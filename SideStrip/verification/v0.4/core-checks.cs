using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;

internal static class CoreChecks
{
    private static readonly List<object> Cases = new List<object>();
    private static readonly List<object> WidthEvidence = new List<object>();
    private static readonly float[] Scales = { 1f, 1.5f, 2f };

    [STAThread]
    private static int Main(string[] args)
    {
        int failed = 0;
        failed += Check("legacy_enabled_groups_migrate_in_order", delegate {
            var settings = AppSettings.Parse("{\"Theme\":\"Dark\",\"MonitorId\":\"display-2\",\"GpuId\":\"/gpu-amd/0\",\"IntervalMs\":2000,\"ShowCpu\":true,\"ShowGpu\":true,\"ShowMemory\":true,\"ShowNetwork\":true,\"ShowTemperature\":true,\"ShowCharts\":true}");
            Assert(settings.MetricIds.SequenceEqual(new[] { "cpu.usage", "cpu.temperature", "gpu.usage", "gpu.temperature", "memory.used", "network.download", "network.upload" }), "legacy flags must migrate to the matching ordered metrics");
            Assert(settings.Theme == "Dark" && settings.MonitorId == "display-2" && settings.GpuId == "/gpu-amd/0" && settings.IntervalMs == 2000, "migration preserves non-metric preferences");
        });
        failed += Check("legacy_disabled_groups_and_temperature_are_respected", delegate {
            var settings = AppSettings.Parse("{\"ShowCpu\":false,\"ShowGpu\":true,\"ShowMemory\":false,\"ShowNetwork\":true,\"ShowTemperature\":false}");
            Assert(settings.MetricIds.SequenceEqual(new[] { "gpu.usage", "network.download", "network.upload" }), "disabled groups and temperatures must remain disabled");
            var defaults = AppSettings.Parse("{}");
            Assert(defaults.MetricIds.SequenceEqual(new[] { "cpu.usage", "cpu.temperature", "gpu.usage", "gpu.temperature", "memory.used", "network.download", "network.upload" }), "missing legacy flags follow previous enabled defaults");
        });
        failed += Check("charts_removed_from_schema_and_migration", delegate {
            var enabled = AppSettings.Parse("{\"ShowCharts\":true}");
            var disabled = AppSettings.Parse("{\"ShowCharts\":false}");
            Assert(enabled.MetricIds.SequenceEqual(disabled.MetricIds), "legacy charts must not create display metrics");
            Assert(typeof(AppSettings).GetProperty("ShowCharts") == null && typeof(AppSettings).GetField("ShowCharts") == null, "chart flag is absent from the new settings schema");
            string json = new JavaScriptSerializer().Serialize(enabled);
            Assert(!json.Contains("ShowCharts") && !json.Contains("ShowCpu"), "new serialization must not write legacy display switches");
        });
        failed += Check("modern_order_and_unknown_ids_survive_legacy_fields", delegate {
            var settings = AppSettings.Parse("{\"MetricIds\":[\"network.upload\",\"lhm:missing-device/sensor\",\"cpu.usage\"],\"ShowCpu\":false,\"ShowGpu\":false,\"ShowMemory\":false,\"ShowNetwork\":false}");
            var expected = new[] { "network.upload", "lhm:missing-device/sensor", "cpu.usage" };
            Assert(settings.MetricIds.SequenceEqual(expected), "explicit order and unavailable ids must be kept");
            var roundTrip = AppSettings.Parse(new JavaScriptSerializer().Serialize(settings));
            Assert(roundTrip.MetricIds.SequenceEqual(expected), "unknown ids and order must survive serialization");
        });
        failed += Check("copy_deep_copies_metric_order", delegate {
            var original = AppSettings.Parse("{\"MetricIds\":[\"cpu.usage\",\"missing\"]}");
            var copy = original.Copy();
            copy.MetricIds[0] = "memory.used";
            copy.Theme = "Dark";
            Assert(!object.ReferenceEquals(copy.MetricIds, original.MetricIds) && original.MetricIds[0] == "cpu.usage" && original.Theme == "Light", "draft edits must not mutate the source settings");
        });
        failed += Check("empty_null_duplicate_and_blank_selections_are_rejected", delegate {
            foreach (string json in new[] { "{\"MetricIds\":[]}", "{\"MetricIds\":null}", "{\"MetricIds\":[\"cpu.usage\",\"cpu.usage\"]}", "{\"MetricIds\":[\" \"]}", "{\"MetricIds\":[null]}" })
                Reject(json);
            Reject("{\"ShowCpu\":false,\"ShowGpu\":false,\"ShowMemory\":false,\"ShowNetwork\":false}");
        });
        failed += Check("common_formats_and_missing_values", delegate {
            var previous = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
                Format("%", null, "—"); Format("%", 53.7, "54%"); Format("°C", 53.2, "53°C");
                Format("GiB", 24.25, "24.3 GiB"); Format("MiB", 1024, "1024.0 MiB");
                Format("V", 1.234, "1.23 V"); Format("W", 125.25, "125.3 W");
                Format("MHz", 999.9, "999.9 MHz"); Format("MHz", 1000, "1.00 GHz"); Format("MHz", 3600, "3.60 GHz");
                Format("RPM", 1500, "1500 RPM"); Format("FPS", 144, "144 FPS"); Format("", 12345, "12345");
                Format("s", 59, "0m 59s"); Format("s", 3661, "1h 1m"); Format("s", 90061, "1d 1h");
            }
            finally { CultureInfo.CurrentCulture = previous; }
        });
        failed += Check("throughput_kib_mib_gib_threshold_formats", delegate {
            Format("B/s", 0, "0.0 KiB/s"); Format("B/s", 1024, "1.0 KiB/s");
            Format("B/s", 1048575, "1024.0 KiB/s"); Format("B/s", 1048576, "1.0 MiB/s");
            Format("B/s", 1073741823, "1024.0 MiB/s"); Format("B/s", 1073741824, "1.0 GiB/s");
        });
        failed += Check("reserve_is_independent_of_current_value", delegate {
            foreach (string unit in new[] { "%", "°C", "B/s", "s", "MHz", "GiB", "MiB", "V", "RPM", "FPS", "", "W", "ms", "IOPS" })
            {
                var metric = new MetricInfo { Unit = unit, Value = null };
                string reserve = MetricCatalog.Reserve(metric);
                foreach (double value in new[] { 0, 1, 999.9, 1048576, 1073741824 })
                { metric.Value = value; Assert(MetricCatalog.Reserve(metric) == reserve, "reserve changed with value for " + unit); }
            }
        });
        failed += Check("throughput_reserve_covers_kib_mib_gib_switches", delegate {
            Widths("B/s", new[] { 0d, 1024, 1048575, 1048576, 1073741823, 1073741824, 10d * 1073741824 });
        });
        failed += Check("clock_reserve_covers_mhz_and_ghz_switch", delegate {
            Widths("MHz", new[] { 0d, 100, 999.9, 1000, 3600, 9999 });
        });
        failed += Check("common_unit_reserves_cover_representative_values", delegate {
            Widths("%", new[] { 0d, 53, 100 }); Widths("°C", new[] { -100d, 0, 125 });
            Widths("GiB", new[] { 0d, 32, 1024, 99999.9 }); Widths("MiB", new[] { 0d, 64, 1024, 99999.9 });
            Widths("V", new[] { 0d, 1.234, 12, 999 }); Widths("RPM", new[] { 0d, 1500, 10000, 99999 });
            Widths("FPS", new[] { 0d, 60, 144, 9999 }); Widths("", new[] { 0d, 12, 12345678 });
            Widths("W", new[] { 0d, 125.25, 1500 }); Widths("ms", new[] { 0d, 0.1, 999.9 });
            Widths("IOPS", new[] { 0d, 99999.9 }); Widths("s", new[] { 0d, 59, 3599, 86399, 999d * 86400 + 23 * 3600 });
        });
        string report = new JavaScriptSerializer().Serialize(new { passed = Cases.Count - failed, failed = failed, skipped = 0, cases = Cases, widthEvidence = WidthEvidence });
        File.WriteAllText(args[0], report, new UTF8Encoding(false));
        Console.WriteLine(new JavaScriptSerializer().Serialize(new { passed = Cases.Count - failed, failed = failed, skipped = 0, cases = Cases, widthMeasurements = WidthEvidence.Count }));
        return failed == 0 ? 0 : 1;
    }

    private static int Check(string name, Action action)
    {
        try { action(); Cases.Add(new { name = name, passed = true, detail = "" }); return 0; }
        catch (Exception error) { Cases.Add(new { name = name, passed = false, detail = error.Message }); return 1; }
    }
    private static void Reject(string json)
    {
        try { AppSettings.Parse(json); }
        catch (ArgumentException) { return; }
        throw new InvalidOperationException("Invalid selection accepted: " + json);
    }
    private static void Format(string unit, double? value, string expected)
    {
        string actual = MetricCatalog.Format(new MetricInfo { Unit = unit, Value = value });
        Assert(actual == expected, unit + " value " + value + ": expected '" + expected + "', actual '" + actual + "'");
    }
    private static void Widths(string unit, double[] values)
    {
        foreach (float scale in Scales)
        using (var font = new Font("Segoe UI", 13.5f * scale, FontStyle.Regular, GraphicsUnit.Pixel))
        {
            var metric = new MetricInfo { Unit = unit };
            string reserve = MetricCatalog.Reserve(metric);
            var flags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
            int reservedWidth = TextRenderer.MeasureText(reserve, font, Size.Empty, flags).Width;
            foreach (double value in values)
            {
                metric.Value = value;
                string formatted = MetricCatalog.Format(metric);
                int actualWidth = TextRenderer.MeasureText(formatted, font, Size.Empty, flags).Width;
                WidthEvidence.Add(new { unit = unit, value = value, scale = scale, reserve = reserve, formatted = formatted, reservedWidth = reservedWidth, actualWidth = actualWidth });
                Assert(actualWidth <= reservedWidth, unit + " value " + value + " at " + scale + "x: '" + formatted + "' is " + actualWidth + "px; reserve '" + reserve + "' is " + reservedWidth + "px");
            }
        }
    }
    private static void Assert(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
}
