using System.Text.Json;
using System.Text.Json.Serialization;

namespace DisplayMage;

public sealed class MonitorConfig
{
    public string DevicePath { get; set; } = "";
    public string LastKnownName { get; set; } = "";
    public bool Enabled { get; set; } = true;
    public string Folder { get; set; } = "";
    public int IntervalMinutes { get; set; } = 30;
    public bool Shuffle { get; set; } = true;
    public bool IncludeSubfolders { get; set; }
    public string? CurrentImage { get; set; }
    public DateTime? LastChangedUtc { get; set; }
}

public sealed class AppSettings
{
    public List<MonitorConfig> Monitors { get; set; } = new();

    [JsonConverter(typeof(JsonStringEnumConverter))]
    public WallpaperFit Fit { get; set; } = WallpaperFit.Fill;

    public bool Paused { get; set; }

    public static string Directory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DisplayMage");

    public static string FilePath => Path.Combine(Directory, "settings.json");

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public MonitorConfig For(MonitorInfo monitor)
    {
        var cfg = Monitors.FirstOrDefault(m => string.Equals(m.DevicePath, monitor.DevicePath, StringComparison.OrdinalIgnoreCase));
        if (cfg == null)
        {
            cfg = new MonitorConfig { DevicePath = monitor.DevicePath };
            Monitors.Add(cfg);
        }
        cfg.LastKnownName = monitor.ShortLabel;
        return cfg;
    }

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), JsonOptions) ?? new AppSettings();
        }
        catch
        {
            // Corrupt settings: keep a copy and start fresh rather than refusing to run.
            try { File.Copy(FilePath, FilePath + ".bad", overwrite: true); } catch { }
        }
        return new AppSettings();
    }

    public void Save()
    {
        System.IO.Directory.CreateDirectory(Directory);
        string tmp = FilePath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(this, JsonOptions));
        File.Move(tmp, FilePath, overwrite: true);
    }
}
