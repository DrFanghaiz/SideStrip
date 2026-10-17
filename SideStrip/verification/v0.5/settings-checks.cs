using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Reflection;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;

internal static class SettingsChecks
{
    private static readonly List<object> Results = new List<object>();
    private static int failures;
    [STAThread]
    private static int Main(string[] args)
    {
        Native.SetProcessDpiAwarenessContext(new IntPtr(-4));
        Application.EnableVisualStyles();
        Check("library_scope_keeps_all_definitions", delegate {
            using (var f = new Fixture()) {
                Assert(Field<ListView>(f.Form, "metricList").Items.Count == 26, "Common scope must contain exactly catalogue common IDs");
                Field<SegmentedChoice>(f.Form, "libraryScope").SelectedIndex = 1;
                Assert(Field<ListView>(f.Form, "metricList").Items.Count == 29, "All scope must retain raw hardware, PDH and volumes");
                Field<TextBox>(f.Form, "metricSearch").Text = "probe-device";
                Assert(Field<ListView>(f.Form, "metricList").Items.Count == 1, "All scope search must find source hardware");
            }
        });
        Check("style_edits_are_draft_only_and_sampling_keeps_caret", delegate {
            using (var f = new Fixture()) {
                var label = Field<TextBox>(f.Form, "shortLabel");
                label.Text = "处理器";
                var precision = Field<ThemedComboBox>(f.Form, "precision"); precision.SelectedIndex = 3;
                Invoke(f.Form, "MetricStyleChanged", precision, EventArgs.Empty);
                var next = (AppSettings)Invoke(f.Form, "CurrentDraft");
                Assert(next.StyleFor("cpu.usage").Label == "处理器" && next.StyleFor("cpu.usage").Decimals == 2, "Style must be in draft: " + new JavaScriptSerializer().Serialize(next) + " selected=" + Field<ListBox>(f.Form, "selectedList").SelectedIndex);
                Assert(f.Original.MetricStyles.Count == 0 && f.Applied == null, "Editing must not mutate original or apply");
                label.SelectionStart = 1;
                var updated = f.Metrics.Select(m => m.Copy()).ToArray(); updated[0].Value = 71.2;
                f.Form.UpdateMetrics(updated, "sample", false);
                Assert(label.Text == "处理器" && label.SelectionStart == 1, "Sampling must not overwrite the editor or caret");
                Assert(Field<Label>(f.Form, "draftStatus").Text == "有未保存的更改", "Draft state must include styles");
            }
        });
        Check("reset_restores_only_selected_metric_defaults", delegate {
            using (var f = new Fixture()) {
                Field<TextBox>(f.Form, "shortLabel").Text = "自定义";
                Click(Field<ActionButton>(f.Form, "resetStyle"));
                Assert(((AppSettings)Invoke(f.Form, "CurrentDraft")).MetricStyles.Count == 0, "Reset must remove selected override");
                Assert(Field<TextBox>(f.Form, "shortLabel").Text == "", "Editor must show blank default");
                Assert(Field<ThemedComboBox>(f.Form, "precision").SelectedIndex == 0, "Precision must return to auto");
            }
        });
        Check("seconds_precision_is_fixed", delegate {
            using (var f = new Fixture()) {
                Field<ListBox>(f.Form, "selectedList").SelectedIndex = 1;
                var precision = Field<ThemedComboBox>(f.Form, "precision");
                Assert(!precision.Enabled && precision.Text.Contains("时分秒"), "Time metrics must explain fixed time format");
                Assert(Field<TextBox>(f.Form, "shortLabel").Enabled, "Time metric names remain editable");
            }
        });
        Check("detail_preserves_device_source_status_and_id", delegate {
            using (var f = new Fixture()) {
                typeof(SettingsForm).GetField("detailId", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(f.Form, "lhm:probe/temp");
                Invoke(f.Form, "UpdateDetail");
                var detail = Field<TextBox>(f.Form, "metricDetail");
                Assert(detail.Multiline && detail.ReadOnly && detail.ScrollBars == ScrollBars.Vertical, "Details must be scrollable read-only text");
                Assert(detail.Text.Contains("probe-device") && detail.Text.Contains("real source path") && detail.Text.Contains("读取被拒绝") && detail.Text.Contains("lhm:probe/temp"), "Full diagnostic fields must survive");
            }
        });
        Check("preview_tracks_style_order_remove_and_target", delegate {
            using (var f = new Fixture()) {
                int before = f.PreviewCalls;
                Field<TextBox>(f.Form, "shortLabel").Text = "新简称";
                Invoke(f.Form, "MoveSelected", 1);
                Invoke(f.Form, "RemoveSelected");
                Invoke(f.Form, "SettingsChanged", Field<ThemedComboBox>(f.Form, "monitor"), EventArgs.Empty);
                Assert(f.PreviewCalls >= before + 4, "Relevant draft mutations must recompute preview: before=" + before + " after=" + f.PreviewCalls);
                Assert(f.LastPreview.MetricIds.SequenceEqual(new[] { "system.uptime" }), "Preview must see current order/removal");
                Assert(Field<Label>(f.Form, "layoutPreview").Text.Contains("预计"), "Preview text must reach UI");
            }
        });
        Check("save_passes_style_draft_once", delegate {
            using (var f = new Fixture()) {
                Field<TextBox>(f.Form, "shortLabel").Text = "存储名";
                Invoke(f.Form, "Save", f.Form, EventArgs.Empty);
                Assert(f.ApplyCalls == 1 && f.Applied.StyleFor("cpu.usage").Label == "存储名", "Save must apply the complete draft: " + new JavaScriptSerializer().Serialize(f.Applied));
                Assert(f.Original.MetricStyles.Count == 0, "Save must pass a copy, not mutate supplied settings");
            }
        });
        Check("close_discards_style_changes", delegate {
            using (var f = new Fixture()) {
                Field<TextBox>(f.Form, "shortLabel").Text = "不保存";
                f.Form.Close();
                Assert(f.ApplyCalls == 0 && f.Original.MetricStyles.Count == 0, "Close must not apply or mutate supplied settings");
            }
        });
        Check("permission_updates_never_request_elevation", delegate {
            using (var f = new Fixture()) {
                f.Form.UpdatePermission("普通权限，设备拒绝访问（5）", true);
                Assert(Field<ActionButton>(f.Form, "elevate").Enabled, "Explicit restart action should be available");
                Assert(Field<TextBox>(f.Form, "permissionStatus").Text.Contains("拒绝访问（5）"), "Permission reason must be visible");
                f.Form.UpdatePermission("已是管理员", false);
                Assert(!Field<ActionButton>(f.Form, "elevate").Enabled && f.ElevationCalls == 0, "Status changes must never elevate");
            }
        });
        var output = new { passed = Results.Count - failures, failed = failures, skipped = 0, checks = Results, scope = "Hidden SettingsForm with synthetic metrics; no AppBar, sampling, disk settings writes or elevation" };
        string json = new JavaScriptSerializer().Serialize(output);
        File.WriteAllText(args[0], json, new UTF8Encoding(false)); Console.WriteLine(json);
        return failures == 0 ? 0 : 1;
    }
    private static void Check(string name, Action run) { try { run(); Results.Add(new { name = name, passed = true }); } catch (Exception e) { failures++; Results.Add(new { name = name, passed = false, error = e.ToString() }); } }
    private static void Assert(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    private static T Field<T>(SettingsForm form, string name) { return (T)typeof(SettingsForm).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(form); }
    private static object Invoke(SettingsForm form, string name, params object[] values) { return typeof(SettingsForm).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(form, values); }
    private static void Click(Control control) { control.GetType().GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(control, new object[] { EventArgs.Empty }); }
    private sealed class Fixture : IDisposable
    {
        public readonly AppSettings Original = new AppSettings();
        public readonly MetricInfo[] Metrics;
        public readonly SettingsForm Form;
        public AppSettings Applied, LastPreview;
        public int ApplyCalls, PreviewCalls, ElevationCalls;
        private readonly ContextMenuStrip menu = new ContextMenuStrip();
        public Fixture() {
            Original.MonitorId = Screen.PrimaryScreen.DeviceName;
            Original.MetricIds = new[] { "cpu.usage", "system.uptime" };
            Metrics = MetricCatalog.Common().Concat(new[] {
                new MetricInfo { Id = "lhm:probe/temp", Name = "Probe temperature", ShortName = "探针", Group = "CPU", Device = "probe-device", Unit = "°C", Status = "读取被拒绝", Source = "real source path " + new string('X', 180) },
                new MetricInfo { Id = "pdh:probe", Name = "Disk activity", Group = "磁盘", ShortName = "磁盘" },
                new MetricInfo { Id = "volume:probe", Name = "Volume capacity", Group = "磁盘", ShortName = "容量" }
            }).ToArray();
            Form = new SettingsForm(Screen.PrimaryScreen, Original, Metrics, "fixture", next => { Applied = next; ApplyCalls++; }, () => {}, menu,
                next => { LastPreview = next; PreviewCalls++; return "预计 1 行 · 36 DIP 高"; }, () => { ElevationCalls++; });
            Field<ListBox>(Form, "selectedList").SelectedIndex = 0;
        }
        public void Dispose() { Form.Dispose(); menu.Dispose(); }
    }
}
