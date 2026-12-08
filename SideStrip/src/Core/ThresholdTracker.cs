using System;
using System.Collections.Generic;
using System.Diagnostics;

internal enum ThresholdLevel { Normal, Warn, Critical }

internal sealed class ThresholdTracker
{
    private struct Starts
    {
        public long? Warn, Critical;
    }

    private readonly Dictionary<string, Starts> pending = new Dictionary<string, Starts>(StringComparer.Ordinal);

    public ThresholdLevel Evaluate(string id, double? value, MetricThreshold threshold, int holdSec, long nowTicks)
    {
        bool critical = threshold != null && threshold.Crit > 0 && value >= threshold.Crit;
        bool warn = threshold != null && threshold.Warn > 0 && value >= threshold.Warn;
        var raw = critical ? ThresholdLevel.Critical : warn ? ThresholdLevel.Warn : ThresholdLevel.Normal;
        if (holdSec <= 0 || raw == ThresholdLevel.Normal)
        {
            pending.Remove(id);
            return raw;
        }

        Starts starts;
        pending.TryGetValue(id, out starts);
        starts.Warn = warn ? starts.Warn ?? nowTicks : (long?)null;
        starts.Critical = critical ? starts.Critical ?? nowTicks : (long?)null;
        pending[id] = starts;
        long duration = holdSec * Stopwatch.Frequency;
        if (nowTicks - starts.Critical >= duration) return ThresholdLevel.Critical;
        if (nowTicks - starts.Warn >= duration) return ThresholdLevel.Warn;
        return ThresholdLevel.Normal;
    }

    public void Reset() { pending.Clear(); }

    public void Prune(HashSet<string> activeIds)
    {
        foreach (string id in new List<string>(pending.Keys))
            if (!activeIds.Contains(id)) pending.Remove(id);
    }
}
