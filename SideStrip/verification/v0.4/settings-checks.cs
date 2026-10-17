using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;

internal static class SettingsChecks
{
    private static readonly List<object> Results = new List<object>();
    private static readonly BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static Screen screen;

    [STAThread]
    private static int Main(string[] args)
    {
        Native.SetProcessDpiAwarenessContext(new IntPtr(-4));
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        screen = Screen.AllScreens.FirstOrDefault(s => !s.Primary) ?? Screen.PrimaryScreen;
        int failed = 0;
        failed += Check("catalogue_and_unknown_selection", delegate {
            using (var form = Create(null))
            {
                Assert(Get<ListView>(form, "metricList").Items.Count == 4, "all catalogue entries are present");
                var selected = Get<ListBox>(form, "selectedList");
                Assert(selected.Items.Count == 2, "saved selections are retained");
                Assert(selected.Items[1].ToString().Contains("暂不可用") && selected.Items[1].ToString().Contains("missing:sensor"), "missing sensor remains accessible and removable");
                Assert(Get<Label>(form, "layoutNote").Text.Contains("全部同时显示"), "all selections remain visible by wrapping");
                Assert(!AllControls(form).Any(c => c.Name == "chartSwitch" || c.Text.Contains("趋势") || c.Text.Contains("历史")), "no chart option exists");
            }
        });
        failed += Check("search_and_group_filter", delegate {
            using (var form = Create(null))
            {
                var list = Get<ListView>(form, "metricList");
                Get<TextBox>(form, "metricSearch").Text = "GPU";
                Assert(list.Items.Count == 2, "query matches GPU metrics");
                Get<TextBox>(form, "metricSearch").Text = "no match";
                Assert(list.Items.Count == 0 && !Get<ActionButton>(form, "addFiltered").Enabled && !Get<ActionButton>(form, "removeFiltered").Enabled, "empty result disables both bulk actions");
                Get<TextBox>(form, "metricSearch").Text = "";
                var groups = Get<ThemedComboBox>(form, "groupFilter");
                groups.SelectedIndex = groups.Items.FindIndex(item => item.ToString() == "GPU");
                Invoke(form, "RebuildMetricList");
                Assert(list.Items.Count == 1 && list.Items[0].Name == "lhm:/gpu-amd/0/temperature/0", "group filter is independent from query");
            }
        });
        failed += Check("checkbox_order_remove_and_bulk_add", delegate {
            using (var form = Create(null))
            {
                var list = Get<ListView>(form, "metricList");
                var selected = Get<ListBox>(form, "selectedList");
                list.CreateControl();
                list.Items["common:gpu"].Checked = true;
                Assert(selected.Items.Count == 3, "checking a metric adds it");
                Assert(Ids(form).Last() == "common:gpu", "new selections append");
                selected.SelectedIndex = 2;
                Invoke(form, "MoveSelected", -1);
                Assert(Ids(form)[1] == "common:gpu", "reorder changes display order");
                Invoke(form, "RemoveSelected");
                Assert(!list.Items["common:gpu"].Checked && !Ids(form).Contains("common:gpu"), "removal clears the corresponding checkbox");
                Click(Get<ActionButton>(form, "addFiltered"));
                Assert(Ids(form).Count == 5 && Ids(form).Distinct().Count() == 5, "bulk add keeps missing selections without duplicates");
            }
        });
        failed += Check("sample_refresh_preserves_filter_selection_and_items", delegate {
            using (var form = Create(null))
            {
                var list = Get<ListView>(form, "metricList");
                Get<TextBox>(form, "metricSearch").Text = "GPU";
                var first = list.Items[0];
                first.Selected = true;
                var metrics = Metrics();
                metrics[1].Value = 66;
                form.UpdateMetrics(metrics, "updated", false);
                Assert(object.ReferenceEquals(first, list.Items[0]), "value refresh must not rebuild the native list");
                Assert(Get<TextBox>(form, "metricSearch").Text == "GPU" && first.Selected, "filter and selected item remain stable");
                Assert(Ids(form).SequenceEqual(new[] { "common:cpu", "missing:sensor" }), "readings do not alter draft selections");
            }
        });
        failed += Check("bulk_remove_matches_only_and_preserves_other_drafts", delegate {
            using (var form = Create(null))
            {
                Click(Get<ActionButton>(form, "addFiltered"));
                var before = Ids(form).ToArray();
                var selected = Get<ListBox>(form, "selectedList");
                selected.SelectedIndex = 4;
                string focusedMetric = selected.SelectedItem.ToString();
                Get<SegmentedChoice>(form, "themeChoice").SelectedIndex = 1;
                Get<TextBox>(form, "metricSearch").Text = "GPU";
                var remove = Get<ActionButton>(form, "removeFiltered");
                Assert(remove.Enabled && remove.AccessibleName.Contains("仅移除当前筛选"), "bulk removal describes its scope");
                Click(remove);
                Assert(Ids(form).SequenceEqual(before.Where(id => id != "common:gpu" && id != "lhm:/gpu-amd/0/temperature/0")), "only matching selected metrics are removed and remaining order is preserved");
                Assert(selected.SelectedItem.ToString() == focusedMetric && Get<SegmentedChoice>(form, "themeChoice").SelectedIndex == 1, "remaining selection and other draft preferences are preserved");
                Assert(Get<TextBox>(form, "metricSearch").Text == "GPU" && !remove.Enabled, "query remains and removing again is disabled when no matches are selected");
                Assert(Get<ListView>(form, "metricList").Items.Cast<ListViewItem>().All(item => !item.Checked), "visible checkboxes synchronize after removal");
                Get<TextBox>(form, "metricSearch").Text = "";
                Click(remove);
                Assert(Ids(form).SequenceEqual(new[] { "missing:sensor" }), "empty query removes all known matching items but retains unknown saved ids");
            }
        });
        failed += Check("discovery_state_and_gpu_targets", delegate {
            int requested = 0;
            using (var form = Create(null, delegate { requested++; }))
            {
                var button = Get<ActionButton>(form, "discover");
                Click(button);
                Assert(requested == 1 && !button.Enabled && button.Text.Contains("正在"), "discovery has explicit pending state");
                form.UpdateMetrics(Metrics(), "", false);
                Assert(button.Enabled && Get<ThemedComboBox>(form, "gpu").Items.Count == 2, "discovery completes with automatic and device-specific GPU choices");
            }
        });
        failed += Check("empty_selection_error_persists_across_samples", delegate {
            using (var form = Create(null))
            {
                var selected = Get<ListBox>(form, "selectedList");
                while (selected.Items.Count != 0) { selected.SelectedIndex = 0; Invoke(form, "RemoveSelected"); }
                Invoke(form, "Save", null, EventArgs.Empty);
                string error = Get<Label>(form, "sensorStatus").Text;
                Assert(error.Contains("至少"), "empty draft is rejected");
                form.UpdateMetrics(Metrics(), "new reading", false);
                Assert(Get<Label>(form, "sensorStatus").Text == error && !form.IsDisposed, "sample refresh cannot erase a save error");
            }
        });
        failed += Check("layout_rejection_keeps_draft", delegate {
            using (var form = Create(delegate { throw new ArgumentException("当前显示器无法容纳所有行。"); }))
            {
                var before = Ids(form).ToArray();
                Invoke(form, "Save", null, EventArgs.Empty);
                Assert(!form.IsDisposed && Get<Label>(form, "sensorStatus").Text.Contains("无法容纳"), "layout error is shown without closing");
                Assert(Ids(form).SequenceEqual(before), "draft survives layout rejection");
            }
        });
        failed += Check("save_copy_cancel_and_footer_bounds", delegate {
            AppSettings applied = null;
            var source = Settings();
            using (var menu = new ContextMenuStrip())
            using (var form = new SettingsForm(screen, source, Metrics(), "", delegate(AppSettings value) { applied = value; }, delegate { }, menu))
            {
                form.PerformLayout();
                var footer = Get<Panel>(form, "settingsFooter");
                Assert(form.ClientRectangle.Contains(footer.Bounds), "footer is within the window");
                Assert(footer.ClientRectangle.Contains(Get<ActionButton>(form, "save").Bounds), "save is visible inside the fixed footer");
                float scale = (float)typeof(SettingsForm).GetField("scale", Private).GetValue(form);
                bool fitsWorkArea = screen.WorkingArea.Width >= (int)Math.Round(680 * scale) + (int)Math.Round(28 * scale) &&
                    screen.WorkingArea.Height >= (int)Math.Round(760 * scale) + (int)Math.Round(28 * scale);
                Assert((fitsWorkArea ? screen.WorkingArea : screen.Bounds).Contains(form.Bounds), "settings uses the working area when it fits and falls back to monitor bounds only when needed");
                if (args.Length > 1 && args[1] == "--render")
                {
                    form.ShowInTaskbar = false;
                    form.Show();
                    Application.DoEvents();
                    using (var bitmap = new Bitmap(form.Width, form.Height))
                    {
                        form.DrawToBitmap(bitmap, form.ClientRectangle);
                        bitmap.Save(Path.Combine(Path.GetDirectoryName(args[0]), "settings-fixture-metrics.png"));
                        Get<SegmentedChoice>(form, "settingsPage").SelectedIndex = 1;
                        Application.DoEvents();
                        form.DrawToBitmap(bitmap, form.ClientRectangle);
                        bitmap.Save(Path.Combine(Path.GetDirectoryName(args[0]), "settings-fixture-appearance.png"));
                    }
                    form.Hide();
                }
                Get<SegmentedChoice>(form, "themeChoice").SelectedIndex = 1;
                Invoke(form, "Save", null, EventArgs.Empty);
                Assert(applied != null && applied.Theme == "Dark" && applied.MetricIds.SequenceEqual(source.MetricIds), "save publishes the draft values");
                Assert(source.Theme == "Light" && !object.ReferenceEquals(applied.MetricIds, source.MetricIds), "draft does not mutate the original settings");
            }
            bool saved = false;
            using (var form = Create(delegate { saved = true; }))
            { Get<SegmentedChoice>(form, "themeChoice").SelectedIndex = 1; Click(Get<ActionButton>(form, "cancel")); Assert(!saved, "cancel does not apply changes"); }
        });
        var report = new { passed = Results.Count - failed, failed = failed, skipped = 0, cases = Results };
        string json = new JavaScriptSerializer().Serialize(report);
        File.WriteAllText(args[0], json, new UTF8Encoding(false));
        Console.WriteLine(json);
        return failed == 0 ? 0 : 1;
    }

    private static int Check(string name, Action test)
    {
        try { test(); Results.Add(new { name = name, passed = true, detail = "" }); return 0; }
        catch (Exception error)
        {
            if (error is TargetInvocationException) error = error.InnerException;
            Results.Add(new { name = name, passed = false, detail = error.ToString() });
            return 1;
        }
    }
    private static AppSettings Settings()
    {
        return new AppSettings { Theme = "Light", MonitorId = screen.DeviceName, GpuId = "/gpu-amd/0", IntervalMs = 1000,
            MetricIds = new[] { "common:cpu", "missing:sensor" } };
    }
    private static MetricInfo[] Metrics()
    {
        return new[] {
            new MetricInfo { Id = "common:cpu", Name = "CPU 使用率", ShortName = "CPU", Group = "常用", Device = "处理器", DeviceId = "", Unit = "%", Status = "读取正常", Value = 12 },
            new MetricInfo { Id = "common:gpu", Name = "GPU 使用率", ShortName = "GPU", Group = "常用", Device = "AMD RX 5600 XT", DeviceId = "/gpu-amd/0", Unit = "%", Status = "读取正常", Value = 22 },
            new MetricInfo { Id = "lhm:/gpu-amd/0/temperature/0", Name = "GPU 核心温度", ShortName = "GPU 温度", Group = "GPU", Device = "AMD RX 5600 XT", DeviceId = "/gpu-amd/0", Unit = "°C", Status = "读取正常", Value = 53 },
            new MetricInfo { Id = "lhm:/intelcpu/0/temperature/0", Name = "CPU 封装温度", ShortName = "CPU 温度", Group = "CPU", Device = "Intel Core i5", DeviceId = "/intelcpu/0", Unit = "°C", Status = "暂不可读", Value = null }
        };
    }
    private static SettingsForm Create(Action<AppSettings> apply, Action discover = null)
    {
        return new SettingsForm(screen, Settings(), Metrics(), "", apply ?? delegate { }, discover ?? delegate { }, new ContextMenuStrip());
    }
    private static T Get<T>(Control form, string name) where T : Control
    { return (T)form.Controls.Find(name, true).Single(); }
    private static IEnumerable<Control> AllControls(Control root)
    { foreach (Control child in root.Controls) { yield return child; foreach (var nested in AllControls(child)) yield return nested; } }
    private static List<string> Ids(SettingsForm form)
    { return (List<string>)typeof(SettingsForm).GetField("selectedIds", Private).GetValue(form); }
    private static void Invoke(SettingsForm form, string name, params object[] args)
    { typeof(SettingsForm).GetMethod(name, Private).Invoke(form, args); }
    private static void Click(ActionButton button)
    { typeof(ActionButton).GetMethod("OnClick", Private).Invoke(button, new object[] { EventArgs.Empty }); }
    private static void Assert(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
}
