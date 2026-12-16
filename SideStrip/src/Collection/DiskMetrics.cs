using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

// Construct, read and dispose on the sampling worker. Uses no polling thread.
internal sealed class DiskMetrics : IDisposable
{
    private const uint MoreData = 0x800007D2;
    private const uint Format = 0x00000200 | 0x00001000 | 0x00008000; // DOUBLE | NOSCALE | NOCAP100
    private IntPtr query;
    private IntPtr readBuffer;
    private int readBufferSize;
    private bool previousSample;
    private string[] cachedSelected;
    private HashSet<string>[] cachedWanted;
    private HashSet<string> cachedWantedInstances;
    private static readonly int FormattedItemStride = Marshal.SizeOf(typeof(FormattedItem));
    private readonly HashSet<string> instances = new HashSet<string>(StringComparer.Ordinal) { "_Total" };
    private readonly Counter[] counters =
    {
        new Counter("read", "读取速度", "读", "Disk Read Bytes/sec", "B/s", 1, true),
        new Counter("write", "写入速度", "写", "Disk Write Bytes/sec", "B/s", 1, true),
        new Counter("read_iops", "读取 IOPS", "读IO", "Disk Reads/sec", "IOPS", 1, true),
        new Counter("write_iops", "写入 IOPS", "写IO", "Disk Writes/sec", "IOPS", 1, true),
        new Counter("queue", "当前队列长度", "队列", "Current Disk Queue Length", "", 1, false),
        new Counter("read_latency", "平均读取延迟", "读延迟", "Avg. Disk sec/Read", "ms", 1000, true),
        new Counter("write_latency", "平均写入延迟", "写延迟", "Avg. Disk sec/Write", "ms", 1000, true),
        new Counter("active", "活动率", "活动", "% Idle Time", "%", 1, true)
    };

    public DiskMetrics()
    {
        uint result = PdhOpenQueryW(null, UIntPtr.Zero, out query);
        if (result != 0) throw new InvalidOperationException("无法打开 Windows 磁盘计数器：" + Code(result));
        foreach (var counter in counters)
            counter.AddStatus = PdhAddEnglishCounterW(query, @"\PhysicalDisk(*)\" + counter.Path,
                UIntPtr.Zero, out counter.Handle);
    }

    public MetricInfo[] Read() { return Read(null, true, true); }

    public MetricInfo[] Read(string[] selected, bool discover, bool settingsOpen)
    {
        bool full = discover || settingsOpen || selected == null;
        HashSet<string>[] wanted = null;
        HashSet<string> wantedInstances = instances;
        if (!full)
        {
            if (cachedSelected == null || !ReferenceEquals(cachedSelected, selected))
            {
                var nextWanted = new HashSet<string>[counters.Length];
                var nextInstances = new HashSet<string>(StringComparer.Ordinal);
                foreach (string id in selected)
                {
                    string diskId = MetricCatalog.LiteNeedsDisk(id) ? MetricCatalog.LiteLegacyId(id) : id;
                    if (!diskId.StartsWith("pdh:disk:", StringComparison.Ordinal)) continue;
                    int separator = diskId.LastIndexOf(':');
                    if (separator <= 9) continue;
                    string counterId = diskId.Substring(separator + 1);
                    for (int index = 0; index < counters.Length; index++)
                    {
                        if (counters[index].Id != counterId) continue;
                        string instance = Uri.UnescapeDataString(diskId.Substring(9, separator - 9));
                        if (nextWanted[index] == null) nextWanted[index] = new HashSet<string>(StringComparer.Ordinal);
                        nextWanted[index].Add(instance);
                        nextInstances.Add(instance);
                        break;
                    }
                }
                cachedSelected = selected;
                cachedWanted = nextWanted;
                cachedWantedInstances = nextInstances;
            }
            wanted = cachedWanted;
            wantedInstances = cachedWantedInstances;
            if (wantedInstances.Count == 0) return new MetricInfo[0];
        }

        uint collected = PdhCollectQueryData(query);
        var values = new Dictionary<string, FormattedValue>[counters.Length];
        var errors = new uint[counters.Length];
        for (int index = 0; index < counters.Length; index++)
        {
            if (!full && wanted[index] == null) continue;
            Counter counter = counters[index];
            if (counter.AddStatus != 0 || collected != 0)
                values[index] = new Dictionary<string, FormattedValue>(StringComparer.Ordinal);
            else
                values[index] = ReadValues(counter.Handle, full ? null : wanted[index], out errors[index]);
            if (full) instances.UnionWith(values[index].Keys);
        }

        var readings = new List<MetricInfo>();
        foreach (string instance in wantedInstances.OrderBy(s => s, StringComparer.Ordinal))
        {
            bool total = instance == "_Total";
            string device = total ? "所有磁盘（Windows 合计）" : "磁盘 " + instance;
            string shortDevice = total ? "磁盘总" : "盘" + instance.Split(' ')[0];
            string deviceId = "pdh:disk:" + Uri.EscapeDataString(instance);
            for (int index = 0; index < counters.Length; index++)
            {
                if (!full && (wanted[index] == null || !wanted[index].Contains(instance))) continue;
                Counter counter = counters[index];
                FormattedValue raw;
                double? value = null;
                string status;
                if (counter.AddStatus != 0) status = "计数器不可用（" + Code(counter.AddStatus) + "）";
                else if (collected != 0) status = "采集失败（" + Code(collected) + "）";
                else if (!previousSample && counter.Delta) status = "等待第二次采样";
                else if (errors[index] != 0) status = "格式化失败（" + Code(errors[index]) + "）";
                else if (!values[index].TryGetValue(instance, out raw)) status = "未检测到该磁盘实例";
                else if (raw.Status != 0 && raw.Status != 1) status = "计数值不可用（" + Code(raw.Status) + "）";
                else if (double.IsNaN(raw.Value) || double.IsInfinity(raw.Value)) status = "计数器返回非有限值";
                else
                {
                    double converted = counter.Id == "active" ? 100 - raw.Value : raw.Value * counter.Scale;
                    if (counter.Id == "active" && (converted < 0 || converted > 100))
                        status = "100 − 空闲率超出 0–100% 范围";
                    else
                    {
                        value = converted;
                        status = "可读";
                    }
                }
                if (counter.Id == "active")
                    status += total
                        ? "；100 − Windows _Total 空闲率，非最忙磁盘/任务管理器总活动率"
                        : "；100 − 此磁盘的 % Idle Time";
                if (counter.Id == "queue") status += "；包含正在处理的请求，瞬时值";
                readings.Add(new MetricInfo
                {
                    Id = deviceId + ":" + counter.Id, Name = counter.Name,
                    ShortName = shortDevice + counter.ShortName, Group = "磁盘", Device = device,
                    DeviceId = deviceId, Unit = counter.Unit, Value = value, Status = status
                });
            }
        }
        previousSample = collected == 0;
        return readings.ToArray();
    }

    private Dictionary<string, FormattedValue> ReadValues(IntPtr counter, HashSet<string> wanted, out uint result)
    {
        var values = new Dictionary<string, FormattedValue>(StringComparer.Ordinal);
        uint bytes = (uint)readBufferSize, count;
        if (readBuffer != IntPtr.Zero && bytes > 0)
        {
            result = PdhGetFormattedCounterArrayW(counter, Format, ref bytes, out count, readBuffer);
            if (result == 0)
            {
                ExtractValues(readBuffer, count, wanted, values);
                return values;
            }
            if (result != MoreData) return values;
        }
        else
        {
            bytes = 0;
            result = PdhGetFormattedCounterArrayW(counter, Format, ref bytes, out count, IntPtr.Zero);
            if (result != MoreData) return values;
        }
        int needed = checked((int)bytes);
        if (readBuffer != IntPtr.Zero) Marshal.FreeHGlobal(readBuffer);
        readBuffer = Marshal.AllocHGlobal(needed);
        readBufferSize = needed;
        result = PdhGetFormattedCounterArrayW(counter, Format, ref bytes, out count, readBuffer);
        if (result == 0) ExtractValues(readBuffer, count, wanted, values);
        return values;
    }

    private static void ExtractValues(IntPtr buffer, uint count, HashSet<string> wanted, Dictionary<string, FormattedValue> values)
    {
        for (int index = 0; index < count; index++)
        {
            var item = Marshal.PtrToStructure<FormattedItem>(IntPtr.Add(buffer, checked(index * FormattedItemStride)));
            string name = Marshal.PtrToStringUni(item.Name);
            if (wanted == null || wanted.Contains(name)) values[name] = item.Value;
        }
    }

    private static string Code(uint result) { return "PDH 0x" + result.ToString("X8"); }

    public void Dispose()
    {
        if (readBuffer != IntPtr.Zero) { Marshal.FreeHGlobal(readBuffer); readBuffer = IntPtr.Zero; readBufferSize = 0; }
        if (query == IntPtr.Zero) return;
        uint result = PdhCloseQuery(query);
        query = IntPtr.Zero;
        if (result != 0) throw new InvalidOperationException("无法关闭 Windows 磁盘计数器：" + Code(result));
    }

    private sealed class Counter
    {
        public readonly string Id, Name, ShortName, Path, Unit;
        public readonly double Scale;
        public readonly bool Delta;
        public IntPtr Handle;
        public uint AddStatus;
        public Counter(string id, string name, string shortName, string path, string unit, double scale, bool delta)
        {
            Id = id; Name = name; ShortName = shortName; Path = path; Unit = unit; Scale = scale; Delta = delta;
        }
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct FormattedValue
    {
        [FieldOffset(0)] public uint Status;
        [FieldOffset(8)] public double Value;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FormattedItem { public IntPtr Name; public FormattedValue Value; }

    [DllImport("pdh.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint PdhOpenQueryW(string dataSource, UIntPtr userData, out IntPtr query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint PdhAddEnglishCounterW(IntPtr query, string path, UIntPtr userData, out IntPtr counter);
    [DllImport("pdh.dll", ExactSpelling = true)]
    private static extern uint PdhCollectQueryData(IntPtr query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint PdhGetFormattedCounterArrayW(IntPtr counter, uint format, ref uint bufferSize, out uint count, IntPtr buffer);
    [DllImport("pdh.dll", ExactSpelling = true)]
    private static extern uint PdhCloseQuery(IntPtr query);
}
