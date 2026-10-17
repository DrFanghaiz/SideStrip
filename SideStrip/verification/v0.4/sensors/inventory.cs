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

internal static class Inventory
{
    private static int Main(string[] args)
    {
        if (args.Length != 2) throw new ArgumentException("Usage: inventory.exe runtime-directory output.json");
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
        var computer = new Computer
        {
            IsCpuEnabled = true, IsGpuEnabled = true, IsMemoryEnabled = true,
            IsStorageEnabled = true, IsNetworkEnabled = true, IsMotherboardEnabled = true,
            IsControllerEnabled = true, IsPsuEnabled = true, IsBatteryEnabled = true,
            IsPowerMonitorEnabled = true
        };
        var samples = new List<object>();
        var watch = Stopwatch.StartNew();
        try
        {
            computer.Open();
            foreach (var hardware in computer.Hardware) DisableHistory(hardware);
            double openSeconds = watch.Elapsed.TotalSeconds;
            for (int i = 0; i < 2; i++)
            {
                Thread.Sleep(1000);
                double start = watch.Elapsed.TotalMilliseconds;
                var devices = new List<object>();
                foreach (var hardware in computer.Hardware) Read(hardware, devices, null);
                samples.Add(new { Timestamp = DateTimeOffset.Now.ToString("o"), ReadMilliseconds = watch.Elapsed.TotalMilliseconds - start, Devices = devices });
            }
            var result = new
            {
                Library = typeof(Computer).Assembly.FullName,
                Elevated = new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator),
                PawnIoInstalled = LibreHardwareMonitor.PawnIo.PawnIo.IsInstalled,
                HardwareTypes = Enum.GetNames(typeof(HardwareType)),
                SensorTypes = Enum.GetNames(typeof(SensorType)),
                GroupProperties = typeof(Computer).GetProperties().Where(p => p.Name.StartsWith("Is") && p.Name.EndsWith("Enabled")).Select(p => p.Name).ToArray(),
                OpenSeconds = openSeconds,
                Samples = samples
            };
            File.WriteAllText(output, new JavaScriptSerializer().Serialize(result), new System.Text.UTF8Encoding(false));
            Console.WriteLine("Saved " + output);
        }
        finally { computer.Close(); }
    }

    private static void DisableHistory(IHardware hardware)
    {
        foreach (var sensor in hardware.Sensors) sensor.ValuesTimeWindow = TimeSpan.Zero;
        foreach (var child in hardware.SubHardware) DisableHistory(child);
    }

    private static void Read(IHardware hardware, List<object> devices, string parentId)
    {
        hardware.Update();
        foreach (var sensor in hardware.Sensors) sensor.ValuesTimeWindow = TimeSpan.Zero;
        devices.Add(new
        {
            Id = hardware.Identifier.ToString(), hardware.Name,
            Type = hardware.HardwareType.ToString(), ParentId = parentId,
            Sensors = hardware.Sensors.Select(s => new
            {
                Id = s.Identifier.ToString(), s.Name, Type = s.SensorType.ToString(), s.Value,
                s.IsDefaultHidden, HistoryCount = s.Values.Count(),
                HistoryWindowSeconds = s.ValuesTimeWindow.TotalSeconds
            }).ToArray()
        });
        foreach (var child in hardware.SubHardware) Read(child, devices, hardware.Identifier.ToString());
    }
}
