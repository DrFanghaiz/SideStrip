using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

internal static class CoreChecks
{
    private static readonly List<object> Cases = new List<object>();

    private static int Main(string[] args)
    {
        int failed = 0;
        failed += Check("old_settings_keep_order_and_default_styles", delegate {
            var settings = AppSettings.Parse("{\"Theme\":\"Dark\",\"MonitorId\":\"display-2\",\"GpuId\":\"/gpu-amd/0\",\"IntervalMs\":2000,\"MetricIds\":[\"network.upload\",\"cpu.usage\",\"lhm:missing\"]}");
            Assert(settings.MetricIds.SequenceEqual(new[] { "network.upload", "cpu.usage", "lhm:missing" }), "old metric order and missing IDs must survive");
            Assert(settings.Theme == "Dark" && settings.MonitorId == "display-2" && settings.GpuId == "/gpu-amd/0" && settings.IntervalMs == 2000, "non-metric settings changed");
            Assert(settings.MetricStyles.Count == 0, "old settings must start without overrides");
            Assert(settings.StyleFor("cpu.usage").Label == "" && settings.StyleFor("cpu.usage").Decimals == -1, "old settings must use original names and auto precision");
            Assert(AppSettings.Parse("{\"ShowCpu\":true,\"ShowGpu\":false,\"ShowMemory\":false,\"ShowNetwork\":false,\"ShowTemperature\":false}").MetricIds.SequenceEqual(new[] { "cpu.usage" }), "legacy boolean settings no longer migrate");
        });
        failed += Check("metric_styles_roundtrip_preserves_unicode_precision_and_missing_ids", delegate {
            var original = new AppSettings();
            original.MetricStyles["cpu.usage"] = new MetricStyle { Label = "处理器", Decimals = 2 };
            original.MetricStyles["lhm:unplugged/temperature/0"] = new MetricStyle { Label = "备用温度", Decimals = 1 };
            var restored = AppSettings.Parse(new JavaScriptSerializer().Serialize(original));
            Assert(restored.MetricStyles.Count == 2 && restored.StyleFor("cpu.usage").Label == "处理器" && restored.StyleFor("cpu.usage").Decimals == 2, "visible style did not roundtrip");
            Assert(restored.StyleFor("lhm:unplugged/temperature/0").Label == "备用温度" && restored.StyleFor("lhm:unplugged/temperature/0").Decimals == 1, "unavailable device style was discarded");
        });
        failed += Check("draft_copy_is_deep_and_cancel_leaves_original_unchanged", delegate {
            var original = new AppSettings();
            original.MetricStyles["cpu.usage"] = new MetricStyle { Label = "处理器", Decimals = 1 };
            string before = new JavaScriptSerializer().Serialize(original);
            var draft = original.Copy();
            Assert(!object.ReferenceEquals(draft.MetricIds, original.MetricIds) && !object.ReferenceEquals(draft.MetricStyles, original.MetricStyles) && !object.ReferenceEquals(draft.StyleFor("cpu.usage"), original.StyleFor("cpu.usage")), "draft contains shared mutable settings");
            draft.MetricIds[0] = "gpu.usage";
            draft.StyleFor("cpu.usage").Label = "草稿";
            draft.StyleFor("cpu.usage").Decimals = 2;
            draft.MetricStyles["new"] = new MetricStyle();
            draft.Theme = "Dark";
            Assert(new JavaScriptSerializer().Serialize(original) == before, "discarding the draft would still alter original settings");
        });
        failed += Check("short_name_trims_and_blank_uses_default_without_mutation", delegate {
            var metric = new MetricInfo { Id = "cpu.usage", ShortName = "CPU", Name = "CPU 总使用率" };
            var style = new MetricStyle { Label = "  处理器  " };
            Assert(MetricCatalog.DisplayName(metric, style) == "处理器", "custom name must trim outside whitespace");
            Assert(style.Label == "  处理器  " && metric.ShortName == "CPU", "name display must not mutate the draft or catalogue");
            foreach (string label in new[] { "", "   ", "\u3000" })
            { style.Label = label; Assert(MetricCatalog.DisplayName(metric, style) == "CPU", "blank name must restore default"); }
            var settings = new AppSettings();
            settings.MetricStyles[metric.Id] = new MetricStyle { Label = new string('中', 24) };
            settings.Validate();
        });
        failed += Check("short_name_rejects_over_24_characters_null_and_controls", delegate {
            foreach (string label in new[] { new string('中', 25), null, "CPU\n温度", "CPU\r温度", "CPU\t温度", "CPU\0温度" })
            {
                var settings = new AppSettings();
                settings.MetricStyles["cpu.usage"] = new MetricStyle { Label = label };
                Reject(settings);
            }
        });
        failed += Check("precision_accepts_auto_zero_one_two_and_rejects_other_values", delegate {
            var settings = new AppSettings();
            var style = new MetricStyle();
            settings.MetricStyles["cpu.usage"] = style;
            foreach (int decimals in new[] { -1, 0, 1, 2 }) { style.Decimals = decimals; settings.Validate(); }
            foreach (int decimals in new[] { -2, 3, int.MinValue, int.MaxValue }) { style.Decimals = decimals; Reject(settings); }
        });
        failed += Check("auto_format_keeps_previous_precision_and_invariant_decimal_point", delegate {
            var previous = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
                Format("cpu.usage", "%", 53.7, -1, "54%");
                Format("app.cpu", "%", 0.26, -1, "0.3%");
                Format("cpu.temperature", "°C", 53.2, -1, "53°C");
                Format("memory.used", "GiB", 24.25, -1, "24.3 GiB");
                Format("test", "V", 1.234, -1, "1.23 V");
                Format("test", "MHz", 3600, -1, "3.60 GHz");
                Format("test", "RPM", 1500.1, -1, "1500 RPM");
                Format("test", "FPS", 144.2, -1, "144 FPS");
                Format("network.download", "B/s", 1048576, -1, "1.0 MiB/s");
                foreach (var metric in MetricCatalog.Common())
                { metric.Value = 12.345; Assert(MetricCatalog.Format(metric) == MetricCatalog.Format(metric, new MetricStyle()), "old overload differs from automatic style for " + metric.Id); }
            }
            finally { CultureInfo.CurrentCulture = previous; }
        });
        failed += Check("custom_precision_applies_after_unit_scaling_and_keeps_units", delegate {
            foreach (int decimals in new[] { 0, 1, 2 })
            {
                string digits = decimals == 0 ? "13" : decimals == 1 ? "12.8" : "12.75";
                foreach (string unit in new[] { "%", "°C", "GiB", "MiB", "V", "W", "RPM", "FPS", "ms", "IOPS", "" })
                    Format("test", unit, 12.75, decimals, digits + (unit == "" ? "" : unit == "%" || unit == "°C" ? unit : " " + unit));
                Format("test", "MHz", 12750, decimals, digits + " GHz");
                Format("test", "B/s", 12.75 * 1048576, decimals, digits + " MiB/s");
                Format("app.cpu", "%", 12.75, decimals, digits + "%");
            }
        });
        failed += Check("missing_stays_dash_and_real_zero_is_not_missing", delegate {
            foreach (int decimals in new[] { -1, 0, 1, 2 })
            foreach (string unit in new[] { "%", "°C", "B/s", "s", "GHz", "", "RPM" })
                Format("test", unit, null, decimals, "—");
            Format("cpu.usage", "%", 0, 2, "0.00%");
            Format("network.download", "B/s", 0, 1, "0.0 KiB/s");
        });
        failed += Check("duration_display_ignores_numeric_precision", delegate {
            foreach (int decimals in new[] { -1, 0, 1, 2 })
            {
                Format("system.uptime", "s", 59, decimals, "0m 59s");
                Format("system.uptime", "s", 3661, decimals, "1h 1m");
                Format("battery.remaining", "s", 90061, decimals, "1d 1h");
            }
        });
        failed += Check("reserve_tracks_precision_without_changing_duration_or_units", delegate {
            Reserve("cpu.usage", "%", -1, "100%");
            Reserve("app.cpu", "%", -1, "100.0%");
            Reserve("cpu.usage", "%", 0, "100%");
            Reserve("cpu.usage", "%", 1, "100.0%");
            Reserve("cpu.usage", "%", 2, "100.00%");
            Reserve("cpu.temperature", "°C", 2, "−100.00°C");
            Reserve("memory.used", "GiB", 0, "99999 GiB");
            Reserve("memory.used", "GiB", 2, "99999.00 GiB");
            Reserve("network.download", "B/s", 2, "1023.00 MiB/s");
            Reserve("test", "MHz", 1, "999.0 MHz");
            foreach (int decimals in new[] { -1, 0, 1, 2 }) Reserve("system.uptime", "s", decimals, "999d 23h");
        });
        failed += Check("common_metrics_have_sources_and_explicit_source_takes_precedence", delegate {
            var common = MetricCatalog.Common();
            Assert(common.Length > 0, "common catalogue is empty");
            foreach (var metric in common)
            {
                string source = MetricCatalog.SourceOf(metric);
                Assert(!string.IsNullOrWhiteSpace(source) && !source.StartsWith("设备未发现", StringComparison.Ordinal), "common metric has no real source description: " + metric.Id);
            }
            var reading = new MetricInfo { Id = "cpu.temperature", Source = "LibreHardwareMonitor · Test CPU · CPU Package · /intelcpu/0/temperature/0" };
            Assert(MetricCatalog.SourceOf(reading) == reading.Source, "actual sensor source was replaced with a generic source");
        });
        failed += Check("unknown_metric_ids_do_not_invent_known_api_sources", delegate {
            foreach (string id in new[] { "missing.metric", "memory.missing", "system.missing", "gpu.missing", "network.missing", "app.missing", "battery.missing" })
            {
                string source = MetricCatalog.SourceOf(MetricCatalog.Unknown(id));
                Assert(source.Contains(id) && !source.Contains("Windows ") && !source.Contains("LibreHardwareMonitor"), "unknown ID was assigned an unverified API source: " + id + " => " + source);
            }
        });
        var result = new { passed = Cases.Count - failed, failed = failed, skipped = 0, cases = Cases };
        string report = new JavaScriptSerializer().Serialize(result);
        File.WriteAllText(args[0], report, new UTF8Encoding(false));
        Console.WriteLine(report);
        return failed == 0 ? 0 : 1;
    }

    private static int Check(string name, Action action)
    {
        try { action(); Cases.Add(new { name = name, passed = true, detail = "" }); return 0; }
        catch (Exception error) { Cases.Add(new { name = name, passed = false, detail = error.Message }); return 1; }
    }
    private static void Reject(AppSettings settings)
    {
        try { settings.Validate(); }
        catch (ArgumentException) { return; }
        throw new InvalidOperationException("Invalid metric style was accepted");
    }
    private static void Format(string id, string unit, double? value, int decimals, string expected)
    {
        string actual = MetricCatalog.Format(new MetricInfo { Id = id, Unit = unit, Value = value }, new MetricStyle { Decimals = decimals });
        Assert(actual == expected, id + " " + unit + " precision " + decimals + ": expected '" + expected + "', actual '" + actual + "'");
    }
    private static void Reserve(string id, string unit, int decimals, string expected)
    {
        var metric = new MetricInfo { Id = id, Unit = unit, Value = null };
        var style = new MetricStyle { Decimals = decimals };
        Assert(MetricCatalog.Reserve(metric, style) == expected, id + " precision " + decimals + ": unexpected reserve");
        metric.Value = 0;
        Assert(MetricCatalog.Reserve(metric, style) == expected, id + ": reserve depends on current reading");
    }
    private static void Assert(bool condition, string message)
    { if (!condition) throw new InvalidOperationException(message); }
}
