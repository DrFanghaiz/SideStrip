using System;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

internal sealed class AppSettings
{
    public string Theme { get; set; }
    public string MonitorId { get; set; }
    public string GpuId { get; set; }
    public int IntervalMs { get; set; }
    public bool ShowCpu { get; set; }
    public bool ShowGpu { get; set; }
    public bool ShowMemory { get; set; }
    public bool ShowNetwork { get; set; }
    public bool ShowTemperature { get; set; }
    public bool ShowCharts { get; set; }

    internal static string FilePath
    {
        get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SideStrip", "settings.json"); }
    }

    public AppSettings()
    {
        Theme = "Light";
        MonitorId = "";
        GpuId = "";
        IntervalMs = 1000;
        ShowCpu = ShowGpu = ShowMemory = ShowNetwork = ShowTemperature = ShowCharts = true;
    }

    public AppSettings Copy() { return (AppSettings)MemberwiseClone(); }

    public void Validate()
    {
        if (Theme != "Light" && Theme != "Dark" && Theme != "System")
            throw new ArgumentException("外观必须是浅色、深色或跟随系统。");
        if (IntervalMs != 500 && IntervalMs != 1000 && IntervalMs != 2000 && IntervalMs != 5000)
            throw new ArgumentException("刷新间隔必须是 0.5、1、2 或 5 秒。");
        if (!ShowCpu && !ShowGpu && !ShowMemory && !ShowNetwork)
            throw new ArgumentException("请至少选择一项监控指标。");
    }

    public static AppSettings Load()
    {
        if (!File.Exists(FilePath)) return new AppSettings();
        var settings = new JavaScriptSerializer().Deserialize<AppSettings>(File.ReadAllText(FilePath, Encoding.UTF8));
        if (settings == null) throw new InvalidDataException("SideStrip 设置文件为空：" + FilePath);
        settings.Validate();
        return settings;
    }

    public void Save()
    {
        Validate();
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
        File.WriteAllText(FilePath, new JavaScriptSerializer().Serialize(this), new UTF8Encoding(false));
    }
}
