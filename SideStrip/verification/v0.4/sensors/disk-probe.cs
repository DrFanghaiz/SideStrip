using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Principal;
using System.Threading;
using System.Web.Script.Serialization;

// A probe-only copy of the host integration contract.
internal sealed class MetricInfo
{
    public string Id, Name, ShortName, Group, Device, DeviceId, Unit, Status;
    public double? Value;
}

internal static class DiskProbe
{
    private static int Main(string[] args)
    {
        if (args.Length != 1) throw new ArgumentException("Usage: disk-probe.exe output.json");
        var watch = Stopwatch.StartNew();
        var samples = new List<object>();
        var readings = new List<MetricInfo[]>();
        var checks = new List<object>();
        int failures = 0;
        double openMilliseconds;
        using (var disks = new DiskMetrics())
        {
            openMilliseconds = watch.Elapsed.TotalMilliseconds;
            for (int sample = 0; sample < 3; sample++)
            {
                if (sample > 0) Thread.Sleep(1000);
                double start = watch.Elapsed.TotalMilliseconds;
                MetricInfo[] current = disks.Read();
                readings.Add(current);
                samples.Add(new { Timestamp = DateTimeOffset.Now.ToString("o"), ReadMilliseconds = watch.Elapsed.TotalMilliseconds - start, Metrics = current });
            }
        }
        MetricInfo[] first = readings[0], last = readings[2];
        Action<string, bool> check = delegate(string name, bool pass)
        {
            checks.Add(new { Name = name, Passed = pass });
            if (!pass) failures++;
        };
        check("first differential readings wait rather than fabricate zero", first.Where(m => !m.Id.EndsWith(":queue", StringComparison.Ordinal)).All(m => !m.Value.HasValue && m.Status.StartsWith("等待第二次采样", StringComparison.Ordinal)));
        check("physical disk instances and Windows total are exposed", last.Any(m => m.DeviceId == "pdh:disk:_Total") && last.Any(m => m.DeviceId != "pdh:disk:_Total"));
        check("all eight metrics per instance", last.GroupBy(m => m.DeviceId).All(g => g.Count() == 8));
        check("subsequent throughput and IOPS are readable", last.Where(m => m.Id.EndsWith(":read", StringComparison.Ordinal) || m.Id.EndsWith(":write", StringComparison.Ordinal) || m.Id.EndsWith(":read_iops", StringComparison.Ordinal) || m.Id.EndsWith(":write_iops", StringComparison.Ordinal)).All(m => m.Value.HasValue));
        check("current queue and average latencies are readable with correct units", last.Where(m => m.Id.EndsWith(":queue", StringComparison.Ordinal) || m.Id.EndsWith("_latency", StringComparison.Ordinal)).All(m => m.Value.HasValue && (m.Id.EndsWith(":queue", StringComparison.Ordinal) ? m.Unit == "" : m.Unit == "ms")));
        check("active time is finite bounded and describes idle basis", last.Where(m => m.Id.EndsWith(":active", StringComparison.Ordinal)).All(m => m.Value.HasValue && m.Value.Value >= 0 && m.Value.Value <= 100 && m.Status.Contains("空闲率") || m.Value.HasValue && m.Value.Value >= 0 && m.Value.Value <= 100 && m.Status.Contains("Idle Time")));
        check("identifiers are unique and stable", first.Select(m => m.Id).OrderBy(m => m).SequenceEqual(last.Select(m => m.Id).OrderBy(m => m)) && last.Select(m => m.Id).Distinct().Count() == last.Length);
        File.WriteAllText(args[0], new JavaScriptSerializer().Serialize(new
        {
            Elevated = new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator),
            OpenMilliseconds = openMilliseconds, Samples = samples,
            Passed = checks.Count - failures, Failed = failures, Skipped = 0, Checks = checks
        }), new System.Text.UTF8Encoding(false));
        Console.WriteLine("Passed=" + (checks.Count - failures) + " Failed=" + failures + " Skipped=0 Metrics=" + last.Length);
        return failures == 0 ? 0 : 1;
    }
}
