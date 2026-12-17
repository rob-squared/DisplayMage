using Microsoft.Win32;

namespace DisplayMage;

internal sealed class TrayContext : ApplicationContext
{
    private readonly NotifyIcon _tray;
    private readonly WallpaperEngine _engine;
    private readonly MessageWindow _messages;
    private readonly System.Windows.Forms.Timer _displayDebounce = new() { Interval = 1500 };
    private readonly Dictionary<string, DateTime> _recentErrors = new();
    private SettingsForm? _settingsForm;

    public TrayContext()
    {
        var settings = AppSettings.Load();
        _engine = new WallpaperEngine(settings);
        _engine.Error += (_, msg) => ShowError(msg);

        _tray = new NotifyIcon
        {
            Icon = AppIcon.Get(SystemInformation.SmallIconSize),
            Text = "DisplayMage",
            Visible = true,
            ContextMenuStrip = new ContextMenuStrip(),
        };
        _tray.ContextMenuStrip.Opening += (_, e) => { BuildMenu(); e.Cancel = false; };
        _tray.DoubleClick += (_, _) => ShowSettings();
        BuildMenu();

        _messages = new MessageWindow(ShowSettings);

        _displayDebounce.Tick += (_, _) => { _displayDebounce.Stop(); _engine.RefreshMonitors(); };
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;

        _engine.Start();
        StartupHelper.RefreshPathIfEnabled();

        bool nothingConfigured = !settings.Monitors.Any(m => !string.IsNullOrWhiteSpace(m.Folder));
        if (nothingConfigured)
        {
            _tray.ShowBalloonTip(4000, "DisplayMage", "Choose a wallpaper folder for each display to get started.", ToolTipIcon.Info);
            ShowSettings();
        }
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e)
    {
        // Docking/undocking fires several of these in a row; wait for things to settle.
        _displayDebounce.Stop();
        _displayDebounce.Start();
    }

    private void BuildMenu()
    {
        var menu = _tray.ContextMenuStrip!;
        menu.Items.Clear();

        menu.Items.Add(new ToolStripMenuItem("DisplayMage") { Enabled = false, Font = new Font(menu.Font, FontStyle.Bold) });
        menu.Items.Add(new ToolStripSeparator());

        foreach (var monitor in _engine.Monitors)
        {
            var cfg = _engine.Settings.For(monitor);
            var sub = new ToolStripMenuItem(monitor.DisplayLabel);

            if (string.IsNullOrWhiteSpace(cfg.Folder))
            {
                sub.DropDownItems.Add(new ToolStripMenuItem("No folder set — open Settings…", null, (_, _) => ShowSettings()));
            }
            else
            {
                var m = monitor;
                sub.DropDownItems.Add(new ToolStripMenuItem("Next wallpaper", null, (_, _) => _engine.Next(m)) { Enabled = cfg.Enabled });
                sub.DropDownItems.Add(new ToolStripMenuItem("Previous wallpaper", null, (_, _) => _engine.Previous(m)) { Enabled = _engine.CanGoBack(m) });
                sub.DropDownItems.Add(new ToolStripSeparator());
                sub.DropDownItems.Add(new ToolStripMenuItem("Show current picture in Explorer", null, (_, _) => Reveal(cfg.CurrentImage))
                    { Enabled = cfg.CurrentImage != null && File.Exists(cfg.CurrentImage) });
                sub.DropDownItems.Add(new ToolStripMenuItem("Open wallpaper folder", null, (_, _) => OpenFolder(cfg.Folder))
                    { Enabled = Directory.Exists(cfg.Folder) });
                sub.DropDownItems.Add(new ToolStripSeparator());
                sub.DropDownItems.Add(new ToolStripMenuItem(StatusText(monitor, cfg)) { Enabled = false });
            }
            menu.Items.Add(sub);
        }

        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem("Next wallpaper on all displays", null, (_, _) => _engine.NextAll()));
        menu.Items.Add(new ToolStripMenuItem("Pause rotation", null, (_, _) => _engine.SetPaused(!_engine.Settings.Paused))
            { Checked = _engine.Settings.Paused });
        menu.Items.Add(new ToolStripMenuItem("Settings…", null, (_, _) => ShowSettings()) { Font = new Font(menu.Font, FontStyle.Bold) });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem("Exit", null, (_, _) => ExitThread()));
    }

    private string StatusText(MonitorInfo monitor, MonitorConfig cfg)
    {
        if (!cfg.Enabled) return "Rotation off for this display";
        if (!Directory.Exists(cfg.Folder)) return "Folder not found";
        if (_engine.Settings.Paused) return "Paused";
        var left = _engine.TimeUntilNext(monitor);
        if (left == null) return "";
        var t = left.Value;
        string when = t.TotalMinutes < 1 ? "less than a minute"
            : t.TotalHours < 1 ? $"{(int)Math.Ceiling(t.TotalMinutes)} min"
            : t.TotalDays < 1 ? $"{(int)t.TotalHours} h {t.Minutes} min"
            : $"{(int)t.TotalDays} d {t.Hours} h";
        return $"Next change in {when}";
    }

    private void ShowSettings()
    {
        if (_settingsForm is { IsDisposed: false })
        {
            _settingsForm.WindowState = FormWindowState.Normal;
            _settingsForm.Activate();
            return;
        }
        _engine.RefreshMonitors();
        _settingsForm = new SettingsForm(_engine);
        _settingsForm.FormClosed += (_, _) => _settingsForm = null;
        _settingsForm.Show();
        _settingsForm.Activate();
    }

    private void ShowError(string message)
    {
        // Don't repeat the same complaint more than once every 30 minutes.
        if (_recentErrors.TryGetValue(message, out var last) && DateTime.UtcNow - last < TimeSpan.FromMinutes(30)) return;
        _recentErrors[message] = DateTime.UtcNow;
        _tray.ShowBalloonTip(5000, "DisplayMage", message, ToolTipIcon.Warning);
    }

    private static void Reveal(string? file)
    {
        if (file == null || !File.Exists(file)) return;
        System.Diagnostics.Process.Start("explorer.exe", $"/select,\"{file}\"");
    }

    private static void OpenFolder(string folder)
    {
        if (!Directory.Exists(folder)) return;
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(folder) { UseShellExecute = true });
    }

    protected override void ExitThreadCore()
    {
        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        _settingsForm?.Close();
        _tray.Visible = false;
        _tray.Dispose();
        _messages.DestroyHandle();
        _displayDebounce.Dispose();
        _engine.Dispose();
        base.ExitThreadCore();
    }

    /// <summary>Hidden top-level window that listens for "open settings" from a second launch.</summary>
    private sealed class MessageWindow : NativeWindow
    {
        private readonly Action _onShow;
        public MessageWindow(Action onShow)
        {
            _onShow = onShow;
            CreateHandle(new CreateParams { Caption = "DisplayMage.MessageWindow" });
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == NativeMethods.WM_SHOWSETTINGS) { _onShow(); return; }
            base.WndProc(ref m);
        }
    }
}
