using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Web.Script.Serialization;
using System.Windows.Forms;

internal static class StripUpgradeChecks
{
    private static readonly List<object> Checks = new List<object>();
    private static int failed;

    [STAThread]
    private static int Main(string[] args)
    {
        Check("settings round trip and copy", delegate {
            var original = new AppSettings {
                DockEdge = "Bottom", BarAlign = "Spread", BarDensity = "Compact", BarOpacity = 75,
                ShowMicroBars = false, PillClickAction = "Settings", AutoHideFullscreen = false
            };
            var serializer = new JavaScriptSerializer();
            foreach (var actual in new[] { original.Copy(), AppSettings.Parse(serializer.Serialize(original)) })
                Assert(actual.DockEdge == "Bottom" && actual.BarAlign == "Spread" && actual.BarDensity == "Compact"
                    && actual.BarOpacity == 75 && !actual.ShowMicroBars && actual.PillClickAction == "Settings"
                    && !actual.AutoHideFullscreen, "A strip setting was lost.");
        });
        Check("legacy settings defaults and invalid options", delegate {
            var legacy = AppSettings.Parse("{\"Theme\":\"Light\",\"MetricIds\":[\"CPU.Load\"]}");
            Assert(legacy.DockEdge == "Top" && legacy.BarAlign == "Left" && legacy.BarDensity == "Standard"
                && legacy.BarOpacity == 100 && legacy.ShowMicroBars && legacy.PillClickAction == "TaskManager"
                && legacy.AutoHideFullscreen, "Legacy JSON did not receive all seven defaults.");
            AssertInvalid(new AppSettings { DockEdge = "Right" });
            AssertInvalid(new AppSettings { BarAlign = "Middle" });
            AssertInvalid(new AppSettings { BarDensity = "Large" });
            AssertInvalid(new AppSettings { BarOpacity = 59 });
            AssertInvalid(new AppSettings { BarOpacity = 101 });
            AssertInvalid(new AppSettings { PillClickAction = "Launch" });
            new AppSettings { DockEdge = "Bottom", BarAlign = "Center", BarDensity = "Comfortable",
                BarOpacity = 60, PillClickAction = "None" }.Validate();
        });
        Check("density sizes and row alignment", CheckLayout);
        Check("CPU and network item positions are unchanged", CheckSlots);
        Check("compact everyday reservations stay single row on 1200px sub-display", CheckCompactSingleRow);
        Check("fullscreen geometry and shell exclusions", CheckFullscreen);
        Check("strip and popover text contrast", CheckContrast);
        Check("live snapshots and light/dark popover fixtures", delegate { CheckPopovers(args[0]); });
        Check("light/dark strip fixtures and micro-bar toggle", delegate { CheckBars(args[0]); });

        string report = new JavaScriptSerializer().Serialize(new { passed = Checks.Count - failed, failed = failed, skipped = 0, checks = Checks });
        File.WriteAllText(Path.Combine(args[0], "out", "strip-upgrade-checks.json"), report);
        Console.WriteLine(report);
        return failed == 0 ? 0 : 1;
    }

    private static void CheckLayout()
    {
        var ids = new[] { "CPU.Load", "CPU.Temp", "GPU.Load" };
        var widths = new[] { 40, 40, 40 };
        foreach (var density in new[] { "Compact", "Standard", "Comfortable" })
        {
            int index = Array.IndexOf(new[] { "Compact", "Standard", "Comfortable" }, density);
            int height = new[] { 30, 36, 42 }[index], row = new[] { 24, 28, 32 }[index];
            int padX = new[] { 6, 8, 10 }[index], padY = new[] { 3, 4, 5 }[index];
            int tools = new[] { 62, 68, 72 }[index], groupGap = new[] { 12, 16, 18 }[index];
            int innerGap = new[] { 6, 8, 10 }[index];
            var left = StripLayout.Create(ids, widths, 300, 300, 1, "Left", density);
            var center = StripLayout.Create(ids, widths, 300, 300, 1, "Center", density);
            var spread = StripLayout.Create(ids, widths, 300, 300, 1, "Spread", density);
            Assert(StripLayout.SingleRowDip(density) == height && left.Height == height
                && StripLayout.HeightDip(2, density) == height + row, density + " height mismatch.");
            Assert(left.Cells[0].Bounds == new Rectangle(padX, padY, 40, row), density + " cell rect mismatch.");
            Assert(left.Cells[1].Bounds.Left - left.Cells[0].Bounds.Right == innerGap
                && left.Cells[2].Bounds.Left - left.Cells[1].Bounds.Right == groupGap, density + " base gaps mismatch.");
            int budget = 300 - 2 * padX - tools;
            Assert(center.Cells[0].Bounds.Left == padX + (budget - 120 - innerGap - groupGap) / 2, density + " center mismatch.");
            Assert(spread.Cells[0].Bounds.Left == padX && spread.Cells[2].Bounds.Right == 300 - padX - tools,
                density + " spread does not fill content bounds.");
            int gapA = spread.Cells[1].Bounds.Left - spread.Cells[0].Bounds.Right;
            int gapB = spread.Cells[2].Bounds.Left - spread.Cells[1].Bounds.Right;
            Assert(Math.Abs(gapA - gapB) <= 1, density + " spread gaps are uneven.");

            int tightWidth = 2 * padX + tools + 120 + innerGap + groupGap + 1;
            var tight = StripLayout.Create(ids, widths, tightWidth, 300, 1, "Spread", density);
            Assert(tight.Cells[2].Bounds.Left - tight.Cells[1].Bounds.Right >= groupGap
                && tight.Cells[2].Bounds.Right == tightWidth - tools - padX, density + " spread lost a minimum gap.");
            var wrapped = StripLayout.Create(ids, widths, 2 * padX + tools + 80 + innerGap, 300, 1, "Spread", density);
            Assert(wrapped.RowCount == 2 && wrapped.Height == height + row
                && wrapped.Cells[2].Bounds.Left == padX + (40 + innerGap) / 2, density + " singleton row is off center.");
        }
    }

    private static void CheckSlots()
    {
        var settings = new AppSettings();
        var reserves = new Dictionary<string, string> { { "CPU.Load", "100%" }, { "NET.Down", "1023.9 MiB/s" } };
        var cpu = new[] { Metric("CPU.Load", "CPU 使用率", "%", 9), Metric("CPU.Temp", "CPU 温度", "°C", 45) };
        var net = new[] { Metric("NET.Down", "下载速度", "B/s", 1.2 * 1024), Metric("NET.Up", "上传速度", "B/s", 1024) };
        using (var bitmap = new Bitmap(800, 80))
        using (var g = Graphics.FromImage(bitmap))
        using (var title = new Font("Microsoft YaHei UI", 11.5f, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var label = new Font("Microsoft YaHei UI", 11f, FontStyle.Regular, GraphicsUnit.Pixel))
        using (var value = new Font("Segoe UI", 13.5f, FontStyle.Regular, GraphicsUnit.Pixel))
        using (var unit = new Font("Segoe UI", 10.5f, FontStyle.Regular, GraphicsUnit.Pixel))
        {
            foreach (var group in new[] { cpu, net })
            {
                var current = new Dictionary<string, MetricInfo> { { group[0].Id, group[0].Copy() }, { group[1].Id, group[1] } };
                string key = StripLayout.GroupKey(group[0].Id), caption = StripLayout.GroupTitle(key);
                int[] before = StripRenderer.MeasureItemPositions(g, key, caption, group, settings, current, reserves, title, label, value, unit, 1);
                int width = StripRenderer.MeasureGroup(g, key, caption, group, settings, current, reserves, false, title, label, value, unit, 1);
                current[group[0].Id].Value = key == "CPU" ? 100 : 128.4 * 1048576;
                int[] after = StripRenderer.MeasureItemPositions(g, key, caption, group, settings, current, reserves, title, label, value, unit, 1);
                Assert(after[1] == before[1], key + " second metric moved by " + (after[1] - before[1]) + " px.");
                Assert(width == StripRenderer.MeasureGroup(g, key, caption, group, settings, current, reserves, false, title, label, value, unit, 1),
                    key + " group width changed.");
            }
        }
    }

    private static void CheckCompactSingleRow()
    {
        var settings = new AppSettings { BarDensity = "Compact", BarFontSize = 12f, BarFont = "Segoe UI Variable Text" };
        float scale = 1.5f;
        var cpu = new[] {
            Metric("cpu.usage", "CPU 使用率", "%", 71),
            Metric("cpu.temperature", "CPU 温度", "°C", 53),
            Metric("CPU.Clock", "CPU 频率", "MHz", 3990),
            Metric("CPU.Power", "CPU 功耗", "W", 53.8)
        };
        var gpu = new[] {
            Metric("gpu.usage", "GPU 使用率", "%", 12),
            Metric("gpu.temperature", "GPU 温度", "°C", 55),
            Metric("GPU.Power", "GPU 功耗", "W", 30.0)
        };
        var mem = new[] {
            Metric("MEM.Load", "内存占用", "%", 66),
            Metric("memory.used", "已用内存", "GiB", 21.0)
        };
        var disk = new[] {
            Metric("DISK.Read", "磁盘读取", "B/s", 12.5 * 1048576),
            Metric("DISK.Write", "磁盘写入", "B/s", 3.3 * 1048576)
        };
        var groups = new[] { cpu, gpu, mem, disk };
        var keys = new[] { "CPU", "GPU", "MEM", "DISK" };
        var current = new Dictionary<string, MetricInfo>(StringComparer.Ordinal);
        foreach (var group in groups)
            foreach (var item in group) current[item.Id] = item;
        var reserves = new Dictionary<string, string>(StringComparer.Ordinal);
        using (var bitmap = new Bitmap(1200, 80))
        using (var g = Graphics.FromImage(bitmap))
        using (var title = new Font("Microsoft YaHei UI", (settings.BarFontSize - 2f) * scale, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var label = new Font("Microsoft YaHei UI", (settings.BarFontSize - 2.5f) * scale, FontStyle.Regular, GraphicsUnit.Pixel))
        using (var value = new Font(settings.BarFont, settings.BarFontSize * scale, FontStyle.Regular, GraphicsUnit.Pixel))
        using (var unit = new Font(settings.BarFont, (settings.BarFontSize - 3f) * scale, FontStyle.Regular, GraphicsUnit.Pixel))
        {
            var widths = new int[groups.Length];
            for (int i = 0; i < groups.Length; i++)
                widths[i] = StripRenderer.MeasureGroup(g, keys[i], StripLayout.GroupTitle(keys[i]), groups[i],
                    settings, current, reserves, true, title, label, value, unit, scale);
            var layout = StripLayout.Create(keys, widths, 1200, 300, scale, "Left", "Compact");
            Assert(layout.RowCount == 1, "Expected 1 row on 1200px @ 1.5x Compact, got " + layout.RowCount + " rows.");

            int basePower = widths[0];
            current["CPU.Power"].Value = 165.4;
            int expandedPower = StripRenderer.MeasureGroup(g, "CPU", "CPU", cpu, settings, current, reserves, true, title, label, value, unit, scale);
            Assert(expandedPower > basePower && reserves.ContainsKey("CPU.Power"), "Readings wider than StripReserve must still expand the slot.");
        }
    }

    private static void CheckFullscreen()
    {
        var monitor = new Rectangle(-1920, 0, 1920, 1080);
        const int caption = 0x00C00000, thickFrame = 0x00040000;
        Assert(FullscreenDetector.IsFullscreenRect(monitor, monitor, 0, "Game"), "Borderless game missed.");
        Assert(FullscreenDetector.IsFullscreenRect(Rectangle.Inflate(monitor, -2, -2), monitor, thickFrame, "Chrome_WidgetWin_1"), "F11 inside tolerance missed.");
        Assert(FullscreenDetector.IsFullscreenRect(monitor, monitor, caption, "Player"), "Fullscreen player without a thick frame missed.");
        Assert(!FullscreenDetector.IsFullscreenRect(monitor, monitor, caption | thickFrame, "Editor"), "Ordinary full-size window was detected.");
        Assert(!FullscreenDetector.IsFullscreenRect(new Rectangle(-1920, 0, 1920, 1040), monitor, caption | thickFrame, "Editor"), "Maximized editor detected.");
        Assert(!FullscreenDetector.IsFullscreenRect(new Rectangle(0, 0, 1920, 1080), monitor, 0, "Game"), "Other monitor detected.");
        Assert(!FullscreenDetector.IsFullscreenRect(Rectangle.Inflate(monitor, -3, -3), monitor, 0, "Game"), "Out-of-tolerance game detected.");
        foreach (var name in new[] { "WorkerW", "Progman", "Shell_TrayWnd", "Shell_SecondaryTrayWnd",
            "NotifyIconOverflowWindow", "MultitaskingViewFrame", "Shell_InputSwitchTopLevelWindow" })
            Assert(!FullscreenDetector.IsFullscreenRect(monitor, monitor, 0, name), name + " incorrectly treated as fullscreen.");
    }

    private static void CheckContrast()
    {
        foreach (string theme in new[] { "Light", "Dark" })
        {
            var colors = Palette.For(theme, "Apple");
            foreach (Color status in new[] { colors.Warn, colors.Critical })
            {
                var severity = status == colors.Warn ? ThresholdLevel.Warn : ThresholdLevel.Critical;
                foreach (bool hovered in new[] { false, true })
                    foreach (Color text in new[] { colors.Muted, colors.Ink, status })
                        Assert(Contrast(text, colors.PillFill(hovered, severity)) >= 4.5, theme + " pill contrast falls below AA.");
                Assert(Contrast(status, Ui.Blend(colors.Surface, status, 0.09f)) >= 4.5, theme + " badge contrast falls below AA.");
            }
            foreach (Color text in new[] { colors.Muted, colors.Ink, colors.Warn, colors.Critical })
                Assert(Contrast(text, colors.Surface) >= 4.5, theme + " popover contrast falls below AA.");
        }
    }

    private static double Contrast(Color a, Color b)
    {
        double left = Luminance(a), right = Luminance(b);
        return (Math.Max(left, right) + 0.05) / (Math.Min(left, right) + 0.05);
    }

    private static double Luminance(Color color)
    {
        return 0.2126 * LinearChannel(color.R) + 0.7152 * LinearChannel(color.G) + 0.0722 * LinearChannel(color.B);
    }

    private static double LinearChannel(int component)
    {
        double srgb = component / 255.0;
        return srgb <= 0.04045 ? srgb / 12.92 : Math.Pow((srgb + 0.055) / 1.055, 2.4);
    }

    private static void CheckPopovers(string output)
    {
        foreach (string theme in new[] { "Light", "Dark" })
        {
            var settings = new AppSettings();
            bool dark = theme == "Dark";
            string key = dark ? "GPU" : "CPU";
            var level = dark ? ThresholdLevel.Critical : ThresholdLevel.Warn;
            double usage = dark ? 96 : 78;
            var load = Metric(key + ".Load", dark ? "显卡使用率" : "处理器使用率", "%", usage);
            load.Device = dark ? "NVIDIA GeForce RTX 4070 Ti SUPER" : "AMD Ryzen 7 7800X3D";
            var temp = Metric(key + ".Temp", dark ? "显卡温度" : "处理器封装温度", "°C", dark ? 83 : 61);
            var items = new[] { load, temp };
            var current = new Dictionary<string, MetricInfo> { { load.Id, load }, { temp.Id, temp } };
            var levels = new Dictionary<string, ThresholdLevel> { { load.Id, level } };
            var snapshot = HoverGroupSnapshot.Create(key, key, items, settings, current, levels, null);
            Assert(snapshot.DeviceName == load.Device && snapshot.Items[0].FormattedValue == usage + "%"
                && snapshot.Items[0].PercentValue == usage && snapshot.Items[0].Severity == level
                && snapshot.Items[1].PercentValue == null && snapshot.HintText.Contains("任务管理器"), "Snapshot did not preserve live data.");
            var unavailable = HoverGroupSnapshot.Create(key, key, items, settings, current, levels, "采样已暂停");
            Assert(unavailable.Items[0].FormattedValue == "—" && unavailable.Items[0].PercentValue == null
                && unavailable.Items[0].StatusText == "采样已暂停" && unavailable.Items[0].Severity == ThresholdLevel.Normal,
                "Sample error did not clear stale hover values.");
            var colors = Palette.For(theme, "Apple");
            using (var bitmap = HoverPopover.RenderToBitmap(snapshot, colors, 1.25f))
            {
                Assert(bitmap.Width > 0 && bitmap.Height > 0 && bitmap.GetPixel(20, 3).ToArgb() == colors.Surface.ToArgb(),
                    theme + " popover failed to paint.");
                bitmap.Save(Path.Combine(output, "popover-" + theme.ToLowerInvariant() + ".png"), ImageFormat.Png);
            }
        }
    }

    private static void CheckBars(string output)
    {
        const float scale = 1.5f;
        const int width = 900;
        var items = new[] {
            new[] { Metric("CPU.Load", "处理器使用率", "%", 36), Metric("CPU.Temp", "处理器温度", "°C", 51) },
            new[] { Metric("GPU.Load", "显卡使用率", "%", 78), Metric("GPU.Temp", "显卡温度", "°C", 68) },
            new[] { Metric("MEM.Load", "内存使用率", "%", 94), Metric("MEM.Used", "已用内存", "GiB", 30.1) }
        };
        var keys = new[] { "CPU", "GPU", "MEM" };
        foreach (string theme in new[] { "Light", "Dark" })
        {
            var colors = Palette.For(theme, "Apple");
            var settings = new AppSettings { Theme = theme };
            using (var bitmap = new Bitmap(width, 54, PixelFormat.Format24bppRgb))
            using (var g = Graphics.FromImage(bitmap))
            using (var title = new Font("Microsoft YaHei UI", 11.5f * scale, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var label = new Font("Microsoft YaHei UI", 11f * scale, FontStyle.Regular, GraphicsUnit.Pixel))
            using (var value = new Font("Segoe UI", 13.5f * scale, FontStyle.Regular, GraphicsUnit.Pixel))
            using (var unit = new Font("Segoe UI", 10.5f * scale, FontStyle.Regular, GraphicsUnit.Pixel))
            {
                var widths = new int[keys.Length];
                for (int i = 0; i < keys.Length; i++)
                    widths[i] = StripRenderer.MeasureGroup(g, keys[i], StripLayout.GroupTitle(keys[i]), items[i],
                        settings, null, null, false, title, label, value, unit, scale);
                var layout = StripLayout.Create(keys, widths, width, bitmap.Height, scale);
                Func<string, MetricInfo, Color> severity = (id, item) => id == "GPU.Load" ? colors.Warn : id == "MEM.Load" ? colors.Critical : colors.Ink;
                int meterX = layout.Cells[0].Bounds.Left + StripRenderer.MeasureItemPositions(g, keys[0], "CPU", items[0],
                    settings, null, null, title, label, value, unit, scale)[0] + 4;
                int meterY = layout.Cells[0].Bounds.Bottom - 7;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(colors.Bar);
                for (int i = 0; i < keys.Length; i++)
                    StripRenderer.DrawGroup(g, layout.Cells[i].Bounds, keys[i], StripLayout.GroupTitle(keys[i]), items[i],
                        settings, null, colors, title, label, value, unit, scale, false, false, severity);
                g.DrawLine(Ui.PenOf(colors.Line, 1), 0, bitmap.Height - 1, bitmap.Width, bitmap.Height - 1);
                Ui.Icon(g, "settings", colors.Muted, width - 87, 15, 24);
                Ui.Icon(g, "more", colors.Muted, width - 39, 15, 24);
                g.Flush();
                bitmap.Save(Path.Combine(output, "bar-" + theme.ToLowerInvariant() + "-microbars.png"), ImageFormat.Png);
                Color withMeter = bitmap.GetPixel(meterX, meterY);
                settings.ShowMicroBars = false;
                g.Clear(colors.Bar);
                StripRenderer.DrawGroup(g, layout.Cells[0].Bounds, keys[0], "CPU", items[0], settings, null,
                    colors, title, label, value, unit, scale, false, false, severity);
                g.Flush();
                Assert(withMeter != bitmap.GetPixel(meterX, meterY), theme + " micro-bar toggle did not change the meter pixel.");
            }
        }
    }

    private static MetricInfo Metric(string id, string name, string unit, double value)
    {
        return new MetricInfo { Id = id, Name = name, ShortName = name, Unit = unit, Value = value, Status = "可读" };
    }

    private static void AssertInvalid(AppSettings settings)
    {
        try { settings.Validate(); }
        catch (ArgumentException) { return; }
        throw new InvalidOperationException("Invalid options passed validation.");
    }

    private static void Check(string name, Action test)
    {
        try { test(); Checks.Add(new { name = name, passed = true }); }
        catch (Exception error) { failed++; Checks.Add(new { name = name, passed = false, error = error.Message }); }
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
