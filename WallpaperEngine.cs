using System.Runtime.InteropServices;

namespace DisplayMage;

/// <summary>Owns the rotation: picks the next image for each monitor from that monitor's folder and applies it.</summary>
internal sealed class WallpaperEngine : IDisposable
{
    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".jfif", ".png", ".bmp", ".gif", ".tif", ".tiff", ".webp",
    };
    private const int HistoryLimit = 25;

    private sealed class MonitorState
    {
        public List<string> Queue = new();
        public string QueueSignature = "";
        public List<string> History = new();
        public DateTime NextChangeUtc;
    }

    private readonly IDesktopWallpaper _wallpaper;
    private readonly Dictionary<string, MonitorState> _state = new(StringComparer.OrdinalIgnoreCase);
    private readonly System.Windows.Forms.Timer _timer;
    private readonly Random _random = new();

    public AppSettings Settings { get; private set; }
    public List<MonitorInfo> Monitors { get; private set; } = new();
    public event EventHandler? MonitorsChanged;
    public event EventHandler<string>? Error;

    public WallpaperEngine(AppSettings settings)
    {
        Settings = settings;
        _wallpaper = DesktopWallpaperFactory.Create();
        _timer = new System.Windows.Forms.Timer { Interval = 5000 };
        _timer.Tick += (_, _) => Tick();
    }

    public void Start()
    {
        RefreshMonitors();
        ApplyFit();
        ScheduleAll(startup: true);
        _timer.Start();
        Tick();
    }

    public void RefreshMonitors()
    {
        try
        {
            Monitors = MonitorEnumerator.GetMonitors(_wallpaper);
            foreach (var m in Monitors) Settings.For(m);
        }
        catch (Exception ex)
        {
            Error?.Invoke(this, "Couldn't read the monitor list: " + ex.Message);
        }
        MonitorsChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Call after the settings window saves.</summary>
    public void SettingsChanged(AppSettings settings)
    {
        Settings = settings;
        foreach (var s in _state.Values) s.QueueSignature = ""; // force rescan of folders
        ApplyFit();
        ScheduleAll(startup: false);
        Tick();
    }

    public void SetPaused(bool paused)
    {
        Settings.Paused = paused;
        if (!paused) ScheduleAll(startup: false);
        Save();
    }

    public TimeSpan? TimeUntilNext(MonitorInfo monitor)
    {
        if (Settings.Paused) return null;
        var cfg = Settings.For(monitor);
        if (!IsActive(cfg)) return null;
        var left = State(monitor.DevicePath).NextChangeUtc - DateTime.UtcNow;
        return left < TimeSpan.Zero ? TimeSpan.Zero : left;
    }

    public void NextAll()
    {
        foreach (var m in Monitors)
            if (IsActive(Settings.For(m))) Next(m);
    }

    public void Next(MonitorInfo monitor)
    {
        var cfg = Settings.For(monitor);
        var st = State(monitor.DevicePath);
        string? img = PickNext(cfg, st);
        // Whether or not it worked, wait a full interval before trying again (avoids retry spam on an empty folder).
        st.NextChangeUtc = DateTime.UtcNow.AddMinutes(Math.Max(1, cfg.IntervalMinutes));
        if (img != null) Apply(monitor, cfg, img, st, pushHistory: true);
    }

    public bool CanGoBack(MonitorInfo monitor) => State(monitor.DevicePath).History.Count > 0;

    public void Previous(MonitorInfo monitor)
    {
        var cfg = Settings.For(monitor);
        var st = State(monitor.DevicePath);
        while (st.History.Count > 0)
        {
            string img = st.History[^1];
            st.History.RemoveAt(st.History.Count - 1);
            if (!File.Exists(img)) continue;
            // Put the image we're leaving back at the front of the queue so "Next" returns to it.
            if (cfg.CurrentImage != null) st.Queue.Insert(0, cfg.CurrentImage);
            if (Apply(monitor, cfg, img, st, pushHistory: false))
                st.NextChangeUtc = DateTime.UtcNow.AddMinutes(Math.Max(1, cfg.IntervalMinutes));
            return;
        }
    }

    // ---------------------------------------------------------------------

    private static bool IsActive(MonitorConfig cfg) =>
        cfg.Enabled && !string.IsNullOrWhiteSpace(cfg.Folder) && Directory.Exists(cfg.Folder);

    private MonitorState State(string devicePath)
    {
        if (!_state.TryGetValue(devicePath, out var st))
            _state[devicePath] = st = new MonitorState();
        return st;
    }

    private void ScheduleAll(bool startup)
    {
        var now = DateTime.UtcNow;
        foreach (var m in Monitors)
        {
            var cfg = Settings.For(m);
            var st = State(m.DevicePath);
            var interval = TimeSpan.FromMinutes(Math.Max(1, cfg.IntervalMinutes));
            bool currentInFolder = cfg.CurrentImage != null && File.Exists(cfg.CurrentImage) && IsUnder(cfg.CurrentImage, cfg);

            if (!currentInFolder)
                st.NextChangeUtc = now; // new folder or nothing shown yet: change right away
            else if (cfg.LastChangedUtc is DateTime last)
                st.NextChangeUtc = last + interval; // pick up where we left off (also catches up after sleep)
            else
                st.NextChangeUtc = now + interval;

            if (!startup && st.NextChangeUtc > now + interval) st.NextChangeUtc = now + interval;
        }
    }

    private void Tick()
    {
        if (Settings.Paused) return;
        var now = DateTime.UtcNow;
        foreach (var m in Monitors)
        {
            var cfg = Settings.For(m);
            if (!IsActive(cfg)) continue;
            if (now >= State(m.DevicePath).NextChangeUtc) Next(m);
        }
    }

    private string? PickNext(MonitorConfig cfg, MonitorState st)
    {
        if (!IsActive(cfg)) return null;

        string signature = $"{cfg.Folder}|{cfg.IncludeSubfolders}|{cfg.Shuffle}";
        if (st.QueueSignature != signature) { st.Queue.Clear(); st.QueueSignature = signature; }

        for (int attempt = 0; attempt < 2; attempt++)
        {
            while (st.Queue.Count > 0)
            {
                string candidate = st.Queue[0];
                st.Queue.RemoveAt(0);
                if (File.Exists(candidate)) return candidate;
            }
            Refill(cfg, st);
            if (st.Queue.Count == 0)
            {
                Error?.Invoke(this, $"No images found in {cfg.Folder}");
                return null;
            }
        }
        return null;
    }

    private void Refill(MonitorConfig cfg, MonitorState st)
    {
        List<string> files;
        try
        {
            var option = cfg.IncludeSubfolders ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly;
            files = Directory.EnumerateFiles(cfg.Folder, "*", new EnumerationOptions
                {
                    RecurseSubdirectories = option == SearchOption.AllDirectories,
                    IgnoreInaccessible = true,
                    AttributesToSkip = FileAttributes.Hidden | FileAttributes.System,
                })
                .Where(f => ImageExtensions.Contains(Path.GetExtension(f)))
                .ToList();
        }
        catch (Exception ex)
        {
            Error?.Invoke(this, $"Couldn't read {cfg.Folder}: {ex.Message}");
            files = new();
        }

        if (cfg.Shuffle)
        {
            for (int i = files.Count - 1; i > 0; i--)
            {
                int j = _random.Next(i + 1);
                (files[i], files[j]) = (files[j], files[i]);
            }
            // Don't show the same picture twice in a row across a reshuffle.
            if (files.Count > 1 && string.Equals(files[0], cfg.CurrentImage, StringComparison.OrdinalIgnoreCase))
                (files[0], files[^1]) = (files[^1], files[0]);
        }
        else
        {
            files.Sort(StringComparer.OrdinalIgnoreCase);
            // Continue after the current image instead of restarting at the top.
            int idx = cfg.CurrentImage == null ? -1 : files.FindIndex(f => string.Equals(f, cfg.CurrentImage, StringComparison.OrdinalIgnoreCase));
            if (idx >= 0) files = files.Skip(idx + 1).Concat(files.Take(idx + 1)).ToList();
        }
        st.Queue = files;
    }

    private bool Apply(MonitorInfo monitor, MonitorConfig cfg, string image, MonitorState st, bool pushHistory)
    {
        try
        {
            _wallpaper.SetWallpaper(monitor.DevicePath, image);
        }
        catch (Exception ex) when (ex is COMException or ArgumentException or FileNotFoundException)
        {
            Error?.Invoke(this, $"Windows couldn't set {Path.GetFileName(image)}: {ex.Message}");
            return false;
        }

        if (pushHistory && cfg.CurrentImage != null && !string.Equals(cfg.CurrentImage, image, StringComparison.OrdinalIgnoreCase))
        {
            st.History.Add(cfg.CurrentImage);
            if (st.History.Count > HistoryLimit) st.History.RemoveAt(0);
        }
        cfg.CurrentImage = image;
        cfg.LastChangedUtc = DateTime.UtcNow;
        Save();
        return true;
    }

    private void ApplyFit()
    {
        try
        {
            if (_wallpaper.GetPosition() != Settings.Fit) _wallpaper.SetPosition(Settings.Fit);
        }
        catch (COMException) { }
    }

    private static bool IsUnder(string file, MonitorConfig cfg)
    {
        string folder = Path.GetFullPath(cfg.Folder).TrimEnd('\\') + "\\";
        string full = Path.GetFullPath(file);
        if (!full.StartsWith(folder, StringComparison.OrdinalIgnoreCase)) return false;
        return cfg.IncludeSubfolders || string.Equals(Path.GetDirectoryName(full)?.TrimEnd('\\') + "\\", folder, StringComparison.OrdinalIgnoreCase);
    }

    private void Save()
    {
        try { Settings.Save(); }
        catch (Exception ex) { Error?.Invoke(this, "Couldn't save settings: " + ex.Message); }
    }

    public void Dispose()
    {
        _timer.Dispose();
        Marshal.FinalReleaseComObject(_wallpaper);
    }
}
