using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;

internal static class Inspect
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Point { public int X, Y; }
    private delegate bool EnumWindow(IntPtr window, IntPtr parameter);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindow action, IntPtr parameter);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr window);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out Native.Rect bounds);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr window, StringBuilder text, int capacity);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(Point point);
    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr window, uint flags);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr window, uint attribute, out Native.Rect bounds, int size);

    private static int Main(string[] args)
    {
        if (args.Length < 1 || args.Length > 2) throw new ArgumentException("Usage: Inspect.exe output.json [sample-count|--capture-bar|--capture-settings]");
        if (!Native.SetProcessDpiAwarenessContext(new IntPtr(-4)))
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        bool captureBar = args.Length == 2 && args[1] == "--capture-bar";
        bool captureSettings = args.Length == 2 && args[1] == "--capture-settings";
        int count = args.Length == 2 && !captureBar && !captureSettings ? int.Parse(args[1]) : 1;
        if (count < 1 || count > 300) throw new ArgumentOutOfRangeException("sample-count");
        var snapshots = new List<object>();
        for (int i = 0; i < count; i++)
        {
            if (i != 0) System.Threading.Thread.Sleep(1000);
            snapshots.Add(Capture());
        }
        File.WriteAllText(args[0], new JavaScriptSerializer().Serialize(count == 1 ? snapshots[0] : snapshots), new UTF8Encoding(false));
        if (captureBar || captureSettings)
        {
            Rectangle bounds = Rectangle.Empty;
            EnumWindows(delegate(IntPtr window, IntPtr parameter)
            {
                var title = new StringBuilder(128);
                GetWindowText(window, title, title.Capacity);
                if (title.ToString() != (captureBar ? "SideStrip — 副屏性能监控" : "SideStrip 设置")) return true;
                Native.Rect rect;
                if (!GetWindowRect(window, out rect)) throw new InvalidOperationException("GetWindowRect failed");
                bounds = Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);
                return false;
            }, IntPtr.Zero);
            if (bounds.IsEmpty) throw new InvalidOperationException("Requested SideStrip window is not running.");
            using (var bitmap = new Bitmap(bounds.Width, bounds.Height))
            {
                using (var graphics = Graphics.FromImage(bitmap))
                    graphics.CopyFromScreen(bounds.Location, System.Drawing.Point.Empty, bounds.Size);
                bitmap.Save(Path.ChangeExtension(args[0], ".png"), ImageFormat.Png);
            }
        }
        Console.WriteLine("Saved " + args[0]);
        return 0;
    }

    private static object Capture()
    {
        var windows = new List<object>();
        EnumWindows(delegate(IntPtr window, IntPtr parameter)
        {
            if (!IsWindowVisible(window)) return true;
            var text = new StringBuilder(512);
            GetWindowText(window, text, text.Capacity);
            string title = text.ToString();
            if (!title.StartsWith("SideStrip")) return true;
            Native.Rect bounds, frame;
            if (!GetWindowRect(window, out bounds)) throw new InvalidOperationException("GetWindowRect failed");
            int dwmResult = DwmGetWindowAttribute(window, 9, out frame, Marshal.SizeOf(typeof(Native.Rect)));
            if (dwmResult != 0) Marshal.ThrowExceptionForHR(dwmResult);
            uint pid;
            GetWindowThreadProcessId(window, out pid);
            bool isBar = title == "SideStrip — 副屏性能监控";
            var visiblePoints = new List<bool>();
            if (isBar)
            {
                foreach (int fraction in new int[] { 1, 3, 5, 7, 9 })
                {
                    var point = new Point { X = frame.Left + (frame.Right - frame.Left) * fraction / 10, Y = (frame.Top + frame.Bottom) / 2 };
                    visiblePoints.Add(GetAncestor(WindowFromPoint(point), 2) == window);
                }
            }
            windows.Add(new { Handle = window.ToInt64(), ProcessId = pid, Title = title, Maximized = IsZoomed(window), Minimized = IsIconic(window), Bounds = bounds, Frame = frame, UncoveredPoints = visiblePoints });
            return true;
        }, IntPtr.Zero);
        var snapshot = new
        {
            Timestamp = DateTimeOffset.Now.ToString("o"),
            LogicalProcessors = Environment.ProcessorCount,
            Monitors = Screen.AllScreens.Select(s => new { s.DeviceName, s.Primary,
                Bounds = new Native.Rect { Left = s.Bounds.Left, Top = s.Bounds.Top, Right = s.Bounds.Right, Bottom = s.Bounds.Bottom },
                Work = new Native.Rect { Left = s.WorkingArea.Left, Top = s.WorkingArea.Top, Right = s.WorkingArea.Right, Bottom = s.WorkingArea.Bottom } }).ToArray(),
            Windows = windows
        };
        return snapshot;
    }
}
