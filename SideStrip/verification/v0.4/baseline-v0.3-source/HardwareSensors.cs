using System;
using System.Linq;
using LibreHardwareMonitor.Hardware;

internal sealed class HardwareReading
{
    public float? CpuTemperature, GpuLoad, GpuTemperature;
    public string CpuTemperatureStatus, GpuStatus, ActiveGpuId, ActiveGpuName;
    public string[] GpuIds, GpuNames;
}

// Construct, read and dispose on the same worker thread. No control APIs are used.
internal sealed class HardwareSensors : IDisposable
{
    private readonly Computer computer;
    private readonly bool cpuTemperature, gpu;
    private readonly string requestedGpuId;

    public HardwareSensors(bool cpuTemperature, bool gpu, string requestedGpuId)
    {
        this.cpuTemperature = cpuTemperature;
        this.gpu = gpu;
        this.requestedGpuId = requestedGpuId;
        if (!cpuTemperature && !gpu) return;

        // LHM 0.9.6 needs CPU enumeration to discover Intel GPUs.
        // The library opens an existing PawnIO device; it does not install a driver.
        computer = new Computer { IsCpuEnabled = cpuTemperature || gpu, IsGpuEnabled = gpu };
        computer.Open();
    }

    public HardwareReading Read()
    {
        var reading = new HardwareReading
        {
            CpuTemperatureStatus = "已关闭",
            GpuStatus = "已关闭",
            GpuIds = new string[0],
            GpuNames = new string[0]
        };
        if (computer == null) return reading;
        var hardware = computer.Hardware;

        if (cpuTemperature)
        {
            int readableCpus = 0;
            foreach (var cpu in hardware.Where(h => h.HardwareType == HardwareType.Cpu))
            {
                cpu.Update();
                var temperature = FindSensor(cpu, SensorType.Temperature,
                    "CPU Package", "Package", "Core (Tctl/Tdie)", "Core (Tdie)", "Core (Tctl)", "Core Max");
                if (temperature == null) continue;
                readableCpus++;
                if (!reading.CpuTemperature.HasValue || temperature.Value.Value > reading.CpuTemperature.Value)
                {
                    reading.CpuTemperature = temperature.Value;
                    reading.CpuTemperatureStatus = temperature.Name;
                }
            }
            if (readableCpus > 1) reading.CpuTemperatureStatus += "（多颗 CPU 取最高）";
            if (!reading.CpuTemperature.HasValue)
                reading.CpuTemperatureStatus = LibreHardwareMonitor.PawnIo.PawnIo.IsInstalled
                    ? "CPU 温度不可读；PawnIO 已安装，当前会话未提供有效温度"
                    : "CPU 温度不可读；未检测到 PawnIO";
        }

        if (!gpu) return reading;
        var gpus = hardware.Where(h => h.HardwareType == HardwareType.GpuAmd ||
            h.HardwareType == HardwareType.GpuNvidia || h.HardwareType == HardwareType.GpuIntel).ToArray();
        reading.GpuIds = gpus.Select(h => h.Identifier.ToString()).ToArray();
        reading.GpuNames = gpus.Select(h => h.Name).ToArray();

        // Empty selection means the first GPU enumerated by LHM, not a multi-GPU sum.
        // An explicit selection never silently switches to another GPU.
        var active = string.IsNullOrEmpty(requestedGpuId) ? gpus.FirstOrDefault()
            : gpus.FirstOrDefault(h => h.Identifier.ToString() == requestedGpuId);
        if (active == null)
        {
            reading.GpuStatus = string.IsNullOrEmpty(requestedGpuId) ? "未检测到可读取的 GPU" : "所选 GPU 当前不可用";
            return reading;
        }

        active.Update();
        reading.ActiveGpuId = active.Identifier.ToString();
        reading.ActiveGpuName = active.Name;
        var coreLoad = FindSensor(active, SensorType.Load, "GPU Core");
        string loadStatus;
        if (coreLoad != null)
        {
            reading.GpuLoad = coreLoad.Value;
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
            loadStatus = engine == null ? "负载不可读" : "D3D 最忙引擎负载（" + engine.Name + "）";
        }
        var coreTemperature = FindSensor(active, SensorType.Temperature, "GPU Core");
        reading.GpuTemperature = coreTemperature == null ? (float?)null : coreTemperature.Value;
        reading.GpuStatus = loadStatus + "；" + (coreTemperature == null ? "核心温度不可读" : "GPU Core 温度");
        return reading;
    }

    private static ISensor FindSensor(IHardware hardware, SensorType type, params string[] names)
    {
        foreach (string name in names)
        {
            var sensor = hardware.Sensors.FirstOrDefault(s => s.SensorType == type && s.Name == name && HasReading(s));
            if (sensor != null) return sensor;
        }
        return null;
    }

    private static bool HasReading(ISensor sensor)
    {
        return sensor.Value.HasValue && !float.IsNaN(sensor.Value.Value) && !float.IsInfinity(sensor.Value.Value);
    }

    public void Dispose()
    {
        if (computer != null) computer.Close();
    }
}
