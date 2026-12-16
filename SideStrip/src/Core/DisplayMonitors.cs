using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

internal static class FullscreenDetector
{
    [ThreadStatic]
    private static StringBuilder classNameBuffer;

    public static bool IsFullscreenOnMonitor(IntPtr barHandle, int ownPid, Rectangle monitorBounds)
    {
        IntPtr window = Native.GetForegroundWindow();
        if (window == IntPtr.Zero || window == barHandle) return false;
        uint pid;
        if (Native.GetWindowThreadProcessId(window, out pid) == 0 || pid == (uint)ownPid) return false;
        var className = classNameBuffer;
        if (className == null) { className = new StringBuilder(256); classNameBuffer = className; }
        className.Clear();
        if (Native.GetClassName(window, className, className.Capacity) == 0) return false;
        Native.Rect rect;
        if (!Native.GetWindowRect(window, out rect)) return false;
        Native.Rect frame;
        if (Native.DwmGetWindowAttribute(window, 9, out frame, Marshal.SizeOf(typeof(Native.Rect))) == 0)
            rect = frame;
        return IsFullscreenRect(Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom),
            monitorBounds, Native.GetWindowLong(window, -16), className.ToString());
    }

    public static bool IsFullscreenRect(Rectangle windowRect, Rectangle monitorBounds, int windowStyle, string className)
    {
        switch (className)
        {
            case "Progman":
            case "WorkerW":
            case "Shell_TrayWnd":
            case "Shell_SecondaryTrayWnd":
            case "NotifyIconOverflowWindow":
            case "MultitaskingViewFrame":
            case "Shell_InputSwitchTopLevelWindow":
                return false;
        }
        const int caption = 0x00C00000, thickFrame = 0x00040000;
        return monitorBounds.Width > 0 && monitorBounds.Height > 0
            && windowRect.Left <= monitorBounds.Left + 2 && windowRect.Top <= monitorBounds.Top + 2
            && windowRect.Right >= monitorBounds.Right - 2 && windowRect.Bottom >= monitorBounds.Bottom - 2
            && ((windowStyle & caption) != caption || (windowStyle & thickFrame) == 0);
    }
}

internal sealed class DisplayTarget
{
    public string DeviceName = "";
    public string MonitorPath = "";
    public string FriendlyName = "";
    public Rectangle Bounds;
    public Rectangle WorkingArea;
    public bool Primary;
    public float DpiScale = 1f;

    public string DisplayNumberLabel()
    {
        if (string.IsNullOrEmpty(DeviceName)) return "显示器";
        return DeviceName.StartsWith(@"\\.\DISPLAY", StringComparison.OrdinalIgnoreCase)
            ? "显示器 " + DeviceName.Substring(@"\\.\DISPLAY".Length)
            : DeviceName;
    }

    public string Summary()
    {
        string res = Bounds.Width + "×" + Bounds.Height;
        return string.IsNullOrWhiteSpace(FriendlyName) ? res : FriendlyName.Trim() + " · " + res;
    }

    public string Caption()
    {
        var parts = new List<string>();
        parts.Add(DisplayNumberLabel());
        if (!string.IsNullOrWhiteSpace(FriendlyName)) parts.Add(FriendlyName.Trim());
        parts.Add(Bounds.Width + "×" + Bounds.Height + (Primary ? "（主屏）" : "（副屏）"));
        return string.Join(" · ", parts);
    }
}

internal static class DisplayMonitors
{
    private struct TargetMeta
    {
        public string MonitorPath;
        public string FriendlyName;
    }

    public static bool IsAuto(AppSettings settings)
    {
        return settings == null || string.IsNullOrEmpty(settings.MonitorId)
            || string.Equals(settings.MonitorId, "auto", StringComparison.OrdinalIgnoreCase);
    }

    public static DisplayTarget[] All()
    {
        var meta = ReadDisplayConfigMeta();
        var list = new List<DisplayTarget>();
        try
        {
            Native.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, delegate(IntPtr hMonitor, IntPtr hdc, ref Native.Rect rect, IntPtr data)
            {
                var info = new Native.MonitorInfoEx { Size = Marshal.SizeOf(typeof(Native.MonitorInfoEx)) };
                if (!Native.GetMonitorInfo(hMonitor, ref info)) return true;
                string dev = info.Device ?? "";
                var bounds = Rectangle.FromLTRB(info.Monitor.Left, info.Monitor.Top, info.Monitor.Right, info.Monitor.Bottom);
                var work = Rectangle.FromLTRB(info.Work.Left, info.Work.Top, info.Work.Right, info.Work.Bottom);
                TargetMeta found;
                meta.TryGetValue(dev, out found);
                list.Add(new DisplayTarget
                {
                    DeviceName = dev,
                    MonitorPath = found.MonitorPath ?? "",
                    FriendlyName = found.FriendlyName ?? "",
                    Bounds = bounds,
                    WorkingArea = work,
                    Primary = (info.Flags & 1) != 0,
                    DpiScale = ReadMonitorScale(hMonitor, bounds)
                });
                return true;
            }, IntPtr.Zero);
        }
        catch (Exception) { }

        if (list.Count == 0)
        {
            foreach (var s in Screen.AllScreens)
            {
                TargetMeta found;
                meta.TryGetValue(s.DeviceName ?? "", out found);
                list.Add(new DisplayTarget
                {
                    DeviceName = s.DeviceName ?? "",
                    MonitorPath = found.MonitorPath ?? "",
                    FriendlyName = found.FriendlyName ?? "",
                    Bounds = s.Bounds,
                    WorkingArea = s.WorkingArea,
                    Primary = s.Primary,
                    DpiScale = 1f
                });
            }
        }

        return list.OrderBy(DisplayOrderKey).ThenBy(d => d.DeviceName, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public static bool Resolve(AppSettings settings, out DisplayTarget target, out bool isFallback)
    {
        return ResolveFrom(All(), settings, out target, out isFallback);
    }

    public static bool ResolveFrom(DisplayTarget[] all, AppSettings settings, out DisplayTarget target, out bool isFallback)
    {
        if (all == null || all.Length == 0)
        {
            target = null;
            isFallback = false;
            return false;
        }
        if (IsAuto(settings))
        {
            var secondary = all.FirstOrDefault(d => !d.Primary);
            if (secondary != null)
            {
                target = secondary;
                isFallback = false;
                return true;
            }
            target = all.FirstOrDefault(d => d.Primary) ?? all[0];
            isFallback = true;
            return true;
        }

        target = MatchExplicit(all, settings.MonitorId, settings.MonitorPath);
        if (target != null)
        {
            isFallback = false;
            return true;
        }

        target = all.FirstOrDefault(d => !d.Primary) ?? all.FirstOrDefault(d => d.Primary) ?? all[0];
        isFallback = true;
        return true;
    }

    public static bool TryResolveExplicit(AppSettings settings, out DisplayTarget target)
    {
        var all = All();
        if (all.Length == 0) { target = null; return false; }
        if (IsAuto(settings))
        {
            target = all.FirstOrDefault(d => !d.Primary) ?? all.FirstOrDefault(d => d.Primary) ?? all[0];
            return target != null;
        }
        target = MatchExplicit(all, settings.MonitorId, settings.MonitorPath);
        return target != null;
    }

    public static bool Matches(DisplayTarget display, string monitorId, string monitorPath)
    {
        if (display == null) return false;
        if (!string.IsNullOrEmpty(monitorPath) && !string.IsNullOrEmpty(display.MonitorPath))
            return string.Equals(display.MonitorPath, monitorPath, StringComparison.OrdinalIgnoreCase);
        if (!string.IsNullOrEmpty(monitorPath) && string.IsNullOrEmpty(display.MonitorPath))
            return false;
        return !string.IsNullOrEmpty(monitorId)
            && string.Equals(display.DeviceName, monitorId, StringComparison.OrdinalIgnoreCase);
    }

    public static Screen ScreenFor(DisplayTarget target)
    {
        var screens = Screen.AllScreens;
        if (target == null) return Screen.AllScreens.FirstOrDefault(s => !s.Primary) ?? Screen.PrimaryScreen;
        var exact = screens.FirstOrDefault(s => string.Equals(s.DeviceName, target.DeviceName, StringComparison.OrdinalIgnoreCase));
        if (exact != null) return exact;
        return screens.FirstOrDefault(s => s.Bounds == target.Bounds)
            ?? Screen.FromRectangle(target.Bounds);
    }

    public static float ScaleFor(Screen screen)
    {
        if (screen == null) return 1f;
        var all = All();
        var match = all.FirstOrDefault(d => string.Equals(d.DeviceName, screen.DeviceName, StringComparison.OrdinalIgnoreCase))
            ?? all.FirstOrDefault(d => d.Bounds == screen.Bounds);
        if (match != null && match.DpiScale > 0.1f) return match.DpiScale;
        using (var probe = new Form { StartPosition = FormStartPosition.Manual, Location = screen.Bounds.Location, Size = new Size(1, 1), AutoScaleMode = AutoScaleMode.None, ShowInTaskbar = false, FormBorderStyle = FormBorderStyle.None })
            return Native.GetDpiForWindow(probe.Handle) / 96f;
    }

    private static DisplayTarget MatchExplicit(DisplayTarget[] all, string monitorId, string monitorPath)
    {
        if (!string.IsNullOrEmpty(monitorPath))
        {
            var byPath = all.FirstOrDefault(d => string.Equals(d.MonitorPath, monitorPath, StringComparison.OrdinalIgnoreCase));
            if (byPath != null) return byPath;
            // Selected physical monitor path exists, but is not active right now. Allow DeviceName fallback ONLY if the slot has no competing physical path.
            return all.FirstOrDefault(d => string.IsNullOrEmpty(d.MonitorPath)
                && string.Equals(d.DeviceName, monitorId, StringComparison.OrdinalIgnoreCase));
        }
        return all.FirstOrDefault(d => string.Equals(d.DeviceName, monitorId, StringComparison.OrdinalIgnoreCase));
    }

    private static int DisplayOrderKey(DisplayTarget target)
    {
        string dev = target.DeviceName ?? "";
        int num;
        if (dev.StartsWith(@"\\.\DISPLAY", StringComparison.OrdinalIgnoreCase)
            && int.TryParse(dev.Substring(@"\\.\DISPLAY".Length), out num))
            return num;
        return int.MaxValue;
    }

    private static float ReadMonitorScale(IntPtr hMonitor, Rectangle bounds)
    {
        try
        {
            uint dx, dy;
            if (Native.GetDpiForMonitor(hMonitor, 0, out dx, out dy) == 0 && dx >= 72)
                return dx / 96f;
        }
        catch (DllNotFoundException) { }
        catch (EntryPointNotFoundException) { }
        try
        {
            using (var probe = new Form { StartPosition = FormStartPosition.Manual, Location = bounds.Location, Size = new Size(1, 1), AutoScaleMode = AutoScaleMode.None, ShowInTaskbar = false, FormBorderStyle = FormBorderStyle.None })
            {
                float d = Native.GetDpiForWindow(probe.Handle) / 96f;
                return d > 0.1f ? d : 1f;
            }
        }
        catch (Exception) { return 1f; }
    }

    private static Dictionary<string, TargetMeta> ReadDisplayConfigMeta()
    {
        var map = new Dictionary<string, TargetMeta>(StringComparer.OrdinalIgnoreCase);
        try
        {
            uint pathCount, modeCount;
            if (Native.GetDisplayConfigBufferSizes(2, out pathCount, out modeCount) != 0 || pathCount == 0)
                return map;
            var paths = new Native.DisplayConfigPathInfo[pathCount];
            var modes = new Native.DisplayConfigModeInfo[modeCount];
            if (Native.QueryDisplayConfig(2, ref pathCount, paths, ref modeCount, modes, IntPtr.Zero) != 0)
                return map;
            for (int i = 0; i < pathCount; i++)
            {
                var src = new Native.DisplayConfigSourceDeviceName
                {
                    Header = new Native.DisplayConfigDeviceInfoHeader
                    {
                        Type = 1,
                        Size = (uint)Marshal.SizeOf(typeof(Native.DisplayConfigSourceDeviceName)),
                        AdapterId = paths[i].SourceInfo.AdapterId,
                        Id = paths[i].SourceInfo.Id
                    }
                };
                if (Native.DisplayConfigGetDeviceInfo(ref src) != 0 || string.IsNullOrEmpty(src.ViewGdiDeviceName))
                    continue;
                var tgt = new Native.DisplayConfigTargetDeviceName
                {
                    Header = new Native.DisplayConfigDeviceInfoHeader
                    {
                        Type = 2,
                        Size = (uint)Marshal.SizeOf(typeof(Native.DisplayConfigTargetDeviceName)),
                        AdapterId = paths[i].TargetInfo.AdapterId,
                        Id = paths[i].TargetInfo.Id
                    }
                };
                if (Native.DisplayConfigGetDeviceInfo(ref tgt) != 0)
                    continue;
                if (!map.ContainsKey(src.ViewGdiDeviceName))
                {
                    map[src.ViewGdiDeviceName] = new TargetMeta
                    {
                        MonitorPath = tgt.MonitorDevicePath ?? "",
                        FriendlyName = tgt.MonitorFriendlyDeviceName ?? ""
                    };
                }
            }
        }
        catch (Exception) { }
        return map;
    }
}
