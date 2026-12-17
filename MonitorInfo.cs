using System.Runtime.InteropServices;
using static DisplayMage.NativeMethods;

namespace DisplayMage;

public sealed class MonitorInfo
{
    public required string DevicePath { get; init; }
    public required Rectangle Bounds { get; init; }
    public required string FriendlyName { get; init; }
    public bool IsBuiltIn { get; init; }
    public bool IsPrimary { get; init; }
    public int Number { get; init; }

    public string DisplayLabel
    {
        get
        {
            string kind = IsBuiltIn ? "Built-in display" : FriendlyName;
            string extra = $"{Bounds.Width}×{Bounds.Height}" + (IsPrimary ? ", primary" : "");
            return $"{Number}. {kind} ({extra})";
        }
    }

    public string ShortLabel => IsBuiltIn ? "Built-in display" : FriendlyName;
}

internal static class MonitorEnumerator
{
    public static List<MonitorInfo> GetMonitors(IDesktopWallpaper wallpaper)
    {
        var names = GetTargetNames();
        var primary = Screen.PrimaryScreen?.Bounds ?? Rectangle.Empty;
        var result = new List<MonitorInfo>();

        uint count = wallpaper.GetMonitorDevicePathCount();
        for (uint i = 0; i < count; i++)
        {
            string path;
            Rectangle rect;
            try
            {
                path = wallpaper.GetMonitorDevicePathAt(i);
                rect = wallpaper.GetMonitorRECT(path).ToRectangle();
            }
            catch (COMException)
            {
                continue; // remembered but not currently attached
            }
            if (string.IsNullOrEmpty(path) || rect.IsEmpty) continue;

            names.TryGetValue(path, out var info);
            result.Add(new MonitorInfo
            {
                DevicePath = path,
                Bounds = rect,
                FriendlyName = string.IsNullOrWhiteSpace(info.Name) ? "External monitor" : info.Name,
                IsBuiltIn = info.BuiltIn,
                IsPrimary = rect.Location == primary.Location,
            });
        }

        // Number left-to-right, top-to-bottom so the labels match the physical layout.
        var ordered = result.OrderBy(m => m.Bounds.Left).ThenBy(m => m.Bounds.Top).ToList();
        return ordered.Select((m, idx) => new MonitorInfo
        {
            DevicePath = m.DevicePath, Bounds = m.Bounds, FriendlyName = m.FriendlyName,
            IsBuiltIn = m.IsBuiltIn, IsPrimary = m.IsPrimary, Number = idx + 1,
        }).ToList();
    }

    private static Dictionary<string, (string Name, bool BuiltIn)> GetTargetNames()
    {
        var map = new Dictionary<string, (string, bool)>(StringComparer.OrdinalIgnoreCase);
        try
        {
            if (GetDisplayConfigBufferSizes(QDC_ONLY_ACTIVE_PATHS, out uint pathCount, out uint modeCount) != 0) return map;
            var paths = new DISPLAYCONFIG_PATH_INFO[pathCount];
            var modes = new DISPLAYCONFIG_MODE_INFO[modeCount];
            if (QueryDisplayConfig(QDC_ONLY_ACTIVE_PATHS, ref pathCount, paths, ref modeCount, modes, IntPtr.Zero) != 0) return map;

            for (int i = 0; i < pathCount; i++)
            {
                var target = new DISPLAYCONFIG_TARGET_DEVICE_NAME
                {
                    header = new DISPLAYCONFIG_DEVICE_INFO_HEADER
                    {
                        type = DISPLAYCONFIG_DEVICE_INFO_GET_TARGET_NAME,
                        size = (uint)Marshal.SizeOf<DISPLAYCONFIG_TARGET_DEVICE_NAME>(),
                        adapterId = paths[i].targetInfo.adapterId,
                        id = paths[i].targetInfo.id,
                    },
                    monitorFriendlyDeviceName = "",
                    monitorDevicePath = "",
                };
                if (DisplayConfigGetDeviceInfo(ref target) != 0 || string.IsNullOrEmpty(target.monitorDevicePath)) continue;

                uint tech = paths[i].targetInfo.outputTechnology;
                bool builtIn = tech == OUTPUT_TECH_INTERNAL || tech == OUTPUT_TECH_DISPLAYPORT_EMBEDDED || tech == OUTPUT_TECH_UDI_EMBEDDED;
                map[target.monitorDevicePath] = (target.monitorFriendlyDeviceName, builtIn);
            }
        }
        catch
        {
            // Friendly names are cosmetic; fall back to generic labels.
        }
        return map;
    }
}
