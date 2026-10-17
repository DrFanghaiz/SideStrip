using System;
using System.Collections.Generic;
using System.IO;
using System.Web.Script.Serialization;

internal static class SettingsChecks
{
    private static int Main(string[] args)
    {
        var passed = new List<string>();
        var settings = new AppSettings();
        settings.Validate(); passed.Add("默认配置有效");
        foreach (int interval in new[] { 500, 1000, 2000, 5000 }) { settings.IntervalMs = interval; settings.Validate(); }
        passed.Add("四种刷新间隔有效");
        foreach (string theme in new[] { "Light", "Dark", "System" }) { settings.Theme = theme; settings.Validate(); }
        passed.Add("三种外观有效");
        var copy = settings.Copy(); copy.ShowNetwork = false;
        if (!settings.ShowNetwork) throw new Exception("Copy must not modify the original settings.");
        passed.Add("工作线程配置快照不修改原配置");
        var serializer = new JavaScriptSerializer();
        var restored = serializer.Deserialize<AppSettings>(serializer.Serialize(copy));
        if (restored.ShowNetwork || restored.Theme != "System" || restored.IntervalMs != 5000) throw new Exception("Settings round-trip failed.");
        passed.Add("设置序列化保留所选值");
        settings.IntervalMs = 50;
        ExpectInvalid(settings); passed.Add("拒绝不支持的刷新间隔");
        settings.IntervalMs = 1000; settings.Theme = "invalid";
        ExpectInvalid(settings); passed.Add("拒绝未知外观值");
        settings.Theme = "Light";
        settings.ShowCpu = settings.ShowGpu = settings.ShowMemory = settings.ShowNetwork = false;
        ExpectInvalid(settings); passed.Add("拒绝关闭全部主指标");
        foreach (string theme in new[] { "Light", "Dark" })
        {
            var palette = Palette.For(theme);
            if (Contrast(palette.Ink, palette.Background) < 4.5 || Contrast(palette.Muted, palette.Background) < 4.5)
                throw new Exception("Text contrast below 4.5:1 in " + theme);
        }
        passed.Add("明暗主题主次文本对比度均达 4.5:1");
        File.WriteAllText(args[0], serializer.Serialize(new { Passed = passed.Count, Failed = 0, Skipped = 0, Checks = passed }));
        Console.WriteLine("Passed: " + passed.Count);
        return 0;
    }
    private static void ExpectInvalid(AppSettings settings)
    {
        try { settings.Validate(); }
        catch (ArgumentException) { return; }
        throw new Exception("Invalid settings unexpectedly accepted.");
    }
    private static double Linear(byte channel)
    {
        double value = channel / 255.0;
        return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
    }
    private static double Contrast(System.Drawing.Color a, System.Drawing.Color b)
    {
        double x = 0.2126 * Linear(a.R) + 0.7152 * Linear(a.G) + 0.0722 * Linear(a.B);
        double y = 0.2126 * Linear(b.R) + 0.7152 * Linear(b.G) + 0.0722 * Linear(b.B);
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }
}
