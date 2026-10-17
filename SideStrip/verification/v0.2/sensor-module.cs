using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Security.Principal;
using System.Threading;
using System.Web.Script.Serialization;

internal static class SensorModuleProbe
{
    private static int Main(string[] args)
    {
        if (args.Length != 2) throw new ArgumentException("Usage: sensor-module.exe runtime-directory output.json");
        AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs e)
        {
            string path = Path.Combine(args[0], new AssemblyName(e.Name).Name + ".dll");
            return File.Exists(path) ? Assembly.LoadFrom(path) : null;
        };
        Verify(args[1]);
        return 0;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Verify(string output)
    {
        var evidence = new List<object>();
        string gpuId;
        using (var sensors = new HardwareSensors(false, false, null))
        {
            var r = sensors.Read();
            if (r.CpuTemperature != null || r.GpuLoad != null || r.GpuTemperature != null || r.GpuIds.Length != 0)
                throw new Exception("Disabled sensors must have no values or GPU enumeration.");
            evidence.Add(new { Case = "disabled", Pass = true, Reading = r });
        }
        using (var sensors = new HardwareSensors(true, true, null))
        {
            var readings = new List<HardwareReading>();
            for (int i = 0; i < 3; i++) { Thread.Sleep(1000); readings.Add(sensors.Read()); }
            var r = readings[readings.Count - 1];
            if (r.GpuIds.Length == 0 || r.ActiveGpuId == null || !r.GpuLoad.HasValue || !r.GpuTemperature.HasValue)
                throw new Exception("This host was expected to expose the RX 5600 XT core load and temperature.");
            if (!r.CpuTemperature.HasValue && string.IsNullOrEmpty(r.CpuTemperatureStatus))
                throw new Exception("Unavailable CPU temperature needs an explicit status.");
            gpuId = r.ActiveGpuId;
            evidence.Add(new { Case = "real-host-auto-gpu", Pass = true, Readings = readings });
        }
        using (var sensors = new HardwareSensors(false, true, gpuId))
        {
            var r = sensors.Read();
            if (r.CpuTemperature != null || r.CpuTemperatureStatus != "已关闭" || r.ActiveGpuId != gpuId)
                throw new Exception("GPU selection or CPU temperature disable failed.");
            evidence.Add(new { Case = "explicit-gpu-cpu-disabled", Pass = true, Reading = r });
        }
        using (var sensors = new HardwareSensors(true, false, null))
        {
            var r = sensors.Read();
            if (r.GpuIds.Length != 0 || r.GpuLoad != null || r.GpuTemperature != null || r.GpuStatus != "已关闭")
                throw new Exception("GPU disable failed.");
            evidence.Add(new { Case = "cpu-only", Pass = true, Reading = r });
        }
        using (var sensors = new HardwareSensors(false, true, "/nonexistent-gpu"))
        {
            var r = sensors.Read();
            if (r.GpuIds.Length == 0 || r.GpuLoad != null || r.GpuTemperature != null || r.ActiveGpuId != null || r.GpuStatus != "所选 GPU 当前不可用")
                throw new Exception("Missing explicit GPU must not silently select another GPU.");
            evidence.Add(new { Case = "missing-explicit-gpu", Pass = true, Reading = r });
        }
        var result = new
        {
            Timestamp = DateTimeOffset.Now.ToString("o"),
            Elevated = new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator),
            Passed = evidence.Count, Failed = 0, Cases = evidence
        };
        File.WriteAllText(output, new JavaScriptSerializer().Serialize(result), new System.Text.UTF8Encoding(false));
        Console.WriteLine("PASS " + evidence.Count + " sensor cases; saved " + output);
    }
}
