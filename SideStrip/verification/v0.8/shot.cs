using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

// Captures every settings page in light and dark from the production code path.
internal static class Shot
{
    private static readonly BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static readonly string[] Names = { "main", "bar", "metrics", "threshold", "hardware", "about" };
    private static readonly string[] Legacy = { "lhm:/intelcpu/0/temperature/1" };
    private static string output;

    [STAThread]
    private static void Main(string[] args)
    {
        output = args[0];
        Native.SetProcessDpiAwarenessContext(new IntPtr(-4));
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        var screen = Screen.AllScreens.FirstOrDefault(s => !s.Primary) ?? Screen.PrimaryScreen;
        foreach (var theme in new[] { "Light", "Dark" })
        {
            var options = new AppSettings { MonitorId = screen.DeviceName, MetricIds = MetricCatalog.DefaultLiteIds(), Theme = theme };
            using (var form = new SettingsForm(screen, options, Metrics(), "合成验证读数", delegate(AppSettings s) { }, delegate { }, new ContextMenuStrip(), s => "预计 2 行 · 合成预览"))
            {
                form.Show();
                Application.DoEvents();
                for (int i = 0; i < Names.Length; i++)
                {
                    typeof(SettingsForm).GetMethod("SelectPage", Private).Invoke(form, new object[] { i });
                    Application.DoEvents();
                    System.Threading.Thread.Sleep(280);
                    Application.DoEvents();
                    Capture(form, theme.ToLowerInvariant() + "-" + Names[i] + ".png");
                }
                form.Hide();
            }
        }
    }

    private static void Capture(Form form, string name)
    {
        using (var bitmap = new Bitmap(form.Width, form.Height))
        {
            form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, form.Size));
            bitmap.Save(Path.Combine(output, name), ImageFormat.Png);
        }
        Console.WriteLine(name);
    }

    private static MetricInfo[] Metrics()
    {
        var items = new List<MetricInfo>();
        foreach (var item in MetricCatalog.LiteItems())
        {
            item.Status = "合成验证读数";
            switch (item.Id)
            {
                case "DASH.HOST": item.TextValue = "CHECK-PC"; break;
                case "DASH.Time": item.TextValue = "12:34:56"; break;
                case "DASH.Uptime": item.Value = 12345; break;
                case "DASH.IP": item.TextValue = "192.168.1.10"; break;
                case "CPU.Load": item.Value = 37; break;
                case "CPU.Temp": item.Value = 52; item.Device = "CPU test"; break;
                case "CPU.Clock": item.Value = 3600; item.Device = "CPU test"; break;
                case "CPU.Power": item.Value = 65; item.Device = "CPU test"; break;
                case "CPU.Voltage": item.Value = 1.2; item.Device = "CPU test"; break;
                case "CPU.Fan": item.Value = 800; item.Device = "Board"; break;
                case "CPU.Pump": item.Value = 2400; item.Device = "AIO"; break;
                case "GPU.Load": item.Value = 61; break;
                case "GPU.Temp": item.Value = 68; item.Device = "GPU test A"; break;
                case "GPU.Clock": item.Value = 1800; item.Device = "GPU test A"; break;
                case "GPU.Power": item.Value = 120; item.Device = "GPU test A"; break;
                case "GPU.Fan": item.Value = 1500; item.Device = "GPU test A"; break;
                case "GPU.VRAM": item.Value = 8; item.Device = "GPU test A"; break;
                case "MEM.Load": item.Value = 47; break;
                case "FPS": item.Value = null; break;
                case "MOBO.Temp": item.Value = 35; item.Device = "Board"; break;
                case "DISK.Temp": item.Value = 40; item.Device = "SSD"; break;
                case "CASE.Fan": item.Value = 900; item.Device = "Board"; break;
                case "BAT.Percent": item.Value = 80; break;
                case "BAT.Power": item.Value = 12.3; item.Device = "Battery"; break;
                case "BAT.Voltage": item.Value = 12.5; item.Device = "Battery"; break;
                case "BAT.Current": item.Value = 2.1; item.Device = "Battery"; break;
                case "DISK.Read": item.Value = 11953766; break;
                case "DISK.Write": item.Value = 4508877; break;
                case "NET.Up": item.Value = 219955; break;
                case "NET.Down": item.Value = 1572864; break;
                case "DATA.DayUp": item.Value = null; break;
                case "DATA.DayDown": item.Value = null; break;
                default: item.Value = 42; break;
            }
            items.Add(item);
        }
        foreach (var item in MetricCatalog.Common())
        {
            item.Status = "合成验证读数";
            if (item.Id == "memory.used") item.Value = 15.2;
            else if (item.Id == "network.download") item.Value = 1536000;
            else if (item.Id == "network.upload") item.Value = 212600;
            else if (item.Id == "system.uptime") item.Value = 12345;
            else item.Value = 42;
            items.Add(item);
        }
        items.Add(new MetricInfo { Id = Legacy[0], Name = "Core Average", ShortName = "CPU均温", Group = "CPU", Device = "CPU test", DeviceId = "/intelcpu/0", Unit = "°C", Value = 52, Status = "合成验证读数" });
        return items.ToArray();
    }
}
