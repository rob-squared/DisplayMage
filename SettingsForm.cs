using System.Text.Json;

namespace DisplayMage;

internal sealed class SettingsForm : Form
{
    private readonly WallpaperEngine _engine;
    private readonly AppSettings _working;
    private readonly List<(MonitorConfig Cfg, Func<bool> Validate)> _rows = new();
    private readonly ComboBox _fit = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 140 };
    private readonly CheckBox _startup = new() { Text = "Start DisplayMage when I sign in", AutoSize = true };

    private static readonly string[] Extensions = { ".jpg", ".jpeg", ".jfif", ".png", ".bmp", ".gif", ".tif", ".tiff", ".webp" };

    public SettingsForm(WallpaperEngine engine)
    {
        _engine = engine;
        // Edit a copy so Cancel really cancels.
        _working = JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(engine.Settings))!;

        Text = "DisplayMage Settings";
        Icon = AppIcon.Get(new Size(32, 32));
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Segoe UI", 9f);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(12);

        var root = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 1 };
        Controls.Add(root);

        root.Controls.Add(new Label
        {
            Text = "Pick a folder of wallpapers for each display. Each one rotates on its own schedule.",
            AutoSize = true, Margin = new Padding(3, 0, 3, 10),
        });

        if (_engine.Monitors.Count == 0)
            root.Controls.Add(new Label { Text = "No displays detected.", AutoSize = true, ForeColor = Color.Firebrick });

        foreach (var monitor in _engine.Monitors)
            root.Controls.Add(BuildMonitorGroup(monitor, _working.For(monitor)));

        root.Controls.Add(BuildGeneralGroup());
        root.Controls.Add(BuildButtons());
    }

    private GroupBox BuildMonitorGroup(MonitorInfo monitor, MonitorConfig cfg)
    {
        var group = new GroupBox
        {
            Text = monitor.DisplayLabel, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(10, 6, 10, 8), Margin = new Padding(3, 3, 3, 10), MinimumSize = new Size(600, 0),
        };
        var grid = new TableLayoutPanel { AutoSize = true, ColumnCount = 3, Dock = DockStyle.Fill };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        group.Controls.Add(grid);

        var enabled = new CheckBox { Text = "Rotate wallpapers on this display", Checked = cfg.Enabled, AutoSize = true };
        grid.Controls.Add(enabled, 0, 0);
        grid.SetColumnSpan(enabled, 3);

        var folder = new TextBox { Text = cfg.Folder, Width = 380, Anchor = AnchorStyles.Left | AnchorStyles.Right };
        var browse = new Button { Text = "Browse…", AutoSize = true };
        var count = new Label { AutoSize = true, ForeColor = SystemColors.GrayText, Margin = new Padding(3, 0, 3, 6) };
        grid.Controls.Add(Lbl("Folder:"), 0, 1);
        grid.Controls.Add(folder, 1, 1);
        grid.Controls.Add(browse, 2, 1);
        grid.Controls.Add(count, 1, 2);

        var interval = new NumericUpDown { Minimum = 1, Maximum = 10080, Value = Math.Clamp(cfg.IntervalMinutes, 1, 10080), Width = 80 };
        var intervalRow = new FlowLayoutPanel { AutoSize = true, Margin = Padding.Empty, WrapContents = false };
        intervalRow.Controls.Add(interval);
        intervalRow.Controls.Add(new Label { Text = "minutes", AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 6, 3, 0) });
        grid.Controls.Add(Lbl("Change every:"), 0, 3);
        grid.Controls.Add(intervalRow, 1, 3);

        var shuffle = new CheckBox { Text = "Shuffle", Checked = cfg.Shuffle, AutoSize = true };
        var subfolders = new CheckBox { Text = "Include subfolders", Checked = cfg.IncludeSubfolders, AutoSize = true };
        var opts = new FlowLayoutPanel { AutoSize = true, Margin = Padding.Empty };
        opts.Controls.Add(shuffle);
        opts.Controls.Add(subfolders);
        grid.Controls.Add(opts, 1, 4);

        void UpdateCount()
        {
            string path = folder.Text.Trim();
            if (path.Length == 0) { count.Text = "No folder chosen"; return; }
            if (!Directory.Exists(path)) { count.Text = "Folder not found"; return; }
            try
            {
                int n = Directory.EnumerateFiles(path, "*", new EnumerationOptions
                    { RecurseSubdirectories = subfolders.Checked, IgnoreInaccessible = true })
                    .Count(f => Extensions.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase));
                count.Text = n == 1 ? "1 image" : $"{n} images";
            }
            catch (Exception ex) { count.Text = ex.Message; }
        }

        void SyncEnabled()
        {
            foreach (Control c in new Control[] { folder, browse, interval, shuffle, subfolders }) c.Enabled = enabled.Checked;
        }

        browse.Click += (_, _) =>
        {
            using var dlg = new FolderBrowserDialog
            {
                Description = $"Wallpaper folder for {monitor.ShortLabel}",
                UseDescriptionForTitle = true,
                SelectedPath = Directory.Exists(folder.Text) ? folder.Text : Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
            };
            if (dlg.ShowDialog(this) == DialogResult.OK) folder.Text = dlg.SelectedPath;
        };
        folder.Leave += (_, _) => UpdateCount();
        folder.TextChanged += (_, _) => { if (Directory.Exists(folder.Text)) UpdateCount(); };
        subfolders.CheckedChanged += (_, _) => UpdateCount();
        enabled.CheckedChanged += (_, _) => SyncEnabled();
        UpdateCount();
        SyncEnabled();

        Func<bool> validate = () =>
        {
            string path = folder.Text.Trim();
            if (enabled.Checked && path.Length > 0 && !Directory.Exists(path))
            {
                MessageBox.Show(this, $"The folder for {monitor.ShortLabel} doesn't exist:\n{path}", "DisplayMage",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                folder.Focus();
                return false;
            }
            cfg.Enabled = enabled.Checked;
            cfg.Folder = path;
            cfg.IntervalMinutes = (int)interval.Value;
            cfg.Shuffle = shuffle.Checked;
            cfg.IncludeSubfolders = subfolders.Checked;
            return true;
        };
        _rows.Add((cfg, validate));

        return group;
    }

    private GroupBox BuildGeneralGroup()
    {
        var group = new GroupBox
        {
            Text = "General", AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(10, 6, 10, 8), MinimumSize = new Size(600, 0),
        };
        var grid = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, Dock = DockStyle.Fill };
        group.Controls.Add(grid);

        foreach (var f in new[] { WallpaperFit.Fill, WallpaperFit.Fit, WallpaperFit.Stretch, WallpaperFit.Center, WallpaperFit.Tile })
            _fit.Items.Add(f);
        _fit.SelectedItem = _working.Fit == WallpaperFit.Span ? WallpaperFit.Fill : _working.Fit;

        grid.Controls.Add(Lbl("Picture fit:"), 0, 0);
        var fitRow = new FlowLayoutPanel { AutoSize = true, Margin = Padding.Empty, WrapContents = false };
        fitRow.Controls.Add(_fit);
        fitRow.Controls.Add(new Label
        {
            Text = "(Windows applies one fit to all displays)", AutoSize = true,
            ForeColor = SystemColors.GrayText, Margin = new Padding(6, 6, 3, 0),
        });
        grid.Controls.Add(fitRow, 1, 0);

        _startup.Checked = StartupHelper.IsEnabled;
        grid.Controls.Add(_startup, 1, 1);
        return group;
    }

    private Control BuildButtons()
    {
        var panel = new FlowLayoutPanel
        {
            AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill,
            Margin = new Padding(0, 10, 0, 0),
        };
        var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, AutoSize = true, MinimumSize = new Size(84, 0) };
        var save = new Button { Text = "Save", AutoSize = true, MinimumSize = new Size(84, 0) };
        var identify = new Button { Text = "Identify displays", AutoSize = true };
        save.Click += (_, _) => SaveAndClose();
        identify.Click += (_, _) => IdentifyForm.ShowAll(_engine.Monitors);
        panel.Controls.Add(cancel);
        panel.Controls.Add(save);
        panel.Controls.Add(identify);
        AcceptButton = save;
        CancelButton = cancel;
        return panel;
    }

    private void SaveAndClose()
    {
        foreach (var row in _rows)
            if (!row.Validate()) return;

        _working.Fit = (WallpaperFit)_fit.SelectedItem!;
        try
        {
            _working.Save();
            StartupHelper.Set(_startup.Checked);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Couldn't save settings:\n" + ex.Message, "DisplayMage", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }
        _engine.SettingsChanged(_working);
        DialogResult = DialogResult.OK;
        Close();
    }

    private static Label Lbl(string text) =>
        new() { Text = text, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 6, 8, 3) };
}
