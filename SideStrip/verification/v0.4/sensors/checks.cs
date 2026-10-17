using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Security.Principal;
using System.Threading;
using System.Web.Script.Serialization;
using LibreHardwareMonitor.Hardware;

internal static class SensorChecks
{
    private static readonly List<object> checks = new List<object>();
    private static int failures;

    private static int Main(string[] args)
    {
        if (args.Length != 2) throw new ArgumentException("Usage: checks.exe runtime-directory output-directory");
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
        var watch = Stopwatch.StartNew();
        var durations = new Dictionary<string, double>();
        var computerField = typeof(HardwareSensors).GetField("computer", BindingFlags.Instance | BindingFlags.NonPublic);
        using (var module = new HardwareSensors(false, false, null))
        {
            HardwareReading empty = module.Read();
            Check("disabled group has no fake values", empty.Sensors.Length == 0 && !empty.CpuTemperature.HasValue && !empty.GpuLoad.HasValue && empty.GpuStatus == "已关闭");
            var computer = (Computer)computerField.GetValue(module);
            module.Configure(new[] { "GPU" });
            Thread.Sleep(1000);
            HardwareReading gpu = module.Read();
            Check("GPU compatibility and generic readings", gpu.ActiveGpuId != null && gpu.GpuLoad.HasValue && gpu.GpuTemperature.HasValue && gpu.Sensors.Length > 0 && gpu.Sensors.All(s => s.Group == "GPU") && gpu.EnabledGroups.SequenceEqual(new[] { "GPU" }));
            Check("stable LHM sensor identifiers", gpu.Sensors.All(s => s.Id.StartsWith(s.HardwareId + "/", StringComparison.Ordinal)) && gpu.Sensors.Select(s => s.Id).Distinct().Count() == gpu.Sensors.Length);

            module.Configure(new[] { "Memory" });
            HardwareReading memory = module.Read();
            Check("group switch disables GPU and keeps memory", memory.Sensors.Length > 0 && memory.Sensors.All(s => s.Group == "Memory") && memory.GpuStatus == "已关闭" && !memory.GpuLoad.HasValue);

            double before = watch.Elapsed.TotalMilliseconds;
            HardwareReading discovered = module.Discover();
            durations["DiscoverAllMilliseconds"] = watch.Elapsed.TotalMilliseconds - before;
            HardwareReading restored = module.Read();
            Check("discovery restores selected groups on same Computer", discovered.EnabledGroups.SequenceEqual(HardwareSensors.AllGroups) && discovered.Sensors.Any(s => s.Group == "GPU") && restored.EnabledGroups.SequenceEqual(new[] { "Memory" }) && restored.Sensors.All(s => s.Group == "Memory") && object.ReferenceEquals(computer, computerField.GetValue(module)));

            module.Configure(HardwareSensors.AllGroups);
            Thread.Sleep(1000);
            before = watch.Elapsed.TotalMilliseconds;
            HardwareReading first = module.Read();
            durations["ReadAllMilliseconds"] = watch.Elapsed.TotalMilliseconds - before;
            Thread.Sleep(1000);
            HardwareReading second = module.Read();
            Check("all current readings retain finite values or explicit unavailable", second.Sensors.All(s => s.Value.HasValue ? !float.IsNaN(s.Value.Value) && !float.IsInfinity(s.Value.Value) && s.Status.StartsWith("可读", StringComparison.Ordinal) : s.Status.StartsWith("当前不可读", StringComparison.Ordinal)));
            Check("AMD fullscreen FPS carries driver scope and unit", second.Sensors.Where(s => s.Name == "Fullscreen FPS").Any() && second.Sensors.Where(s => s.Name == "Fullscreen FPS").All(s => s.Unit == "FPS" && s.Status.Contains("AMD 驱动全屏计数") && s.Status.Contains("0 可能表示未统计") && s.Status.Contains("非通用窗口/游戏 FPS")));
            Check("stable identifiers across consecutive readings", first.Sensors.Select(s => s.Id).OrderBy(s => s).SequenceEqual(second.Sensors.Select(s => s.Id).OrderBy(s => s)));
            var rawSensors = computer.Hardware.SelectMany(AllSensors).ToArray();
            Check("LHM history window and retained sample count are zero", rawSensors.Length > 0 && rawSensors.All(s => s.ValuesTimeWindow == TimeSpan.Zero && !s.Values.Any()));
            var unitFor = typeof(HardwareSensors).GetMethod("UnitFor", BindingFlags.Static | BindingFlags.NonPublic);
            var units = Enum.GetValues(typeof(SensorType)).Cast<SensorType>().Select(t => new { SensorType = t.ToString(), Unit = (string)unitFor.Invoke(null, new object[] { t }) }).ToArray();
            Check("all 21 sensor types have correct unit mapping", units.Length == 21 && units.All(t => t.Unit != null) && units.Single(t => t.SensorType == "Data").Unit == "GiB" && units.Single(t => t.SensorType == "SmallData").Unit == "MiB" && units.Single(t => t.SensorType == "Throughput").Unit == "B/s" && units.Single(t => t.SensorType == "Energy").Unit == "mWh");
            var catalogue = new
            {
                Elevated = new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator),
                Timestamp = DateTimeOffset.Now.ToString("o"), Library = typeof(Computer).Assembly.FullName,
                TotalSensors = second.Sensors.Length, ReadableSensors = second.Sensors.Count(s => s.Value.HasValue),
                UnreadableSensors = second.Sensors.Count(s => !s.Value.HasValue),
                SensorTypes = units,
                Groups = HardwareSensors.AllGroups.Select(g => new
                {
                    Group = g, Count = second.Sensors.Count(s => s.Group == g),
                    Readable = second.Sensors.Count(s => s.Group == g && s.Value.HasValue),
                    Status = second.Sensors.Any(s => s.Group == g) ? "已检测到传感器" : "当前未检测到可列出的传感器"
                }).ToArray(),
                DurationsMilliseconds = durations, Reading = second
            };
            Write(Path.Combine(output, "catalogue.json"), catalogue);
            module.Configure(new string[0]);
            Check("clearing selected groups returns no stale sensor values", module.Read().Sensors.Length == 0 && computer.Hardware.Count == 0);
        }
        using (var absent = new HardwareSensors(false, true, "/gpu-missing/0"))
        {
            HardwareReading reading = absent.Read();
            Check("missing explicit legacy GPU does not silently fall back", reading.GpuStatus == "所选 GPU 当前不可用" && !reading.GpuLoad.HasValue && reading.ActiveGpuId == null && reading.Sensors.Any(s => s.Group == "GPU"));
        }
        Write(Path.Combine(output, "checks-results.json"), new { Passed = checks.Count - failures, Failed = failures, Skipped = 0, Checks = checks, DurationsMilliseconds = durations });
        Console.WriteLine("Passed=" + (checks.Count - failures) + " Failed=" + failures + " Skipped=0");
    }

    private static IEnumerable<ISensor> AllSensors(IHardware hardware)
    {
        return hardware.Sensors.Concat(hardware.SubHardware.SelectMany(AllSensors));
    }

    private static void Check(string name, bool pass)
    {
        checks.Add(new { Name = name, Passed = pass });
        if (!pass) failures++;
    }

    private static void Write(string path, object result)
    {
        File.WriteAllText(path, new JavaScriptSerializer().Serialize(result), new System.Text.UTF8Encoding(false));
    }
}
