using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;

internal static class CompactChecks
{
    private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
    private static readonly string[] Seven = { "cpu.usage", "cpu.temperature", "gpu.usage", "gpu.temperature", "memory.used", "network.download", "network.upload" };
    private static readonly List<object> Cases = new List<object>(), WidthEvidence = new List<object>();
    private static readonly Dictionary<string, MetricInfo> Metrics = MetricCatalog.Common().ToDictionary(m => m.Id, StringComparer.Ordinal);
    private static readonly MethodInfo CellWidthMethod = typeof(MonitorBar).GetMethod("CellWidth", PrivateInstance);
    private static readonly MethodInfo NameWidthMethod = typeof(MonitorBar).GetMethod("NameWidth", BindingFlags.Static | BindingFlags.NonPublic);
    private static MonitorBar bar;
    private static Graphics context;
    private static float scale;
    private static int screenWidth, failed;
    private static Dictionary<string, MetricInfo> current;
    private static Dictionary<string, string> reservations;
    private static Font labels, values;

    [STAThread]
    private static int Main(string[] args)
    {
        if (!Native.SetProcessDpiAwarenessContext(new IntPtr(-4))) throw new InvalidOperationException("PMv2 setup failed.");
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        var screen = Screen.AllScreens.First(s => !s.Primary);
        var options = new AppSettings { MonitorId = screen.DeviceName, MetricIds = (string[])Seven.Clone() };
        using (bar = new MonitorBar(screen, options, false))
        {
            uint dpi = Native.GetDpiForWindow(bar.Handle);
            scale = dpi / 96f;
            screenWidth = screen.Bounds.Width;
            Invoke("SetFonts", scale);
            labels = (Font)Field("labelFont");
            values = (Font)Field("valueFont");
            current = (Dictionary<string, MetricInfo>)Field("current");
            reservations = (Dictionary<string, string>)Field("valueReservations");
            using (context = bar.CreateGraphics())
            {
                Check("hidden_real_bar_at_secondary_144_dpi", delegate {
                    Assert(dpi == 144 && screenWidth == 1200 && context.DpiX == 144, "This evidence requires the actual 1200px / 144 DPI secondary monitor.");
                    Assert(labels.Size == 16.5f && values.Size == 20.25f, "Production label/value fonts must remain 11/13.5 DIP.");
                    AssertIdle();
                });
                Check("seven_metrics_fit_one_36_dip_row", delegate {
                    Reset();
                    var result = Layout(Seven, screenWidth);
                    Assert(result.RowCount == 1 && result.Height == P(36), "Seven ordinary metrics must fit one 36 DIP row.");
                    Assert(result.Cells.Sum(c => c.Bounds.Width) <= screenWidth - 2 * P(8) - P(68), "Seven metrics exceed the first-row budget.");
                    AssertOrder(result, Seven);
                    foreach (var cell in result.Cells) WidthEvidence.Add(new { kind = "default", id = cell.Id, width = cell.Bounds.Width });
                });
                Check("representative_long_values_fit_actual_value_box", delegate {
                    Reset();
                    var cases = new[] {
                        new { Id = "cpu.usage", Value = 100d }, new { Id = "gpu.usage", Value = 100d },
                        new { Id = "cpu.temperature", Value = -100d }, new { Id = "gpu.temperature", Value = 125d },
                        new { Id = "memory.used", Value = 99999.9 }, new { Id = "network.download", Value = 0d },
                        new { Id = "network.download", Value = 1048575d }, new { Id = "network.download", Value = 1048576d },
                        new { Id = "network.upload", Value = 1073741823d }, new { Id = "network.upload", Value = 1073741824d },
                        new { Id = "network.upload", Value = 999.9 * 1073741824 }
                    };
                    foreach (var test in cases)
                    {
                        SetValue(test.Id, test.Value);
                        CheckValueBox(test.Id, Width(test.Id));
                    }
                    current["cpu.temperature"].Value = null;
                    CheckValueBox("cpu.temperature", Width("cpu.temperature"));
                });
                Check("self_cpu_retains_decimal_and_regular_percent_is_integer", delegate {
                    Reset();
                    Assert(MetricCatalog.Format(new MetricInfo { Id = "app.cpu", Unit = "%", Value = 0.14 }) == "0.1%", "Self CPU precision changed.");
                    Assert(MetricCatalog.Format(new MetricInfo { Id = "cpu.usage", Unit = "%", Value = 0.14 }) == "0%", "Ordinary percentage precision changed.");
                    Assert(MetricCatalog.Reserve(Metrics["app.cpu"]) == "100.0%" && MetricCatalog.Reserve(Metrics["cpu.usage"]) == "100%", "Percentage reservations do not match their formats.");
                    SetValue("app.cpu", 100);
                    CheckValueBox("app.cpu", Width("app.cpu"));
                });
                Check("long_value_expands_once_and_falls_back_to_reserve", delegate {
                    Reset();
                    int baseline = Width("memory.used");
                    SetValue("memory.used", 123456.7);
                    int expanded = Width("memory.used");
                    Assert(expanded > baseline, "A value wider than the reserve did not expand the production cell.");
                    CheckValueBox("memory.used", expanded);
                    // v2.0 reservation semantics: the exemplar follows the last real value instead of the
                    // historic maximum, so the cell falls back to the reserve once a shorter value is
                    // recorded and must stay there instead of oscillating. The first measure lets the
                    // production cell record the shorter text into its reservation state.
                    SetValue("memory.used", 1d);
                    Width("memory.used");
                    SetValue("memory.used", 1d);
                    int fellBack = Width("memory.used");
                    Assert(fellBack == baseline, "Cell width did not fall back to the reserve after a shorter value.");
                    foreach (double value in new[] { 31.8, 99999.9, 2d })
                    {
                        SetValue("memory.used", value);
                        Assert(Width("memory.used") == fellBack, "Cell width oscillated after falling back.");
                    }
                    Assert(reservations.Count == 1 && reservations.ContainsKey("memory.used"), "The retained width state must be one exemplar for this metric.");
                });
                Check("additional_metrics_wrap_and_deletion_reflows", delegate {
                    Reset();
                    var expandedIds = Seven.Concat(new[] { "memory.available", "memory.total", "memory.commit", "memory.commit_limit", "system.handles" }).ToArray();
                    var expanded = Layout(expandedIds, screenWidth);
                    Assert(expanded.RowCount > 1 && expanded.Height == P(8 + 28 * expanded.RowCount), "Extra metrics must add complete rows.");
                    AssertOrder(expanded, expandedIds);
                    var reduced = Layout(Seven, screenWidth);
                    Assert(reduced.RowCount == 1 && reduced.Height == P(36), "Deleting extra metrics must restore one row.");
                    AssertOrder(reduced, Seven);
                });
                Check("one_pixel_wrap_boundary_preserves_order", delegate {
                    Reset();
                    int sum = Seven.Select(Width).Sum(), gaps = 0;
                    for (int i = 1; i < Seven.Length; i++) gaps += StripLayout.SameGroup(Seven[i - 1], Seven[i]) ? P(8) : P(16);
                    int exactWidth = sum + gaps + 2 * P(8) + P(68);
                    var exact = Layout(Seven, exactWidth);
                    var narrow = Layout(Seven, exactWidth - 1);
                    Assert(exact.RowCount == 1 && narrow.RowCount == 2, "An exact first-row fit and one pixel less must differ by one row.");
                    AssertOrder(narrow, Seven);
                    int firstRow = narrow.Cells.Count(c => c.Bounds.Y == narrow.Cells[0].Bounds.Y);
                    Assert(firstRow >= 2 && firstRow <= Seven.Length - 2, "Balanced wrapping should split the row instead of stranding one metric.");
                });
                Check("synthetic_worst_value_paint_fixture_and_idle_state", delegate {
                    Reset();
                    double[] worst = { 100, -100, 100, 125, 99999.9, 1073741823, 999.9 * 1073741824 };
                    for (int i = 0; i < Seven.Length; i++) SetValue(Seven[i], worst[i]);
                    var result = Layout(Seven, screenWidth);
                    Assert(result.RowCount == 1, "The worst-case fixture must retain one row.");
                    foreach (var cell in result.Cells) CheckValueBox(cell.Id, cell.Bounds.Width);
                    var grouped = (StripLayoutResult)Invoke("CalculateLayout", Field("settings"), screen, scale);
                    Assert(grouped.RowCount == 1, "The grouped fixture must retain one row.");
                    typeof(MonitorBar).GetField("layout", PrivateInstance).SetValue(bar, grouped);
                    typeof(MonitorBar).GetField("layoutGroups", PrivateInstance).SetValue(bar,
                        typeof(MonitorBar).GetField("pendingGroups", PrivateInstance).GetValue(bar));
                    bar.ClientSize = new Size(screenWidth, grouped.Height);
                    // Invoke only the production bar painter. Child buttons are deliberately omitted,
                    // so their constructor-default positions cannot cover the test's first metric.
                    using (var bitmap = new Bitmap(screenWidth, grouped.Height + P(28)))
                    {
                        bitmap.SetResolution(dpi, dpi);
                        using (var g = Graphics.FromImage(bitmap))
                        {
                            g.Clear(bar.BackColor);
                            Invoke("OnPaint", new PaintEventArgs(g, new Rectangle(0, 0, screenWidth, grouped.Height)));
                            TextRenderer.DrawText(g, "SYNTHETIC · worst-case values · production OnPaint · controls omitted", labels,
                                new Rectangle(P(8), grouped.Height + P(4), screenWidth - P(16), P(20)), Color.DimGray,
                                TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
                        }
                        bitmap.Save(args[1], ImageFormat.Png);
                    }
                    AssertIdle();
                });
                var report = new { passed = Cases.Count - failed, failed = failed, skipped = 0, dpi = dpi, screenWidth = screenWidth,
                    firstRowBudget = screenWidth - 2 * P(8) - P(68), cases = Cases, widthEvidence = WidthEvidence,
                    fixture = args[1], synthetic = true, collectorStarted = false, appBarRegistered = false, windowShown = false };
                string json = new JavaScriptSerializer().Serialize(report);
                File.WriteAllText(args[0], json, new UTF8Encoding(false));
                Console.WriteLine(json);
            }
        }
        return failed == 0 ? 0 : 1;
    }

    private static int P(float dip) { return (int)Math.Round(dip * scale); }
    private static object Field(string name) { return typeof(MonitorBar).GetField(name, PrivateInstance).GetValue(bar); }
    private static object Invoke(string method, params object[] args) { return typeof(MonitorBar).GetMethod(method, PrivateInstance).Invoke(bar, args); }
    private static void Reset() { current.Clear(); reservations.Clear(); }
    private static int Width(string id) { return (int)CellWidthMethod.Invoke(bar, new object[] { context, Metrics[id], labels, values, scale }); }
    private static StripLayoutResult Layout(string[] ids, int width) { return StripLayout.Create(ids, ids.Select(Width).ToArray(), width, 5000, scale); }
    private static void SetValue(string id, double value) { var item = Metrics[id].Copy(); item.Value = value; current[id] = item; }
    private static void CheckValueBox(string id, int width)
    {
        int nameWidth = (int)NameWidthMethod.Invoke(null, new object[] { context, Metrics[id], labels, scale });
        int valueBox = width - P(2) - nameWidth - P(8); // Exact production OnPaint value rectangle.
        string text = MetricCatalog.Format(current[id]);
        int actual = TextRenderer.MeasureText(context, text, values, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
        WidthEvidence.Add(new { kind = "value", id = id, text = text, textWidth = actual, valueBoxWidth = valueBox });
        Assert(actual <= valueBox, id + " text '" + text + "' exceeds the production value box by " + (actual - valueBox) + "px.");
    }
    private static void AssertOrder(StripLayoutResult result, string[] ids)
    {
        Assert(result.Cells.Select(c => c.Id).SequenceEqual(ids) && result.Cells.Select(c => c.Id).Distinct().Count() == ids.Length, "Selection order or membership changed.");
        for (int i = 0; i < result.Cells.Length; i++)
            for (int j = 0; j < i; j++) Assert(!result.Cells[i].Bounds.IntersectsWith(result.Cells[j].Bounds), "Metric cells overlap.");
    }
    private static void AssertIdle()
    {
        Assert(!bar.Visible && !(bool)Field("registered") && !((BackgroundWorker)Field("worker")).IsBusy, "The hidden check must not show or register the bar or run its worker.");
        Assert(Field("hardware") == null && Field("systemMetrics") == null && Field("diskMetrics") == null, "The check must not initialize collectors.");
    }
    private static void Check(string name, Action action)
    {
        try { action(); Cases.Add(new { name = name, passed = true, detail = "" }); }
        catch (Exception error) { failed++; Cases.Add(new { name = name, passed = false, detail = error.GetBaseException().ToString() }); }
    }
    private static void Assert(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
}
