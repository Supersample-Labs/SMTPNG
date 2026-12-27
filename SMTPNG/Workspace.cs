namespace DummySmtp;

public sealed partial class MainForm
{
    private static readonly Color Ink = Color.FromArgb(27, 45, 68);
    private static readonly Color Accent = Color.FromArgb(0, 106, 104);
    private static readonly Color Paper = Color.FromArgb(242, 246, 250);
    private readonly TextBox logFilter = new() { Width = 350, PlaceholderText = "Filter by subject, address or queue ID", AccessibleName = "Filter recent activity" };
    private readonly System.Text.StringBuilder recentActivity = new();

    private void LoadLocalActivity()
    {
        try
        {
            var path = DailyLogs.Files(SelectedStorage, "activity").FirstOrDefault();
            if (path != null) SetActivity(DailyLogs.Tail(path) + recentActivity);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { Log($"Cannot read activity log: {ex.Message}"); }
    }

    private void SetActivity(string text)
    {
        recentActivity.Clear().Append(text);
        RenderLog();
    }

    private void RenderLog()
    {
        activity.Text = logFilter.Text.Length == 0 ? recentActivity.ToString() :
            string.Concat(recentActivity.ToString().Split('\n').Where(line => line.Contains(logFilter.Text, StringComparison.OrdinalIgnoreCase))
                .Select(line => line.TrimEnd('\r') + "\r\n"));
        activity.SelectionStart = activity.TextLength;
        activity.ScrollToCaret();
    }

    private static FlowLayoutPanel SettingsPage() => new()
    {
        Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false,
        AutoScroll = true, Padding = new Padding(14), BackColor = Color.White
    };

    private static FlowLayoutPanel Actions(params Control[] controls)
    {
        var row = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(0, 2, 0, 9) };
        row.Controls.AddRange(controls);
        return row;
    }

    private Action<Panel> BuildWorkspace(FlowLayoutPanel toolbar, Button help, Button save, Button apply,
        params (string Title, Panel Page)[] pages)
    {
        BackColor = Paper;
        toolbar.BackColor = Color.White;
        toolbar.Padding = new Padding(14, 9, 8, 9);
        status.ForeColor = Accent;
        status.Text = "Stopped";
        viewService.Padding = new Padding(6, 4, 0, 0);
        int navWidth = Math.Max(171, pages.Max(item => TextRenderer.MeasureText(item.Title, Font).Width) + 26);
        var sidebar = new FlowLayoutPanel { Dock = DockStyle.Left, Width = navWidth + 40, BackColor = Ink,
            FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, Padding = new Padding(9, 12, 0, 8) };
        void Caption(string label, float size) => sidebar.Controls.Add(new Label
        {
            Text = label, AutoSize = true, ForeColor = size > 12 ? Color.White : Color.FromArgb(151, 202, 214),
            Font = new Font("Segoe UI", size, FontStyle.Bold), Margin = new Padding(12, 14, 0, 8)
        });
        Caption("SMTPNG", 18);
        var body = new Panel { Dock = DockStyle.Fill, Padding = new Padding(18, 8, 18, 14) };
        var title = new Label { Dock = DockStyle.Top, Height = 54, TextAlign = ContentAlignment.MiddleLeft,
            Font = new Font("Segoe UI Semibold", 17) };
        var footer = Actions(save, apply);
        footer.Dock = DockStyle.Bottom;
        footer.Padding = new Padding(0, 10, 0, 0);
        var buttons = new Dictionary<Panel, Button>();
        void Navigate(Panel page)
        {
            body.SuspendLayout();
            foreach (var (name, target) in pages)
            {
                var active = page == target;
                target.Visible = active;
                buttons[target].BackColor = active ? Accent : Ink;
                if (active) title.Text = name;
            }
            footer.Visible = page != pages[0].Page && page != pages[1].Page && page != pages[2].Page;
            body.ResumeLayout(true);
        }
        foreach (var (name, page) in pages)
        {
            if (page == pages[0].Page) Caption("MONITOR", 9);
            if (page == pages[3].Page) Caption("CONFIGURE", 9);
            if (page == pages[6].Page) Caption("SECURITY", 9);
            if (page == pages[9].Page) Caption("SYSTEM", 9);
            page.Dock = DockStyle.Fill;
            page.Visible = false;
            body.Controls.Add(page);
            var button = new Button { Text = name, Width = navWidth, Height = Math.Max(39, Font.Height + 14), FlatStyle = FlatStyle.Flat,
                TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(8, 0, 0, 0), ForeColor = Color.White,
                Margin = new Padding(2, 1, 2, 1), Cursor = Cursors.Hand };
            button.FlatAppearance.BorderSize = 0;
            button.FlatAppearance.MouseOverBackColor = Color.FromArgb(39, 83, 105);
            button.Click += (_, _) => Navigate(page);
            buttons.Add(page, button);
            sidebar.Controls.Add(button);
            StyleControls(page);
        }
        help.Text = "User guide";
        help.ForeColor = Color.White;
        help.FlatStyle = FlatStyle.Flat;
        help.FlatAppearance.BorderSize = 0;
        help.Cursor = Cursors.Hand;
        help.Margin = new Padding(10, 14, 0, 0);
        sidebar.Controls.Add(help);
        var heading = new Panel { Dock = DockStyle.Top, Height = 54 };
        title.Dock = DockStyle.Fill;
        serviceStatus.Dock = DockStyle.Right;
        serviceStatus.ForeColor = Color.SlateGray;
        serviceStatus.Padding = new Padding(5, 17, 3, 0);
        heading.Controls.Add(title);
        heading.Controls.Add(serviceStatus);
        body.Controls.Add(heading);
        body.Controls.Add(footer);
        var main = new Panel { Dock = DockStyle.Fill };
        main.Controls.Add(body);
        main.Controls.Add(toolbar);
        Controls.Add(main);
        Controls.Add(sidebar);
        StyleControls(toolbar);
        StyleControls(footer);
        save.Enabled = apply.Enabled = !stop.Enabled;
        stop.EnabledChanged += (_, _) => save.Enabled = apply.Enabled = !stop.Enabled;
        Navigate(pages[0].Page);
        return Navigate;
    }

    private void StyleControls(Control parent)
    {
        foreach (Control control in parent.Controls)
        {
            switch (control)
            {
                case Button button:
                    bool primary = button == start || button.Text == "Save GUI settings";
                    button.FlatStyle = FlatStyle.Flat;
                    button.FlatAppearance.BorderSize = primary ? 0 : 1;
                    button.FlatAppearance.BorderColor = Color.FromArgb(198, 211, 222);
                    button.BackColor = primary ? Accent : Color.White;
                    button.ForeColor = primary ? Color.White : Ink;
                    button.Cursor = Cursors.Hand;
                    button.Padding = new Padding(7, 3, 7, 3);
                    button.AutoSizeMode = AutoSizeMode.GrowAndShrink;
                    break;
                case DataGridView table:
                    table.BackgroundColor = Color.White;
                    table.BorderStyle = BorderStyle.None;
                    table.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
                    table.GridColor = Paper;
                    table.EnableHeadersVisualStyles = false;
                    table.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
                    table.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle { BackColor = Color.FromArgb(223, 233, 241),
                        ForeColor = Ink, Font = new Font("Segoe UI Semibold", 10), Padding = new Padding(4) };
                    table.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.EnableResizing;
                    table.ColumnHeadersHeight = 40;
                    table.RowTemplate.Height = 36;
                    table.DefaultCellStyle.Padding = new Padding(4, 0, 4, 0);
                    table.DefaultCellStyle.SelectionBackColor = Color.FromArgb(201, 239, 234);
                    table.DefaultCellStyle.SelectionForeColor = Ink;
                    table.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(248, 250, 252);
                    break;
                case TextBox box:
                    box.BorderStyle = BorderStyle.FixedSingle;
                    if (box.ReadOnly) box.BackColor = Color.White;
                    if (box == activity || box == queueDetail) box.Font = new Font("Consolas", 10);
                    break;
                case Panel or SplitContainer or GroupBox:
                    StyleControls(control);
                    break;
            }
        }
    }
}
