using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;

internal static class UiPerformanceProbe
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length != 4) throw new ArgumentException("Usage: probe A|B runtime output.json settings.json");
        try
        {
            AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs e)
            {
                string path = Path.Combine(args[1], new AssemblyName(e.Name).Name + ".dll");
                return File.Exists(path) ? Assembly.LoadFrom(path) : null;
            };
            if (!Native.SetProcessDpiAwarenessContext(new IntPtr(-4)))
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            var json = new JavaScriptSerializer();
            var settings = json.Deserialize<AppSettings>(File.ReadAllText(args[3]));
            settings.Validate();
            var screen = string.IsNullOrEmpty(settings.MonitorId) ? Screen.AllScreens.First(s => !s.Primary)
                : Screen.AllScreens.First(s => s.DeviceName == settings.MonitorId);
            var reading = new HardwareReading
            {
                CpuTemperature = null, CpuTemperatureStatus = "固定诊断数据：温度不可用",
                GpuLoad = 27, GpuTemperature = 53,
                ActiveGpuId = "/gpu-amd/0", ActiveGpuName = "AMD Radeon RX 5600 XT",
                GpuStatus = "GPU Core 负载；GPU Core 温度",
                GpuIds = new[] { "/gpu-amd/0" }, GpuNames = new[] { "AMD Radeon RX 5600 XT" }
            };
            object result = null;
            using (var process = Process.GetCurrentProcess())
            using (var menu = new ContextMenuStrip())
            using (var timer = new Timer { Interval = 1000 })
            {
                SettingsForm form = null;
                using (form = new SettingsForm(screen, settings, reading, null, delegate { }, delegate { form.Close(); }, menu))
                {
                    form.Text = "SideStrip UI性能诊断（自动关闭） · " + args[0];
                    form.AccessibleName = form.Text;
                    var warmup = new Stopwatch();
                    var measure = new Stopwatch();
                    double cpuStart = 0;
                    timer.Tick += delegate
                    {
                        if (!measure.IsRunning)
                        {
                            if (warmup.Elapsed.TotalSeconds < 3) return;
                            process.Refresh();
                            cpuStart = process.TotalProcessorTime.TotalSeconds;
                            measure.Start();
                            return;
                        }
                        if (measure.Elapsed.TotalSeconds < 8) return;
                        measure.Stop();
                        timer.Stop();
                        process.Refresh();
                        double cpu = process.TotalProcessorTime.TotalSeconds - cpuStart;
                        result = new
                        {
                            Variant = args[0],
                            Difference = args[0] == "A" ? "Current source unchanged" : "ConfigureCombo Region assignment removed; button Regions unchanged",
                            Timestamp = DateTimeOffset.Now.ToString("o"),
                            ProcessId = process.Id,
                            Elevated = new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator),
                            AgentUiaObservation = false,
                            OtherUiaObservation = "Not instrumented; no agent desktop observation tools used",
                            RealSensorsEnabled = false,
                            FixedReading = reading,
                            Configuration = settings,
                            WindowVisible = form.Visible,
                            Monitor = screen.DeviceName,
                            Dpi = Native.GetDpiForWindow(form.Handle),
                            WarmupSeconds = warmup.Elapsed.TotalSeconds - measure.Elapsed.TotalSeconds,
                            MeasurementSeconds = measure.Elapsed.TotalSeconds,
                            LogicalProcessors = Environment.ProcessorCount,
                            CpuSeconds = cpu,
                            CpuPercentMachine = 100 * cpu / measure.Elapsed.TotalSeconds / Environment.ProcessorCount,
                            WorkingSetMiB = process.WorkingSet64 / 1048576.0,
                            PrivateBytesMiB = process.PrivateMemorySize64 / 1048576.0,
                            Threads = process.Threads.Count
                        };
                        form.Close();
                    };
                    form.Shown += delegate { warmup.Start(); timer.Start(); };
                    Application.Run(form);
                }
            }
            if (result == null) throw new InvalidOperationException("Diagnostic window closed before measurement finished.");
            File.WriteAllText(args[2], json.Serialize(result), new UTF8Encoding(false));
            return 0;
        }
        catch (Exception error)
        {
            File.WriteAllText(args[2], new JavaScriptSerializer().Serialize(new { Variant = args[0], Error = error.ToString() }), new UTF8Encoding(false));
            return 1;
        }
    }
}
