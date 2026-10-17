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

internal static class SensorPerformanceProbe
{
    private static int Main(string[] args)
    {
        if (args.Length != 2) throw new ArgumentException("Usage: probe runtime-directory output.json");
        AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs e)
        {
            string path = Path.Combine(args[0], new AssemblyName(e.Name).Name + ".dll");
            return File.Exists(path) ? Assembly.LoadFrom(path) : null;
        };
        Measure(args[1]);
        return 0;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Measure(string output)
    {
        var scenarios = new List<object>();
        using (var process = Process.GetCurrentProcess())
        {
            foreach (bool cpuTemperature in new[] { false, true })
            {
                // Each previous Computer is disposed before opening the next one.
                using (var sensors = new HardwareSensors(cpuTemperature, true, "/gpu-amd/0"))
                {
                    sensors.Read();
                    Thread.Sleep(2000);
                    var readMilliseconds = new List<double>();
                    HardwareReading last = null;
                    process.Refresh();
                    double initialCpu = process.TotalProcessorTime.TotalSeconds;
                    var active = Stopwatch.StartNew();
                    for (int sample = 0; sample < 5; sample++)
                    {
                        var read = Stopwatch.StartNew();
                        last = sensors.Read();
                        read.Stop();
                        readMilliseconds.Add(read.Elapsed.TotalMilliseconds);
                        int wait = (int)Math.Ceiling((sample + 1) * 2000 - active.Elapsed.TotalMilliseconds);
                        if (wait > 0) Thread.Sleep(wait);
                    }
                    active.Stop();
                    process.Refresh();
                    double activeCpu = process.TotalProcessorTime.TotalSeconds - initialCpu;
                    long activeWorkingSet = process.WorkingSet64;
                    int activeThreads = process.Threads.Count;

                    process.Refresh();
                    initialCpu = process.TotalProcessorTime.TotalSeconds;
                    var idle = Stopwatch.StartNew();
                    Thread.Sleep(10000); // Object retained; no Read, UI or timer.
                    idle.Stop();
                    process.Refresh();
                    double idleCpu = process.TotalProcessorTime.TotalSeconds - initialCpu;
                    scenarios.Add(new
                    {
                        CpuTemperatureEnabled = cpuTemperature,
                        GpuId = "/gpu-amd/0",
                        WarmupSeconds = 2,
                        Active = new
                        {
                            Seconds = active.Elapsed.TotalSeconds,
                            Samples = readMilliseconds.Count,
                            IntervalMs = 2000,
                            ReadMilliseconds = readMilliseconds,
                            MeanReadMilliseconds = readMilliseconds.Average(),
                            MaxReadMilliseconds = readMilliseconds.Max(),
                            CpuSeconds = activeCpu,
                            CpuPercentMachine = 100 * activeCpu / active.Elapsed.TotalSeconds / Environment.ProcessorCount,
                            WorkingSetMiB = activeWorkingSet / 1048576.0,
                            Threads = activeThreads
                        },
                        Idle = new
                        {
                            Seconds = idle.Elapsed.TotalSeconds,
                            CpuSeconds = idleCpu,
                            CpuPercentMachine = 100 * idleCpu / idle.Elapsed.TotalSeconds / Environment.ProcessorCount,
                            WorkingSetMiB = process.WorkingSet64 / 1048576.0,
                            Threads = process.Threads.Count
                        },
                        LastReading = last
                    });
                }
            }
        }
        var result = new
        {
            Timestamp = DateTimeOffset.Now.ToString("o"),
            Elevated = new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator),
            LogicalProcessors = Environment.ProcessorCount,
            Scenarios = scenarios
        };
        File.WriteAllText(output, new JavaScriptSerializer().Serialize(result), new System.Text.UTF8Encoding(false));
        Console.WriteLine("Saved " + output);
    }
}
