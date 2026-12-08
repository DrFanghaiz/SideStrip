using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

internal sealed class MetricStyle
{
    public string Label { get; set; }
    public int Decimals { get; set; }
    public MetricStyle() { Label="";Decimals=-1; }
    public MetricStyle Copy() { return (MetricStyle)MemberwiseClone(); }
}

// 版本号的唯一来源；侧栏、关于页与发布说明都引用这里。
internal static class AppInfo
{
    internal const string Version = "v2.3";
    internal const string ProductName = "SideStrip";
}

internal sealed class MetricThreshold
{
    public double Warn { get; set; }
    public double Crit { get; set; }
    public MetricThreshold Copy() { return (MetricThreshold)MemberwiseClone(); }
}

internal sealed class AppSettings
{
    public string Theme { get; set; }
    public string Accent { get; set; }
    public string BarFont { get; set; }
    public float BarFontSize { get; set; }
    public bool BarFontBold { get; set; }
    public string DockEdge { get; set; }
    public string BarAlign { get; set; }
    public string BarDensity { get; set; }
    public int BarOpacity { get; set; }
    public bool ShowMicroBars { get; set; }
    public string PillClickAction { get; set; }
    public bool AutoHideFullscreen { get; set; }
    public bool AutoStart { get; set; }
    public bool ShowTrayIcon { get; set; }
    public int TrayDoubleClick { get; set; }
    public bool ClickThrough { get; set; }
    public Dictionary<string,MetricThreshold> Thresholds { get; set; }
    public int? WindowX { get; set; }
    public int? WindowY { get; set; }
    public string[] GroupOrder { get; set; }
    public string MonitorId { get; set; }
    public string MonitorPath { get; set; }
    public string MonitorName { get; set; }
    public string GpuId { get; set; }
    public string NetworkMode { get; set; }
    public string NetworkAdapterId { get; set; }
    public int ThresholdHoldSec { get; set; }
    public int IntervalMs { get; set; }
    public string[] MetricIds { get; set; }
    public Dictionary<string,MetricStyle> MetricStyles { get; set; }
    internal static string FilePath { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SideStrip", "settings.json"); } }
    public AppSettings()
    {
        Theme="Light";Accent="Apple";BarFont="Segoe UI";BarFontSize=13.5f;BarFontBold=false;
        DockEdge="Top";BarAlign="Left";BarDensity="Standard";BarOpacity=100;
        ShowMicroBars=true;PillClickAction="TaskManager";AutoHideFullscreen=true;
        AutoStart=false;ShowTrayIcon=true;TrayDoubleClick=0;ClickThrough=false;
        Thresholds=new Dictionary<string,MetricThreshold>(StringComparer.Ordinal);
        MonitorId="";MonitorPath="";MonitorName="";GpuId="";IntervalMs=1000;
        NetworkMode="Physical";NetworkAdapterId="";ThresholdHoldSec=0;
        // New installations use the LiteMonitor-style catalogue. Existing
        // settings.json is read as-is; old ids remain valid and are not rewritten.
        MetricIds=MetricCatalog.DefaultLiteIds();
        MetricStyles=new Dictionary<string,MetricStyle>(StringComparer.Ordinal);
        GroupOrder=(string[])StripLayout.CanonicalGroupOrder.Clone();
    }
    public MetricStyle StyleFor(string id) {MetricStyle style;return MetricStyles.TryGetValue(id,out style)?style:new MetricStyle();}
    public AppSettings Copy()
    {
        var copy=(AppSettings)MemberwiseClone();copy.MetricIds=(string[])MetricIds.Clone();
        copy.MetricStyles=MetricStyles.ToDictionary(p=>p.Key,p=>p.Value.Copy(),StringComparer.Ordinal);
        copy.Thresholds=Thresholds.ToDictionary(p=>p.Key,p=>p.Value.Copy(),StringComparer.Ordinal);
        copy.GroupOrder=GroupOrder==null?null:(string[])GroupOrder.Clone();return copy;
    }
    public void Validate()
    {
        if(Theme!="Light"&&Theme!="Dark"&&Theme!="System")throw new ArgumentException("外观必须是浅色、深色或跟随系统。");
        if(Accent!="Apple"&&Accent!="Claude")throw new ArgumentException("配色必须是 Apple 或 Claude。");
        if(string.IsNullOrWhiteSpace(BarFont)||BarFont.Length>80||BarFont.Any(char.IsControl))throw new ArgumentException("横条数值字体名称无效。");
        if(BarFontSize<9||BarFontSize>24)throw new ArgumentException("横条数值字号必须在 9 到 24 之间。");
        if(DockEdge!="Top"&&DockEdge!="Bottom")throw new ArgumentException("横条只能停靠在顶部或底部。");
        if(BarAlign!="Left"&&BarAlign!="Center"&&BarAlign!="Spread")throw new ArgumentException("横条对齐方式无效。");
        if(BarDensity!="Compact"&&BarDensity!="Standard"&&BarDensity!="Comfortable")throw new ArgumentException("横条密度无效。");
        if(BarOpacity<60||BarOpacity>100)throw new ArgumentException("横条不透明度必须在 60 到 100 之间。");
        if(PillClickAction!="TaskManager"&&PillClickAction!="Settings"&&PillClickAction!="None")
            throw new ArgumentException("指标组点击动作无效。");
        if(TrayDoubleClick<0||TrayDoubleClick>1)throw new ArgumentException("托盘双击动作无效。");
        if(ClickThrough&&!ShowTrayIcon)throw new ArgumentException("开启鼠标穿透时必须保留托盘图标，否则无法关闭穿透。");
        if(MonitorId==null)MonitorId="";
        if(MonitorPath==null)MonitorPath="";
        if(MonitorName==null)MonitorName="";
        if(string.Equals(MonitorId,"auto",StringComparison.OrdinalIgnoreCase)){MonitorId="";MonitorPath="";MonitorName="";}
        if(GpuId==null)GpuId="";
        if(string.IsNullOrEmpty(NetworkMode))NetworkMode="Physical";
        if(NetworkMode!="Physical"&&NetworkMode!="All"&&NetworkMode!="Adapter")
            throw new ArgumentException("网络采集模式无效。");
        if(NetworkAdapterId==null)NetworkAdapterId="";
        if(NetworkMode=="Adapter"&&string.IsNullOrWhiteSpace(NetworkAdapterId))
            throw new ArgumentException("单网卡采集模式必须指定网卡。");
        if(ThresholdHoldSec!=0&&ThresholdHoldSec!=3&&ThresholdHoldSec!=5&&ThresholdHoldSec!=10)
            throw new ArgumentException("阈值持续时间必须是 0、3、5 或 10 秒。");
        if(GroupOrder==null)GroupOrder=(string[])StripLayout.CanonicalGroupOrder.Clone();
        if(Thresholds==null)throw new ArgumentException("阈值设置不能为空。");
        foreach(var entry in Thresholds)
        {
            if(string.IsNullOrWhiteSpace(entry.Key)||entry.Value==null)throw new ArgumentException("阈值设置无效。");
            var threshold=entry.Value;
            if(double.IsNaN(threshold.Warn)||double.IsInfinity(threshold.Warn)||double.IsNaN(threshold.Crit)||double.IsInfinity(threshold.Crit)||
                threshold.Warn<0||threshold.Crit<0||threshold.Warn>1000000||threshold.Crit>1000000)
                throw new ArgumentException("阈值必须是 0 到 1000000 的数字。");
            if(threshold.Warn>0&&threshold.Crit>0&&threshold.Crit<=threshold.Warn)throw new ArgumentException("严重阈值必须大于警告阈值。");
        }
        if(IntervalMs!=500&&IntervalMs!=1000&&IntervalMs!=2000&&IntervalMs!=5000)throw new ArgumentException("刷新间隔必须是 0.5、1、2 或 5 秒。");
        if(MetricIds==null||MetricIds.Length==0)throw new ArgumentException("请至少选择一项显示指标。");
        if(MetricIds.Any(string.IsNullOrWhiteSpace)||MetricIds.Distinct(StringComparer.Ordinal).Count()!=MetricIds.Length)
            throw new ArgumentException("显示指标包含空值或重复项，请重新选择。");
        if(MetricStyles==null)throw new ArgumentException("指标显示设置不能为空。");
        foreach(var entry in MetricStyles)
        {
            if(string.IsNullOrWhiteSpace(entry.Key)||entry.Value==null)throw new ArgumentException("指标显示设置无效。");
            var style=entry.Value;
            if(style.Label==null||style.Label.Length>24||style.Label.Any(char.IsControl))
                throw new ArgumentException("指标简称最多 24 个字符，不能包含换行或控制字符。");
            if(style.Decimals < -1||style.Decimals > 2)throw new ArgumentException("指标精度必须是自动、整数、1 位或 2 位小数。");
        }
    }
    internal static AppSettings Parse(string json)
    {
        var serializer=new JavaScriptSerializer();
        var fields=serializer.Deserialize<Dictionary<string,object>>(json);
        if(fields==null)throw new InvalidDataException("SideStrip 设置文件为空。");
        var settings=serializer.Deserialize<AppSettings>(json);
        if(!fields.ContainsKey("DockEdge"))settings.DockEdge="Top";
        if(!fields.ContainsKey("BarAlign"))settings.BarAlign="Left";
        if(!fields.ContainsKey("BarDensity"))settings.BarDensity="Standard";
        if(!fields.ContainsKey("BarOpacity"))settings.BarOpacity=100;
        if(!fields.ContainsKey("ShowMicroBars"))settings.ShowMicroBars=true;
        if(!fields.ContainsKey("PillClickAction"))settings.PillClickAction="TaskManager";
        if(!fields.ContainsKey("AutoHideFullscreen"))settings.AutoHideFullscreen=true;
        if(!fields.ContainsKey("MetricIds"))
        {
            var ids=new List<string>();
            bool temperature=!fields.ContainsKey("ShowTemperature")||Convert.ToBoolean(fields["ShowTemperature"]);
            if(!fields.ContainsKey("ShowCpu")||Convert.ToBoolean(fields["ShowCpu"])) {ids.Add("cpu.usage");if(temperature)ids.Add("cpu.temperature");}
            if(!fields.ContainsKey("ShowGpu")||Convert.ToBoolean(fields["ShowGpu"])) {ids.Add("gpu.usage");if(temperature)ids.Add("gpu.temperature");}
            if(!fields.ContainsKey("ShowMemory")||Convert.ToBoolean(fields["ShowMemory"]))ids.Add("memory.used");
            if(!fields.ContainsKey("ShowNetwork")||Convert.ToBoolean(fields["ShowNetwork"]))ids.AddRange(new[]{"network.download","network.upload"});
            settings.MetricIds=ids.ToArray();
        }
        if(settings.ClickThrough)settings.ShowTrayIcon=true;
        if(settings.Thresholds==null)settings.Thresholds=new Dictionary<string,MetricThreshold>(StringComparer.Ordinal);
        settings.Validate();return settings;
    }
    public static AppSettings Load()
    {
        if(!File.Exists(FilePath))return new AppSettings();
        try{return Parse(File.ReadAllText(FilePath,Encoding.UTF8));}
        catch(Exception)
        {
            // 设置损坏时保留现场并回落默认值，保证应用总能启动。
            try{File.Copy(FilePath,FilePath+".corrupt-"+DateTime.Now.ToString("yyyyMMdd-HHmmss"),true);}catch(IOException){}catch(UnauthorizedAccessException){}
            return new AppSettings();
        }
    }
    public void Save()
    {
        Validate();Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
        var path=new JavaScriptSerializer().Serialize(this);
        // 先写临时文件再原子替换，避免断电或崩溃留下半个 settings.json。
        var temp=FilePath+".tmp";File.WriteAllText(temp,path,new UTF8Encoding(false));
        if(File.Exists(FilePath))File.Replace(temp,FilePath,null);else File.Move(temp,FilePath);
    }
}
