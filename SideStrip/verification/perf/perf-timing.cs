using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

// 设置页交互耗时探针：对同一套生产代码分别跑“切页 / 改选项 / 每秒刷新 / 整窗重绘”，
// 输出毫秒数，用来对比优化前后的 UI 线程占用。仅在合成数据上运行，不读硬件、不写用户设置。
internal static class PerfTiming
{
    private static readonly BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    [STAThread]
    private static void Main(string[] args)
    {
        Native.SetProcessDpiAwarenessContext(new IntPtr(-4));
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        var screen = Screen.AllScreens.FirstOrDefault(s => !s.Primary) ?? Screen.PrimaryScreen;
        var options = new AppSettings { MonitorId = screen.DeviceName, MetricIds = MetricCatalog.DefaultLiteIds(), Theme = "Light" };
        var metrics = MetricCatalog.LiteItems().ToArray();
        var switchPage = typeof(SettingsForm).GetMethod("SelectPage", Private);
        var changed = typeof(SettingsForm).GetMethod("Changed", Private);
        long pageMs = 0, changeMs = 0, sampleClosedPageMs = 0, sampleMetricPageMs = 0, repaintMs = 0;
        using (var form = new SettingsForm(screen, options, metrics, "合成验证读数",
            delegate(AppSettings s) { }, delegate { }, new ContextMenuStrip(), s => "预计 2 行 · 合成预览"))
        {
            form.Show();
            Pump(400);
            // 1) 切换页面 12 次（旧实现每帧 DrawToBitmap 整页）
            var sw = Stopwatch.StartNew();
            for (int i = 0; i < 12; i++) { switchPage.Invoke(form, new object[] { i % 6 }); Pump(0); }
            pageMs = sw.ElapsedMilliseconds;
            // 2) 改选项：每次改动都走 Changed() → 预览重排 + 状态比较
            sw = Stopwatch.StartNew();
            for (int i = 0; i < 30; i++) { changed.Invoke(form, null); Pump(0); }
            changeMs = sw.ElapsedMilliseconds;
            // 3) 停留在“主界面”页时，模拟每秒采样通知 20 次
            switchPage.Invoke(form, new object[] { 0 }); Pump(120);
            sw = Stopwatch.StartNew();
            for (int i = 0; i < 20; i++) { form.UpdateMetrics(metrics, "采样 #" + i, false); Pump(0); }
            sampleClosedPageMs = sw.ElapsedMilliseconds;
            // 4) 停留在“监控项”页时同样 20 次（新实现有 200ms 节流）
            switchPage.Invoke(form, new object[] { 2 }); Pump(120);
            sw = Stopwatch.StartNew();
            for (int i = 0; i < 20; i++) { form.UpdateMetrics(metrics, "采样 #" + i, false); Pump(0); }
            sampleMetricPageMs = sw.ElapsedMilliseconds;
            // 5) 整窗强制重绘 10 次（卡片阴影、表格单元格）
            sw = Stopwatch.StartNew();
            for (int i = 0; i < 10; i++) { form.Refresh(); Pump(0); }
            repaintMs = sw.ElapsedMilliseconds;
        }
        Console.WriteLine("{\"page_switch_12_ms\":" + pageMs + ",\"changed_30_ms\":" + changeMs +
            ",\"sample_other_page_20_ms\":" + sampleClosedPageMs + ",\"sample_metric_page_20_ms\":" + sampleMetricPageMs +
            ",\"repaint_10_ms\":" + repaintMs + "}");
    }
    private static void Pump(int sleepMs)
    {
        Application.DoEvents();
        if (sleepMs > 0) System.Threading.Thread.Sleep(sleepMs);
        Application.DoEvents();
    }
}
