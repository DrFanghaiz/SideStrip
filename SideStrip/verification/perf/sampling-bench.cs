using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;

internal static class SamplingBench
{
    private const int SyntheticTicks = 1000, SensorCount = 150, LiveTicks = 200;

    [STAThread]
    private static void Main()
    {
        var settings = new AppSettings();
        var hardware = new HardwareReading {
            ActiveGpuId = "/gpu/0", GpuLoad = 37, GpuTemperature = 58, CpuTemperature = 45,
            Sensors = Enumerable.Range(0, SensorCount).Select(i => new SensorReading {
                Id = (i < 100 ? "/cpu/0/" : "/gpu/0/") + i,
                HardwareId = i < 100 ? "/cpu/0" : "/gpu/0",
                HardwareName = i < 100 ? "Test CPU" : "Test GPU",
                Group = i < 100 ? "CPU" : "GPU",
                Name = i == 100 ? "GPU Memory Used" : i < 100 ? "CPU Core #" + i : "D3D Compute " + i,
                SensorType = i == 100 ? "SmallData" : "Load",
                Unit = i == 100 ? "MiB" : "%", Value = i == 100 ? 4096 : i % 100, Status = "Readable"
            }).ToArray()
        };
        var disks = new[] {
            new MetricInfo { Id = "pdh:disk:_Total:read", Unit = "B/s", Value = 10000 },
            new MetricInfo { Id = "pdh:disk:_Total:write", Unit = "B/s", Value = 21000 }
        };
        var system = MetricCatalog.Common();
        var current = MonitorBar.Combine(system, hardware, disks, settings.MetricIds, false, false)
            .ToDictionary(m => m.Id, StringComparer.Ordinal);
        Require(current.Values.Count(m => MetricCatalog.IsLite(m.Id)) == 11 &&
            !current.Keys.Any(id => id.StartsWith("lhm:", StringComparison.Ordinal)) &&
            current["GPU.VRAM"].Value == 4, "The closed-Settings sampling path returned unexpected metrics.");
        Require(MetricCatalog.Hardware(hardware).Length == SensorCount, "The hardware catalogue lost sensors.");

        var selectedTypes = MetricCatalog.SelectedSensorTypes(settings.MetricIds);
        Require(selectedTypes.SetEquals(new[] { "SmallData", "Data" }), "Default GPU memory candidates changed.");
        Require(MetricCatalog.SelectedSensorTypes(new[] { "CPU.CoreMax", "CPU.Clock", "GPU.Power" })
            .SetEquals(new[] { "Load", "Clock", "Power" }), "Selected sensor types are incomplete.");
        var filtered = new HardwareReading {
            ActiveGpuId = hardware.ActiveGpuId, GpuLoad = hardware.GpuLoad,
            GpuTemperature = hardware.GpuTemperature, CpuTemperature = hardware.CpuTemperature,
            Sensors = hardware.Sensors.Where(s => selectedTypes.Contains(s.SensorType)).ToArray()
        };
        foreach (var item in MonitorBar.Combine(system, filtered, disks, settings.MetricIds, false, false))
            Require(current[item.Id].Value == item.Value && current[item.Id].Status == item.Status,
                "Filtering changed " + item.Id);

        object hotPath = Measure(SyntheticTicks, delegate {
            MonitorBar.Combine(system, hardware, disks, settings.MetricIds, false, false);
        });
        object fullCatalogue = Measure(SyntheticTicks, delegate { MetricCatalog.Hardware(hardware); });
        object drawGroup;
        var gpuItems = settings.MetricIds.Where(id => StripLayout.GroupKey(id) == "GPU").Select(id => current[id]).ToArray();
        Require(gpuItems.Length == 3, "The representative GPU group must contain three default metrics.");
        var colors = Palette.For(settings.Theme, settings.Accent);
        using (var image = new Bitmap(480, 36))
        using (var graphics = Graphics.FromImage(image))
        using (var titles = new Font("Microsoft YaHei UI", 11, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var labels = new Font("Microsoft YaHei UI", 11, FontStyle.Regular, GraphicsUnit.Pixel))
        using (var values = new Font("Segoe UI", 13.5f, FontStyle.Regular, GraphicsUnit.Pixel))
        using (var units = new Font("Segoe UI", 10.5f, FontStyle.Regular, GraphicsUnit.Pixel))
        {
            Func<string, MetricInfo, Color> valueColor = (id, metric) => colors.Ink;
            drawGroup = Measure(SyntheticTicks, delegate {
                StripRenderer.DrawGroup(graphics, new Rectangle(0, 0, 480, 36), "GPU", "GPU", gpuItems, settings,
                    current, colors, titles, labels, values, units, 1, false, false, valueColor);
            });
        }

        object adapterSummary = VerifyNetwork();
        object systemRead;
        string traffic = Path.GetTempFileName();
        try
        {
            using (var sampler = new SystemMetrics(traffic))
                systemRead = Measure(LiveTicks, delegate {
                    sampler.Read(settings.MetricIds, false, false, settings.NetworkMode, settings.NetworkAdapterId);
                });
        }
        finally
        {
            File.Delete(traffic);
            File.Delete(traffic + ".bak");
            File.Delete(traffic + ".tmp");
        }
        Console.WriteLine(new JavaScriptSerializer().Serialize(new {
            sensors = SensorCount, defaultLiteMetrics = settings.MetricIds.Length,
            liteSampling = hotPath, hardwareCatalogue = fullCatalogue, drawGroup = drawGroup,
            network = adapterSummary, systemRead = systemRead
        }));
    }

    private static object VerifyNetwork()
    {
        var layout = typeof(NetworkSampler.MibIfRow2);
        int size = Marshal.SizeOf(layout);
        Require(IntPtr.Size == 8 && size == 1352, "Expected 1352-byte x64 MIB_IF_ROW2.");
        var offsets = new Dictionary<string, int> {
            {"InterfaceLuid",0}, {"InterfaceIndex",8}, {"InterfaceGuid",12}, {"Alias",28}, {"Description",542},
            {"PhysicalAddressLength",1056}, {"PhysicalAddress",1060}, {"PermanentPhysicalAddress",1092},
            {"Mtu",1124}, {"Type",1128}, {"TunnelType",1132}, {"MediaType",1136}, {"PhysicalMediumType",1140},
            {"AccessType",1144}, {"DirectionType",1148}, {"InterfaceAndOperStatusFlags",1152},
            {"OperStatus",1156}, {"AdminStatus",1160}, {"MediaConnectState",1164}, {"NetworkGuid",1168},
            {"ConnectionType",1184}, {"TransmitLinkSpeed",1192}, {"ReceiveLinkSpeed",1200}, {"InOctets",1208},
            {"InUcastPkts",1216}, {"InNUcastPkts",1224}, {"InDiscards",1232}, {"InErrors",1240},
            {"InUnknownProtos",1248}, {"InUcastOctets",1256}, {"InMulticastOctets",1264}, {"InBroadcastOctets",1272},
            {"OutOctets",1280}, {"OutUcastPkts",1288}, {"OutNUcastPkts",1296}, {"OutDiscards",1304},
            {"OutErrors",1312}, {"OutUcastOctets",1320}, {"OutMulticastOctets",1328}, {"OutBroadcastOctets",1336},
            {"OutQLen",1344}
        };
        foreach (var field in offsets)
            Require(Marshal.OffsetOf(layout, field.Key).ToInt32() == field.Value, "Incorrect offset for " + field.Key);

        var managed = NetworkInterface.GetAllNetworkInterfaces();
        var before = managed.Where(m => m.OperationalStatus == OperationalStatus.Up)
            .ToDictionary(m => Guid.Parse(m.Id), m => m.GetIPStatistics());
        var byGuid = managed.ToDictionary(m => Guid.Parse(m.Id));
        IntPtr table;
        uint code = NetworkSampler.GetIfTable2(out table);
        if (code != 0) throw new Win32Exception((int)code, "GetIfTable2 failed.");
        int count, matched = 0, countersMatched = 0, nonzeroReceived = 0, nonzeroSent = 0, ethernetWifiUp = 0;
        var luids = new Dictionary<Guid, ulong>();
        try
        {
            count = Marshal.ReadInt32(table);
            for (int i = 0; i < count; i++)
            {
                IntPtr row = IntPtr.Add(table, NetworkSampler.FirstRowOffset + i * size);
                var data = Marshal.PtrToStructure<NetworkSampler.MibIfRow2>(row);
                if (data.OperStatus == 1 && (data.Type == 6 || data.Type == 71)) ethernetWifiUp++;
                luids[data.InterfaceGuid] = data.InterfaceLuid;
                NetworkInterface adapter;
                if (!byGuid.TryGetValue(data.InterfaceGuid, out adapter)) continue;
                string alias = Marshal.PtrToStringUni(IntPtr.Add(row, NetworkSampler.AliasOffset));
                string description = Marshal.PtrToStringUni(IntPtr.Add(row, NetworkSampler.DescriptionOffset));
                Require(alias == adapter.Name && description == adapter.Description &&
                    data.OperStatus == (uint)adapter.OperationalStatus,
                    "Native and managed adapter metadata disagree for " + data.InterfaceGuid);
                matched++;
                IPInterfaceStatistics prior;
                if (!before.TryGetValue(data.InterfaceGuid, out prior)) continue;
                var after = adapter.GetIPStatistics();
                Require((ulong)prior.BytesReceived <= data.InOctets && data.InOctets <= (ulong)after.BytesReceived &&
                    (ulong)prior.BytesSent <= data.OutOctets && data.OutOctets <= (ulong)after.BytesSent,
                    "Native byte counters fall outside the surrounding managed readings for " + data.InterfaceGuid);
                countersMatched++;
                if (data.InOctets > 0) nonzeroReceived++;
                if (data.OutOctets > 0) nonzeroSent++;
            }
        }
        finally { NetworkSampler.FreeMibTable(table); }
        Require(count != 0 && matched != 0 && countersMatched != 0, "No live adapters matched the managed readings.");

        var adapters = NetworkSampler.ListAdapters();
        int physical = adapters.Count(a => a.IsPhysical);
        int up = adapters.Count(a => a.IsUp);
        int physicalUp = adapters.Count(a => a.IsPhysical && a.IsUp);
        var sampler = new NetworkSampler();
        long received, sent;
        int active;
        string status;
        sampler.Sample("Physical", "", out received, out sent, out active, out status);
        Require(active == physicalUp && sampler.ReadyCount == 0, "Physical mode must select the active physical adapters.");
        sampler.Sample("Physical", "", out received, out sent, out active, out status);
        Require(sampler.ReadyCount == physicalUp, "Second sample must have a baseline for stable physical adapters.");
        sampler.Sample("All", "", out received, out sent, out active, out status);
        Require(active == ethernetWifiUp && sampler.ReadyCount == 0, "All mode must include every active Ethernet and Wi-Fi row.");
        var selected = adapters.First(a => a.IsUp);
        foreach (string id in new[]{selected.Id, luids[Guid.Parse(selected.Id)].ToString(), selected.Alias})
        {
            sampler.Sample("Adapter", id, out received, out sent, out active, out status);
            Require(active == 1 && sampler.ReadyCount == 0, "Adapter mode must select one adapter and start a fresh baseline.");
        }
        return new {
            nativeRows = count, rowSize = size, verifiedOffsets = offsets.Count,
            inOctetsOffset = offsets["InOctets"], outOctetsOffset = offsets["OutOctets"],
            adapters = adapters.Length, physical = physical, virtualAdapters = adapters.Length - physical,
            up = up, physicalUp = physicalUp, ethernetWifiUp = ethernetWifiUp, adapterIdFormatsChecked = 3,
            metadataMatched = matched, countersMatched = countersMatched,
            nonzeroReceived = nonzeroReceived, nonzeroSent = nonzeroSent
        };
    }

    private static object Measure(int ticks, Action sample)
    {
        sample();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        int gen0 = GC.CollectionCount(0), gen1 = GC.CollectionCount(1), gen2 = GC.CollectionCount(2);
        var watch = Stopwatch.StartNew();
        for (int i = 0; i < ticks; i++) sample();
        watch.Stop();
        return new {
            ticks = ticks, ms = Math.Round(watch.Elapsed.TotalMilliseconds, 3),
            gen0 = GC.CollectionCount(0) - gen0, gen1 = GC.CollectionCount(1) - gen1, gen2 = GC.CollectionCount(2) - gen2
        };
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
