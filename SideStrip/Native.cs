using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal static class Native
{
    [StructLayout(LayoutKind.Sequential)]
    internal struct Rect
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct AppBarData
    {
        public int Size;
        public IntPtr Window;
        public uint Callback, Edge;
        public Rect Bounds;
        public IntPtr Parameter;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct MemoryStatus
    {
        public uint Length, Load;
        public ulong TotalPhysical, AvailablePhysical, TotalPageFile, AvailablePageFile;
        public ulong TotalVirtual, AvailableVirtual, AvailableExtendedVirtual;
    }

    [DllImport("shell32.dll")]
    internal static extern UIntPtr SHAppBarMessage(uint message, ref AppBarData data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    internal static extern uint RegisterWindowMessage(string message);
    [DllImport("user32.dll", SetLastError = true)]
    internal static extern bool SetProcessDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll")]
    internal static extern uint GetDpiForWindow(IntPtr window);
    [DllImport("user32.dll", SetLastError = true)]
    internal static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("kernel32.dll", SetLastError = true)]
    internal static extern bool GetSystemTimes(out ulong idle, out ulong kernel, out ulong user);
    [DllImport("kernel32.dll", SetLastError = true)]
    internal static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    internal static extern IntPtr FindWindow(string className, string windowName);
    [DllImport("user32.dll")]
    internal static extern bool PostMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")]
    internal static extern bool ReleaseCapture();
    [DllImport("user32.dll")]
    internal static extern IntPtr SendMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")]
    internal static extern bool DestroyIcon(IntPtr icon);
    [DllImport("dwmapi.dll")]
    internal static extern int DwmSetWindowAttribute(IntPtr window, uint attribute, ref int value, int size);
    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    internal static extern int SetWindowTheme(IntPtr window, string appName, string idList);
    [DllImport("user32.dll", SetLastError = true)]
    internal static extern bool SystemParametersInfo(uint action, uint parameter, out int value, uint flags);
    [StructLayout(LayoutKind.Sequential)]
    internal struct PerformanceInformation
    {
        public uint Size;
        public UIntPtr CommitTotal, CommitLimit, CommitPeak, PhysicalTotal, PhysicalAvailable;
        public UIntPtr SystemCache, KernelTotal, KernelPaged, KernelNonpaged, PageSize;
        public uint HandleCount, ProcessCount, ThreadCount;
    }
    [DllImport("psapi.dll", SetLastError = true)]
    internal static extern bool GetPerformanceInfo(ref PerformanceInformation information, uint size);
    [DllImport("kernel32.dll")]
    internal static extern ulong GetTickCount64();
    [DllImport("user32.dll",EntryPoint="GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd,int nIndex);
    [DllImport("user32.dll",EntryPoint="SetWindowLongPtrW")]
    private static extern IntPtr SetWindowLongPtr64(IntPtr hWnd,int nIndex,IntPtr value);
    [DllImport("user32.dll",EntryPoint="GetWindowLongW")]
    private static extern int GetWindowLong32(IntPtr hWnd,int nIndex);
    [DllImport("user32.dll",EntryPoint="SetWindowLongW")]
    private static extern int SetWindowLong32(IntPtr hWnd,int nIndex,int value);
    internal static int GetWindowLong(IntPtr hWnd,int nIndex)
    { return IntPtr.Size==8?(int)GetWindowLongPtr64(hWnd,nIndex).ToInt64():GetWindowLong32(hWnd,nIndex); }
    internal static void SetWindowLong(IntPtr hWnd,int nIndex,int value)
    { if(IntPtr.Size==8)SetWindowLongPtr64(hWnd,nIndex,new IntPtr(value));else SetWindowLong32(hWnd,nIndex,value); }

    internal delegate bool MonitorEnumProc(IntPtr monitor, IntPtr hdc, ref Rect rect, IntPtr data);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    internal struct MonitorInfoEx
    {
        public int Size;
        public Rect Monitor;
        public Rect Work;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string Device;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct Luid
    {
        public uint LowPart;
        public int HighPart;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct DisplayConfigRational
    {
        public uint Numerator;
        public uint Denominator;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct DisplayConfigPathSourceInfo
    {
        public Luid AdapterId;
        public uint Id;
        public uint ModeInfoIdx;
        public uint StatusFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct DisplayConfigPathTargetInfo
    {
        public Luid AdapterId;
        public uint Id;
        public uint ModeInfoIdx;
        public uint OutputTechnology;
        public uint Rotation;
        public uint Scaling;
        public DisplayConfigRational RefreshRate;
        public uint ScanLineOrdering;
        [MarshalAs(UnmanagedType.Bool)]
        public bool TargetAvailable;
        public uint StatusFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct DisplayConfigPathInfo
    {
        public DisplayConfigPathSourceInfo SourceInfo;
        public DisplayConfigPathTargetInfo TargetInfo;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct DisplayConfigModeInfo
    {
        public uint InfoType;
        public uint Id;
        public Luid AdapterId;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 48)]
        public byte[] Data;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct DisplayConfigDeviceInfoHeader
    {
        public int Type;
        public uint Size;
        public Luid AdapterId;
        public uint Id;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    internal struct DisplayConfigSourceDeviceName
    {
        public DisplayConfigDeviceInfoHeader Header;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string ViewGdiDeviceName;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    internal struct DisplayConfigTargetDeviceName
    {
        public DisplayConfigDeviceInfoHeader Header;
        public uint Flags;
        public uint OutputTechnology;
        public ushort EdidManufactureId;
        public ushort EdidProductCodeId;
        public uint ConnectorInstance;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
        public string MonitorFriendlyDeviceName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string MonitorDevicePath;
    }

    [DllImport("user32.dll")]
    internal static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc callback, IntPtr data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetMonitorInfoW")]
    internal static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfoEx info);
    [DllImport("shcore.dll")]
    internal static extern int GetDpiForMonitor(IntPtr monitor, int dpiType, out uint dpiX, out uint dpiY);
    [DllImport("user32.dll")]
    internal static extern int GetDisplayConfigBufferSizes(uint flags, out uint numPath, out uint numMode);
    [DllImport("user32.dll")]
    internal static extern int QueryDisplayConfig(uint flags, ref uint numPath, [Out] DisplayConfigPathInfo[] paths, ref uint numMode, [Out] DisplayConfigModeInfo[] modes, IntPtr currentTopologyId);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    internal static extern int DisplayConfigGetDeviceInfo(ref DisplayConfigSourceDeviceName request);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    internal static extern int DisplayConfigGetDeviceInfo(ref DisplayConfigTargetDeviceName request);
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
