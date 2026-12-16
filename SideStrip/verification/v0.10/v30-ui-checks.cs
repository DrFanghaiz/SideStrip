using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Web.Script.Serialization;
using System.Windows.Forms;

internal static class SettingsV30Checks
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static readonly List<object> Checks = new List<object>();
    private static readonly Dictionary<string, Dictionary<string, double>> Contrast = new Dictionary<string, Dictionary<string, double>>();
    private static readonly JavaScriptSerializer Json = new JavaScriptSerializer();
    private static Screen screen;
    private static int failed, dpi;

    [STAThread]
    private static int Main(string[] args)
    {
        Native.SetProcessDpiAwarenessContext(new IntPtr(-4));
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        screen = Screen.AllScreens.FirstOrDefault(s => !s.Primary) ?? Screen.PrimaryScreen;

        Check("WCAG AA light and dark text contrast", CheckContrast);
        Check("v5 presets, module toggle and chip toggle", CheckContentInteractions);
        Check("v5 on-demand popovers and inline metric edit", CheckPopovers);
        Check("dynamic controls release and drawing cache limits", CheckResourceRelease);
        Check("v5 floating save pill dirty, discard and apply flow", CheckSavePillFlow);
        Check("v5 style controls, dock visual, theme and typography drawer", CheckStyleTab);
        Check("v5 preferences switches, threshold validation and drill-in subviews", CheckPrefsTab);
        Check("configuration JSON export/import round trip", CheckImportExport);
        Check("capture real screenshots in light and dark themes", delegate { CaptureAllShots(Path.Combine(args[0], "shots")); });

        string report = Json.Serialize(new { passed = Checks.Count - failed, failed = failed, skipped = 0, dpi = dpi, contrast = Contrast, checks = Checks });
        File.WriteAllText(Path.Combine(args[0], "out", "v30-ui-checks.json"), report);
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
            foreach (var pair in new Dictionary<string, Color> { { "Background", c.Background }, { "Surface", c.Surface }, { "Bar", c.Bar }, { "Pill", c.Pill } })
            {
                AddRatio(ratios, "Ink / " + pair.Key, c.Ink, pair.Value);
                AddRatio(ratios, "Muted / " + pair.Key, c.Muted, pair.Value);
            }
            AddRatio(ratios, "Muted / Track", c.Muted, c.Track);
            AddRatio(ratios, "ActionInk / Action", c.ActionInk, c.Action);
            AddRatio(ratios, "ActionInk / ActionHover", c.ActionInk, c.ActionHover);
            AddRatio(ratios, "Accent / Surface", c.Accent, c.Surface);
            AddRatio(ratios, "Accent / Selected", c.Accent, c.Selected);
            AddRatio(ratios, "SegmentInk / SegmentFill", c.SegmentInk, c.SegmentFill);
            var failing = ratios.Where(p => p.Value < 4.5);
            Assert(!failing.Any(), theme + " below 4.5: " + string.Join(", ", failing.Select(p => p.Key + " " + p.Value.ToString("0.00"))));
        }
    }

    private static void CheckContentInteractions()
    {
        using (var form = Open(new AppSettings(), null, 0))
        {
            dpi = (int)Native.GetDpiForWindow(form.Handle);
            var pill = Field<FloatingSavePill>(form, "savePill");
            Assert(!pill.Visible, "Save pill must stay hidden when clean.");

            // Switch preset to 极简 (5 items)
            Field<SegmentedChoice>(form, "presetChoice").SelectedIndex = 0;
            Pump();
            Assert(Draft(form).MetricIds.Length == 5, "Minimal preset must select 5 metrics.");
            Assert(pill.Visible, "Preset change must surface floating save pill.");

            // Toggle CPU module off then on
            Invoke(form, "OnModuleSwitchClicked", "CPU");
            Assert(!Draft(form).MetricIds.Any(id => id.StartsWith("CPU.")), "Toggling CPU module off must clear CPU metrics.");
            Invoke(form, "OnModuleSwitchClicked", "CPU");
            Assert(Draft(form).MetricIds.Contains("CPU.Load") && Draft(form).MetricIds.Contains("CPU.Temp") && Draft(form).MetricIds.Contains("CPU.Clock"),
                "Toggling CPU module on must enable core CPU metrics.");

            // Toggle single chip
            Invoke(form, "OnMetricChipClicked", "CPU.Clock");
            Assert(!Draft(form).MetricIds.Contains("CPU.Clock"), "Clicking chip must toggle single metric.");
        }
    }

    private static void CheckPopovers()
    {
        using (var form = Open(new AppSettings(), null, 0))
        {
            var overlay = Field<OverlayHost>(form, "overlay");
            Assert(!overlay.Visible, "Overlay must start hidden.");
            Invoke(form, "OpenModuleSensorsPopover", "CPU");
            Pump();
            Assert(overlay.Visible && Field<Panel>(form, "popBody").Controls.Count == 8, "CPU popover must list all 8 CPU sensors.");
            Invoke(form, "CloseOverlay");
            Assert(!overlay.Visible, "Closing overlay must hide backdrop.");

            Invoke(form, "OpenMetricEditPopover", "CPU.Temp");
            Pump();
            Assert(overlay.Visible, "Clicking strip metric must open edit popover.");
            Invoke(form, "SetMetricLabel", "CPU.Temp", "核温");
            Invoke(form, "SetMetricDecimals", "CPU.Temp", 0);
            Assert(Draft(form).StyleFor("CPU.Temp").Label == "核温" && Draft(form).StyleFor("CPU.Temp").Decimals == 0,
                "Inline metric edits must update draft MetricStyles.");
            Invoke(form, "CloseOverlay");
        }
    }

    private static void CheckResourceRelease()
    {
        using (var form = Open(new AppSettings(), null, 3))
        {
            var tips = Field<ToolTip>(form, "tips");
            var rows = Field<Panel>(form, "threshScroll");
            var boxes = rows.Controls.Cast<Control>().SelectMany(row => row.Controls.Cast<Control>())
                .SelectMany(frame => frame.Controls.OfType<TextBox>()).ToArray();
            Assert(boxes.Length > 0 && boxes.All(b => tips.GetToolTip(b).Length > 0), "Missing threshold tips.");
            Invoke(form, "RebuildThresholdRows");
            Assert(boxes.All(b => b.IsDisposed && string.IsNullOrEmpty(tips.GetToolTip(b))), "Old threshold controls retained.");
        }
        using (var form = Open(new AppSettings(), null, 0))
        {
            var body = Field<Panel>(form, "popBody");
            Invoke(form, "OpenModuleSensorsPopover", "CPU");
            var button = body.Controls[0];
            Invoke(form, "OpenMetricEditPopover", "CPU.Temp");
            Assert(button.IsDisposed, "Old sensor button retained.");
            var editor = body.Controls.OfType<TextBox>().Single();
            Invoke(form, "CloseOverlay");
            Assert(editor.IsDisposed && body.Controls.Count == 0, "Closed editor retained.");
        }
        using (var image = new Bitmap(8, 8))
        using (var g = Graphics.FromImage(image))
        {
            for (int i = 0; i < Ui.DrawingCacheLimit * 3; i++)
            {
                var color = Color.FromArgb(255, 1, i / 256, i % 256);
                g.FillRectangle(Ui.BrushOf(color), 0, 0, 8, 8);
                g.DrawLine(Ui.PenOf(color, 1f), 0, 0, 7, 7);
            }
            foreach (string name in new[] { "brushCache", "penCache" })
            {
                var cache = (System.Collections.IDictionary)typeof(Ui).GetField(name, BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
                Assert(cache.Count <= Ui.DrawingCacheLimit, name + " exceeded its limit.");
            }
        }
    }

    private static void CheckSavePillFlow()
    {
        AppSettings applied = null;
        int count = 0;
        using (var form = Open(new AppSettings(), s => { applied = s.Copy(); count++; }, 0))
        {
            var pill = Field<FloatingSavePill>(form, "savePill");
            Assert(!pill.Visible, "Clean form hides save pill.");
            Invoke(form, "OnMetricChipClicked", "CPU.Clock");
            Assert(pill.Visible && pill.ApplyEnabled, "Dirty form shows active save pill.");
            Invoke(form, "DiscardDraft");
            Assert(!pill.Visible && !Draft(form).MetricIds.Contains("CPU.Clock"), "Discard must revert draft and hide pill.");

            Invoke(form, "OnMetricChipClicked", "CPU.Clock");
            Invoke(form, "Save", false);
            Assert(count == 1 && applied != null && applied.MetricIds.Contains("CPU.Clock"), "Apply must persist edited draft.");
            Assert(!pill.Visible && form.Visible, "Apply without close must keep form open and hide save pill.");
        }
    }

    private static void CheckStyleTab()
    {
        using (var form = Open(new AppSettings(), null, 1))
        {
            Assert(Field<PagePanel>(form, "stylePage").Visible, "Page 1 must activate style tab.");
            Field<SegmentedChoice>(form, "densityChoice").SelectedIndex = 0;
            Field<SmoothSlider>(form, "opacitySlider").Value = 85;
            Field<SegmentedChoice>(form, "microSwitch").SelectedIndex = 0;
            Assert(Draft(form).BarDensity == "Compact" && Draft(form).BarOpacity == 85 && !Draft(form).ShowMicroBars,
                "Style controls must mutate draft.");

            var drawer = Field<Panel>(form, "typoDrawer");
            Assert(!drawer.Visible, "Typography drawer must start collapsed.");
            typeof(Control).GetMethod("OnClick", Private).Invoke(Field<DrillRow>(form, "typoDisclosure"), new object[] { EventArgs.Empty });
            Pump();
            Assert(drawer.Visible, "Clicking disclosure must expand typography drawer.");
        }
    }

    private static void CheckPrefsTab()
    {
        using (var form = Open(new AppSettings(), null, 3))
        {
            Assert(Field<PagePanel>(form, "prefsPage").Visible && Field<Panel>(form, "subThresh").Visible,
                "Legacy index 3 must jump directly to threshold subview.");
            Invoke(form, "CommitThresholdEdit", "CPU.Temp", "90", "80");
            Assert(Field<Label>(form, "threshErrBanner").Visible, "Crit <= Warn must surface inline error.");
            Invoke(form, "CommitThresholdEdit", "CPU.Temp", "78", "90");
            Assert(!Field<Label>(form, "threshErrBanner").Visible && Draft(form).Thresholds["CPU.Temp"].Crit == 90,
                "Valid threshold must save into draft.");

            Invoke(form, "ShowPrefSub", "root");
            Field<SegmentedChoice>(form, "clickThroughSwitch").SelectedIndex = 1;
            Assert(Draft(form).ClickThrough && Draft(form).ShowTrayIcon, "Click-through must keep tray icon visible.");
        }
    }

    private static void CheckImportExport()
    {
        var imported = new AppSettings {
            Theme = "Dark", BarDensity = "Compact", BarOpacity = 90, DockEdge = "Bottom", BarAlign = "Center",
            IntervalMs = 2000, ThresholdHoldSec = 5, MetricIds = new[] { "CPU.Load", "GPU.Load" }
        };
        imported.MetricStyles["CPU.Load"] = new MetricStyle { Label = "处理器", Decimals = 1 };
        imported.Thresholds["CPU.Load"] = new MetricThreshold { Warn = 70, Crit = 90 };

        using (var form = Open(new AppSettings(), null, 0))
        {
            string json = Json.Serialize(imported);
            form.ImportDraftJson(json);
            string round = Json.Serialize(AppSettings.Parse(form.ExportDraftJson()));
            Assert(round == json, "Export after import must preserve all settings.");
            Assert(Field<FloatingSavePill>(form, "savePill").Visible, "Import must stage draft and show save pill.");
        }
    }

    private static void CaptureAllShots(string dir)
    {
        Directory.CreateDirectory(dir);
        foreach (string theme in new[] { "Light", "Dark" })
        {
            string prefix = theme.ToLowerInvariant();
            var opt = new AppSettings { Theme = theme };
            opt.MetricIds = new[] { "CPU.Load", "CPU.Temp", "CPU.Clock", "GPU.Load", "GPU.Temp", "GPU.VRAM", "MEM.Load", "DISK.Read", "DISK.Write", "NET.Down", "NET.Up" };
            using (var form = Open(opt, null, 0))
            {
                Pump(); SaveShot(form, Path.Combine(dir, prefix + "-content.png"));

                if (theme == "Light")
                {
                    Invoke(form, "OpenModuleSensorsPopover", "CPU");
                    Pump(); SaveShot(form, Path.Combine(dir, "light-popover.png"));
                    Invoke(form, "CloseOverlay");
                    Pump();

                    Invoke(form, "OnMetricChipClicked", "CPU.Power");
                    Pump(); SaveShot(form, Path.Combine(dir, "light-savepill.png"));
                    Invoke(form, "DiscardDraft");
                    Pump();
                }

                form.SelectTab(1, "root");
                Pump(); SaveShot(form, Path.Combine(dir, prefix + "-style.png"));

                form.SelectTab(2, "root");
                Pump(); SaveShot(form, Path.Combine(dir, prefix + "-prefs.png"));

                if (theme == "Light")
                {
                    form.SelectTab(2, "thresh");
                    Pump(); SaveShot(form, Path.Combine(dir, "light-thresh.png"));
                }
            }
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool PrintWindow(IntPtr hwnd, IntPtr hdcBlt, uint nFlags);

    private static void SaveShot(Form form, string path)
    {
        form.Refresh();
        Pump();
        using (var bmp = new Bitmap(form.Width, form.Height))
        {
            using (var g = Graphics.FromImage(bmp))
            {
                IntPtr hdc = g.GetHdc();
                try { PrintWindow(form.Handle, hdc, 2); }
                finally { g.ReleaseHdc(hdc); }
            }
            bmp.Save(path, ImageFormat.Png);
        }
    }

    private static SettingsForm Open(AppSettings options, Action<AppSettings> apply, int page)
    {
        var form = new SettingsForm(screen, options, FakeMetrics(), "合成验证数据", apply ?? delegate { }, delegate { }, null, null, page);
        form.UpdatePermission("可访问 · 合成验证数据");
        form.Show();
        Pump();
        return form;
    }

    private static MetricInfo[] FakeMetrics()
    {
        var vals = new Dictionary<string, double?>(StringComparer.Ordinal) {
            { "CPU.Load", 14 }, { "CPU.Temp", 38 }, { "CPU.Clock", 3590 }, { "CPU.CoreMax", 32 }, { "CPU.Power", 24.6 },
            { "CPU.Voltage", 1.12 }, { "CPU.Fan", 980 }, { "CPU.Pump", 2350 },
            { "GPU.Load", 28 }, { "GPU.Temp", 46 }, { "GPU.VRAM", 4.8 }, { "GPU.Clock", 1920 }, { "GPU.Power", 41.2 },
            { "GPU.Voltage", 0.91 }, { "GPU.Fan", 1120 },
            { "MEM.Load", 48 }, { "MOBO.Temp", 34 }, { "DISK.Temp", 41 }, { "CASE.Fan", 760 },
            { "DISK.Read", 12.4 * 1048576 }, { "DISK.Write", 4.2 * 1048576 },
            { "NET.Down", 3.6 * 1048576 }, { "NET.Up", 420 * 1024 },
            { "DATA.DayDown", 18.4 }, { "DATA.DayUp", 2.1 },
            { "DASH.Uptime", 18 * 3600 + 29 * 60 }
        };
        var items = MetricCatalog.LiteItems();
        foreach (var m in items)
        {
            double? v;
            if (vals.TryGetValue(m.Id, out v)) m.Value = v;
            if (m.Id == "DASH.Time") m.TextValue = "00:31:08";
            if (m.Id == "DASH.IP") m.TextValue = "198.18.0.1";
            if (m.Id == "DASH.HOST") m.TextValue = "ATOM-QIN";
        }
        return items;
    }

    private static AppSettings Draft(SettingsForm form) { return (AppSettings)typeof(SettingsForm).GetMethod("CurrentDraft", Private).Invoke(form, null); }
    private static T Field<T>(object target, string name) { return (T)target.GetType().GetField(name, Private).GetValue(target); }
    private static void Invoke(object target, string name, params object[] args) { target.GetType().GetMethod(name, Private).Invoke(target, args); }
    private static void Pump() { Application.DoEvents(); }

    private static void Check(string name, Action body)
    {
        try { body(); Checks.Add(new { name = name, passed = true }); }
        catch (Exception err) { failed++; Checks.Add(new { name = name, passed = false, error = err.ToString() }); }
    }
    private static void Assert(bool ok, string msg) { if (!ok) throw new InvalidOperationException(msg); }
    private static void AddRatio(Dictionary<string, double> r, string name, Color fg, Color bg)
    { double a = Lum(fg), b = Lum(bg); r.Add(name, (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05)); }
    private static double Lum(Color c) { return 0.2126 * Lin(c.R) + 0.7152 * Lin(c.G) + 0.0722 * Lin(c.B); }
    private static double Lin(int v) { double x = v / 255.0; return x <= 0.04045 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4); }
}
