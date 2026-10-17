using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Web.Script.Serialization;

internal static class DiagnosticsChecks
{
    private static readonly List<object> Checks = new List<object>();
    private static int failures;

    private static int Main(string[] args)
    {
        if (args.Length != 2) throw new ArgumentException("Usage: diagnostics-checks.exe runtime-directory output-json");
        AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs e)
        {
            string path = Path.Combine(args[0], new AssemblyName(e.Name).Name + ".dll");
            return File.Exists(path) ? Assembly.LoadFrom(path) : null;
        };
        Probe(args[1]);
        return failures == 0 ? 0 : 1;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Probe(string output)
    {
        var method = typeof(HardwareSensors).GetMethod("DescribePawnIoAccess", BindingFlags.Static | BindingFlags.NonPublic);
        Func<bool, int, bool, string> describe = (installed, error, admin) =>
            (string)method.Invoke(null, new object[] { installed, error, admin });
        Check("missing driver is not reported as denied permission", describe(false, 0, false).Contains("未检测到") && !describe(false, 0, false).Contains("拒绝"));
        Check("ordinary accessible device is distinguished", describe(true, 0, false).Contains("可访问（普通会话）"));
        Check("administrator accessible device is distinguished", describe(true, 0, true).Contains("可访问（管理员会话）"));
        Check("ordinary access denial preserves Win32 5 and actionable text", describe(true, 5, false).Contains("Win32 5") && describe(true, 5, false).Contains("重新启动后验证"));
        Check("administrator denial does not suggest another elevation", describe(true, 5, true).Contains("管理员会话") && !describe(true, 5, true).Contains("重新启动"));
        Check("other device error remains its actual error code", describe(true, 2, false).Contains("Win32 2：") && !describe(true, 2, false).Contains("拒绝"));
        HardwareReading reading;
        using (var sensors = new HardwareSensors(false, false, null))
        {
            reading = sensors.Read();
            var again = sensors.Read();
            Check("disabled hardware remains disabled while permission status is available",
                reading.Sensors.Length == 0 && reading.CpuTemperatureStatus == "已关闭" && !string.IsNullOrEmpty(reading.PermissionStatus));
            Check("read returns cached diagnosis and elevation requires ordinary access denial",
                ReferenceEquals(reading.PermissionStatus, again.PermissionStatus) &&
                reading.CanRequestElevation == (reading.PermissionStatus.Contains("Win32 5") && reading.PermissionStatus.Contains("普通会话")));
            typeof(HardwareSensors).GetField("cpuName", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(sensors, "Synthetic CPU identity");
            typeof(HardwareSensors).GetField("cpuId", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(sensors, "/synthetic-cpu/0");
            var cached = sensors.Read();
            Check("disabled hardware retains discovered CPU identity without sampling",
                cached.CpuName == "Synthetic CPU identity" && cached.CpuId == "/synthetic-cpu/0" &&
                cached.Sensors.Length == 0 && cached.EnabledGroups.Length == 0 && !cached.CpuTemperature.HasValue);
        }
        File.WriteAllText(output, new JavaScriptSerializer().Serialize(new
        {
            Passed = Checks.Count - failures, Failed = failures, Skipped = 0,
            PermissionStatus = reading.PermissionStatus, reading.CanRequestElevation,
            Scope = "Pure diagnostic branches and disabled collector; no hardware sampling or elevation.",
            Checks
        }), new System.Text.UTF8Encoding(false));
        Console.WriteLine("diagnostics: {0} passed, {1} failed, 0 skipped", Checks.Count - failures, failures);
    }

    private static void Check(string name, bool passed)
    {
        Checks.Add(new { Name = name, Passed = passed });
        if (!passed) failures++;
    }
}
