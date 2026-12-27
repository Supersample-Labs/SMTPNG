using System.ComponentModel;
using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Security.Cryptography.X509Certificates;

namespace DummySmtp;

public sealed partial class MainForm : Form
{
    private readonly NumericUpDown workerCount = QueueNumber(1, 32, 4);
    private readonly NumericUpDown perDestination = QueueNumber(1, 16, 2);
    private readonly NumericUpDown incomingCount = QueueNumber(1, 256, 32);
    private readonly NumericUpDown queueCount = QueueNumber(1, 1000000, 10000);
    private readonly NumericUpDown queueMegabytes = QueueNumber(1, 1048576, 1024);
    private readonly NumericUpDown freeMegabytes = QueueNumber(0, 1048576, 256);
    private readonly NumericUpDown retryMinutes = QueueNumber(1, 1440, 30);
    private readonly NumericUpDown retryDays = QueueNumber(1, 30, 5);
    private readonly CheckBox failureNotices = new() { Text = "Send delivery failure notices to envelope senders", Checked = true, AutoSize = true };
    private readonly DataGridView queueGrid = new() { Dock = DockStyle.Fill, ReadOnly = true, AutoGenerateColumns = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect, MultiSelect = false, RowHeadersVisible = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells };
    private readonly Label queueStatus = new() { AutoSize = true, MaximumSize = new Size(950, 0) };
    private readonly TextBox queueDetail = new() { Dock = DockStyle.Fill, ReadOnly = true, Multiline = true, ScrollBars = ScrollBars.Both, WordWrap = false };
    private long queueRequestId;
    private QueueActionResult? queueResult;
    private QueueRow[] shownQueueRows = Array.Empty<QueueRow>();
    private string lastQueueAlert = "";
    private static NumericUpDown QueueNumber(int minimum, int maximum, int value) => new() { Minimum = minimum, Maximum = maximum, Value = value, Width = 100 };
    private SmtpServer server = new();
    private readonly BindingList<CapturedMail> messages = new();
    private readonly TextBox bind = new() { Text = "0.0.0.0", Width = 110 };
    private readonly NumericUpDown port = new() { Minimum = 1, Maximum = 65535, Value = 25, Width = 75 };
    private readonly Button start = new() { Text = "Start listening", AutoSize = true };
    private readonly Button stop = new() { Text = "Stop", Enabled = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, MinimumSize = new Size(72, 32) };
    private readonly Label status = new() { Text = "Stopped", AutoSize = true, Padding = new Padding(8) };
    private readonly DataGridView grid = new() { Dock = DockStyle.Fill, ReadOnly = true, AutoGenerateColumns = false, AllowUserToAddRows = false, AllowUserToDeleteRows = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect, MultiSelect = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, RowHeadersVisible = false };
    private readonly TextBox detail = new() { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false, Font = new Font("Consolas", 10) };
    private readonly TextBox activity = new() { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical };
    private readonly RadioButton capture = new() { Text = "Capture only", Checked = true, AutoSize = true };
    private readonly RadioButton forwarding = new() { Text = "Upstream SMTP", AutoSize = true };
    private readonly RadioButton direct = new() { Text = "Direct to MX", AutoSize = true };
    private readonly TextBox helo = new() { Width = 270 };
    private readonly CheckBox dkim = new() { Text = "Enable DKIM signing", AutoSize = true };
    private readonly TextBox dkimDomain = new() { Width = 270 };
    private readonly TextBox dkimSelector = new() { Width = 140, Text = "smtp" };
    private readonly TextBox dkimDns = new() { Width = 700, Height = 150, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both };
    private readonly TextBox dmarcDomain = new() { Width = 300 };
    private readonly ComboBox dmarcPolicy = new() { Width = 160, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly TextBox dmarcReport = new() { Width = 350 };
    private readonly ComboBox dmarcDkimAlignment = new() { Width = 80, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly ComboBox dmarcSpfAlignment = new() { Width = 80, DropDownStyle = ComboBoxStyle.DropDownList };
    private string protectedDkimKey = "";
    private readonly TextBox host = new() { Width = 270 };
    private readonly NumericUpDown upstreamPort = new() { Minimum = 1, Maximum = 65535, Value = 587, Width = 85 };
    private readonly CheckBox tls = new() { Text = "Require STARTTLS", Checked = true, AutoSize = true };
    private readonly TextBox username = new() { Width = 270 };
    private readonly TextBox password = new() { Width = 270, UseSystemPasswordChar = true };
    private readonly TextBox allowed = new() { Dock = DockStyle.Fill, Multiline = true, AcceptsReturn = true, ScrollBars = ScrollBars.Both, WordWrap = false, Font = new Font("Consolas", 11), Text = "127.0.0.1\r\n::1" };
    private readonly NotifyIcon tray = new();
    private readonly CheckBox saveEml = new() { Text = "Enable .eml saving", Appearance = Appearance.Button, AutoSize = true };
    private readonly CheckBox incomingTls = new() { Text = "Enable incoming STARTTLS", AutoSize = true };
    private readonly CheckBox requireTls = new() { Text = "Require TLS before accepting mail", AutoSize = true };
    private readonly ComboBox certStore = new() { Width = 160, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly ComboBox certName = new() { Width = 360, Text = "SMTPNG" };
    private readonly Label serviceStatus = new() { AutoSize = true, Padding = new Padding(5) };
    private readonly CheckBox viewService = new() { Text = "View service captures", AutoSize = true };
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 2000 };
    private string indexStamp = "";
    private string SelectedStorage => viewService.Checked ? AppSettings.ServiceLogDirectory : server.StoragePath;

    public MainForm()
    {
        SuspendLayout();
        Font = new Font("Segoe UI", 9);
        ForeColor = Ink;
        Text = "SMTPNG — SMTP capture and relay";
        Size = new Size(1240, 820); MinimumSize = new Size(900, 600);
        StartPosition = FormStartPosition.CenterScreen;
        var toolbar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(8), WrapContents = true };
        var export = new Button { Text = "Export CSV", AutoSize = true };
        var folder = new Button { Text = "Open logs", AutoSize = true };
        var emails = new Button { Text = "Open saved emails", AutoSize = true };
        var clear = new Button { Text = "Clear view", AutoSize = true };
        var help = new Button { Text = "README", AutoSize = true };
        toolbar.Controls.AddRange(new Control[] { new Label { Text = "Bind IP", AutoSize = true, Padding = new Padding(0, 6, 0, 0) }, bind, new Label { Text = "Port", AutoSize = true, Padding = new Padding(0, 6, 0, 0) }, port, start, stop, status, viewService });
        foreach (var button in toolbar.Controls.OfType<Button>())
        { button.AutoSize = true; button.AutoSizeMode = AutoSizeMode.GrowAndShrink; button.MinimumSize = new Size(72, 32); button.Padding = new Padding(6, 3, 6, 3); }
        var inbox = new Panel();
        var activityPage = new Panel();
        var settingsTab = new Panel();
        var limits = SettingsPage();
        var signing = SettingsPage();
        var service = SettingsPage();
        var settingsPanel = SettingsPage();
        settingsTab.Controls.Add(settingsPanel);
        var group = settingsPanel;
        void Row(string label, params Control[] controls)
        {
            var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 0, 0, 6) };
            row.Controls.Add(new Label { Text = label, AutoSize = true, MinimumSize = new Size(300, 0), Padding = new Padding(0, 5, 0, 0) });
            row.Controls.AddRange(controls); group.Controls.Add(row);
        }
        var save = new Button { Text = "Save GUI settings", AutoSize = true };
        Row("Mode", capture, forwarding, direct);
        Row("Public EHLO hostname", helo);
        Row("Upstream SMTP", host, upstreamPort, tls);
        Row("Upstream username", username);
        Row("Upstream password", password);
        var modeHint = new Label { AutoSize = true, MaximumSize = new Size(720, 0), Padding = new Padding(4, 12, 4, 12) };
        group.Controls.Add(modeHint);
        void UpdateMode()
        {
            host.Enabled = upstreamPort.Enabled = tls.Enabled = username.Enabled = password.Enabled = forwarding.Checked;
            modeHint.Text = forwarding.Checked ? "Forward through your SMTP server. Require STARTTLS to prevent unencrypted delivery."
                : direct.Checked ? "Send to recipient MX servers on port 25. Delivery may be unencrypted if STARTTLS is unavailable."
                : "Capture only. Messages stay on this computer. Choose a delivery option above to relay mail.";
        }
        forwarding.CheckedChanged += (_, _) => UpdateMode();
        direct.CheckedChanged += (_, _) => UpdateMode();
        UpdateMode();
        group = signing;
        Row("DKIM", dkim);
        Row("DKIM domain / selector", dkimDomain, dkimSelector);
        var generateDkim = new Button { Text = "Generate DKIM key", AutoSize = true };
        Row("Signing key", generateDkim);
        Row("DNS record to publish", dkimDns);
        void RefreshDkimDns()
        {
            try { dkimDns.Text = protectedDkimKey.Length == 0 ? "Generate a key to see the DNS TXT record." : DkimSigning.DnsRecord(protectedDkimKey, dkimDomain.Text.Trim(), dkimSelector.Text.Trim()); }
            catch (Exception ex) { dkimDns.Text = ex.Message; }
        }
        generateDkim.Click += (_, _) =>
        {
            if (protectedDkimKey.Length > 0 && MessageBox.Show(this, "Replace the existing signing key? Publish the new DNS record before enabling signing.", "Rotate DKIM key", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            using var rsa = System.Security.Cryptography.RSA.Create(2048);
            protectedDkimKey = Secret.Protect(rsa.ExportRSAPrivateKeyPem());
            RefreshDkimDns();
        };
        dkimDomain.TextChanged += (_, _) => RefreshDkimDns();
        dkimSelector.TextChanged += (_, _) => RefreshDkimDns();
        group.Controls.Add(new Label { AutoSize = true, MaximumSize = new Size(850, 0), Text = "Publish the DKIM TXT record before enabling signing. Save/apply settings to retain the generated key. Direct delivery uses outbound TCP 25 and recipient MX records; no upstream credentials are used." });
        group = limits;
        Row("Delivery workers / per destination", workerCount, perDestination);
        Row("Incoming connection limit", incomingCount);
        Row("Queue message / size (MiB) limits", queueCount, queueMegabytes);
        Row("Minimum free disk (MiB)", freeMegabytes);
        Row("Initial retry (minutes) / lifetime (days)", retryMinutes, retryDays);
        Row("Delivery failure notices", failureNotices);
        Row("Message files", saveEml, new Label { AutoSize = true, Text = "Daily logs retained for 30 days", Padding = new Padding(0, 5, 0, 0) });
        Row("GUI emails folder", new TextBox { ReadOnly = true, Width = 520, Text = AppSettings.EmailDirectory });
        Row("Service emails folder", new TextBox { ReadOnly = true, Width = 520, Text = Path.Combine(AppSettings.InstallDirectory, "Emails") });
        saveEml.CheckedChanged += (_, _) => saveEml.Text = saveEml.Checked ? ".eml saving enabled" : "Enable .eml saving";
        group = service;
        var install = new Button { Text = "Install / update service", AutoSize = true };
        var apply = new Button { Text = "Apply settings to service", AutoSize = true };
        var load = new Button { Text = "Load service settings", AutoSize = true };
        Row("Windows service", install, load);
        var startService = new Button { Text = "Start service", AutoSize = true };
        var stopService = new Button { Text = "Stop service", AutoSize = true };
        var remove = new Button { Text = "Uninstall service", AutoSize = true };
        Row("Service controls", startService, stopService, remove);
        Row("GUI logs folder", new TextBox { ReadOnly = true, Width = 520, Text = AppSettings.LogDirectory });
        Row("Service logs folder", new TextBox { ReadOnly = true, Width = 520, Text = AppSettings.ServiceLogDirectory });
        Row("GUI settings file", new TextBox { ReadOnly = true, Width = 520, Text = AppSettings.UserConfig });
        Row("Service settings file", new TextBox { ReadOnly = true, Width = 520, Text = AppSettings.ServiceConfig });
        group.Controls.Add(new Label { AutoSize = true, Text = "Service controls request Windows administrator approval. Stop the listener/service before switching or applying settings.\r\nInstalled service starts automatically with Windows. Closing this window leaves the service running." });
        var accessTab = new Panel();
        var accessLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(12) };
        accessLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize)); accessLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); accessLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        accessLayout.Controls.Add(new Label { AutoSize = true, Dock = DockStyle.Fill, Text = "Allowed relay clients — enter one IP address or CIDR subnet per line.\r\nExamples: 192.168.1.50   •   10.20.0.0/16   •   2001:db8::/32\r\nRules apply to upstream and direct relay. Stop the listener before editing; save/apply in Delivery or Windows service.", Padding = new Padding(0, 0, 0, 10) }, 0, 0);
        var accessSplit = new SplitContainer { Dock = DockStyle.Fill, Size = new Size(900, 350), SplitterDistance = 350 };
        accessSplit.Panel1.Controls.Add(allowed);
        var preview = new DataGridView { Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false, RowHeadersVisible = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, BackgroundColor = SystemColors.Window };
        preview.Columns.Add("Network", "Effective IP / network"); preview.Columns.Add("Type", "Rule type"); accessSplit.Panel2.Controls.Add(preview);
        accessLayout.Controls.Add(accessSplit, 0, 1);
        var validation = new Label { AutoSize = true, Dock = DockStyle.Fill, Padding = new Padding(0, 8, 0, 0) };
        accessLayout.Controls.Add(validation, 0, 2); accessTab.Controls.Add(accessLayout);
        void PreviewRules()
        {
            preview.Rows.Clear(); int errors = 0;
            foreach (var entry in RelayAccess.Entries(allowed.Text))
            {
                try { var rule = RelayNetwork.Parse(entry); preview.Rows.Add(rule.Network, rule.Type); }
                catch (ArgumentException) { int row = preview.Rows.Add(entry, "Invalid rule"); preview.Rows[row].DefaultCellStyle.ForeColor = Color.Firebrick; errors++; }
            }
            validation.Text = errors > 0 ? $"{errors} invalid rule(s). Correct the highlighted entries before saving." : $"{preview.Rows.Count} valid rule(s). Subnets are normalized to their network address in the preview.";
            validation.ForeColor = errors > 0 ? Color.Firebrick : SystemColors.ControlText;
        }
        allowed.TextChanged += (_, _) => PreviewRules(); PreviewRules();
        var tlsTab = new Panel();
        var tlsPanel = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, Padding = new Padding(16) };
        tlsTab.Controls.Add(tlsPanel);
        certStore.Items.AddRange(new object[] { "My", "WebHosting" }); certStore.SelectedIndex = 0;
        tlsPanel.Controls.Add(incomingTls); tlsPanel.Controls.Add(requireTls);
        tlsPanel.Controls.Add(new Label { AutoSize = true, Text = "Local Computer certificate store (My = Personal)", Padding = new Padding(0, 12, 0, 0) }); tlsPanel.Controls.Add(certStore);
        tlsPanel.Controls.Add(new Label { AutoSize = true, Text = "Certificate friendly name — exact match, case-insensitive", Padding = new Padding(0, 10, 0, 0) }); tlsPanel.Controls.Add(certName);
        var certButtons = new FlowLayoutPanel { AutoSize = true };
        var refreshCerts = new Button { Text = "Refresh friendly names", AutoSize = true };
        var checkCert = new Button { Text = "Check certificate", AutoSize = true };
        certButtons.Controls.AddRange(new Control[] { refreshCerts, checkCert }); tlsPanel.Controls.Add(certButtons);
        var certResult = new TextBox { Width = 760, Height = 110, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical };
        tlsPanel.Controls.Add(certResult);
        tlsPanel.Controls.Add(new Label { AutoSize = true, MaximumSize = new Size(850, 0), Text = "SMTPNG selects the newest valid matching certificate with an accessible private key for every STARTTLS handshake. Renewed certificates are used without restarting the listener.\r\nThe sending system must connect using a DNS name on the certificate. The service account needs permission to read its private key.\r\nSave GUI settings or Apply settings to service under Delivery or Windows service. See README for win-acme renewal setup.", Padding = new Padding(0, 8, 0, 0) });
        refreshCerts.Click += (_, _) =>
        {
            try
            {
                var text = certName.Text;
                using var store = new X509Store(certStore.Text, StoreLocation.LocalMachine); store.Open(OpenFlags.ReadOnly | OpenFlags.OpenExistingOnly);
                var certificates = store.Certificates;
                try
                {
                    certName.Items.Clear(); certName.Items.AddRange(certificates.Cast<X509Certificate2>().Where(c => c.HasPrivateKey && c.FriendlyName.Length > 0).Select(c => c.FriendlyName).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(n => n).Cast<object>().ToArray());
                    certName.Text = text; certResult.Text = $"Found {certName.Items.Count} friendly name(s) in Local Computer\\{certStore.Text}.";
                }
                finally { foreach (var cert in certificates) cert.Dispose(); }
            }
            catch (Exception ex) { certResult.Text = ex.Message; }
        };
        checkCert.Click += (_, _) =>
        {
            try
            {
                using var cert = CertificateSelector.Select(new AppSettings { CertificateStore = certStore.Text, CertificateFriendlyName = certName.Text.Trim() });
                certResult.Text = $"Usable as current GUI user: {cert.Subject}\r\nFriendly name: {cert.FriendlyName}\r\nExpires: {cert.NotAfter:yyyy-MM-dd HH:mm:ss}\r\nThumbprint: {cert.Thumbprint}\r\nService private-key permissions are checked separately when the service starts.";
            }
            catch (Exception ex) { certResult.Text = ex.Message; }
        };
        var dmarcTab = new Panel();
        var dmarcPanel = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, Padding = new Padding(12) };
        dmarcTab.Controls.Add(dmarcPanel);
        void DmarcRow(string label, params Control[] controls)
        {
            var row = new FlowLayoutPanel { AutoSize = true, WrapContents = true, MaximumSize = new Size(850, 0) };
            row.Controls.Add(new Label { Text = label, AutoSize = true, Width = 200, Padding = new Padding(0, 5, 0, 0) });
            row.Controls.AddRange(controls); dmarcPanel.Controls.Add(row);
        }
        dmarcPolicy.Items.AddRange(new object[] { "none", "quarantine", "reject" }); dmarcPolicy.SelectedIndex = 0;
        foreach (var combo in new[] { dmarcDkimAlignment, dmarcSpfAlignment }) { combo.Items.AddRange(new object[] { "r", "s" }); combo.SelectedIndex = 0; }
        dmarcPanel.Controls.Add(new Label { AutoSize = true, MaximumSize = new Size(850, 0), Text = "Publish DMARC in your domain's DNS. Start with none (monitoring); review reports and all authorized senders before using quarantine or reject. This policy affects all mail using the domain, including mail sent outside SMTPNG." });
        DmarcRow("Visible From domain", dmarcDomain);
        DmarcRow("Failure policy", dmarcPolicy);
        DmarcRow("Aggregate report email (optional)", dmarcReport);
        DmarcRow("DKIM / SPF alignment", dmarcDkimAlignment, dmarcSpfAlignment);
        dmarcPanel.Controls.Add(new Label { AutoSize = true, MaximumSize = new Size(850, 0), Text = "r = relaxed; s = strict. Use an existing mailbox or report service for reports; SMTPNG does not receive or analyze them. External reporting destinations may require a DNS authorization record from that provider." });
        var dmarcRecord = new TextBox { Width = 800, Height = 90, ReadOnly = true, Multiline = true, ScrollBars = ScrollBars.Both };
        DmarcRow("DNS TXT record to publish", dmarcRecord);
        void RefreshDmarc()
        {
            try { dmarcRecord.Text = "Name: _dmarc." + DmarcSetup.Domain(dmarcDomain.Text) + "\r\nType: TXT\r\nValue: " + DmarcSetup.Record(dmarcDomain.Text, dmarcPolicy.Text, dmarcReport.Text.Trim(), dmarcDkimAlignment.Text, dmarcSpfAlignment.Text); }
            catch (ArgumentException ex) { dmarcRecord.Text = ex.Message; }
        }
        foreach (var control in new Control[] { dmarcDomain, dmarcPolicy, dmarcReport, dmarcDkimAlignment, dmarcSpfAlignment }) control.TextChanged += (_, _) => RefreshDmarc();
        var checkDmarc = new Button { Text = "Check published DNS and DKIM alignment", AutoSize = true };
        DmarcRow("", checkDmarc);
        var dmarcResult = new TextBox { Width = 800, Height = 190, ReadOnly = true, Multiline = true, ScrollBars = ScrollBars.Vertical };
        DmarcRow("Check results", dmarcResult);
        checkDmarc.Click += async (_, _) =>
        {
            checkDmarc.Enabled = false; dmarcResult.Text = "Checking DNS...";
            try
            {
                var snapshot = new AppSettings { DmarcDomain = dmarcDomain.Text.Trim(), DmarcPolicy = dmarcPolicy.Text, DmarcReportAddress = dmarcReport.Text.Trim(), DmarcDkimAlignment = dmarcDkimAlignment.Text, DmarcSpfAlignment = dmarcSpfAlignment.Text, DkimEnabled = dkim.Checked, DkimDomain = dkimDomain.Text.Trim(), DkimSelector = dkimSelector.Text.Trim(), ProtectedDkimKey = protectedDkimKey };
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(25));
                var result = await DmarcSetup.CheckAsync(snapshot, timeout.Token);
                if (!IsDisposed) dmarcResult.Text = result;
            }
            catch (Exception ex) { if (!IsDisposed) dmarcResult.Text = ex is OperationCanceledException ? "DNS check timed out. Try again." : ex.Message; }
            finally { if (!IsDisposed) checkDmarc.Enabled = true; }
        };
        RefreshDmarc();
        var queueTab = new Panel();
        var queueLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Padding = new Padding(8) };
        queueLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize)); queueLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        queueLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 65)); queueLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 35));
        var queueButtons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
        var refreshQueue = new Button { Text = "Refresh", AutoSize = true };
        var retryQueue = new Button { Text = "Retry selected", AutoSize = true };
        var pauseQueue = new Button { Text = "Pause", AutoSize = true };
        var resumeQueue = new Button { Text = "Resume", AutoSize = true };
        var inspectQueue = new Button { Text = "Inspect", AutoSize = true };
        var exportQueue = new Button { Text = "Export .eml", AutoSize = true };
        queueButtons.Controls.AddRange(new Control[] { refreshQueue, retryQueue, pauseQueue, resumeQueue, inspectQueue, exportQueue });
        queueLayout.Controls.Add(queueButtons, 0, 0); queueLayout.Controls.Add(queueStatus, 0, 1); queueLayout.Controls.Add(queueGrid, 0, 2); queueLayout.Controls.Add(queueDetail, 0, 3); queueTab.Controls.Add(queueLayout);
        async Task QueueAction(string action, bool exportBody = false)
        {
            try
            {
                queueRequestId = (queueGrid.CurrentRow?.DataBoundItem as QueueRow)?.RecipientId ?? 0;
                if (action is "queue-retry" or "queue-read" && queueRequestId == 0) throw new InvalidOperationException("Select a recipient first.");
                if (viewService.Checked)
                {
                    if (!await ServiceAction(action)) return;
                }
                else
                {
                    var owned = server.Queue;
                    if (owned == null && !File.Exists(Path.Combine(server.QueueDirectory, "queue.db"))) throw new IOException("No GUI relay queue yet. Enable a relay mode and start the listener.");
                    using var inspector = owned == null ? new QueueStore(server.QueueDirectory, owner: false) : null;
                    var store = owned ?? inspector!;
                    if (action == "queue-retry") store.Retry(queueRequestId);
                    if (action == "queue-pause") store.SetPaused(true);
                    if (action == "queue-resume") store.SetPaused(false);
                    queueResult = new(store.Overview(), store.Paused, action == "queue-read" ? store.ReadBody(queueRequestId) : null);
                }
                ShowQueueResult();
                if (action == "queue-read" && queueResult?.Body is { } body)
                {
                    if (exportBody)
                    {
                        using var dialog = new SaveFileDialog { Filter = "Email|*.eml", FileName = "queued-message.eml" };
                        if (dialog.ShowDialog(this) == DialogResult.OK) await File.WriteAllTextAsync(dialog.FileName, body, Encoding.Latin1);
                    }
                    else queueDetail.Text = body.Length <= 65536 ? body : body[..65536] + "\r\n[Preview truncated; export for full content]";
                    queueResult = queueResult with { Body = null };
                }
            }
            catch (Exception ex) { queueStatus.Text = "QUEUE ALERT: " + ex.Message; queueStatus.ForeColor = Color.Firebrick; }
        }
        refreshQueue.Click += async (_, _) => await QueueAction("queue-list");
        retryQueue.Click += async (_, _) => await QueueAction("queue-retry");
        pauseQueue.Click += async (_, _) => await QueueAction("queue-pause");
        resumeQueue.Click += async (_, _) => await QueueAction("queue-resume");
        inspectQueue.Click += async (_, _) => await QueueAction("queue-read");
        exportQueue.Click += async (_, _) => await QueueAction("queue-read", true);
        queueStatus.Text = "Relay mail is durably queued before acceptance. Select View service captures to manage the service queue (administrator approval). Failed messages are retained; delivered bodies are released. Showing up to 500 recipients.";
        queueGrid.SelectionChanged += (_, _) => { if (queueGrid.CurrentRow?.DataBoundItem is QueueRow row) queueDetail.Text = $"Subject: {row.Subject}\r\nQueue ID: {row.MessageId}\r\nRecipient: {row.Recipient}\r\nState: {row.State}\r\nAttempts: {row.Attempts}\r\nLast error: {row.LastError}"; };
        var split = new SplitContainer { Dock = DockStyle.Fill, Size = new Size(900, 600), Orientation = Orientation.Horizontal, SplitterDistance = 340, SplitterWidth = 8 };
        split.Panel1.Controls.Add(grid);
        split.Panel2.Controls.Add(detail);
        var trace = new Button { Text = "Find in activity", AutoSize = true, Enabled = false };
        var inboxTools = Actions(trace, export, emails, clear);
        inbox.Controls.Add(split);
        inbox.Controls.Add(inboxTools);
        var reset = new Button { Text = "Reset filter", AutoSize = true };
        reset.Click += (_, _) => logFilter.Clear();
        logFilter.TextChanged += (_, _) => RenderLog();
        activityPage.Controls.Add(activity);
        activityPage.Controls.Add(Actions(new Label { Text = "Search", AutoSize = true, Padding = new Padding(0, 5, 4, 0) }, logFilter, reset, folder, new Label { Text = "Recent activity  •  30 days on disk", AutoSize = true, Padding = new Padding(6) }));
        var navigate = BuildWorkspace(toolbar, help, save, apply,
            ("Messages", inbox), ("Delivery queue", queueTab), ("Activity log", activityPage),
            ("Delivery", settingsTab), ("Storage and limits", limits), ("Relay access", accessTab),
            ("Incoming TLS", tlsTab), ("DKIM signing", signing), ("DMARC setup", dmarcTab), ("Windows service", service));
        trace.Click += (_, _) =>
        {
            if (grid.CurrentRow?.DataBoundItem is not CapturedMail mail) return;
            logFilter.Text = mail.Delivery.StartsWith("Queued ") ? mail.Delivery[7..] : mail.Subject;
            navigate(activityPage);
        };
        grid.SelectionChanged += (_, _) => trace.Enabled = grid.CurrentRow?.DataBoundItem is CapturedMail;
        stop.EnabledChanged += (_, _) => limits.Enabled = signing.Enabled = service.Enabled = viewService.Enabled = !stop.Enabled;
        ResumeLayout(true);
        foreach (var (property, label, weight) in new[] { ("Received", "Received", 18f), ("From", "From", 22f), ("To", "To", 28f), ("Subject", "Subject", 35f), ("Remote", "Client", 18f), ("Delivery", "Delivery", 16f) })
            grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = property, HeaderText = label, FillWeight = weight });
        grid.Columns[0].DefaultCellStyle.Format = "yyyy-MM-dd HH:mm:ss";
        grid.DataSource = messages;
        grid.Paint += (_, e) =>
        {
            if (messages.Count != 0) return;
            var hint = viewService.Checked ? "No service captures to display." : stop.Enabled
                ? "Waiting for incoming mail..." : "Start listening to capture mail or select View service captures.";
            TextRenderer.DrawText(e.Graphics, hint, Font, new Rectangle(0, 40, grid.Width, Math.Max(0, grid.Height - 40)),
                Color.SlateGray, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
        };
        stop.EnabledChanged += (_, _) => grid.Invalidate();
        viewService.CheckedChanged += (_, _) => grid.Invalidate();
        grid.SelectionChanged += (_, _) =>
        {
            if (grid.CurrentRow?.DataBoundItem is CapturedMail mail)
            {
                string raw = mail.Raw;
                try { if (raw.Length == 0 && File.Exists(mail.File)) raw = ReadPreview(mail.File); }
                catch (Exception ex) { raw = ex.Message; }
                if (raw.Length == 0 && mail.File.Length == 0) raw = "Message content was not saved. Enable .eml saving to retain future message bodies.";
                detail.Text = $"Saved: {(mail.File.Length == 0 ? "Not saved (.eml saving disabled)" : mail.File)}\r\nStatus: {mail.Delivery}\r\nEnvelope from: <{mail.From}>\r\nEnvelope to: {mail.To}\r\n\r\n{raw}";
            }
            else detail.Clear();
        };
        start.Click += async (_, _) =>
        {
            if (!IPAddress.TryParse(bind.Text.Trim(), out var ip)) { MessageBox.Show(this, "Enter a valid bind IP address."); return; }
            try
            {
                var settings = ReadSettings(); if (!await SaveGuiSettings(settings)) return;
                if (WindowsService.State() is "Running" or "Starting") throw new InvalidOperationException("Stop the Windows service before starting the GUI listener.");
                server = new SmtpServer(settings);
                server.Log += value => Ui(() =>
                {
                    if (viewService.Checked) return;
                    Log(value);
                    if (value.StartsWith("LOG ALERT:") || value.StartsWith("Metadata log failed")) status.Text = "Log write failed — see Activity log";
                    if (value.StartsWith("QUEUE ALERT:", StringComparison.Ordinal)) ShowQueueAlert(value);
                });
                server.Received += mail => Ui(() =>
                {
                    if (viewService.Checked) return;
                    messages.Insert(0, mail);
                    while (messages.Count > 1000 || messages.Sum(m => (long)m.Raw.Length) > 4 * 1024 * 1024)
                        messages.RemoveAt(messages.Count - 1);
                    if (!status.Text.StartsWith("Log write failed")) status.Text = $"Listening • {messages.Count} in view";
                });
                viewService.Checked = false;
                server.Start(ip, (int)port.Value); start.Enabled = false; stop.Enabled = true; bind.Enabled = port.Enabled = false; settingsPanel.Enabled = false; allowed.Enabled = false; tlsPanel.Enabled = false; status.Text = settings.RelayEnabled ? "Listening / relay" : "Listening / capture";
            }
            catch (Exception ex) { MessageBox.Show(this, $"Cannot start listener: {ex.Message}\n\nCheck whether another program is using this port.", "SMTP listener", MessageBoxButtons.OK, MessageBoxIcon.Error); }
        };
        stop.Click += (_, _) => { server.Stop(); start.Enabled = true; stop.Enabled = false; bind.Enabled = port.Enabled = true; settingsPanel.Enabled = true; allowed.Enabled = true; tlsPanel.Enabled = true; status.Text = "Stopped"; Log("Listener stopped."); };
        help.Click += (_, _) => { try { var path = Path.Combine(AppContext.BaseDirectory, "README.md"); if (!File.Exists(path)) InstallationFiles.Write(AppContext.BaseDirectory); Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); } catch (Exception ex) { MessageBox.Show(this, ex.Message); } };
        clear.Click += (_, _) => { messages.Clear(); detail.Clear(); };
        folder.Click += (_, _) => { try { Directory.CreateDirectory(SelectedStorage); Process.Start(new ProcessStartInfo(SelectedStorage) { UseShellExecute = true }); } catch (Exception ex) { MessageBox.Show(this, ex.Message); } };
        emails.Click += (_, _) =>
        {
            try
            {
                var path = viewService.Checked ? Path.Combine(AppSettings.InstallDirectory, "Emails") : AppSettings.EmailDirectory;
                if (!Directory.Exists(path)) { MessageBox.Show(this, "No saved email folder yet. Enable .eml saving and start the listener or install the service."); return; }
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message); }
        };
        export.Click += (_, _) =>
        {
            using var dialog = new SaveFileDialog { Filter = "CSV file|*.csv", FileName = "smtp-captures.csv" };
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            static string Csv(string text) => "\"" + text.Replace("\"", "\"\"") + "\"";
            try
            {
                var lines = new List<string> { "Received,From,To,Subject,Client,MessageFile,Delivery" };
                lines.AddRange(messages.Select(m => string.Join(",", new[] { m.Received.ToString("O"), m.From, m.To, m.Subject, m.Remote, m.File, m.Delivery }.Select(Csv))));
                File.WriteAllLines(dialog.FileName, lines, new UTF8Encoding(true));
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "Export failed"); }
        };
        save.Click += async (_, _) => { try { if (await SaveGuiSettings(ReadSettings())) Log("GUI settings saved. Service settings require Apply settings to service."); } catch (Exception ex) { MessageBox.Show(this, ex.Message); } };
        load.Click += async (_, _) => await ServiceAction("load");
        install.Click += async (_, _) => await ServiceAction("install");
        apply.Click += async (_, _) => await ServiceAction("configure");
        startService.Click += async (_, _) => { if (!stop.Enabled && await ServiceAction("start")) viewService.Checked = true; };
        stopService.Click += async (_, _) => await ServiceAction("stop");
        remove.Click += async (_, _) => await ServiceAction("uninstall");
        viewService.CheckedChanged += (_, _) => { messages.Clear(); status.Text = viewService.Checked ? "Service captures" : "Listener stopped"; SetActivity(""); queueDetail.Clear(); queueResult = null; shownQueueRows = Array.Empty<QueueRow>(); queueGrid.DataSource = null; lastQueueAlert = ""; indexStamp = ""; logFilter.Clear(); if (!viewService.Checked) LoadLocalActivity(); PollService(); };
        timer.Tick += (_, _) =>
        {
            PollService();
            if (queueTab.Visible && !viewService.Checked && server.Queue is { } store)
            {
                try { queueResult = new(store.Overview(), store.Paused); ShowQueueResult(); }
                catch (Exception ex) { queueStatus.Text = "QUEUE ALERT: " + ex.Message; }
            }
        }; timer.Start();
        try { LoadSettings(AppSettings.LoadGui()); }
        catch (UnauthorizedAccessException) { Shown += async (_, _) => await ServiceAction("load-gui"); }
        catch (Exception ex) { Log($"Settings could not be loaded: {ex.Message}"); }
        LoadLocalActivity();
        PollService();
        using (var iconStream = typeof(MainForm).Assembly.GetManifestResourceStream("SMTPNG.ico"))
        {
            if (iconStream != null) { using var loaded = new Icon(iconStream); Icon = (Icon)loaded.Clone(); }
        }
        tray.Icon = Icon; tray.Text = "SMTPNG — SMTP capture and relay";
        var trayMenu = new ContextMenuStrip();
        void RestoreWindow() { Show(); WindowState = FormWindowState.Normal; Activate(); }
        trayMenu.Items.Add("Open SMTPNG", null, (_, _) => RestoreWindow());
        var trayStart = trayMenu.Items.Add("Start GUI listener", null, (_, _) => { RestoreWindow(); start.PerformClick(); });
        var trayStop = trayMenu.Items.Add("Stop GUI listener", null, (_, _) => { RestoreWindow(); stop.PerformClick(); });
        trayMenu.Items.Add(new ToolStripSeparator()); trayMenu.Items.Add("Exit SMTPNG", null, (_, _) => Close());
        trayMenu.Opening += (_, _) => { trayStart.Enabled = start.Enabled; trayStop.Enabled = stop.Enabled; };
        tray.ContextMenuStrip = trayMenu; tray.DoubleClick += (_, _) => RestoreWindow(); tray.Visible = true;
        Resize += (_, _) => { if (WindowState == FormWindowState.Minimized) Hide(); };
        FormClosing += (_, _) => { tray.Visible = false; tray.Dispose(); trayMenu.Dispose(); timer.Stop(); timer.Dispose(); server.Stop(); };
    }

    private static string ReadPreview(string path)
    {
        using var reader = new StreamReader(path, Encoding.Latin1);
        var buffer = new char[65536]; var count = reader.ReadBlock(buffer, 0, buffer.Length);
        return new string(buffer, 0, count) + (reader.Peek() < 0 ? "" : "\r\n[Preview truncated]");
    }

    private AppSettings ReadSettings()
    {
        var settings = new AppSettings { DeliveryWorkers = (int)workerCount.Value, ConnectionsPerDestination = (int)perDestination.Value, MaxIncomingConnections = (int)incomingCount.Value, MaxQueueMessages = (int)queueCount.Value, MaxQueueMegabytes = (int)queueMegabytes.Value, MinimumFreeDiskMegabytes = (int)freeMegabytes.Value, RetryMinutes = (int)retryMinutes.Value, RetryDays = (int)retryDays.Value, NotifyDeliveryFailures = failureNotices.Checked, BindAddress = bind.Text.Trim(), Port = (int)port.Value, Forwarding = forwarding.Checked, DirectDelivery = direct.Checked, HeloHostname = helo.Text.Trim(), DkimEnabled = dkim.Checked, DkimDomain = dkimDomain.Text.Trim(), DkimSelector = dkimSelector.Text.Trim(), ProtectedDkimKey = protectedDkimKey, UpstreamHost = host.Text.Trim(), UpstreamPort = (int)upstreamPort.Value, StartTls = tls.Checked, Username = username.Text, ProtectedPassword = Secret.Protect(password.Text), AllowedClients = string.Join(";", RelayAccess.Entries(allowed.Text)), IncomingStartTls = incomingTls.Checked, RequireIncomingTls = requireTls.Checked, CertificateStore = certStore.Text, CertificateFriendlyName = certName.Text.Trim(), SaveEml = saveEml.Checked, DmarcDomain = dmarcDomain.Text.Trim(), DmarcPolicy = dmarcPolicy.Text, DmarcReportAddress = dmarcReport.Text.Trim(), DmarcDkimAlignment = dmarcDkimAlignment.Text, DmarcSpfAlignment = dmarcSpfAlignment.Text };
        settings.Validate(); return settings;
    }

    private void LoadSettings(AppSettings settings)
    {
        workerCount.Value = settings.DeliveryWorkers; perDestination.Value = settings.ConnectionsPerDestination; incomingCount.Value = settings.MaxIncomingConnections;
        queueCount.Value = settings.MaxQueueMessages; queueMegabytes.Value = settings.MaxQueueMegabytes; freeMegabytes.Value = settings.MinimumFreeDiskMegabytes;
        retryMinutes.Value = settings.RetryMinutes; retryDays.Value = settings.RetryDays; failureNotices.Checked = settings.NotifyDeliveryFailures;
        bind.Text = settings.BindAddress; port.Value = settings.Port; forwarding.Checked = settings.Forwarding;
        host.Text = settings.UpstreamHost; upstreamPort.Value = settings.UpstreamPort; tls.Checked = settings.StartTls;
        username.Text = settings.Username; password.Text = Secret.Unprotect(settings.ProtectedPassword); allowed.Text = string.Join(Environment.NewLine, RelayAccess.Entries(settings.AllowedClients));
        incomingTls.Checked = settings.IncomingStartTls; requireTls.Checked = settings.RequireIncomingTls; certStore.SelectedItem = settings.CertificateStore; certName.Text = settings.CertificateFriendlyName;
        saveEml.Checked = settings.SaveEml;
        dmarcDomain.Text = settings.DmarcDomain; dmarcPolicy.SelectedItem = settings.DmarcPolicy; dmarcReport.Text = settings.DmarcReportAddress;
        dmarcDkimAlignment.SelectedItem = settings.DmarcDkimAlignment; dmarcSpfAlignment.SelectedItem = settings.DmarcSpfAlignment;
        direct.Checked = settings.DirectDelivery; capture.Checked = !settings.RelayEnabled; helo.Text = settings.HeloHostname;
        protectedDkimKey = settings.ProtectedDkimKey; dkim.Checked = settings.DkimEnabled;
        dkimDomain.Text = settings.DkimDomain; dkimSelector.Text = settings.DkimSelector;
        dkimDns.Text = protectedDkimKey.Length == 0 ? "Generate a key to see the DNS TXT record." : DkimSigning.DnsRecord(protectedDkimKey, settings.DkimDomain, settings.DkimSelector);
    }

    private async Task<bool> SaveGuiSettings(AppSettings settings)
    {
        try { settings.Save(AppSettings.UserConfig); return true; }
        catch (UnauthorizedAccessException) { return await ServiceAction("save-gui"); }
    }

    private async Task<bool> ServiceAction(string action)
    {
        var config = Path.Combine(Path.GetTempPath(), $"DummySmtp-{Guid.NewGuid():N}.json");
        var result = config + ".result";
        try
        {
            if (stop.Enabled) throw new InvalidOperationException("Stop the GUI listener first.");
            if (action is "install" or "configure" or "save-gui") ReadSettings().Save(config);
            if (action.StartsWith("queue-", StringComparison.Ordinal)) File.WriteAllText(config, JsonSerializer.Serialize(new QueueRequest(queueRequestId)));
            var info = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden };
            info.Arguments = $"--service-action {action} \"{config}\" \"{result}\"";
            Enabled = false;
            using var process = Process.Start(info) ?? throw new IOException("Could not start service management.");
            await process.WaitForExitAsync();
            var outcome = File.Exists(result) ? File.ReadAllText(result) : "Service management did not return a result.";
            if (outcome != "OK") throw new InvalidOperationException(outcome);
            if (action is "load" or "load-gui") LoadSettings(AppSettings.Load(config));
            if (action.StartsWith("queue-", StringComparison.Ordinal)) queueResult = JsonSerializer.Deserialize<QueueActionResult>(File.ReadAllText(config));
            Log($"Service action completed: {action}." );
            if (action is "install" or "configure") MessageBox.Show(this, "Service settings saved. Install / update service copies this release and its dependencies; Apply settings changes configuration only. Click Start service afterward.", "Windows service");
            return true;
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Windows service", MessageBoxButtons.OK, MessageBoxIcon.Information); return false; }
        finally
        {
            Enabled = true;
            try { File.Delete(config); File.Delete(result); } catch (IOException) { }
            PollService();
        }
    }

    private void ShowQueueResult()
    {
        if (queueResult == null) return;
        var value = queueResult.Overview;
        var id = (queueGrid.CurrentRow?.DataBoundItem as QueueRow)?.RecipientId;
        if (!shownQueueRows.SequenceEqual(value.Rows))
        {
            shownQueueRows = value.Rows;
            queueGrid.DataSource = value.Rows;
        }
        foreach (DataGridViewRow row in queueGrid.Rows) if ((row.DataBoundItem as QueueRow)?.RecipientId == id) { queueGrid.CurrentCell = row.Cells[0]; break; }
        queueStatus.Text = $"{(queueResult.Paused ? "PAUSED — " : "")}Pending/retrying: {value.Pending} | Sending: {value.Sending} | Failed: {value.Failed} | Delivered: {value.Delivered} | Stored bodies: {value.BodyBytes / 1048576.0:F1} MiB | Oldest pending (UTC): {value.OldestPendingUtc:yyyy-MM-dd HH:mm}\r\nFailed bodies are retained. Retry targets only the selected recipient. Pause stops new attempts; in-flight sends finish.";
        queueStatus.ForeColor = value.Failed > 0 || value.OldestPendingUtc < DateTime.UtcNow.AddHours(-1) ? Color.Firebrick : SystemColors.ControlText;
    }

    private void ShowQueueAlert(string text)
    {
        queueStatus.Text = text; queueStatus.ForeColor = Color.Firebrick;
        if (lastQueueAlert == text) return;
        lastQueueAlert = text;
        tray.ShowBalloonTip(10000, "SMTPNG delivery queue needs attention", text, ToolTipIcon.Warning);
    }

    private void PollService()
    {
        serviceStatus.Text = "Service: " + WindowsService.State();
        if (!viewService.Checked) return;
        try
        {
            var log = DailyLogs.Files(SelectedStorage, "activity").FirstOrDefault();
            var text = log == null ? "" : DailyLogs.Tail(log);
            if (!recentActivity.Equals(text.AsSpan()))
            {
                SetActivity(text);
                var alert = text.Split('\n').LastOrDefault(line => line.Contains("QUEUE ALERT:", StringComparison.Ordinal));
                if (alert != null) ShowQueueAlert(alert.Trim());
            }
            var indexes = DailyLogs.Files(SelectedStorage, "messages");
            var stamp = string.Join("|", indexes.Select(p => p + ":" + new FileInfo(p).Length));
            if (stamp == indexStamp && status.Text != "Service logs unavailable") return;
            // Service appends may race with reads; retry incomplete JSON lines on the next tick.
            var rows = new List<CapturedMail>();
            foreach (var index in indexes)
            {
                if (rows.Count >= 1000) break;
                using var stream = new FileStream(index, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                bool tail = stream.Length > 4 * 1024 * 1024;
                if (tail) stream.Seek(-4 * 1024 * 1024, SeekOrigin.End);
                using var reader = new StreamReader(stream);
                if (tail) reader.ReadLine();
                var dayRows = new List<CapturedMail>();
                while (reader.ReadLine() is { } line)
                {
                    CapturedMail? mail;
                    try { mail = JsonSerializer.Deserialize<CapturedMail>(line); }
                    catch (JsonException) { continue; }
                    if (mail != null) dayRows.Add(mail);
                    if (dayRows.Count > 1000) dayRows.RemoveAt(0);
                }
                rows.AddRange(dayRows.OrderByDescending(m => m.Received).Take(1000 - rows.Count));
            }
            messages.RaiseListChangedEvents = false;
            messages.Clear(); foreach (var mail in rows.OrderByDescending(m => m.Received)) messages.Add(mail);
            messages.RaiseListChangedEvents = true; messages.ResetBindings(); indexStamp = stamp;
            status.Text = $"Service captures • {messages.Count} in view";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            status.Text = "Service logs unavailable";
            SetActivity($"Cannot read service logs: {ex.Message}");
        }
    }

    private void Ui(Action action)
    {
        if (IsDisposed || !IsHandleCreated) return;
        try { BeginInvoke((Action)(() => { if (!IsDisposed) action(); })); }
        catch (InvalidOperationException) { }
    }
    private void Log(string text)
    {
        var line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {text}\r\n";
        if (recentActivity.Length > 200000) SetActivity(recentActivity.ToString(100000, recentActivity.Length - 100000));
        recentActivity.Append(line);
        if (line.Contains(logFilter.Text, StringComparison.OrdinalIgnoreCase)) activity.AppendText(line);
    }
}
