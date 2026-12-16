using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Principal;
using LibreHardwareMonitor.Hardware;
using Microsoft.Win32.SafeHandles;

internal sealed class SensorReading
{
    public string Id, Name, Group, HardwareName, HardwareId, SensorType, Unit, Status, Source;
    public float? Value;
}

internal sealed class HardwareReading
{
    public float? CpuTemperature, GpuLoad, GpuTemperature;
    public string CpuTemperatureStatus, GpuStatus, ActiveGpuId, ActiveGpuName, CpuName, CpuId;
    public string PermissionStatus, CpuTemperatureSource, GpuLoadSource, GpuTemperatureSource;
    public bool CanRequestElevation;
    public string[] GpuIds, GpuNames;
    public SensorReading[] Sensors;
    public string[] EnabledGroups;
}

// Construct, read and dispose on the same worker thread. No control APIs are used.
internal sealed class HardwareSensors : IDisposable
{
    public static readonly string[] AllGroups =
        { "CPU", "GPU", "Memory", "Storage", "Network", "Motherboard", "Cooler", "PSU", "Battery", "PowerMonitor" };
    private readonly Computer computer = new Computer();
    private readonly string requestedGpuId;
    private readonly string permissionStatus;
    private readonly bool canRequestElevation, pawnIoAccessible;
    private static readonly string[] CpuTemperatureNames =
        { "CPU Package", "Package", "Core (Tctl/Tdie)", "Core (Tdie)", "Core (Tctl)", "Core Max" };
    private sealed class SensorMeta
    {
        public string Id, Name, Group, HardwareName, HardwareId, SensorType, Unit, Source;
        public bool DriverFps;
    }

    private readonly Dictionary<ISensor, SensorMeta> sensorCache = new Dictionary<ISensor, SensorMeta>();
    private readonly List<SensorReading> reusableReadings = new List<SensorReading>(64);
    private string cpuName, cpuId;
    private HashSet<string> groups = new HashSet<string>(StringComparer.Ordinal);
    private bool opened;

    public HardwareSensors(bool cpuTemperature, bool gpu, string requestedGpuId)
    {
        this.requestedGpuId = requestedGpuId;
        // Probe once per collector, not once per sample. Opening and closing the
        // device sends no hardware commands and does not change driver settings.
        bool installed = LibreHardwareMonitor.PawnIo.PawnIo.IsInstalled;
        int accessError = 0;
        if (installed)
        {
            using (SafeFileHandle device = CreateFile(@"\\?\GLOBALROOT\Device\PawnIO",
                0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero))
                if (device.IsInvalid) accessError = Marshal.GetLastWin32Error();
        }
        bool administrator;
        using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
            administrator = new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        permissionStatus = DescribePawnIoAccess(installed, accessError, administrator);
        pawnIoAccessible = installed && accessError == 0;
        canRequestElevation = installed && accessError == 5 && !administrator;
        Configure((cpuTemperature ? new[] { "CPU" } : new string[0])
            .Concat(gpu ? new[] { "GPU" } : new string[0]).ToArray());
    }

    // Changing enabled groups closes and reopens Computer: LHM reads the IsXxxEnabled
    // flags only at Open() and creates its driver handles there, so flipping flags on
    // an open Computer would leave unselected hardware attached to its drivers.
    public void Configure(string[] enabledGroups)
    {
        var desired = new HashSet<string>(enabledGroups, StringComparer.Ordinal);
        if (groups.SetEquals(desired) && opened == (desired.Count != 0)) return;
        if (opened) { computer.Close(); opened = false; }
        sensorCache.Clear();
        reusableReadings.Clear();
        bool gpu = desired.Contains("GPU");
        // Close Intel GPUs before closing their CPU discovery dependency.
        if (!gpu) computer.IsGpuEnabled = false;
        computer.IsCpuEnabled = desired.Contains("CPU") || gpu;
        computer.IsGpuEnabled = gpu;
        computer.IsMemoryEnabled = desired.Contains("Memory");
        computer.IsStorageEnabled = desired.Contains("Storage");
        computer.IsNetworkEnabled = desired.Contains("Network");
        computer.IsMotherboardEnabled = desired.Contains("Motherboard");
        computer.IsControllerEnabled = desired.Contains("Cooler");
        computer.IsPsuEnabled = desired.Contains("PSU");
        computer.IsBatteryEnabled = desired.Contains("Battery");
        computer.IsPowerMonitorEnabled = desired.Contains("PowerMonitor");
        if (desired.Count != 0)
        {
            computer.Open();
            opened = true;
        }
        groups = desired;
        foreach (var hardware in computer.Hardware) DisableHistory(hardware);
    }

    // Explicit catalogue refresh only. Restore the selected groups after discovery.
    public HardwareReading Discover()
    {
        cpuName = cpuId = null;
        string[] previous = groups.ToArray();
        try
        {
            Configure(AllGroups);
            return Read();
        }
        finally
        {
            Configure(previous);
            Native.TrimMemory();
        }
    }

    public HardwareReading Read() { return Read(true, true); }

    public HardwareReading Read(bool includeDetails, bool includeAllGpus, HashSet<string> sensorTypes = null)
    {
        var reading = new HardwareReading
        {
            CpuTemperatureStatus = "已关闭",
            GpuStatus = "已关闭",
            PermissionStatus = permissionStatus,
            CanRequestElevation = canRequestElevation,
            CpuName = cpuName,
            CpuId = cpuId,
            GpuIds = new string[0],
            GpuNames = new string[0],
            Sensors = new SensorReading[0],
            EnabledGroups = AllGroups.Where(groups.Contains).ToArray()
        };
        if (!opened || groups.Count == 0) return reading;
        var hardware = computer.Hardware;
        var cpus = hardware.Where(h => h.HardwareType == HardwareType.Cpu).ToArray();
        if (cpus.Length != 0)
        {
            reading.CpuName = cpuName = string.Join("；", cpus.Select(cpu => cpu.Name));
            reading.CpuId = cpuId = string.Join(";", cpus.Select(cpu => cpu.Identifier.ToString()));
        }
        bool sampleGpu = groups.Contains("GPU");
        var gpus = sampleGpu ? hardware.Where(h => GroupFor(h.HardwareType) == "GPU").ToArray() : new IHardware[0];
        // Empty selection means the first GPU enumerated by LHM.
        var active = string.IsNullOrEmpty(requestedGpuId) ? gpus.FirstOrDefault()
            : gpus.FirstOrDefault(h => h.Identifier.ToString() == requestedGpuId);
        foreach (var item in hardware)
        {
            // GPU discovery enables the CPU group, but unselected CPU is not sampled.
            string group = GroupFor(item.HardwareType);
            if (groups.Contains(group) && (group != "GPU" || includeAllGpus || item == active))
                ReadHardware(item, reusableReadings, includeDetails, sensorTypes);
        }
        reading.Sensors = reusableReadings.ToArray();
        reusableReadings.Clear();

        if (groups.Contains("CPU"))
        {
            int readableCpus = 0;
            foreach (var cpu in cpus)
            {
                var temperature = FindSensor(cpu, SensorType.Temperature, CpuTemperatureNames);
                if (temperature == null) continue;
                readableCpus++;
                if (!reading.CpuTemperature.HasValue || temperature.Value.Value > reading.CpuTemperature.Value)
                {
                    reading.CpuTemperature = temperature.Value;
                    reading.CpuTemperatureStatus = temperature.Name;
                    reading.CpuTemperatureSource = includeDetails ? SourceFor(cpu, temperature) : "";
                }
            }
            if (readableCpus > 1) reading.CpuTemperatureStatus += "（多颗 CPU 取最高）";
            if (!reading.CpuTemperature.HasValue)
            {
                if (!pawnIoAccessible) reading.CpuTemperatureStatus = "CPU 温度不可读；" + permissionStatus;
                else if (cpus.Length == 0) reading.CpuTemperatureStatus = "PawnIO 设备可访问；未检测到 CPU 硬件";
                else reading.CpuTemperatureStatus = cpus.Any(cpu => cpu.Sensors.Any(sensor =>
                    sensor.SensorType == SensorType.Temperature && CpuTemperatureNames.Contains(sensor.Name)))
                    ? "PawnIO 设备可访问；CPU 温度传感器尚未返回有效数值"
                    : "PawnIO 设备可访问；采集器未提供受支持的 CPU 汇总温度传感器";
            }
        }

        if (!sampleGpu) return reading;
        if (includeDetails)
        {
            reading.GpuIds = gpus.Select(h => h.Identifier.ToString()).ToArray();
            reading.GpuNames = gpus.Select(h => h.Name).ToArray();
        }

        if (active == null)
        {
            reading.ActiveGpuId = "";
            reading.GpuStatus = string.IsNullOrEmpty(requestedGpuId) ? "未检测到可读取的 GPU" : "所选 GPU 当前不可用";
            return reading;
        }

        reading.ActiveGpuId = active.Identifier.ToString();
        reading.ActiveGpuName = active.Name;
        var coreLoad = FindSensor(active, SensorType.Load, "GPU Core");
        string loadStatus;
        if (coreLoad != null)
        {
            reading.GpuLoad = coreLoad.Value;
            reading.GpuLoadSource = includeDetails ? SourceFor(active, coreLoad) : "";
            loadStatus = "GPU Core 负载";
        }
        else
        {
            // Intel iGPUs can expose only D3D engine loads. Use the busiest engine,
            // explicitly labelled; memory/PCIe loads and multiple GPUs are never summed.
            var engine = active.Sensors.Where(s => s.SensorType == SensorType.Load &&
                s.Name.StartsWith("D3D ", StringComparison.Ordinal) && HasReading(s))
                .OrderByDescending(s => s.Value.Value).FirstOrDefault();
            reading.GpuLoad = engine == null ? (float?)null : engine.Value;
            reading.GpuLoadSource = includeDetails && engine != null ? SourceFor(active, engine) : "";
            loadStatus = engine == null ? "负载不可读" : "D3D 最忙引擎负载（" + engine.Name + "）";
        }
        var coreTemperature = FindSensor(active, SensorType.Temperature, "GPU Core");
        reading.GpuTemperature = coreTemperature == null ? (float?)null : coreTemperature.Value;
        reading.GpuTemperatureSource = includeDetails && coreTemperature != null ? SourceFor(active, coreTemperature) : "";
        reading.GpuStatus = loadStatus + "；" + (coreTemperature == null ? "核心温度不可读" : "GPU Core 温度");
        return reading;
    }

    private static void DisableHistory(IHardware hardware)
    {
        foreach (var sensor in hardware.Sensors)
            if (sensor.ValuesTimeWindow != TimeSpan.Zero) sensor.ValuesTimeWindow = TimeSpan.Zero;
        foreach (var child in hardware.SubHardware) DisableHistory(child);
    }

    private void ReadHardware(IHardware hardware, List<SensorReading> readings, bool includeDetails, HashSet<string> sensorTypes)
    {
        hardware.Update();
        var hwType = hardware.HardwareType;
        string hwId = null;
        string hwGroup = GroupFor(hwType);
        foreach (var sensor in hardware.Sensors)
        {
            // Includes sensors first exposed by this Update. Zero clears LHM's own
            // default one-day history and prevents future history accumulation.
            if (sensor.ValuesTimeWindow != TimeSpan.Zero) sensor.ValuesTimeWindow = TimeSpan.Zero;
            // Summary CPU/GPU readings use the live hardware directly below.
            if (sensorTypes != null && !sensorTypes.Contains(SensorTypeName(sensor.SensorType))) continue;
            SensorMeta meta;
            if (!sensorCache.TryGetValue(sensor, out meta))
            {
                if (hwId == null) hwId = hardware.Identifier.ToString();
                bool isDriverFps = hwType == HardwareType.GpuAmd &&
                    sensor.SensorType == SensorType.Factor && sensor.Name == "Fullscreen FPS";
                string sid = sensor.Identifier.ToString();
                meta = new SensorMeta {
                    Id = sid,
                    Name = sensor.Name,
                    Group = hwGroup,
                    HardwareName = hardware.Name,
                    HardwareId = hwId,
                    SensorType = SensorTypeName(sensor.SensorType),
                    Unit = isDriverFps ? "FPS" : UnitFor(sensor.SensorType),
                    Source = "LibreHardwareMonitor · " + hardware.Name + " · " + sensor.Name + " [" + sid + "]",
                    DriverFps = isDriverFps
                };
                sensorCache[sensor] = meta;
            }
            // AMD initializes this counter to -1 before its first successful read.
            bool readable = HasReading(sensor) && (!meta.DriverFps || sensor.Value.Value >= 0);
            string status = readable ? "可读" : "当前不可读";
            if (!readable && hwType == HardwareType.Cpu && !pawnIoAccessible)
                status += "；" + permissionStatus;
            if (meta.DriverFps) status += "：AMD 驱动全屏计数；0 可能表示未统计，非通用窗口/游戏 FPS";
            readings.Add(new SensorReading
            {
                Id = meta.Id, Name = meta.Name,
                Group = meta.Group,
                HardwareName = meta.HardwareName, HardwareId = meta.HardwareId,
                SensorType = meta.SensorType, Unit = meta.Unit,
                Value = readable ? sensor.Value : null,
                Status = status, Source = includeDetails ? meta.Source : ""
            });
        }
        foreach (var child in hardware.SubHardware) ReadHardware(child, readings, includeDetails, sensorTypes);
    }

    private static string SensorTypeName(SensorType type)
    {
        switch (type)
        {
            case SensorType.Voltage: return "Voltage";
            case SensorType.Current: return "Current";
            case SensorType.Power: return "Power";
            case SensorType.Clock: return "Clock";
            case SensorType.Temperature: return "Temperature";
            case SensorType.Load: return "Load";
            case SensorType.Frequency: return "Frequency";
            case SensorType.Fan: return "Fan";
            case SensorType.Flow: return "Flow";
            case SensorType.Control: return "Control";
            case SensorType.Level: return "Level";
            case SensorType.Factor: return "Factor";
            case SensorType.Data: return "Data";
            case SensorType.SmallData: return "SmallData";
            case SensorType.Throughput: return "Throughput";
            case SensorType.TimeSpan: return "TimeSpan";
            case SensorType.Energy: return "Energy";
            case SensorType.Noise: return "Noise";
            case SensorType.Conductivity: return "Conductivity";
            case SensorType.Humidity: return "Humidity";
            default: return type.ToString();
        }
    }

    private static string SourceFor(IHardware hardware, ISensor sensor)
    {
        return "LibreHardwareMonitor · " + hardware.Name + " · " + sensor.Name + " [" + sensor.Identifier + "]";
    }

    private static string DescribePawnIoAccess(bool installed, int accessError, bool administrator)
    {
        if (!installed) return "未检测到 PawnIO 驱动安装记录";
        if (accessError == 0) return "PawnIO 设备可访问" + (administrator ? "（管理员会话）" : "（普通会话）");
        if (accessError == 5) return "PawnIO 已安装；设备访问被拒绝（Win32 5，" +
            (administrator ? "管理员会话）" : "普通会话；可用管理员权限重新启动后验证）");
        return "PawnIO 已安装；设备无法打开（Win32 " + accessError + "：" + new Win32Exception(accessError).Message + "）";
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFile(string fileName, uint desiredAccess, uint shareMode,
        IntPtr securityAttributes, uint creationDisposition, uint flagsAndAttributes, IntPtr templateFile);

    private static string GroupFor(HardwareType type)
    {
        switch (type)
        {
            case HardwareType.Cpu: return "CPU";
            case HardwareType.GpuAmd:
            case HardwareType.GpuIntel:
            case HardwareType.GpuNvidia: return "GPU";
            case HardwareType.Memory: return "Memory";
            case HardwareType.Storage: return "Storage";
            case HardwareType.Network: return "Network";
            case HardwareType.Motherboard:
            case HardwareType.SuperIO:
            case HardwareType.EmbeddedController: return "Motherboard";
            case HardwareType.Cooler: return "Cooler";
            case HardwareType.Psu: return "PSU";
            case HardwareType.Battery: return "Battery";
            case HardwareType.PowerMonitor: return "PowerMonitor";
            default: throw new ArgumentOutOfRangeException("type");
        }
    }

    private static string UnitFor(SensorType type)
    {
        switch (type)
        {
            case SensorType.Voltage: return "V";
            case SensorType.Current: return "A";
            case SensorType.Power: return "W";
            case SensorType.Clock: return "MHz";
            case SensorType.Temperature: return "°C";
            case SensorType.Load:
            case SensorType.Control:
            case SensorType.Level:
            case SensorType.Humidity: return "%";
            case SensorType.Frequency: return "Hz";
            case SensorType.Fan: return "RPM";
            case SensorType.Flow: return "L/h";
            case SensorType.Factor: return "";
            case SensorType.Data: return "GiB";
            case SensorType.SmallData: return "MiB";
            case SensorType.Throughput: return "B/s";
            case SensorType.TimeSpan: return "s";
            case SensorType.Timing: return "ns";
            case SensorType.Energy: return "mWh";
            case SensorType.Noise: return "dBA";
            case SensorType.Conductivity: return "µS/cm";
            default: throw new ArgumentOutOfRangeException("type");
        }
    }

    private static ISensor FindSensor(IHardware hardware, SensorType type, params string[] names)
    {
        var sensors = hardware.Sensors;
        foreach (string name in names)
            foreach (var sensor in sensors)
                if (sensor.SensorType == type && sensor.Name == name && HasReading(sensor)) return sensor;
        return null;
    }

    private static bool HasReading(ISensor sensor)
    {
        return sensor.Value.HasValue && !float.IsNaN(sensor.Value.Value) && !float.IsInfinity(sensor.Value.Value);
    }

    public void Dispose()
    {
        if (opened) computer.Close();
    }
}
