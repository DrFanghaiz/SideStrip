using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows.Forms;

internal sealed class MetricInfo
{
    public string Id="",Name="",ShortName="",Group="",Device="",DeviceId="",Unit="",Status="",SourceGroup="",Source="";
    public double? Value;
    public MetricInfo Copy(){return (MetricInfo)MemberwiseClone();}
}

internal static class MetricCatalog
{
    private static readonly HashSet<string> CommonIds=new HashSet<string>(Common().Select(m=>m.Id),StringComparer.Ordinal);
    private static MetricInfo Make(string id,string name,string shortName,string group,string unit)
    {return new MetricInfo{Id=id,Name=name,ShortName=shortName,Group=group,Unit=unit,Status="等待采样"};}
    public static MetricInfo[] Common()
    {
        return new[]{
            Make("cpu.usage","CPU 总使用率","CPU","CPU","%"),Make("cpu.temperature","CPU 封装温度","CPU温","CPU","°C"),
            Make("gpu.usage","GPU 核心使用率（所选显卡）","GPU","GPU","%"),Make("gpu.temperature","GPU 核心温度（所选显卡）","GPU温","GPU","°C"),
            Make("memory.used","已用物理内存","内存","内存","GiB"),Make("memory.available","可用物理内存","可用","内存","GiB"),
            Make("memory.total","物理内存总量","总内存","内存","GiB"),Make("memory.percent","物理内存使用率","内存率","内存","%"),
            Make("memory.commit","系统提交内存","已提交","内存","GiB"),Make("memory.commit_limit","系统提交限制","提交上限","内存","GiB"),
            Make("memory.commit_percent","系统提交使用率","提交率","内存","%"),Make("memory.cache","系统缓存工作集","系统缓存","内存","GiB"),
            Make("memory.kernel_paged","内核分页池","分页池","内存","MiB"),Make("memory.kernel_nonpaged","内核非分页池","非分页池","内存","MiB"),
            Make("network.download","活动 Ethernet/Wi-Fi 下载合计","下载","网络","B/s"),Make("network.upload","活动 Ethernet/Wi-Fi 上传合计","上传","网络","B/s"),
            Make("system.uptime","系统运行时间（自启动）","已运行","系统","s"),Make("system.processes","系统进程数","进程","系统",""),
            Make("system.threads","系统线程数","线程","系统",""),Make("system.handles","系统句柄数","句柄","系统",""),
            Make("system.logical_processors","逻辑处理器数量","逻辑核","系统",""),
            Make("app.cpu","SideStrip 自身 CPU（整机口径）","本程序CPU","本程序","%"),Make("app.memory","SideStrip 工作集","本程序内存","本程序","MiB"),
            Make("app.private","SideStrip 专用内存","专用内存","本程序","MiB"),
            Make("battery.percent","电池剩余电量","电量","电池","%"),Make("battery.remaining","电池预计剩余时间","续航","电池","s")
        };
    }
    public static MetricInfo Unknown(string id)
    {return new MetricInfo{Id=id,Name=id,ShortName="未找到指标",Group="暂不可用",Status="设备未检测到或尚未刷新指标库"};}
    public static MetricInfo[] Hardware(HardwareReading reading)
    {
        var result=new List<MetricInfo>();
        foreach(var sensor in reading.Sensors)
        {
            string group=GroupName(sensor.Group);
            string prefix=sensor.Group=="CPU"?"CPU ":sensor.Group=="GPU"?"GPU ":sensor.Group=="Storage"?"盘 ":"";
            string shortName=CompactName(sensor.Name);
            if(prefix.Length!=0&&!shortName.StartsWith(prefix.Trim(),StringComparison.OrdinalIgnoreCase))shortName=prefix+shortName;
            var peers=reading.Sensors.Where(s=>s.Group==sensor.Group)
                .Select(s=>s.HardwareId).Distinct(StringComparer.Ordinal).OrderBy(id=>id,StringComparer.Ordinal).ToArray();
            if(peers.Length>1||sensor.Group=="Network")
            {
                string family=sensor.Group=="Network"?"网":sensor.Group=="Storage"?"盘":group;
                string detail=shortName.StartsWith(family,StringComparison.Ordinal)?shortName.Substring(family.Length).TrimStart():" "+shortName;
                shortName=family+(Array.IndexOf(peers,sensor.HardwareId)+1)+detail;
            }
            var duplicates=reading.Sensors.Where(s=>s.HardwareId==sensor.HardwareId&&s.Name==sensor.Name&&s.Unit==sensor.Unit)
                .Select(s=>s.Id).OrderBy(id=>id,StringComparer.Ordinal).ToArray();
            if(duplicates.Length>1)shortName+=(Array.IndexOf(duplicates,sensor.Id)+1).ToString(CultureInfo.InvariantCulture);
            result.Add(new MetricInfo{Id="lhm:"+sensor.Id,Name=sensor.Name,ShortName=shortName,Group=group,Device=sensor.HardwareName,
                DeviceId=sensor.HardwareId,Unit=sensor.Unit,Value=sensor.Value.HasValue?(double?)sensor.Value.Value:null,
                Status=sensor.Status,SourceGroup=sensor.Group,Source=sensor.Source});
        }
        return result.ToArray();
    }
    private static string CompactName(string name)
    {
        var core=Regex.Match(name,@"^CPU Core #(\d+)(?: Thread #(\d+)|( Distance to TjMax))?$");
        if(core.Success)return "CPU核"+core.Groups[1].Value+(core.Groups[2].Success?"线程"+core.Groups[2].Value:core.Groups[3].Success?"距温限":"");
        var engine=Regex.Match(name,@"^D3D (Compute|Security|Timer|True Audio|Video JPEG|Video Decode|Video Codec) (\d+)$");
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
    public static string Format(MetricInfo metric) { return Format(metric,new MetricStyle()); }
    public static string Format(MetricInfo metric,MetricStyle style)
    {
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
        if(style.Decimals>=0)number=value.ToString(style.Decimals==0?"0":"0."+new string('0',style.Decimals),CultureInfo.InvariantCulture);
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
        int index=0;
        while(index<text.Length&&(char.IsDigit(text[index])||text[index]=='-'||text[index]=='−'||text[index]=='.'||text[index]==','))index++;
        if(index==0)return;
        number=text.Substring(0,index);
        unit=text.Substring(index).Trim();
    }
    public static string Reserve(MetricInfo metric)
    {
        switch(metric.Unit){case "%":return metric.Id=="app.cpu"?"100.0%":"100%";case "°C":return "−100°C";case "B/s":return "1023.9 MiB/s";
            case "s":return "999d 23h";case "MHz":return "999.9 MHz";case "GiB":return "99999.9 GiB";case "MiB":return "99999.9 MiB";
            case "V":return "999.00 V";case "RPM":return "99999 RPM";case "FPS":return "9999 FPS";case "":return "99999999";default:return "99999.9 "+metric.Unit;}
    }
    public static string Reserve(MetricInfo metric,MetricStyle style)
    {
        string sample=Reserve(metric);
        if(style.Decimals<0||metric.Unit=="s")return sample;
        return Regex.Replace(sample,@"\d+(?:\.\d+)?",m=>m.Value.Split('.')[0]+(style.Decimals==0?"":"."+new string('0',style.Decimals)),RegexOptions.None);
    }
}

internal sealed class SystemMetrics : IDisposable
{
    private ulong idle,kernel,user;
    private long lastTick;
    private double previousProcessCpu;
    private Dictionary<string,long[]> network=new Dictionary<string,long[]>();
    private readonly Process process=Process.GetCurrentProcess();
    public MetricInfo[] Read(string[] selected,bool discover)
    {
        var items=MetricCatalog.Common().ToDictionary(m=>m.Id,StringComparer.Ordinal);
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
        var perf=new Native.PerformanceInformation();perf.Size=(uint)Marshal.SizeOf(perf);
        if(!Native.GetPerformanceInfo(ref perf,perf.Size))throw new Win32Exception(Marshal.GetLastWin32Error(),"系统性能信息采样失败。");
        double page=perf.PageSize.ToUInt64();
        Set(items,"memory.commit",perf.CommitTotal.ToUInt64()*page/1073741824.0);Set(items,"memory.commit_limit",perf.CommitLimit.ToUInt64()*page/1073741824.0);
        Set(items,"memory.commit_percent",100.0*perf.CommitTotal.ToUInt64()/perf.CommitLimit.ToUInt64());
        Set(items,"memory.cache",perf.SystemCache.ToUInt64()*page/1073741824.0);Set(items,"memory.kernel_paged",perf.KernelPaged.ToUInt64()*page/1048576.0);
        Set(items,"memory.kernel_nonpaged",perf.KernelNonpaged.ToUInt64()*page/1048576.0);
        Set(items,"system.processes",perf.ProcessCount);Set(items,"system.threads",perf.ThreadCount);Set(items,"system.handles",perf.HandleCount);
        Set(items,"system.uptime",Native.GetTickCount64()/1000.0);Set(items,"system.logical_processors",Environment.ProcessorCount);
        process.Refresh();double processCpu=process.TotalProcessorTime.TotalSeconds;
        Set(items,"app.cpu",seconds==0?(double?)null:100*(processCpu-previousProcessCpu)/seconds/Environment.ProcessorCount);
        previousProcessCpu=processCpu;Set(items,"app.memory",process.WorkingSet64/1048576.0);Set(items,"app.private",process.PrivateMemorySize64/1048576.0);
        var power=SystemInformation.PowerStatus;
        bool battery=(power.BatteryChargeStatus&BatteryChargeStatus.NoSystemBattery)==0&&power.BatteryChargeStatus!=BatteryChargeStatus.Unknown;
        Set(items,"battery.percent",battery&&power.BatteryLifePercent>=0&&power.BatteryLifePercent<=1?(double?)(100*power.BatteryLifePercent):null);
        Set(items,"battery.remaining",battery&&power.BatteryLifeRemaining>=0?(double?)power.BatteryLifeRemaining:null);
        if(!battery){items["battery.percent"].Status="未检测到电池";items["battery.remaining"].Status="未检测到电池";}
        if(discover||selected.Any(id=>id.StartsWith("network.",StringComparison.Ordinal)))
        {
            long received=0,sent=0;int readyAdapters=0;
            var next=new Dictionary<string,long[]>();
            foreach(var adapter in NetworkInterface.GetAllNetworkInterfaces())
            {
                if(adapter.OperationalStatus!=OperationalStatus.Up||(adapter.NetworkInterfaceType!=NetworkInterfaceType.Ethernet&&adapter.NetworkInterfaceType!=NetworkInterfaceType.Wireless80211))continue;
                var stats=adapter.GetIPStatistics();long[] previous;
                if(network.TryGetValue(adapter.Id,out previous)&&stats.BytesReceived>=previous[0]&&stats.BytesSent>=previous[1])
                {received+=stats.BytesReceived-previous[0];sent+=stats.BytesSent-previous[1];readyAdapters++;}
                next.Add(adapter.Id,new[]{stats.BytesReceived,stats.BytesSent});
            }
            Set(items,"network.download",seconds==0||readyAdapters==0?(double?)null:received/seconds);
            Set(items,"network.upload",seconds==0||readyAdapters==0?(double?)null:sent/seconds);
            string status=next.Count==0?"网卡未连接":"活动Ethernet/Wi-Fi合计；虚拟网卡可能重复计数";
            items["network.download"].Status=items["network.upload"].Status=status;network=next;
        }
        else network.Clear();
        if(discover||selected.Any(id=>id.StartsWith("volume:",StringComparison.Ordinal)))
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
    public void Dispose(){process.Dispose();}
}
