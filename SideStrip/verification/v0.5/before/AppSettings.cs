using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

internal sealed class AppSettings
{
    public string Theme { get; set; }
    public string MonitorId { get; set; }
    public string GpuId { get; set; }
    public int IntervalMs { get; set; }
    public string[] MetricIds { get; set; }
    internal static string FilePath { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SideStrip", "settings.json"); } }
    public AppSettings()
    {
        Theme="Light";MonitorId="";GpuId="";IntervalMs=1000;
        MetricIds=new[]{"cpu.usage","gpu.usage","gpu.temperature","memory.used","network.download","network.upload"};
    }
    public AppSettings Copy() {var copy=(AppSettings)MemberwiseClone();copy.MetricIds=(string[])MetricIds.Clone();return copy;}
    public void Validate()
    {
        if(Theme!="Light"&&Theme!="Dark"&&Theme!="System")throw new ArgumentException("外观必须是浅色、深色或跟随系统。");
        if(IntervalMs!=500&&IntervalMs!=1000&&IntervalMs!=2000&&IntervalMs!=5000)throw new ArgumentException("刷新间隔必须是 0.5、1、2 或 5 秒。");
        if(MetricIds==null||MetricIds.Length==0)throw new ArgumentException("请至少选择一项显示指标。");
        if(MetricIds.Any(string.IsNullOrWhiteSpace)||MetricIds.Distinct(StringComparer.Ordinal).Count()!=MetricIds.Length)
            throw new ArgumentException("显示指标包含空值或重复项，请重新选择。");
    }
    internal static AppSettings Parse(string json)
    {
        var serializer=new JavaScriptSerializer();
        var fields=serializer.Deserialize<Dictionary<string,object>>(json);
        if(fields==null)throw new InvalidDataException("SideStrip 设置文件为空。");
        var settings=serializer.Deserialize<AppSettings>(json);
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
        settings.Validate();return settings;
    }
    public static AppSettings Load(){return File.Exists(FilePath)?Parse(File.ReadAllText(FilePath,Encoding.UTF8)):new AppSettings();}
    public void Save()
    {
        Validate();Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
        File.WriteAllText(FilePath,new JavaScriptSerializer().Serialize(this),new UTF8Encoding(false));
    }
}