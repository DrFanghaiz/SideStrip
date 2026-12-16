using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows.Forms;

internal sealed class MetricInfo
{
    public string Id="",Name="",ShortName="",Group="",Device="",DeviceId="",Unit="",Status="",SourceGroup="",Source="";
    public string TextValue="";
    public double? Value;
    public MetricInfo Copy(){return (MetricInfo)MemberwiseClone();}
}

internal static class MetricCatalog
{
    private static readonly HashSet<string> CommonIds=new HashSet<string>(Common().Select(m=>m.Id),StringComparer.Ordinal);
    private static readonly MetricInfo[] LiteDefinitions=BuildLite();
    private static readonly Dictionary<string,MetricInfo> LiteById=LiteDefinitions.ToDictionary(m=>m.Id,StringComparer.Ordinal);
    private static readonly Dictionary<string,LiteBinding> LiteBindingTable=BuildLiteBindings();
    private static readonly Dictionary<string,string> LiteByLegacy=BuildLiteByLegacy();
    private static readonly string[] DefaultLiteIdList={
        "CPU.Load","CPU.Temp","GPU.Load","GPU.Temp","GPU.VRAM","MEM.Load",
        "DISK.Read","DISK.Write","NET.Down","NET.Up","DASH.Uptime"
    };
    private const string LiteUnsupported="当前版本未接入（FPS 需 PresentMon；数据统计需持久化）";
    private static MetricInfo Make(string id,string name,string shortName,string group,string unit)
    {return new MetricInfo{Id=id,Name=name,ShortName=shortName,Group=group,Unit=unit,Status="等待采样"};}
    private static MetricInfo MakeLite(string id,string name,string shortName,string group,string unit,string source,string status="等待采样")
    {return new MetricInfo{Id=id,Name=name,ShortName=shortName,Group=group,Unit=unit,Source=source,Status=status};}
    public static MetricInfo[] Common()
    {
        return new[]{
            Make("cpu.usage","CPU 总使用率","CPU","CPU","%"),Make("system.cpu_coremax","CPU 最高核心负载","CPU峰","CPU","%"),
            Make("cpu.temperature","CPU 封装温度","CPU温","CPU","°C"),
            Make("gpu.usage","GPU 核心使用率（所选显卡）","GPU","GPU","%"),Make("gpu.temperature","GPU 核心温度（所选显卡）","GPU温","GPU","°C"),
            Make("memory.used","已用物理内存","内存","内存","GiB"),Make("memory.available","可用物理内存","可用","内存","GiB"),
            Make("memory.total","物理内存总量","总内存","内存","GiB"),Make("memory.percent","物理内存使用率","内存率","内存","%"),
            Make("memory.commit","系统提交内存","已提交","内存","GiB"),Make("memory.commit_limit","系统提交限制","提交上限","内存","GiB"),
            Make("memory.commit_percent","系统提交使用率","提交率","内存","%"),Make("memory.cache","系统缓存工作集","系统缓存","内存","GiB"),
            Make("memory.kernel_paged","内核分页池","分页池","内存","MiB"),Make("memory.kernel_nonpaged","内核非分页池","非分页池","内存","MiB"),
            Make("network.download","活动 Ethernet/Wi-Fi 下载合计","下载","网络","B/s"),Make("network.upload","活动 Ethernet/Wi-Fi 上传合计","上传","网络","B/s"),
            Make("traffic.daily_up","今日上传合计","日上传","网络","GiB"),Make("traffic.daily_down","今日下载合计","日下载","网络","GiB"),
            Make("system.uptime","系统运行时间（自启动）","已运行","系统","s"),Make("system.processes","系统进程数","进程","系统",""),
            Make("system.threads","系统线程数","线程","系统",""),Make("system.handles","系统句柄数","句柄","系统",""),
            Make("system.logical_processors","逻辑处理器数量","逻辑核","系统",""),
            Make("app.cpu","SideStrip 自身 CPU（整机口径）","本程序CPU","本程序","%"),Make("app.memory","SideStrip 工作集","本程序内存","本程序","MiB"),
            Make("app.private","SideStrip 专用内存","专用内存","本程序","MiB"),
            Make("battery.percent","电池剩余电量","电量","电池","%"),Make("battery.remaining","电池预计剩余时间","续航","电池","s")
        };
    }
    // The fixed LiteMonitor-style catalogue. The logical keys are stable; the
    // old SideStrip ids remain available through Common() for saved settings.
    private static MetricInfo[] BuildLite()
    {
        return new[]{
            MakeLite("DASH.HOST","主机名","主机","DASH","","Windows Environment.MachineName · 当前计算机名"),
            MakeLite("DASH.Time","当前时间","时间","DASH","","本机当前时间 · HH:mm:ss"),
            MakeLite("DASH.Uptime","运行时间","运行","DASH","s","Windows GetTickCount64 · 自启动时间"),
            MakeLite("DASH.IP","内网 IP","IP","DASH","","Windows 网络接口 · 第一块活动 IPv4"),

            MakeLite("CPU.Load","CPU 使用率","CPU","CPU","%","Windows GetSystemTimes · 整机时间差分"),
            MakeLite("CPU.CoreMax","最高核负载","CPU峰","CPU","%","LibreHardwareMonitor · CPU Core Max/各核负载最大值"),
            MakeLite("CPU.Temp","CPU 温度","CPU温","CPU","°C","LibreHardwareMonitor · CPU 封装/控制温度候选"),
            MakeLite("CPU.Clock","CPU 频率","CPU频","CPU","MHz","LibreHardwareMonitor · CPU Clock 传感器（第一项）"),
            MakeLite("CPU.Power","CPU 功耗","CPU功","CPU","W","LibreHardwareMonitor · CPU Package/Cores Power（第一项）"),
            MakeLite("CPU.Voltage","CPU 电压","CPU压","CPU","V","LibreHardwareMonitor · CPU Core/VID Voltage（第一项）"),
            MakeLite("CPU.Fan","CPU 风扇","CPU扇","CPU","RPM","LibreHardwareMonitor · CPU/主板 Fan 传感器（第一项）"),
            MakeLite("CPU.Pump","CPU 水泵","CPU泵","CPU","RPM","LibreHardwareMonitor · Pump/Water/AIO Fan 传感器（第一项）"),

            MakeLite("GPU.Load","GPU 使用率","GPU","GPU","%","LibreHardwareMonitor · 所选显卡核心负载"),
            MakeLite("GPU.Temp","GPU 温度","GPU温","GPU","°C","LibreHardwareMonitor · 所选显卡核心温度"),
            MakeLite("GPU.Clock","GPU 频率","GPU频","GPU","MHz","LibreHardwareMonitor · GPU Core Clock 传感器（第一项）"),
            MakeLite("GPU.Power","GPU 功耗","GPU功","GPU","W","LibreHardwareMonitor · GPU Package/Board Power（第一项）"),
            MakeLite("GPU.Voltage","GPU 电压","GPU压","GPU","V","LibreHardwareMonitor · GPU Core/GPU Voltage 传感器（第一项）"),
            MakeLite("GPU.Fan","GPU 风扇","GPU扇","GPU","RPM","LibreHardwareMonitor · GPU Fan 传感器（第一项）"),
            MakeLite("GPU.VRAM","显存占用","显存","GPU","GiB","LibreHardwareMonitor · GPU 已用显存传感器（第一项）"),

            MakeLite("MEM.Load","内存占用","内存","HOST","%","Windows GlobalMemoryStatusEx · 物理内存使用率"),
            MakeLite("FPS","实时帧率","FPS","HOST","FPS","AMD 驱动全屏帧率计数（仅全屏应用统计；窗口/游戏需 PresentMon）"),
            MakeLite("MOBO.Temp","主板温度","主板","HOST","°C","LibreHardwareMonitor · 主板温度传感器（第一项）"),
            MakeLite("DISK.Temp","磁盘温度","盘温","HOST","°C","LibreHardwareMonitor · Storage 温度传感器（第一项）"),
            MakeLite("CASE.Fan","机箱风扇","机箱","HOST","RPM","LibreHardwareMonitor · 机箱/主板风扇传感器（第一项）"),

            MakeLite("BAT.Percent","电池电量","电量","BAT","%","Windows PowerStatus · 电池剩余电量"),
            MakeLite("BAT.Power","电池功耗","电功","BAT","W","LibreHardwareMonitor · Battery Power 传感器（第一项）"),
            MakeLite("BAT.Voltage","电池电压","电压","BAT","V","LibreHardwareMonitor · Battery Voltage 传感器（第一项）"),
            MakeLite("BAT.Current","电池电流","电流","BAT","A","LibreHardwareMonitor · Battery Current 传感器（第一项）"),

            MakeLite("DISK.Read","磁盘读取","盘读","DISK","B/s","Windows PDH · PhysicalDisk(_Total) Disk Read Bytes/sec"),
            MakeLite("DISK.Write","磁盘写入","盘写","DISK","B/s","Windows PDH · PhysicalDisk(_Total) Disk Write Bytes/sec"),

            MakeLite("NET.Up","上传","上传","NET","B/s","Windows 网卡字节计数差分 · 活动 Ethernet/Wi-Fi 上传"),
            MakeLite("NET.Down","下载","下载","NET","B/s","Windows 网卡字节计数差分 · 活动 Ethernet/Wi-Fi 下载"),

            MakeLite("DATA.DayUp","今日上传","日上传","DATA","GiB","活动网卡字节计数按本地日期累计，跨日归零，落盘于 traffic.json"),
            MakeLite("DATA.DayDown","今日下载","日下载","DATA","GiB","活动网卡字节计数按本地日期累计，跨日归零，落盘于 traffic.json")
        };
    }
    public static MetricInfo[] LiteItems()
    {
        var result=new MetricInfo[LiteDefinitions.Length];
        for(int i=0;i<LiteDefinitions.Length;i++)result[i]=LiteDefinitions[i].Copy();
        return result;
    }
    public static bool IsLite(string id){return LiteById.ContainsKey(id);}
    public static string LiteLegacyId(string id)
    {
        LiteBinding binding;
        return LiteBindingTable.TryGetValue(id,out binding)?binding.LegacyId:"";
    }
    public static string LiteIdForLegacy(string id)
    {
        string lite;
        return id!=null&&LiteByLegacy.TryGetValue(id,out lite)?lite:null;
    }
    public static bool LiteIsUnsupported(string id)
    {
        var definition=LiteDefinitions.FirstOrDefault(m=>m.Id==id);
        return definition!=null&&definition.Status==LiteUnsupported;
    }
    public static string[] DefaultLiteIds(){return (string[])DefaultLiteIdList.Clone();}
    public static string[] LiteGroups(string id)
    {
        LiteBinding binding;
        return LiteBindingTable.TryGetValue(id,out binding)&&binding.Groups!=null?binding.Groups:new string[0];
    }
    public static HashSet<string> SelectedSensorTypes(string[] ids)
    {
        var types=new HashSet<string>(StringComparer.Ordinal);
        foreach(string id in ids)
        {
            LiteBinding binding;
            if(LiteBindingTable.TryGetValue(id,out binding))types.UnionWith(binding.SensorTypes);
        }
        return types;
    }
    public static bool LiteNeedsDisk(string id)
    {
        LiteBinding binding;
        return LiteBindingTable.TryGetValue(id,out binding)&&binding.NeedsDisk;
    }
    public static MetricInfo ResolveLite(MetricInfo definition,IDictionary<string,MetricInfo> values,HardwareReading devices)
    {
        var item=definition.Copy();item.TextValue="";
        LiteBinding binding;
        if(!LiteBindingTable.TryGetValue(definition.Id,out binding))
        {item.Value=null;item.Status="当前设备未提供";return item;}
        if(binding.Special=="host")
        {
            item.TextValue=Environment.MachineName;item.Status="可读";return item;
        }
        if(binding.Special=="time")
        {
            item.TextValue=DateTime.Now.ToString("HH:mm:ss",CultureInfo.InvariantCulture);item.Status="可读";return item;
        }
        if(binding.Special=="ip")
        {
            string address=NetworkSampler.FirstActiveIPv4();
            if(address.Length==0){item.Value=null;item.Status="未检测到活动 IPv4";}
            else{item.TextValue=address;item.Status="可读";}
            return item;
        }
        if(binding.Special=="unsupported")
        {
            item.Value=null;item.Status=LiteUnsupported;return item;
        }
        if(binding.Special=="coremax")
        {
            double? peak=null;
            if(devices!=null&&devices.Sensors!=null)
                foreach(var core in devices.Sensors)
                {
                    if(!string.Equals(core.Group,"CPU",StringComparison.Ordinal))continue;
                    if(!string.Equals(core.SensorType,"Load",StringComparison.Ordinal))continue;
                    if(!core.Value.HasValue)continue;
                    if(!peak.HasValue||core.Value.Value>peak.Value)peak=core.Value;
                }
            item.Value=peak;item.Status=peak.HasValue?"可读":"当前设备未提供";
            item.Source=definition.Source;return item;
        }
        if(binding.LegacyId.Length!=0)
        {
            MetricInfo source;
            if(values!=null&&values.TryGetValue(binding.LegacyId,out source))
            {
                item.Value=source.Value;
                item.Status=string.IsNullOrEmpty(source.Status)?"当前不可读":source.Status;
                item.Device=source.Device??"";item.DeviceId=source.DeviceId??"";
                item.Source=string.IsNullOrEmpty(source.Source)?definition.Source:source.Source;
            }
            else{item.Value=null;item.Status="当前设备未提供";}
            return item;
        }
        SensorReading sensor=FindLiteSensor(binding,devices);
        if(sensor==null){item.Value=null;item.Status="当前设备未提供";return item;}
        double? value=sensor.Value.HasValue?(double?)sensor.Value.Value:null;
        string sensorUnit=sensor.Unit??"";
        if(binding.MemoryToGiB)
        {
            if(sensorUnit=="MiB"&&value.HasValue)value/=1024.0;
            item.Unit=sensorUnit=="MiB"||sensorUnit=="GiB"?"GiB":sensorUnit;
        }
        item.Value=value;
        item.Status=string.IsNullOrEmpty(sensor.Status)?"当前不可读":sensor.Status;
        item.Device=sensor.HardwareName??"";item.DeviceId=sensor.HardwareId??"";
        item.Source=string.IsNullOrEmpty(sensor.Source)?definition.Source:sensor.Source;
        return item;
    }
    public static void ResolveLiteItems(Dictionary<string,MetricInfo> items,HardwareReading devices,string[] selected)
    {
        if(selected==null)
        {
            foreach(var lite in LiteDefinitions)items[lite.Id]=ResolveLite(lite,items,devices);
            return;
        }
        foreach(string id in selected)
        {
            MetricInfo lite;
            if(LiteById.TryGetValue(id,out lite))items[id]=ResolveLite(lite,items,devices);
        }
    }
    private static SensorReading FindLiteSensor(LiteBinding binding,HardwareReading devices)
    {
        if(devices==null||devices.Sensors==null)return null;
        SensorReading named=null,readable=null,fallback=null;
        int namedRank=int.MaxValue,readableRank=int.MaxValue;
        foreach(var sensor in devices.Sensors)
        {
            if(Array.IndexOf(binding.Groups,sensor.Group)<0||
                (binding.SensorTypes.Length!=0&&Array.IndexOf(binding.SensorTypes,sensor.SensorType)<0))continue;
            if(sensor.Group=="GPU"&&devices.ActiveGpuId!=null&&sensor.HardwareId!=devices.ActiveGpuId)continue;
            string sensorName=sensor.Name??"";
            bool excluded=false;
            foreach(string term in binding.Exclude)
                if(sensorName.IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0){excluded=true;break;}
            if(excluded)continue;

            for(int i=0;i<binding.Names.Length;i++)
            {
                string name=binding.Names[i];
                bool matches=binding.NameContains?sensorName.IndexOf(name,StringComparison.OrdinalIgnoreCase)>=0:
                    string.Equals(sensorName,name,StringComparison.OrdinalIgnoreCase);
                if(!matches)continue;
                if(i<namedRank){named=sensor;namedRank=i;}
                if(sensor.Value.HasValue&&i<readableRank){readable=sensor;readableRank=i;}
                break;
            }
            if(readableRank==0)return readable;
            if(binding.Fallback&&sensorName.IndexOf(binding.FallbackContains,StringComparison.OrdinalIgnoreCase)>=0&&
                (fallback==null||(!fallback.Value.HasValue&&sensor.Value.HasValue)))
                fallback=sensor;
        }
        return readable??named??fallback;
    }
    private static Dictionary<string,LiteBinding> BuildLiteBindings()
    {
        var map=new Dictionary<string,LiteBinding>(StringComparer.Ordinal);
        map["DASH.HOST"]=new LiteBinding{Special="host"};
        map["DASH.Time"]=new LiteBinding{Special="time"};
        map["DASH.Uptime"]=new LiteBinding{LegacyId="system.uptime"};
        map["DASH.IP"]=new LiteBinding{Special="ip"};
        map["CPU.Load"]=new LiteBinding{LegacyId="cpu.usage"};
        map["CPU.Temp"]=new LiteBinding{LegacyId="cpu.temperature",Groups=new[]{"CPU"}};
        map["CPU.CoreMax"]=new LiteBinding{Special="coremax",Groups=new[]{"CPU"},SensorTypes=new[]{"Load"}};
        map["CPU.Clock"]=new LiteBinding{Groups=new[]{"CPU"},SensorTypes=new[]{"Clock"},Names=new[]{"CPU Core #1","Core #1","CPU Core"}};
        map["CPU.Power"]=new LiteBinding{Groups=new[]{"CPU"},SensorTypes=new[]{"Power"},Names=new[]{"Package","CPU Package","Cores"}};
        map["CPU.Voltage"]=new LiteBinding{Groups=new[]{"CPU"},SensorTypes=new[]{"Voltage"},Names=new[]{"Core","CPU Core","Vcore","VID"}};
        map["CPU.Fan"]=new LiteBinding{Groups=new[]{"CPU","Motherboard","Cooler"},SensorTypes=new[]{"Fan"},Names=new[]{"CPU"},NameContains=true,Exclude=new[]{"Pump","Water","AIO"}};
        map["CPU.Pump"]=new LiteBinding{Groups=new[]{"Motherboard","Cooler","CPU"},SensorTypes=new[]{"Fan"},Names=new[]{"Pump","Water","AIO"},NameContains=true,Fallback=false};
        map["GPU.Load"]=new LiteBinding{LegacyId="gpu.usage",Groups=new[]{"GPU"}};
        map["GPU.Temp"]=new LiteBinding{LegacyId="gpu.temperature",Groups=new[]{"GPU"}};
        map["GPU.Clock"]=new LiteBinding{Groups=new[]{"GPU"},SensorTypes=new[]{"Clock"},Names=new[]{"GPU Core Clock","GPU Core","Core Clock"}};
        map["GPU.Power"]=new LiteBinding{Groups=new[]{"GPU"},SensorTypes=new[]{"Power"},Names=new[]{"GPU Package Power","GPU Package","Board Power","Package Power","GPU Total Power","GPU Power","Package"}};
        map["GPU.Voltage"]=new LiteBinding{Groups=new[]{"GPU"},SensorTypes=new[]{"Voltage"},Names=new[]{"GPU Core","GPU Voltage","Core Voltage","GPU Core Voltage"}};
        map["GPU.Fan"]=new LiteBinding{Groups=new[]{"GPU"},SensorTypes=new[]{"Fan"},Names=new[]{"GPU Fan"}};
        map["GPU.VRAM"]=new LiteBinding{Groups=new[]{"GPU"},SensorTypes=new[]{"SmallData","Data"},Names=new[]{"GPU Memory Used","D3D Dedicated Memory Used"},FallbackContains="Memory Used",Exclude=new[]{"Total","Free"},MemoryToGiB=true};
        map["MEM.Load"]=new LiteBinding{LegacyId="memory.percent"};
        map["FPS"]=new LiteBinding{Groups=new[]{"GPU"},SensorTypes=new[]{"Factor"},Names=new[]{"Fullscreen FPS"}};
        map["MOBO.Temp"]=new LiteBinding{Groups=new[]{"Motherboard"},SensorTypes=new[]{"Temperature"},Names=new[]{"System","Motherboard","Chipset","PCH"}};
        map["DISK.Temp"]=new LiteBinding{Groups=new[]{"Storage"},SensorTypes=new[]{"Temperature"},Names=new[]{"Temperature","Drive Temperature"}};
        map["CASE.Fan"]=new LiteBinding{Groups=new[]{"Motherboard","Cooler"},SensorTypes=new[]{"Fan"},Names=new[]{"Chassis","Case","System","Rear"},NameContains=true,Exclude=new[]{"CPU","Pump"}};
        map["BAT.Percent"]=new LiteBinding{LegacyId="battery.percent"};
        map["BAT.Power"]=new LiteBinding{Groups=new[]{"Battery"},SensorTypes=new[]{"Power"}};
        map["BAT.Voltage"]=new LiteBinding{Groups=new[]{"Battery"},SensorTypes=new[]{"Voltage"}};
        map["BAT.Current"]=new LiteBinding{Groups=new[]{"Battery"},SensorTypes=new[]{"Current"}};
        map["DISK.Read"]=new LiteBinding{LegacyId="pdh:disk:_Total:read",NeedsDisk=true};
        map["DISK.Write"]=new LiteBinding{LegacyId="pdh:disk:_Total:write",NeedsDisk=true};
        map["NET.Up"]=new LiteBinding{LegacyId="network.upload"};
        map["NET.Down"]=new LiteBinding{LegacyId="network.download"};
        map["DATA.DayUp"]=new LiteBinding{LegacyId="traffic.daily_up"};
        map["DATA.DayDown"]=new LiteBinding{LegacyId="traffic.daily_down"};
        return map;
    }
    private static Dictionary<string,string> BuildLiteByLegacy()
    {
        var map=new Dictionary<string,string>(StringComparer.Ordinal);
        foreach(var entry in LiteBindingTable)
            if(entry.Value.LegacyId.Length!=0)map[entry.Value.LegacyId]=entry.Key;
        return map;
    }
    private sealed class LiteBinding
    {
        public string LegacyId="",Special="",FallbackContains="";
        public string[] Groups=new string[0],SensorTypes=new string[0],Names=new string[0],Exclude=new string[0];
        public bool NameContains,NeedsDisk,MemoryToGiB,Fallback=true;
    }
    public static MetricInfo Unknown(string id)
    {return new MetricInfo{Id=id,Name=id,ShortName="未找到指标",Group="暂不可用",Status="设备未检测到或尚未刷新指标库"};}
    private struct SensorDupKey : IEquatable<SensorDupKey>
    {
        public readonly string HardwareId, Name, Unit;
        public SensorDupKey(string h, string n, string u) { HardwareId = h; Name = n; Unit = u; }
        public bool Equals(SensorDupKey o) { return HardwareId == o.HardwareId && Name == o.Name && Unit == o.Unit; }
        public override bool Equals(object obj) { return obj is SensorDupKey && Equals((SensorDupKey)obj); }
        public override int GetHashCode()
        {
            unchecked
            {
                int h = HardwareId == null ? 0 : HardwareId.GetHashCode();
                h = (h * 397) ^ (Name == null ? 0 : Name.GetHashCode());
                return (h * 397) ^ (Unit == null ? 0 : Unit.GetHashCode());
            }
        }
    }

    public static MetricInfo[] Hardware(HardwareReading reading)
    {
        var sensors = reading.Sensors;
        var groupHardwareIds=new Dictionary<string,HashSet<string>>(StringComparer.Ordinal);
        var firstSeen=new Dictionary<SensorDupKey,string>(sensors.Length);
        Dictionary<SensorDupKey,List<string>> duplicateIds=null;
        for(int i=0;i<sensors.Length;i++)
        {
            var sensor=sensors[i];
            HashSet<string> hardwareIds;
            if(!groupHardwareIds.TryGetValue(sensor.Group,out hardwareIds))
                groupHardwareIds.Add(sensor.Group,hardwareIds=new HashSet<string>(StringComparer.Ordinal));
            hardwareIds.Add(sensor.HardwareId);
            var key=new SensorDupKey(sensor.HardwareId,sensor.Name,sensor.Unit);
            string firstId;
            if(!firstSeen.TryGetValue(key,out firstId))
                firstSeen.Add(key,sensor.Id);
            else
            {
                if(duplicateIds==null)duplicateIds=new Dictionary<SensorDupKey,List<string>>();
                List<string> ids;
                if(!duplicateIds.TryGetValue(key,out ids))
                {
                    ids=new List<string>(4){firstId};
                    duplicateIds.Add(key,ids);
                }
                ids.Add(sensor.Id);
            }
        }

        Dictionary<string,Dictionary<string,int>> hardwareRanks=null;
        foreach(var group in groupHardwareIds)
        {
            if(group.Value.Count==1&&group.Key!="Network")continue;
            if(hardwareRanks==null)hardwareRanks=new Dictionary<string,Dictionary<string,int>>(StringComparer.Ordinal);
            var sorted=new string[group.Value.Count];
            group.Value.CopyTo(sorted);
            Array.Sort(sorted,StringComparer.Ordinal);
            var ranks=new Dictionary<string,int>(sorted.Length,StringComparer.Ordinal);
            for(int i=0;i<sorted.Length;i++)ranks.Add(sorted[i],i+1);
            hardwareRanks.Add(group.Key,ranks);
        }
        Dictionary<SensorDupKey,Dictionary<string,int>> duplicateRanks=null;
        if(duplicateIds!=null)
        {
            duplicateRanks=new Dictionary<SensorDupKey,Dictionary<string,int>>(duplicateIds.Count);
            foreach(var entry in duplicateIds)
            {
                entry.Value.Sort(StringComparer.Ordinal);
                var ranks=new Dictionary<string,int>(entry.Value.Count,StringComparer.Ordinal);
                for(int i=0;i<entry.Value.Count;i++)
                    if(!ranks.ContainsKey(entry.Value[i]))ranks.Add(entry.Value[i],i+1);
                duplicateRanks.Add(entry.Key,ranks);
            }
        }

        var result=new MetricInfo[sensors.Length];
        for(int i=0;i<sensors.Length;i++)
        {
            var sensor=sensors[i];
            string group=GroupName(sensor.Group);
            string prefix=sensor.Group=="CPU"?"CPU":sensor.Group=="GPU"?"GPU":sensor.Group=="Storage"?"盘":"";
            string shortName=CompactName(sensor.Name);
            if(prefix.Length!=0&&!shortName.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))shortName=prefix+" "+shortName;
            Dictionary<string,int> ranks;
            if(hardwareRanks!=null&&hardwareRanks.TryGetValue(sensor.Group,out ranks))
            {
                string family=sensor.Group=="Network"?"网":sensor.Group=="Storage"?"盘":group;
                string detail=shortName.StartsWith(family,StringComparison.Ordinal)?shortName.Substring(family.Length).TrimStart():" "+shortName;
                shortName=family+ranks[sensor.HardwareId]+detail;
            }
            if(duplicateRanks!=null&&duplicateRanks.TryGetValue(new SensorDupKey(sensor.HardwareId,sensor.Name,sensor.Unit),out ranks))
                shortName+=ranks[sensor.Id].ToString(CultureInfo.InvariantCulture);
            result[i]=new MetricInfo{Id="lhm:"+sensor.Id,Name=sensor.Name,ShortName=shortName,Group=group,Device=sensor.HardwareName,
                DeviceId=sensor.HardwareId,Unit=sensor.Unit,Value=sensor.Value.HasValue?(double?)sensor.Value.Value:null,
                Status=sensor.Status,SourceGroup=sensor.Group,Source=sensor.Source};
        }
        return result;
    }
    private static readonly Regex CoreName=new Regex(@"^CPU Core #(\d+)(?: Thread #(\d+)|( Distance to TjMax))?$",RegexOptions.Compiled);
    private static readonly Regex EngineName=new Regex(@"^D3D (Compute|Security|Timer|True Audio|Video JPEG|Video Decode|Video Codec) (\d+)$",RegexOptions.Compiled);
    private static readonly Regex ReserveDigits=new Regex(@"\d+(?:\.\d+)?",RegexOptions.Compiled);
    private static readonly object CompactNameGate=new object();
    private static readonly Dictionary<string,string> CompactNameCache=new Dictionary<string,string>(128,StringComparer.Ordinal);

    private static string CompactName(string name)
    {
        if(string.IsNullOrEmpty(name))return "";
        lock(CompactNameGate)
        {
            string cached;
            if(CompactNameCache.TryGetValue(name,out cached))return cached;
        }
        string computed=ComputeCompactName(name);
        lock(CompactNameGate)
        {
            if(CompactNameCache.Count>=512)CompactNameCache.Clear();
            CompactNameCache[name]=computed;
        }
        return computed;
    }

    private static string ComputeCompactName(string name)
    {
        var core=CoreName.Match(name);
        if(core.Success)return "CPU核"+core.Groups[1].Value+(core.Groups[2].Success?"线程"+core.Groups[2].Value:core.Groups[3].Success?"距温限":"");
        var engine=EngineName.Match(name);
        if(engine.Success)
        {
            string kind=engine.Groups[1].Value;
            string label=kind=="Compute"?"计算":kind=="Security"?"安全":kind=="Timer"?"计时":kind=="True Audio"?"音频":
                kind=="Video JPEG"?"JPEG":kind=="Video Decode"?"解码":"编解码";
            return "GPU"+label+engine.Groups[2].Value;
        }
        switch(name)
        {
            case "CPU Total":return "CPU总负载";
            case "CPU Core Max":return "CPU最高负载";
            case "Core Max":return "CPU最高温";
            case "Core Average":return "CPU均温";
            case "CPU Package":return "CPU封装";
            case "CPU Cores":return "CPU核心";
            case "CPU Memory":return "CPU内存";
            case "CPU Platform":return "CPU平台";
            case "GPU Memory Total":return "GPU显存总量";
            case "GPU Memory Used":return "GPU显存已用";
            case "GPU Memory Free":return "GPU显存空闲";
            case "D3D Dedicated Memory Total":return "GPU专用总量";
            case "D3D Dedicated Memory Used":return "GPU专用已用";
            case "D3D Dedicated Memory Free":return "GPU专用空闲";
            case "D3D Shared Memory Total":return "GPU共享总量";
            case "D3D Shared Memory Used":return "GPU共享已用";
            case "D3D Shared Memory Free":return "GPU共享空闲";
            case "D3D 3D":return "GPU3D";
            case "D3D Copy":return "GPU复制";
            case "D3D High Priority Compute":return "GPU高优计算";
            case "D3D High Priority 3D":return "GPU高优3D";
            case "Fullscreen FPS":return "GPU全屏FPS";
            case "GPU Package":return "GPU封装";
            case "GPU Core":return "GPU核心";
            case "GPU SoC":return "GPU SoC";
            case "GPU Memory":return "GPU显存";
            case "GPU VR VDDC":return "GPU VDDC";
            case "GPU Hot Spot":return "GPU热点";
            case "GPU Fan":return "GPU风扇";
            case "Memory":return "内存率";
            case "Memory Available":return "内存可用";
            case "Memory Used":return "内存已用";
            case "Data Uploaded":return "网累计上传";
            case "Data Downloaded":return "网累计下载";
            case "Upload Speed":return "网上传";
            case "Download Speed":return "网下载";
            case "Network Utilization":return "网占用";
            default:return name;
        }
    }
    public static string GroupName(string name)
    {
        switch(name){case "Memory":return "内存";case "Storage":return "磁盘";case "Network":return "网络";case "Motherboard":return "主板";
            case "Cooler":return "散热";case "PSU":return "电源";case "Battery":return "电池";case "PowerMonitor":return "功率监测";default:return name;}
    }
    public static string DisplayName(MetricInfo metric,MetricStyle style)
    {return string.IsNullOrWhiteSpace(style.Label)?metric.ShortName:style.Label.Trim();}
    public static string SourceOf(MetricInfo metric)
    {
        if(metric.Group=="暂不可用")return "设备未发现；保留指标 ID："+metric.Id;
        if(!string.IsNullOrEmpty(metric.Source))return metric.Source;
        string id=metric.Id;
        if(id.StartsWith("lhm:",StringComparison.Ordinal))return "LibreHardwareMonitor · "+id.Substring(4);
        if(id.StartsWith("pdh:",StringComparison.Ordinal))return "Windows PDH · "+id.Substring(4);
        if(id.StartsWith("volume:",StringComparison.Ordinal))return "Windows DriveInfo · "+metric.Device+" · 当前用户可用空间";
        if(!CommonIds.Contains(id))return "来源未识别；指标 ID："+id;
        if(id=="cpu.usage")return "Windows GetSystemTimes · 整机时间差分";
        if(id=="system.cpu_coremax")return "LibreHardwareMonitor · CPU 各核心负载的最大值";
        if(id=="cpu.temperature")return "LibreHardwareMonitor · CPU 封装/控制温度候选；尚无有效读数";
        if(id.StartsWith("gpu.",StringComparison.Ordinal))return "LibreHardwareMonitor · 所选显卡 · 尚无匹配传感器";
        if(id.StartsWith("network.",StringComparison.Ordinal))return "Windows 网卡字节计数差分 · 活动 Ethernet/Wi-Fi 合计";
        if(id.StartsWith("app.",StringComparison.Ordinal))return "Windows Process · 当前 SideStrip 进程";
        if(id.StartsWith("battery.",StringComparison.Ordinal))return "Windows PowerStatus · 系统电源状态";
        if(id=="system.uptime")return "Windows GetTickCount64 · 自启动时间";
        if(id=="system.logical_processors")return "Windows Environment.ProcessorCount";
        if(id=="memory.used"||id=="memory.available"||id=="memory.total"||id=="memory.percent")return "Windows GlobalMemoryStatusEx · 物理内存";
        if(id.StartsWith("memory.",StringComparison.Ordinal)||id.StartsWith("system.",StringComparison.Ordinal))return "Windows GetPerformanceInfo";
        return "设备未发现；保留指标 ID："+id;
    }
    private static readonly string[] DecimalFormats = { "0", "0.0", "0.00" };
    public static string Format(MetricInfo metric) { return Format(metric,new MetricStyle()); }
    public static string Format(MetricInfo metric,MetricStyle style)
    {
        if(!string.IsNullOrEmpty(metric.TextValue))return metric.TextValue;
        if(!metric.Value.HasValue)return "—";
        double value=metric.Value.Value;string unit=metric.Unit,number;
        if(unit=="s")
        {
            var span=TimeSpan.FromSeconds(Math.Max(0,value));
            return span.TotalDays>=1?((int)span.TotalDays)+"d "+span.Hours+"h":span.TotalHours>=1?((int)span.TotalHours)+"h "+span.Minutes+"m":span.Minutes+"m "+span.Seconds+"s";
        }
        if(unit=="B/s")
        {if(Math.Abs(value)>=1073741824){value/=1073741824;unit="GiB/s";}else if(Math.Abs(value)>=1048576){value/=1048576;unit="MiB/s";}else{value/=1024;unit="KiB/s";}}
        else if(unit=="MHz"&&Math.Abs(value)>=1000){value/=1000;unit="GHz";}
        if(style.Decimals>=0)number=value.ToString(style.Decimals<DecimalFormats.Length?DecimalFormats[style.Decimals]:"0."+new string('0',style.Decimals),CultureInfo.InvariantCulture);
        else if(metric.Id=="app.cpu"&&unit=="%")number=value.ToString("0.0",CultureInfo.InvariantCulture);
        else if(unit=="%"||unit=="°C"||unit=="RPM"||unit=="FPS"||unit=="")number=value.ToString("0",CultureInfo.InvariantCulture);
        else number=value.ToString(unit=="V"||unit=="GHz"?"0.00":"0.0",CultureInfo.InvariantCulture);
        if(number.Length>8)number=value.ToString("0.##E+0",CultureInfo.InvariantCulture);
        return number+(unit==""?"":unit=="%"||unit=="°C"?unit:" "+unit);
    }
    public static void SplitValue(string text,out string number,out string unit)
    {
        number=text;unit="";
        if(string.IsNullOrEmpty(text)||text=="—")return;
        // Clock text (HH:mm:ss) must stay one value, not split at the first colon.
        if(text.IndexOf(':')>=0)return;
        int index=0;
        while(index<text.Length&&(char.IsDigit(text[index])||text[index]=='-'||text[index]=='−'||text[index]=='.'||text[index]==','))index++;
        if(index==0)return;
        number=text.Substring(0,index);
        unit=text.Substring(index).Trim();
    }
    public static string Reserve(MetricInfo metric)
    {
        if(metric.Id=="DASH.HOST")return "DESKTOP-123456";
        if(metric.Id=="DASH.IP")return "255.255.255.255";
        if(metric.Id=="DASH.Time")return "23:59:59";
        if(!string.IsNullOrEmpty(metric.TextValue))return metric.TextValue;
        switch(metric.Unit){case "%":return metric.Id=="app.cpu"?"100.0%":"100%";case "°C":return "−100°C";case "B/s":return "1023.9 MiB/s";
            case "s":return "999d 23h";case "MHz":return "999.9 MHz";case "GiB":return "99999.9 GiB";case "MiB":return "99999.9 MiB";
            case "V":return "999.00 V";case "RPM":return "99999 RPM";case "FPS":return "9999 FPS";case "":return "99999999";default:return "99999.9 "+metric.Unit;}
    }
    public static string Reserve(MetricInfo metric,MetricStyle style)
    {
        return ApplyReservePrecision(Reserve(metric),metric.Unit,style);
    }
    // Compact everyday slot reservations for the live capsule strip; readings wider
    // than these expand their slot on demand without truncating values.
    public static string StripReserve(MetricInfo metric)
    {
        if(metric.Id=="DASH.HOST")return "DESKTOP-123456";
        if(metric.Id=="DASH.IP")return "255.255.255.255";
        if(metric.Id=="DASH.Time")return "23:59:59";
        if(!string.IsNullOrEmpty(metric.TextValue))return metric.TextValue;
        switch(metric.Unit){
            case "%":return metric.Id=="app.cpu"?"100.0%":"100%";
            case "°C":return "99°C";
            case "B/s":return "99.9 MiB/s";
            case "s":return "99d 23h";
            case "MHz":return "9.99 GHz";
            case "GiB":return "99.9 GiB";
            case "MiB":return "999.9 MiB";
            case "W":return "99.9 W";
            case "V":return "9.99 V";
            case "A":return "99.9 A";
            case "RPM":return "9999 RPM";
            case "FPS":return "999 FPS";
            case "":return "9999";
            default:return "999.9 "+metric.Unit;
        }
    }
    public static string StripReserve(MetricInfo metric,MetricStyle style)
    {
        return ApplyReservePrecision(StripReserve(metric),metric.Unit,style);
    }
    private static string ApplyReservePrecision(string sample,string unit,MetricStyle style)
    {
        if(style.Decimals<0||unit=="s")return sample;
        string fraction=style.Decimals==0?"":"."+new string('0',style.Decimals);
        return ReserveDigits.Replace(sample,m=>{
            int dot=m.Value.IndexOf('.');
            return (dot<0?m.Value:m.Value.Substring(0,dot))+fraction;
        });
    }
}

// 每日网络流量累计：参照 LiteMonitor 的 TrafficLogger——按本地日期保存历史字典，
// 原子写入（tmp → 主文件）并保留 .bak 备份，跨日自动开新桶，节流落盘。
internal sealed class DailyTraffic
{
    private static readonly string DefaultPath=Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SideStrip","traffic.json");
    private readonly string filePath,backupPath,tempPath;
    private readonly Dictionary<string,double[]> history=new Dictionary<string,double[]>(StringComparer.Ordinal);
    private string day;
    private long nextMidnightTicks;
    private double[] todayBucket;
    private long lastSave;
    private bool dirty;

    public DailyTraffic(string path)
    {
        filePath=path??DefaultPath;backupPath=filePath+".bak";tempPath=filePath+".tmp";
        RefreshDay();Load();
        if(!history.TryGetValue(day,out todayBucket)){todayBucket=new double[2];history[day]=todayBucket;}
    }

    private void RefreshDay()
    {
        var localToday=DateTime.Today;
        day=localToday.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);
        nextMidnightTicks=localToday.AddDays(1).Ticks;
    }

    private void Load()
    {
        try
        {
            string json=TryRead(filePath)??TryRead(backupPath);
            if(json==null)return;
            var root=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(json);
            object raw;
            if(root==null||!root.TryGetValue("history",out raw)||raw==null)return;
            var map=raw as Dictionary<string,object>;
            if(map==null)return;
            foreach(var pair in map)
            {
                var record=pair.Value as Dictionary<string,object>;
                if(record==null)continue;
                double up=ReadNumber(record,"up"),down=ReadNumber(record,"down");
                history[pair.Key]=new[]{up,down};
            }
        }
        catch(Exception){history.Clear();}
    }

    private static string TryRead(string path)
    {
        try{return File.Exists(path)?File.ReadAllText(path,Encoding.UTF8):null;}
        catch(IOException){return null;}
        catch(UnauthorizedAccessException){return null;}
    }

    private static double ReadNumber(Dictionary<string,object> record,string key)
    {
        object value;
        if(!record.TryGetValue(key,out value)||value==null)return 0;
        double parsed;
        return double.TryParse(Convert.ToString(value,CultureInfo.InvariantCulture),NumberStyles.Any,CultureInfo.InvariantCulture,out parsed)?parsed:0;
    }

    private double[] TodayBucket()
    {
        if(DateTime.Now.Ticks>=nextMidnightTicks||todayBucket==null)
        {
            string prev=day;
            RefreshDay();
            if(day!=prev)dirty=true;
            if(!history.TryGetValue(day,out todayBucket)){todayBucket=new double[2];history[day]=todayBucket;}
        }
        return todayBucket;
    }

    public void Add(long sent,long received)
    {
        var bucket=TodayBucket();
        bucket[0]+=sent;bucket[1]+=received;dirty=true;
        long now=Stopwatch.GetTimestamp();
        if(lastSave==0||now-lastSave>60*Stopwatch.Frequency){lastSave=now;Save();}
    }

    public double UpGiB{get{return TodayBucket()[0]/1073741824.0;}}
    public double DownGiB{get{return TodayBucket()[1]/1073741824.0;}}

    public void Save()
    {
        if(!dirty)return;
        try
        {
            var historyMap=new Dictionary<string,object>(StringComparer.Ordinal);
            foreach(var pair in history)
                historyMap[pair.Key]=new Dictionary<string,object>{{"up",(long)pair.Value[0]},{"down",(long)pair.Value[1]}};
            var root=new Dictionary<string,object>{{"history",historyMap}};
            string json=new JavaScriptSerializer().Serialize(root);
            string directory=Path.GetDirectoryName(filePath);
            if(!string.IsNullOrEmpty(directory))Directory.CreateDirectory(directory);
            File.WriteAllText(tempPath,json,new UTF8Encoding(false));
            if(File.Exists(filePath)){try{File.Copy(filePath,backupPath,true);}catch(IOException){}}
            if(File.Exists(filePath))File.Delete(filePath);
            File.Move(tempPath,filePath);
            dirty=false;
        }
        catch(IOException){}catch(UnauthorizedAccessException){}
    }
}

internal sealed class SystemMetrics : IDisposable
{
    private ulong idle,kernel,user;
    private long lastTick,lastProcessTick;
    private double previousProcessCpu;
    private readonly NetworkSampler network=new NetworkSampler();
    private readonly Process process=Process.GetCurrentProcess();
    private readonly DailyTraffic traffic;
    private static readonly string[] NoIds=new string[0];
    public SystemMetrics() : this(null) {}
    internal SystemMetrics(string trafficPath) { traffic=new DailyTraffic(trafficPath); }
    public MetricInfo[] Read(string[] selected,bool discover)
    {return Read(selected,discover,false,"Physical","");}
    public MetricInfo[] Read(string[] selected,bool discover,bool settingsOpen,string networkMode,string networkAdapterId)
    {
        bool full=discover||settingsOpen;
        bool performance=full,application=full,batteryStatus=full,networkStatus=full,volumes=discover;
        if(!discover)
            foreach(string id in selected??NoIds)
            {
                if(id.StartsWith("memory.commit",StringComparison.Ordinal)||id=="memory.cache"||
                    id.StartsWith("memory.kernel_",StringComparison.Ordinal)||id=="system.processes"||
                    id=="system.threads"||id=="system.handles")performance=true;
                if(id.StartsWith("app.",StringComparison.Ordinal))application=true;
                if(id.StartsWith("battery.",StringComparison.Ordinal)||id.StartsWith("BAT.",StringComparison.Ordinal))batteryStatus=true;
                if(id.StartsWith("network.",StringComparison.Ordinal)||id.StartsWith("traffic.",StringComparison.Ordinal)||
                    id.StartsWith("NET.",StringComparison.Ordinal)||id.StartsWith("DATA.",StringComparison.Ordinal))networkStatus=true;
                if(id.StartsWith("volume:",StringComparison.Ordinal))volumes=true;
            }
        var common=MetricCatalog.Common();
        var items=new Dictionary<string,MetricInfo>(common.Length+8,StringComparer.Ordinal);
        for(int i=0;i<common.Length;i++)items[common[i].Id]=common[i];
        ulong nextIdle,nextKernel,nextUser;
        if(!Native.GetSystemTimes(out nextIdle,out nextKernel,out nextUser))throw new Win32Exception(Marshal.GetLastWin32Error(),"CPU采样失败。");
        long now=Stopwatch.GetTimestamp();double seconds=lastTick==0?0:(now-lastTick)/(double)Stopwatch.Frequency;
        ulong total=(nextKernel-kernel)+(nextUser-user);
        Set(items,"cpu.usage",lastTick==0||total==0?(double?)null:100.0*(total-(nextIdle-idle))/total);
        idle=nextIdle;kernel=nextKernel;user=nextUser;
        var memory=new Native.MemoryStatus();memory.Length=(uint)Marshal.SizeOf(memory);
        if(!Native.GlobalMemoryStatusEx(ref memory))throw new Win32Exception(Marshal.GetLastWin32Error(),"内存采样失败。");
        Set(items,"memory.used",(memory.TotalPhysical-memory.AvailablePhysical)/1073741824.0);
        Set(items,"memory.available",memory.AvailablePhysical/1073741824.0);Set(items,"memory.total",memory.TotalPhysical/1073741824.0);
        Set(items,"memory.percent",100.0*(memory.TotalPhysical-memory.AvailablePhysical)/memory.TotalPhysical);
        if(performance)
        {
            var perf=new Native.PerformanceInformation();perf.Size=(uint)Marshal.SizeOf(perf);
            if(!Native.GetPerformanceInfo(ref perf,perf.Size))throw new Win32Exception(Marshal.GetLastWin32Error(),"系统性能信息采样失败。");
            double page=perf.PageSize.ToUInt64();
            Set(items,"memory.commit",perf.CommitTotal.ToUInt64()*page/1073741824.0);Set(items,"memory.commit_limit",perf.CommitLimit.ToUInt64()*page/1073741824.0);
            Set(items,"memory.commit_percent",100.0*perf.CommitTotal.ToUInt64()/perf.CommitLimit.ToUInt64());
            Set(items,"memory.cache",perf.SystemCache.ToUInt64()*page/1073741824.0);Set(items,"memory.kernel_paged",perf.KernelPaged.ToUInt64()*page/1048576.0);
            Set(items,"memory.kernel_nonpaged",perf.KernelNonpaged.ToUInt64()*page/1048576.0);
            Set(items,"system.processes",perf.ProcessCount);Set(items,"system.threads",perf.ThreadCount);Set(items,"system.handles",perf.HandleCount);
        }
        Set(items,"system.uptime",Native.GetTickCount64()/1000.0);Set(items,"system.logical_processors",Environment.ProcessorCount);
        if(application)
        {
            process.Refresh();double processCpu=process.TotalProcessorTime.TotalSeconds;
            double processSeconds=lastProcessTick==0?0:(now-lastProcessTick)/(double)Stopwatch.Frequency;
            Set(items,"app.cpu",processSeconds<=0?(double?)null:100*(processCpu-previousProcessCpu)/processSeconds/Environment.ProcessorCount);
            lastProcessTick=now;previousProcessCpu=processCpu;
            Set(items,"app.memory",process.WorkingSet64/1048576.0);Set(items,"app.private",process.PrivateMemorySize64/1048576.0);
        }
        else lastProcessTick=0;
        if(batteryStatus)
        {
            var power=SystemInformation.PowerStatus;
            bool battery=(power.BatteryChargeStatus&BatteryChargeStatus.NoSystemBattery)==0&&power.BatteryChargeStatus!=BatteryChargeStatus.Unknown;
            Set(items,"battery.percent",battery&&power.BatteryLifePercent>=0&&power.BatteryLifePercent<=1?(double?)(100*power.BatteryLifePercent):null);
            Set(items,"battery.remaining",battery&&power.BatteryLifeRemaining>=0?(double?)power.BatteryLifeRemaining:null);
            if(!battery){items["battery.percent"].Status="未检测到电池";items["battery.remaining"].Status="未检测到电池";}
        }
        if(networkStatus)
        {
            long received,sent;int activeCount;string status;
            network.Sample(networkMode,networkAdapterId,out received,out sent,out activeCount,out status);
            bool ready=seconds>0&&network.ReadyCount>0;
            Set(items,"network.download",ready?(double?)(received/seconds):null);
            Set(items,"network.upload",ready?(double?)(sent/seconds):null);
            if(received>0||sent>0)traffic.Add(sent,received);
            Set(items,"traffic.daily_up",traffic.UpGiB);
            Set(items,"traffic.daily_down",traffic.DownGiB);
            items["traffic.daily_up"].Status="自本地零点累计；跨日自动归零；当前采样："+status;
            items["traffic.daily_down"].Status=items["traffic.daily_up"].Status;
            items["network.download"].Status=items["network.upload"].Status=status;
        }
        else network.Reset();
        if(volumes)
        {
            foreach(var drive in DriveInfo.GetDrives().Where(d=>d.DriveType==DriveType.Fixed||d.DriveType==DriveType.Removable))
            {
                if(!drive.IsReady)continue;
                string device=drive.Name.TrimEnd('\\'),prefix="volume:"+device+":";
                if(!discover&&!selected.Any(id=>id.StartsWith(prefix,StringComparison.Ordinal)))continue;
                long size=drive.TotalSize,free=drive.AvailableFreeSpace;
                var suffixes=new[]{"used","free","total","percent"};var labels=new[]{"已用空间","可用空间","总容量","空间使用率"};
                var values=new[]{(size-free)/1073741824.0,free/1073741824.0,size/1073741824.0,100.0*(size-free)/size};
                for(int i=0;i<suffixes.Length;i++)items.Add(prefix+suffixes[i],new MetricInfo{Id=prefix+suffixes[i],Name=device+" "+labels[i],
                    ShortName=device+new[]{"已用","可用","容量","占用"}[i],Group="磁盘",Device=drive.Name,DeviceId=device,Unit=i==3?"%":"GiB",Value=values[i],Status="当前用户可用空间口径"});
            }
        }
        lastTick=now;return items.Values.ToArray();
    }
    private static void Set(Dictionary<string,MetricInfo> items,string id,double? value)
    {items[id].Value=value;items[id].Status=value.HasValue?"可读":"等待采样或当前不可读";}
    public void Dispose(){traffic.Save();process.Dispose();}
}
