using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

// Tests the production controls with synthetic readings. Never loads or saves user settings,
// creates HardwareSensors, registers an AppBar, or sends input to another process.
internal static class UiChecks
{
    private static readonly List<CheckResult> results = new List<CheckResult>();

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length != 1) { Console.Error.WriteLine("Usage: ui-checks.exe <result.json>"); return 2; }
        Native.SetProcessDpiAwarenessContext(new IntPtr(-4));
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        Run("草稿取消不调用 apply，也不修改输入配置", delegate {
            int calls = 0;
            var original = Settings();
            using (var menu = new ContextMenuStrip())
            using (var form = ShowSettings(original, delegate { calls++; }, menu))
            {
                Find<SegmentedChoice>(form, "themeChoice").SelectedIndex = 1;
                Find<SegmentedChoice>(form, "intervalChoice").SelectedIndex = 3;
                Find<SwitchRow>(form, "networkSwitch").Checked = false;
                Find<ActionButton>(form, "cancel").PerformClick();
                Assert(calls == 0, "Cancel called apply.");
                Assert(form.IsDisposed, "Cancel did not close the settings form.");
                Assert(original.Theme == "Light" && original.IntervalMs == 1000 && original.ShowNetwork,
                    "Draft editing changed the input configuration.");
            }
        });

        Run("保存只提交一次，并返回正确主题、间隔与指标", delegate {
            int calls = 0;
            AppSettings submitted = null;
            var original = Settings();
            using (var menu = new ContextMenuStrip())
            using (var form = ShowSettings(original, delegate(AppSettings next) { calls++; submitted = next; }, menu))
            {
                Find<SegmentedChoice>(form, "themeChoice").SelectedIndex = 1;
                Find<SegmentedChoice>(form, "intervalChoice").SelectedIndex = 3;
                Find<SwitchRow>(form, "gpuSwitch").Checked = false;
                Find<SwitchRow>(form, "memorySwitch").Checked = false;
                Find<SwitchRow>(form, "temperatureSwitch").Checked = false;
                Find<SwitchRow>(form, "chartSwitch").Checked = false;
                Find<ActionButton>(form, "save").PerformClick();
                Assert(calls == 1 && submitted != null, "Save did not submit exactly once.");
                Assert(submitted.Theme == "Dark" && submitted.IntervalMs == 5000,
                    "Theme or interval differed from the draft.");
                Assert(submitted.ShowCpu && !submitted.ShowGpu && !submitted.ShowMemory && submitted.ShowNetwork &&
                    !submitted.ShowTemperature && !submitted.ShowCharts, "Submitted metric flags differed from the draft.");
                Assert(submitted.MonitorId == original.MonitorId && submitted.GpuId == original.GpuId,
                    "Unchanged display or GPU selection was lost.");
                Assert(form.IsDisposed, "Successful save did not close settings.");
                Assert(original.Theme == "Light" && original.ShowGpu, "Save mutated the caller's original settings.");
            }
        });

        Run("全部主指标关闭时阻止保存，保留可访问错误并聚焦 CPU", delegate {
            int calls = 0;
            using (var menu = new ContextMenuStrip())
            using (var form = ShowSettings(Settings(), delegate { calls++; }, menu))
            {
                foreach (string name in new[] { "cpuSwitch", "gpuSwitch", "memorySwitch", "networkSwitch" })
                    Find<SwitchRow>(form, name).Checked = false;
                var save = Find<ActionButton>(form, "save");
                save.Focus(); save.PerformClick();
                var cpu = Find<SwitchRow>(form, "cpuSwitch");
                var status = Find<Label>(form, "sensorStatus");
                Assert(calls == 0 && !form.IsDisposed, "Invalid draft was applied or closed.");
                Assert(cpu.Focused, "Invalid draft did not focus CPU.");
                string error = status.Text;
                Assert(error.Contains("至少") && status.AccessibleName == "设置错误：" + error &&
                    status.AccessibleDescription == error && status.AccessibilityObject.Name == status.AccessibleName,
                    "Validation error was not exposed consistently to accessibility.");
                form.UpdateReading(Reading(), "测试用采样状态更新");
                Assert(status.Text == error && status.AccessibleName == "设置错误：" + error &&
                    status.AccessibleDescription == error, "A reading overwrote the validation error.");
                cpu.Checked = true;
                Assert(status.Text == "测试用采样状态更新" && status.AccessibleName == "读取状态：" + status.Text &&
                    status.AccessibleDescription == status.Text, "Editing did not restore accessible reading status.");
                Assert(calls == 0, "Error recovery unexpectedly applied the draft.");
            }
        });

        Run("显式 GPU ID 不可用时保留原 ID，不自动替换", delegate {
            var original = Settings();
            original.GpuId = "/gpu-missing/test";
            AppSettings submitted = null;
            using (var menu = new ContextMenuStrip())
            using (var form = ShowSettings(original, delegate(AppSettings next) { submitted = next; }, menu))
            {
                var gpu = Find<ThemedComboBox>(form, "gpu");
                Assert(gpu.Text.Contains("不可用"), "Missing GPU did not remain visibly unavailable.");
                var changed = Reading();
                changed.GpuIds = new[] { "/gpu-amd/0", "/gpu-intel/0" };
                changed.GpuNames = new[] { "测试显卡 A", "测试显卡 B" };
                form.UpdateReading(changed, null);
                Assert(gpu.Text.Contains("不可用"), "Inventory update replaced the missing explicit selection.");
                Find<ActionButton>(form, "save").PerformClick();
                Assert(submitted != null && submitted.GpuId == original.GpuId,
                    "Saving silently substituted another GPU or automatic selection.");
            }
        });

        int animations;
        if (!Native.SystemParametersInfo(0x1042, 0, out animations, 0))
            results.Add(new CheckResult("读取系统动画偏好", "failed", new Win32Exception(Marshal.GetLastWin32Error()).Message));
        else if (animations == 0)
            results.Add(new CheckResult("MotionValue 快速重定向后到达终点并停止时钟", "skipped", "Windows 已关闭客户端动画；未改动系统设置。"));
        else
            Run("MotionValue 快速重定向后到达终点并停止时钟", delegate {
                using (var host = new Form { Text = "SideStrip UI 定向验证 · Motion", ShowInTaskbar = false, Size = new Size(240, 100) })
                using (var owner = new Panel { Dock = DockStyle.Fill })
                {
                    host.Controls.Add(owner); host.Show(); Pump(30);
                    using (var value = new MotionValue(owner, 0))
                    {
                        value.Set(1, true); Pump(40);
                        Assert(MotionValue.ClockRunning && MotionValue.ActiveCount > 0,
                            "Animation did not enter the active clock.");
                        value.Set(0.2f, true); Pump(30);
                        value.Set(0.9f, true); Pump(300);
                        Assert(Math.Abs(value.Value - 0.9f) < 0.0001f, "Retargeted animation missed its final value.");
                        Assert(MotionValue.ActiveCount == 0 && !MotionValue.ClockRunning,
                            "Animation clock remained active after the final frame.");
                    }
                    host.Close();
                }
            });

        Run("非动画设置即时到达终点且不启动时钟", delegate {
            using (var owner = new Panel())
            using (var value = new MotionValue(owner, 0))
            {
                value.Set(0.75f, false);
                Assert(value.Value == 0.75f, "Non-animated assignment did not complete synchronously.");
                Assert(MotionValue.ActiveCount == 0 && !MotionValue.ClockRunning,
                    "Non-animated assignment left a running timer.");
            }
        });

        Run("键盘分段选择即时更新，并保留 RadioButton 选中状态", delegate {
            using (var menu = new ContextMenuStrip())
            using (var form = ShowSettings(Settings(), delegate { throw new InvalidOperationException("Unexpected apply."); }, menu))
            {
                var group = Find<SegmentedChoice>(form, "intervalChoice");
                group.SelectedIndex = 0;
                Key(group.Controls[0], Keys.Right);
                Assert(group.SelectedIndex == 1, "Right arrow did not select the next segment.");
                Key(group.Controls[1], Keys.End);
                Assert(group.SelectedIndex == 3, "End did not select the final segment.");
                var indicator = (MotionValue)typeof(SegmentedChoice).GetField("indicator", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(group);
                Assert(indicator.Value == 3 && MotionValue.ActiveCount == 0 && !MotionValue.ClockRunning,
                    "Keyboard segment selection animated or left an intermediate indicator position.");
                for (int i = 0; i < group.Controls.Count; i++)
                {
                    var option = (RadioButton)group.Controls[i];
                    Assert(option.Checked == (i == 3) && option.TabStop == (i == 3), "Segment checked or tab-stop state is inconsistent.");
                    Assert(((option.AccessibilityObject.State & AccessibleStates.Checked) != 0) == (i == 3),
                        "Accessible checked state differs from the selected segment.");
                }
            }
        });

        Run("选择控件键盘值与可访问 Value 同步", delegate {
            using (var menu = new ContextMenuStrip())
            using (var form = ShowSettings(Settings(), delegate { throw new InvalidOperationException("Unexpected apply."); }, menu))
            {
                var selector = Find<ThemedComboBox>(form, "gpu");
                int commits = 0;
                selector.SelectionChangeCommitted += delegate { commits++; };
                Assert(selector.AccessibilityObject.Role == AccessibleRole.ComboBox &&
                    selector.AccessibilityObject.Value == selector.SelectedItem.ToString(), "Initial accessible selector value is incorrect.");
                Key(selector, Keys.Home);
                Assert(selector.SelectedIndex == 0 && selector.AccessibilityObject.Value == "自动选择",
                    "Home did not expose automatic selection.");
                Key(selector, Keys.End);
                Assert(selector.SelectedIndex == selector.Items.Count - 1 &&
                    selector.AccessibilityObject.Value == selector.SelectedItem.ToString() && commits == 2,
                    "End, committed events, or accessible value is inconsistent.");
                Assert((selector.AccessibilityObject.State & AccessibleStates.Collapsed) != 0 &&
                    (selector.AccessibilityObject.State & AccessibleStates.HasPopup) != 0,
                    "Closed selector does not expose collapsed popup semantics.");
            }
        });

        int passed = 0, failed = 0, skipped = 0;
        foreach (var result in results)
        {
            if (result.Status == "passed") passed++;
            else if (result.Status == "failed") failed++;
            else skipped++;
        }
        var report = new { Passed = passed, Failed = failed, Skipped = skipped,
            Method = "Production WinForms controls; synthetic readings; keyboard event handlers invoked directly; no collector, config I/O, AppBar or external process interaction.", Checks = results };
        File.WriteAllText(args[0], new JavaScriptSerializer().Serialize(report), new UTF8Encoding(false));
        Console.WriteLine("Passed: {0}; Failed: {1}; Skipped: {2}", passed, failed, skipped);
        foreach (var result in results) Console.WriteLine("{0}: {1}{2}", result.Status, result.Name,
            string.IsNullOrEmpty(result.Detail) ? "" : " — " + result.Detail);
        return failed == 0 ? 0 : 1;
    }

    private static AppSettings Settings()
    {
        return new AppSettings { MonitorId = Screen.PrimaryScreen.DeviceName, GpuId = "/gpu-amd/0" };
    }

    private static HardwareReading Reading()
    {
        return new HardwareReading { CpuTemperature = null, CpuTemperatureStatus = "测试：CPU 温度不可读", GpuLoad = 27,
            GpuTemperature = 53, GpuStatus = "GPU Core", ActiveGpuId = "/gpu-amd/0", ActiveGpuName = "测试显卡 A",
            GpuIds = new[] { "/gpu-amd/0" }, GpuNames = new[] { "测试显卡 A" } };
    }

    private static SettingsForm ShowSettings(AppSettings settings, Action<AppSettings> apply, ContextMenuStrip menu)
    {
        var form = new SettingsForm(Screen.PrimaryScreen, settings, Reading(), null, apply,
            delegate { throw new InvalidOperationException("Unexpected exit command."); }, menu);
        form.Text = "SideStrip UI 定向验证 · 临时设置窗口";
        form.ShowInTaskbar = false;
        form.Show(); form.Activate(); Pump(30);
        return form;
    }

    private static T Find<T>(Control parent, string name) where T : Control
    {
        Control[] matches = parent.Controls.Find(name, true);
        if (matches.Length != 1) throw new InvalidOperationException("Expected one control: " + name);
        return (T)matches[0];
    }

    private static void Key(Control control, Keys key)
    {
        control.GetType().GetMethod("OnKeyDown", BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(control, new object[] { new KeyEventArgs(key) });
    }

    private static void Pump(int milliseconds)
    {
        var watch = Stopwatch.StartNew();
        while (watch.ElapsedMilliseconds < milliseconds) { Application.DoEvents(); Thread.Sleep(5); }
        Application.DoEvents();
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void Run(string name, Action test)
    {
        try { test(); results.Add(new CheckResult(name, "passed", "")); }
        catch (Exception error) { results.Add(new CheckResult(name, "failed", error.GetBaseException().ToString())); }
    }

    private sealed class CheckResult
    {
        public string Name { get; set; }
        public string Status { get; set; }
        public string Detail { get; set; }
        public CheckResult(string name, string status, string detail) { Name = name; Status = status; Detail = detail; }
    }
}
