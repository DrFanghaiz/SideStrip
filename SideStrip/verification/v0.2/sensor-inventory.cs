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

internal static class SensorInventory
{
    private static int Main(string[] args)
    {
        if (args.Length != 2) throw new ArgumentException("Usage: sensor-inventory.exe runtime-directory output.json");
        AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs e)
        {
            string path = Path.Combine(args[0], new AssemblyName(e.Name).Name + ".dll");
            return File.Exists(path) ? Assembly.LoadFrom(path) : null;
        };
        Probe(args[1]);
        return 0;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Probe(string output)
    {
        var computer = new Computer { IsCpuEnabled = true, IsGpuEnabled = true };
        var samples = new List<object>();
        var watch = Stopwatch.StartNew();
        try
        {
            computer.Open();
            double openSeconds = watch.Elapsed.TotalSeconds;
            for (int i = 0; i < 3; i++)
            {
                Thread.Sleep(1000);
                var devices = new List<object>();
                foreach (var hardware in computer.Hardware)
                {
                    hardware.Update();
                    foreach (var sub in hardware.SubHardware) sub.Update();
                    devices.Add(new
                    {
                        Id = hardware.Identifier.ToString(), hardware.Name,
                        Type = hardware.HardwareType.ToString(),
                        Sensors = hardware.Sensors.Where(s => s.SensorType == SensorType.Load || s.SensorType == SensorType.Temperature)
                            .Select(s => new { s.Name, Type = s.SensorType.ToString(), Id = s.Identifier.ToString(), s.Value }).ToArray()
                    });
                }
                samples.Add(new { Timestamp = DateTimeOffset.Now.ToString("o"), Devices = devices });
            }
            var result = new
            {
                Library = typeof(Computer).Assembly.FullName,
                Elevated = new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator),
                PawnIoInstalled = LibreHardwareMonitor.PawnIo.PawnIo.IsInstalled,
                PawnIoVersion = Convert.ToString(LibreHardwareMonitor.PawnIo.PawnIo.Version),
                OpenSeconds = openSeconds,
                Samples = samples,
                LoadedAssemblies = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetName().FullName).ToArray()
            };
            File.WriteAllText(output, new JavaScriptSerializer().Serialize(result), new System.Text.UTF8Encoding(false));
            Console.WriteLine("Saved " + output);
        }
        finally { computer.Close(); }
    }
}
