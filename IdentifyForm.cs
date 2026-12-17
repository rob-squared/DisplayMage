namespace DisplayMage;

/// <summary>Big translucent label shown briefly on each monitor so you can tell which is which.</summary>
internal sealed class IdentifyForm : Form
{
    public IdentifyForm(MonitorInfo monitor)
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        BackColor = Color.FromArgb(40, 20, 70);
        ForeColor = Color.White;
        Opacity = 0.9;

        var label = new Label
        {
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleCenter,
            Font = new Font("Segoe UI", 28, FontStyle.Bold),
            Text = $"{monitor.Number}\n{monitor.ShortLabel}",
        };
        Controls.Add(label);

        var b = monitor.Bounds;
        int w = Math.Min(520, b.Width / 2), h = Math.Min(260, b.Height / 3);
        Bounds = new Rectangle(b.Left + (b.Width - w) / 2, b.Top + (b.Height - h) / 2, w, h);

        var timer = new System.Windows.Forms.Timer { Interval = 2500 };
        timer.Tick += (_, _) => { timer.Dispose(); Close(); };
        timer.Start();
        label.Click += (_, _) => Close();
    }

    protected override bool ShowWithoutActivation => true;

    public static void ShowAll(IEnumerable<MonitorInfo> monitors)
    {
        foreach (var m in monitors) new IdentifyForm(m).Show();
    }
}
