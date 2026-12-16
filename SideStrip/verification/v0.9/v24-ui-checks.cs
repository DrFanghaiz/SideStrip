using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

internal static class SettingsV24Checks
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static readonly List<object> Checks = new List<object>();
    private static readonly Dictionary<string, Dictionary<string, double>> Contrast = new Dictionary<string, Dictionary<string, double>>();
    private static readonly JavaScriptSerializer Json = new JavaScriptSerializer();
    private static Screen screen;
    private static int failed, dpi, fullMetricRows, adapterCount;

    [STAThread]
    private static int Main(string[] args)
    {
        Native.SetProcessDpiAwarenessContext(new IntPtr(-4));
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        screen = Screen.AllScreens.FirstOrDefault(s => !s.Primary) ?? Screen.PrimaryScreen;
        Check("WCAG AA light and dark text contrast", CheckContrast);
        Check("shell surfaces and one-pixel inner edge in both docks", CheckBarEdge);
        Check("shadow orientation, opacity and falloff", CheckShadowPixels);
        Check("layered shadow placement, hit testing and fullscreen order", CheckShadowWindow);
        Check("grouped metric search, checked-only filter and 144 DPI layout", CheckMetricFilters);
        Check("four metric presets replace the selection", CheckPresets);
        Check("configuration export/import and invalid input isolation", CheckImport);
        Check("chip clicks, drag reorder and Apply", CheckGroupOrder);
        Check("main, bar, threshold and hardware settings Apply", CheckControls);
        Check("live opacity and pinned preview in a short viewport", CheckPreview);
        Check("six settings pages in both themes", delegate { CapturePages(Path.Combine(args[0], "shots")); });

        string report = Json.Serialize(new { passed = Checks.Count - failed, failed = failed, skipped = 0,
            dpi = dpi, fullMetricRows = fullMetricRows, adapterCount = adapterCount, contrast = Contrast, checks = Checks });
        File.WriteAllText(Path.Combine(args[0], "out", "v24-ui-checks.json"), report);
        Console.WriteLine(report);
        return failed == 0 ? 0 : 1;
    }

    private static void CheckContrast()
    {
        foreach (string theme in new[] { "Light", "Dark" })
        {
            var c = Palette.For(theme, "Apple");
            var ratios = new Dictionary<string, double>();
            Contrast.Add(theme, ratios);
            var backgrounds = new Dictionary<string, Color> { { "Background", c.Background }, { "Surface", c.Surface },
                { "Sidebar", c.Sidebar }, { "Bar", c.Bar }, { "Pill", c.Pill } };
            foreach (var pair in backgrounds)
            {
                AddRatio(ratios, "Ink / " + pair.Key, c.Ink, pair.Value);
                AddRatio(ratios, "Muted / " + pair.Key, c.Muted, pair.Value);
            }
            AddRatio(ratios, "Muted / Track", c.Muted, c.Track);
            AddRatio(ratios, "ActionInk / Action", c.ActionInk, c.Action);
            AddRatio(ratios, "ActionInk / ActionHover", c.ActionInk, c.ActionHover);
            AddRatio(ratios, "ActionInk / ActionPressed", c.ActionInk, c.ActionPressed);
            AddRatio(ratios, "Accent / Surface", c.Accent, c.Surface);
            AddRatio(ratios, "SegmentInk / SegmentFill", c.SegmentInk, c.SegmentFill);
            foreach (var level in new[] { ThresholdLevel.Warn, ThresholdLevel.Critical })
            {
                Color ink = level == ThresholdLevel.Warn ? c.Warn : c.Critical;
                AddRatio(ratios, level + " / Pill", ink, c.Pill);
                AddRatio(ratios, level + " / Tinted Pill", ink, c.PillFill(false, level));
                AddRatio(ratios, level + " / Tinted Hover Pill", ink, c.PillFill(true, level));
                AddRatio(ratios, level + " / Popover Badge", ink, Ui.Blend(c.Surface, ink, 0.09f));
            }
            var failing = ratios.Where(pair => pair.Value < 4.5);
            Assert(!failing.Any(), theme + " below 4.5: " + string.Join(", ", failing.Select(pair => pair.Key + " " + pair.Value)));
        }
    }

    private static void AddRatio(Dictionary<string, double> ratios, string name, Color ink, Color background)
    {
        double a = Luminance(ink), b = Luminance(background);
        ratios.Add(name, (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05));
    }

    private static double Luminance(Color color)
    { return 0.2126 * Linear(color.R) + 0.7152 * Linear(color.G) + 0.0722 * Linear(color.B); }

    private static double Linear(int component)
    {
        double channel = component / 255.0;
        return channel <= 0.04045 ? channel / 12.92 : Math.Pow((channel + 0.055) / 1.055, 2.4);
    }

    private static void CheckBarEdge()
    {
        foreach (string theme in new[] { "Light", "Dark" })
        {
            var c = Palette.For(theme, "Apple");
            Assert(c.Bar.ToArgb() == ColorTranslator.FromHtml(c.Dark ? "#0E1116" : "#EEF1F6").ToArgb()
                && c.BarEdge.ToArgb() == ColorTranslator.FromHtml(c.Dark ? "#252C38" : "#DCE2EC").ToArgb(),
                theme + " shell colors changed.");
            Assert(Luminance(c.Pill) > Luminance(c.Bar) && c.BarEdge != c.Line
                && (c.Dark ? Luminance(c.BarEdge) > Luminance(c.Bar) : Luminance(c.BarEdge) < Luminance(c.Bar)),
                theme + " shell separation lost.");
            foreach (bool bottom in new[] { false, true })
            using (var bitmap = new Bitmap(16, 20))
            {
                using (var g = Graphics.FromImage(bitmap))
                {
                    g.Clear(c.Bar);
                    g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    StripRenderer.DrawEdge(g, new Rectangle(0, 2, 16, 16), bottom, c, 1f);
                }
                int edge = bottom ? 2 : 17, step = bottom ? 1 : -1;
                Assert(bitmap.GetPixel(8, edge).ToArgb() == c.BarEdge.ToArgb()
                    && Luminance(bitmap.GetPixel(8, edge + step)) < Luminance(bitmap.GetPixel(8, edge + 4 * step))
                    && bitmap.GetPixel(8, edge + 5 * step).ToArgb() == c.Bar.ToArgb(), theme + " inner fade mismatch.");
            }
        }
    }

    private static void CheckShadowPixels()
    {
        foreach (bool dark in new[] { false, true })
        foreach (bool bottom in new[] { false, true })
        foreach (int opacity in new[] { 60, 100 })
        using (var bitmap = new Bitmap(16, 10, PixelFormat.Format32bppPArgb))
        {
            using (var g = Graphics.FromImage(bitmap))
                BarShadow.Draw(g, new Rectangle(0, 0, 16, 10), bottom, dark, opacity);
            int peak = (int)Math.Round((dark ? 56 : 24) * opacity / 100.0);
            int previous = peak;
            for (int i = 0; i < 10; i++)
            {
                int alpha = bitmap.GetPixel(8, bottom ? 9 - i : i).A;
                Assert(alpha <= previous && (i != 0 || alpha == peak) && (i != 4 || alpha < peak / 2)
                    && (i != 9 || alpha == 0), "Unexpected shadow alpha at distance " + i);
                previous = alpha;
            }
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr WindowFromPoint(Point point);

    private static void CheckShadowWindow()
    {
        using (var target = new Form { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual,
            Bounds = new Rectangle(Center(screen.WorkingArea), new Size(200, 120)), ShowInTaskbar = false })
        using (var shadow = new BarShadow())
        {
            target.Show();
            var bar = new Rectangle(target.Left + 10, target.Top + 30, 160, 36);
            var foreground = Native.GetForegroundWindow();
            shadow.Sync(bar, false, false, 100, 1f, false);
            Assert(shadow.Visible && shadow.Bounds == new Rectangle(bar.Left, bar.Bottom, 160, 7), "Top shadow placement.");
            const int styles = 0x80000 | 0x20 | 0x80 | 0x08000000 | 0x8;
            Assert((Native.GetWindowLong(shadow.Handle, -20) & styles) == styles
                && Native.GetForegroundWindow() == foreground, "Shadow styles or activation changed.");
            Assert(Native.SendMessage(shadow.Handle, 0x84, IntPtr.Zero, IntPtr.Zero) == new IntPtr(-1)
                && WindowFromPoint(new Point(bar.Left + 10, bar.Bottom)) == target.Handle, "Shadow intercepted hit testing.");
            bar.Offset(5, 3);
            shadow.Sync(bar, false, false, 100, 1f, false);
            Assert(shadow.Location == new Point(bar.Left, bar.Bottom), "Cached shadow failed to move.");
            shadow.Sync(bar, true, true, 60, 1.5f, true);
            Assert(shadow.Bounds == new Rectangle(bar.Left, bar.Top - 10, 160, 10)
                && (Native.GetWindowLong(shadow.Handle, -20) & 8) == 0, "Bottom shadow or fullscreen order.");
            shadow.Hide();
            shadow.Sync(bar, true, true, 60, 1.5f, false);
            Assert(shadow.Visible && (Native.GetWindowLong(shadow.Handle, -20) & 8) != 0, "Shadow did not return to topmost.");
        }
    }

    private static void CheckMetricFilters()
    {
        using (var form = Open(new AppSettings(), null, 2))
        {
            var grid = Field<DataGridView>(form, "grid");
            var search = Field<TextBox>(form, "search");
            dpi = (int)Native.GetDpiForWindow(form.Handle);
            fullMetricRows = grid.DisplayedRowCount(false);
            Assert(dpi == 144 && fullMetricRows >= 8, "Expected 144 DPI and at least eight full rows.");
            Assert(grid.Rows.Count == 42 && search.Visible, "Expected complete catalogue and visible search.");
            search.Text = "温度";
            Assert(grid.Rows.Count < 42 && grid.Rows.Count > 2 && Rows(grid).All(r => r.Tag is GroupHeaderInfo
                || MetricCatalog.LiteItems().Any(m => m.Id == (string)r.Tag && m.Name.Contains("温度"))), "Search did not filter within groups.");
            search.Text = "NET.Down";
            Assert(grid.Rows.Count == 2 && (string)grid.Rows[1].Tag == "NET.Down", "Search must match the metric ID.");
            Click(Field<GlyphButton>(form, "clearSearch"));
            Assert(grid.Rows.Count == 42, "Clearing search did not restore the catalogue.");
            Set(form, "metricFilterChoice", 1);
            Assert(Rows(grid).Count(r => r.Tag is string) == 11 && Rows(grid).Where(r => r.Tag is GroupHeaderInfo)
                .All(r => ((GroupHeaderInfo)r.Tag).Count > 0), "Checked-only filter must hide empty groups and unchecked metrics.");
            search.Text = "没有这样的指标";
            Assert(grid.Rows.Count == 0 && Field<Label>(form, "emptyState").Visible, "No-match state is missing.");
            search.Clear(); Set(form, "metricFilterChoice", 0);
            Assert(grid.Rows.Count == 42, "Disabling both filters must restore all rows.");
        }
    }

    private static void CheckPresets()
    {
        string[][] expected = {
            new[] { "CPU.Load", "GPU.Load", "MEM.Load", "NET.Down", "NET.Up" },
            new[] { "CPU.Load", "CPU.CoreMax", "CPU.Temp", "GPU.Load", "GPU.Temp", "GPU.VRAM", "GPU.Power", "FPS", "MEM.Load" },
            new[] { "CPU.Load", "CPU.Temp", "CPU.Power", "GPU.Load", "GPU.Temp", "GPU.VRAM", "GPU.Power", "MEM.Load",
                "DISK.Read", "DISK.Write", "NET.Down", "NET.Up", "DATA.DayDown", "DASH.Uptime" },
            MetricCatalog.DefaultLiteIds()
        };
        using (var form = Open(new AppSettings(), null, 2))
        {
            Set(form, "metricFilterChoice", 1);
            for (int i = 0; i < expected.Length; i++)
            {
                Invoke(form, "ApplyMetricPreset", i);
                Assert(Draft(form).MetricIds.SequenceEqual(expected[i]), "Wrong selection for preset " + i);
                Assert(Rows(Field<DataGridView>(form, "grid")).Count(r => r.Tag is string) == expected[i].Length, "Preset did not rebuild grid.");
                Assert(Field<Label>(form, "status").Text.Contains("已套用"), "Preset did not report its result.");
            }
        }
    }

    private static void CheckImport()
    {
        var current = new AppSettings();
        var imported = new AppSettings { Theme = "Dark", Accent = "Claude", BarFont = "Test Font", BarFontSize = 17.25f,
            BarFontBold = true, DockEdge = "Bottom", BarAlign = "Center", BarDensity = "Comfortable", BarOpacity = 92,
            ShowMicroBars = false, PillClickAction = "None", AutoHideFullscreen = false, AutoStart = true, TrayDoubleClick = 1,
            ClickThrough = true, WindowX = 30, WindowY = 48, GroupOrder = new[] { "GPU", "CPU" },
            MonitorId = @"\.DISPLAY99", MonitorPath = "ConfigTestMonitor", MonitorName = "Test Display", IntervalMs = 2000,
            GpuId = "ConfigTestGpu", NetworkMode = "Adapter", NetworkAdapterId = "ConfigTestAdapter", ThresholdHoldSec = 10,
            MetricIds = new[] { "GPU.Load", "CPU.Load", "unknown:old" } };
        imported.MetricStyles.Add("GPU.Load", new MetricStyle { Label = "图形负载", Decimals = 1 });
        imported.Thresholds.Add("GPU.Load", new MetricThreshold { Warn = 76, Crit = 92 });
        int applied = 0;
        using (var form = Open(current, delegate { applied++; }, 2))
        {
            // Normalize via the same JSON parser used for existing files.
            string json = Json.Serialize(imported);
            form.ImportDraftJson(json);
            Assert(Json.Serialize(AppSettings.Parse(form.ExportDraftJson())) == json, "An imported property was changed or lost.");
            Assert(Field<Label>(form, "status").Text.Contains("已导入配置草稿"), "Import status is missing.");
            Assert(Field<ActionButton>(form, "applyButton").Enabled && applied == 0
                && Json.Serialize(Field<AppSettings>(form, "original")) == Json.Serialize(current), "Import must stage only.");
            foreach (string invalid in new[] { "{\"Theme\":", "{\"MetricIds\":[]}" })
            {
                bool rejected = false;
                try { form.ImportDraftJson(invalid); }
                catch (ArgumentException) { rejected = true; }
                catch (InvalidOperationException) { rejected = true; }
                Assert(rejected && form.ExportDraftJson() == json && applied == 0
                    && Json.Serialize(Field<AppSettings>(form, "original")) == Json.Serialize(current), "Bad import affected settings.");
            }
        }
    }

    private static void CheckGroupOrder()
    {
        AppSettings applied = null;
        using (var form = Open(new AppSettings(), next => applied = next, 1))
        {
            var strip = Field<GroupOrderStrip>(form, "groupStrip");
            var chips = Field<List<Rectangle>>(strip, "chipBounds");
            var order = StripLayout.OrderGroups(Draft(form).GroupOrder);
            Assert(chips.Count >= 3, "Expected at least three group chips.");
            SendMouse(strip, 0x201, Center(chips[1]), true);
            SendMouse(strip, 0x202, Center(chips[1]), false);
            Assert(Field<ThemedComboBox>(form, "groupPicker").SelectedIndex == 1, "Chip click no longer selects.");
            SendMouse(strip, 0x201, Center(chips[0]), true);
            var target = new Point(chips[2].Right - 2, Center(chips[2]).Y);
            SendMouse(strip, 0x200, target, true);
            Assert(Field<int>(strip, "draggingIndex") == 0 && strip.Cursor == Cursors.SizeWE, "Drag threshold did not activate.");
            SendMouse(strip, 0x202, target, false);
            Assert(Draft(form).GroupOrder.Take(3).SequenceEqual(new[] { order[1], order[2], order[0] }), "Drag did not insert the chip.");
            strip.MoveChipForTest(2, 1);
            Assert(Field<ActionButton>(form, "applyButton").Enabled, "Reorder must enable Apply.");
            Invoke(form, "Save", false);
            Assert(applied != null && applied.GroupOrder.Take(3).SequenceEqual(new[] { order[1], order[0], order[2] }), "Reorder did not reach Apply.");
        }
    }

    private static void CheckControls()
    {
        AppSettings applied = null;
        using (var form = Open(new AppSettings(), next => applied = next, 0))
        {
            Set(form, "mainDockEdgeChoice", 1);
            Assert(Field<SegmentedChoice>(form, "dockEdgeChoice").SelectedIndex == 1, "Main dock edge did not sync to Bar.");
            Set(form, "dockEdgeChoice", 0);
            Assert(Field<SegmentedChoice>(form, "mainDockEdgeChoice").SelectedIndex == 0, "Bar dock edge did not sync to Main.");
            Set(form, "dockEdgeChoice", 1); Set(form, "barAlignChoice", 2); Set(form, "barDensityChoice", 0);
            Set(form, "barOpacityChoice", 1); Set(form, "microBarsChoice", 0); Set(form, "pillClickChoice", 1);
            Set(form, "fullscreenHideChoice", 0); Set(form, "thresholdHoldChoice", 2); Set(form, "networkModeChoice", 1);
            form.SelectPage(4);
            var picker = Field<ThemedComboBox>(form, "networkAdapterPicker");
            Assert(Draft(form).NetworkMode == "All" && !picker.Enabled, "All-adapter mode did not disable the picker.");
            Set(form, "networkModeChoice", 2);
            adapterCount = picker.Items.Count - 1;
            Assert(picker.Enabled && adapterCount > 0, "Specified-adapter mode did not expose available adapters.");
            var adapter = NetworkSampler.ListAdapters()[0];
            int index = picker.Items.FindIndex(item => item.ToString().StartsWith(adapter.Alias + " [", StringComparison.Ordinal));
            Assert(index > 0 && picker.Items[index].ToString().Contains(adapter.IsUp ? "在线" : "离线")
                && picker.Items[index].ToString().Contains(adapter.Description), "Adapter caption is incomplete.");
            picker.SelectedIndex = index;
            ((EventHandler)typeof(ThemedComboBox).GetField("SelectionChangeCommitted", Private).GetValue(picker))(picker, EventArgs.Empty);
            Assert(Field<ActionButton>(form, "applyButton").Enabled, "Settings edits should enable Apply.");
            Invoke(form, "Save", false);
            Assert(applied != null && applied.DockEdge == "Bottom" && applied.BarAlign == "Spread" && applied.BarDensity == "Compact"
                && applied.BarOpacity == 85 && !applied.ShowMicroBars && applied.PillClickAction == "Settings"
                && !applied.AutoHideFullscreen && applied.ThresholdHoldSec == 5 && applied.NetworkMode == "Adapter"
                && applied.NetworkAdapterId == adapter.Id, "Apply dropped a setting.");
        }
    }

    private static void CheckPreview()
    {
        using (var form = Open(new AppSettings(), null, 1))
        {
            var scroll = Field<Panel>(form, "styleOptions");
            var preview = Field<StripPreview>(form, "preview");
            form.Height -= 120;
            Application.DoEvents();
            Assert(scroll.VerticalScroll.Visible && !scroll.HorizontalScroll.Visible, "Upper Bar controls must scroll vertically.");
            var before = preview.PointToScreen(Point.Empty);
            scroll.AutoScrollPosition = new Point(0, 120);
            Application.DoEvents();
            Assert(scroll.AutoScrollPosition.Y < 0 && preview.PointToScreen(Point.Empty) == before, "Scrolling displaced pinned preview.");
            using (var bitmap = new Bitmap(preview.Width, preview.Height))
            {
                preview.DrawToBitmap(bitmap, preview.ClientRectangle);
                Assert(Enumerable.Range(0, bitmap.Height).Any(y => bitmap.GetPixel(bitmap.Width / 2, y).ToArgb()
                    == preview.Colors.BarEdge.ToArgb()), "Preview clipped the bar edge.");
                var opaque = bitmap.GetPixel(preview.Width - 10, 3);
                Set(form, "barOpacityChoice", 0);
                preview.DrawToBitmap(bitmap, preview.ClientRectangle);
                Assert(bitmap.GetPixel(preview.Width - 10, 3) != opaque, "Opacity did not update the preview.");
            }
            form.SelectPage(0);
            Assert(Field<Panel>(form, "mainOptions").VerticalScroll.Visible, "Main page does not scroll when height is tight.");
        }
    }

    private static void CapturePages(string directory)
    {
        Directory.CreateDirectory(directory);
        string[] pages = { "main", "bar", "metrics", "threshold", "hardware", "about" };
        foreach (string theme in new[] { "Light", "Dark" })
        {
            var settings = new AppSettings { Theme = theme };
            settings.Thresholds.Add("CPU.Load", new MetricThreshold { Warn = 75, Crit = 92 });
            using (var form = Open(settings, null, 0))
            {
                form.UpdatePermission("可访问 · 合成验证数据");
                Assert(!Field<Panel>(form, "mainOptions").VerticalScroll.Visible, "Main page unexpectedly scrolls at normal height.");
                for (int i = 0; i < pages.Length; i++)
                {
                    form.SelectPage(i); Application.DoEvents();
                    // Let the sidebar's 220 ms selection transition reach its final frame.
                    Thread.Sleep(240); Application.DoEvents();
                    using (var image = new Bitmap(form.Width, form.Height))
                    {
                        form.DrawToBitmap(image, form.ClientRectangle);
                        image.Save(Path.Combine(directory, theme.ToLowerInvariant() + "-" + pages[i] + ".png"), ImageFormat.Png);
                    }
                }
            }
        }
    }

    private static SettingsForm Open(AppSettings settings, Action<AppSettings> apply, int page)
    {
        var metrics = MetricCatalog.LiteItems().ToArray();
        double value = 30;
        foreach (var metric in metrics)
        {
            metric.Status = "可读";
            if (metric.Id == "DASH.HOST") metric.TextValue = "WORKSTATION";
            else if (metric.Id == "DASH.Time") metric.TextValue = "14:28:05";
            else if (metric.Id == "DASH.IP") metric.TextValue = "192.168.1.24";
            else if (metric.Id == "DASH.Uptime") metric.Value = 12300;
            else if (metric.Id == "CPU.Load") metric.Value = 37;
            else if (metric.Id == "CPU.CoreMax") metric.Value = 54;
            else if (metric.Id == "CPU.Temp") metric.Value = 52;
            else if (metric.Id == "CPU.Clock") metric.Value = 4250;
            else if (metric.Id == "GPU.Load") metric.Value = 61;
            else if (metric.Id == "GPU.Temp") metric.Value = 68;
            else if (metric.Id == "GPU.VRAM") metric.Value = 7.8;
            else if (metric.Id == "MEM.Load") metric.Value = 48;
            else if (metric.Id == "DISK.Read") metric.Value = 12.4 * 1048576;
            else if (metric.Id == "DISK.Write") metric.Value = 4.2 * 1048576;
            else if (metric.Id == "NET.Down") metric.Value = 3.6 * 1048576;
            else if (metric.Id == "NET.Up") metric.Value = 420 * 1024;
            else { metric.Value = value; value += 1.7; }
        }
        var form = new SettingsForm(screen, settings, metrics, "", apply ?? delegate { }, delegate { }, null, null, page);
        form.Show(); Application.DoEvents();
        return form;
    }

    private static void Check(string name, Action test)
    {
        try { test(); Checks.Add(new { name = name, passed = true }); }
        catch (Exception error) { failed++; Checks.Add(new { name = name, passed = false, error = error.ToString() }); }
    }

    private static T Field<T>(object target, string name)
    { return (T)target.GetType().GetField(name, Private).GetValue(target); }

    private static object Invoke(object target, string name, params object[] args)
    { return target.GetType().GetMethod(name, Private).Invoke(target, args); }

    private static AppSettings Draft(SettingsForm form) { return (AppSettings)Invoke(form, "CurrentDraft"); }
    private static IEnumerable<DataGridViewRow> Rows(DataGridView grid) { return grid.Rows.Cast<DataGridViewRow>(); }
    private static void Set(SettingsForm form, string name, int index) { Field<SegmentedChoice>(form, name).SelectedIndex = index; }
    private static void Click(Control control) { typeof(Control).GetMethod("OnClick", Private).Invoke(control, new object[] { EventArgs.Empty }); }
    private static Point Center(Rectangle rect) { return new Point(rect.Left + rect.Width / 2, rect.Top + rect.Height / 2); }
    private static void SendMouse(Control control, uint message, Point point, bool down)
    { Native.SendMessage(control.Handle, message, new IntPtr(down ? 1 : 0), new IntPtr((point.Y << 16) | point.X)); }
    private static void Assert(bool condition, string message)
    { if (!condition) throw new InvalidOperationException(message); }
}
