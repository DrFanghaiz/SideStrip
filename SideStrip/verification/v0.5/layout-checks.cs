using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;

internal static class LayoutChecks
{
    private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
    private static readonly string[] Seven = { "cpu.usage", "cpu.temperature", "gpu.usage", "gpu.temperature", "memory.used", "network.download", "network.upload" };
    private static readonly List<object> Cases = new List<object>(), Evidence = new List<object>();
    private static MonitorBar bar;
    private static Screen screen;
    private static float scale;
    private static int failed;

    [STAThread]
    private static int Main(string[] args)
    {
        if (!Native.SetProcessDpiAwarenessContext(new IntPtr(-4))) throw new InvalidOperationException("PMv2 setup failed.");
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        screen = Screen.AllScreens.First(s => !s.Primary);
        var options = new AppSettings { MonitorId = screen.DeviceName, MetricIds = (string[])Seven.Clone() };
        using (bar = new MonitorBar(screen, options, false))
        {
            uint dpi = Native.GetDpiForWindow(bar.Handle);
            scale = dpi / 96f;
            Invoke("SetFonts", scale);
            Check("seven_metrics_preview_one_36_dip_row", delegate {
                Assert(dpi == 144 && screen.Bounds.Width == 1200, "This evidence requires the actual 1200px / 144 DPI secondary monitor.");
                var layout = Layout(options);
                Assert(layout.RowCount == 1 && layout.Height == (int)Math.Round(36 * scale), "Seven common metrics must remain one 36 DIP row.");
                AssertPreviewMatches(options, layout);
                AssertIdle();
            });
            Check("custom_names_and_two_decimals_match_actual_layout", delegate {
                var draft = options.Copy();
                foreach (string id in Seven) draft.MetricStyles[id] = new MetricStyle { Label = "自定义监控指标名称", Decimals = 2 };
                var originalLayout = Layout(options);
                var customLayout = Layout(draft);
                Assert(customLayout.Cells.Sum(c => c.Bounds.Width) > originalLayout.Cells.Sum(c => c.Bounds.Width), "Custom labels and precision did not affect cell measurements.");
                Assert(customLayout.RowCount > originalLayout.RowCount, "Long labels and two decimals must wrap on this secondary monitor.");
                Assert(customLayout.Cells.Select(c => c.Id).SequenceEqual(Seven), "Custom formatting changed metric order or membership.");
                AssertPreviewMatches(draft, customLayout);
            });
            Check("empty_draft_returns_editable_error_without_throwing", delegate {
                var draft = options.Copy(); draft.MetricIds = new string[0];
                string message = Preview(draft);
                Assert(message.Contains("至少选择"), "Empty draft must return its validation message.");
                Evidence.Add(new { kind = "empty", preview = message });
            });
            Check("excessive_height_returns_editable_error_without_throwing", delegate {
                var draft = options.Copy();
                draft.MetricIds = Enumerable.Range(0, 500).Select(i => "missing.metric." + i).ToArray();
                string message = Preview(draft);
                Assert(message.Contains("超过当前显示器"), "Over-height draft must return the layout error.");
                Evidence.Add(new { kind = "overheight", preview = message });
            });
            Check("disconnected_monitor_returns_editable_error_without_throwing", delegate {
                var draft = options.Copy(); draft.MonitorId = "SideStrip-test-disconnected-monitor";
                Assert(!Screen.AllScreens.Any(s => s.DeviceName == draft.MonitorId), "Disconnected-monitor fixture matches a real monitor.");
                string message = Preview(draft);
                Assert(message.Contains("显示器已断开"), "Disconnected monitor must return a visible error.");
                Evidence.Add(new { kind = "disconnected", preview = message });
            });
            Check("preview_does_not_mutate_running_settings_widths_or_worker_state", delegate {
                var running = (AppSettings)Field("settings");
                var reservations = (Dictionary<string, string>)Field("valueReservations");
                var current = (Dictionary<string, MetricInfo>)Field("current");
                reservations["cpu.usage"] = "100.0%";
                current["memory.used"] = new MetricInfo { Id = "memory.used", Unit = "GiB", Value = 123456.7 };
                string beforeSettings = Json(running), beforeReservations = Json(reservations), beforeCurrent = Json(current);
                var draft = options.Copy();
                draft.MetricStyles["memory.used"] = new MetricStyle { Label = "测试内存" };
                string beforeDraft = Json(draft);
                var previewLayout = Layout(draft);
                AssertPreviewMatches(draft, previewLayout);
                Assert(object.ReferenceEquals(running, Field("settings")) && Json(running) == beforeSettings, "Preview changed the running settings.");
                Assert(Json(reservations) == beforeReservations, "Preview added or changed a retained width exemplar.");
                Assert(Json(current) == beforeCurrent && Json(draft) == beforeDraft, "Preview changed readings or the draft.");
                Assert(Field("layout") == null && (string)Field("layoutSignature") == "", "Preview applied a real layout.");
                AssertIdle();
            });
            var report = new { passed = Cases.Count - failed, failed = failed, skipped = 0, dpi = dpi,
                monitor = screen.DeviceName, screenWidth = screen.Bounds.Width, cases = Cases, evidence = Evidence,
                collectorStarted = ((BackgroundWorker)Field("worker")).IsBusy || Field("hardware") != null || Field("systemMetrics") != null || Field("diskMetrics") != null,
                appBarRegistered = (bool)Field("registered"), windowShown = bar.Visible, userSettingsReadOrWritten = false };
            string json = Json(report);
            File.WriteAllText(args[0], json, new UTF8Encoding(false));
            Console.WriteLine(json);
        }
        return failed == 0 ? 0 : 1;
    }

    private static object Field(string name) { return typeof(MonitorBar).GetField(name, PrivateInstance).GetValue(bar); }
    private static object Invoke(string name, params object[] args) { return typeof(MonitorBar).GetMethod(name, PrivateInstance).Invoke(bar, args); }
    private static string Preview(AppSettings draft) { return (string)Invoke("PreviewLayout", draft); }
    private static StripLayoutResult Layout(AppSettings draft) { return (StripLayoutResult)Invoke("CalculateLayout", draft, screen, scale); }
    private static string Json(object value) { return new JavaScriptSerializer().Serialize(value); }
    private static void AssertPreviewMatches(AppSettings draft, StripLayoutResult layout)
    {
        string expected = "预计 " + layout.RowCount + " 行 · " + (8 + 28 * layout.RowCount) + " DIP 高（" + layout.Height + " px）";
        string actual = Preview(draft);
        Assert(actual == expected, "Preview disagrees with the production CalculateLayout result: " + actual + " / " + expected);
        Evidence.Add(new { kind = "layout", rows = layout.RowCount, height = layout.Height, widths = layout.Cells.Select(c => c.Bounds.Width).ToArray(), preview = actual });
    }
    private static void AssertIdle()
    {
        var worker = (BackgroundWorker)Field("worker");
        Assert(!bar.Visible && !(bool)Field("registered") && !worker.IsBusy && !worker.CancellationPending, "Preview showed or registered the bar, or changed worker state.");
        Assert(Field("requestedWork") == null && Field("hardware") == null && Field("systemMetrics") == null && Field("diskMetrics") == null, "Preview queued or initialized sampling.");
    }
    private static void Check(string name, Action action)
    {
        try { action(); Cases.Add(new { name = name, passed = true, detail = "" }); }
        catch (Exception error) { failed++; Cases.Add(new { name = name, passed = false, detail = error.GetBaseException().ToString() }); }
    }
    private static void Assert(bool condition, string message)
    { if (!condition) throw new InvalidOperationException(message); }
}
