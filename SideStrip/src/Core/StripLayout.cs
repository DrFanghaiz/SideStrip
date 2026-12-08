using System;
using System.Collections.Generic;
using System.Drawing;

internal sealed class StripCell
{
    public string Id;
    public Rectangle Bounds;
}

internal sealed class StripLayoutResult
{
    public StripCell[] Cells;
    public int Width, Height, RowCount;
}

internal static class StripLayout
{
    private const int RowDip = 28;
    private const int PadDip = 8;
    private const int ToolsDip = 68;
    private const int InnerGapDip = 8;
    private const int GroupGapDip = 16;

    public static StripLayoutResult Create(string[] ids, int[] widths, int availableWidth, int maxHeight, float scale)
    {
        if (ids.Length == 0) throw new ArgumentException("请至少选择一项监控指标。");
        int padding = Pixels(PadDip, scale), tools = Pixels(ToolsDip, scale);
        if (availableWidth < padding * 2 + tools)
            throw new ArgumentException("显示器过窄，无法容纳设置和菜单按钮，请更换更宽的显示器。");
        for (int i = 0; i < ids.Length; i++)
            if (widths[i] > availableWidth - padding * 2 - tools)
                throw new ArgumentException("显示器无法完整容纳一个指标，请取消该指标或更换更宽的显示器。");

        int n = ids.Length;
        int contentRight = availableWidth - padding - tools;
        int cellBudget = contentRight - padding;
        var gaps = new int[n];
        for (int i = 1; i < n; i++)
            gaps[i] = SameGroup(ids[i - 1], ids[i]) ? Pixels(InnerGapDip, scale) : Pixels(GroupGapDip, scale);

        int[] rowOf = new int[n];
        if (RowWidth(widths, gaps, 0, n - 1) <= cellBudget)
        {
            // one row: all zero
        }
        else
        {
            int best = -1, bestDiff = int.MaxValue;
            for (int k = 1; k < n; k++)
            {
                int w1 = RowWidth(widths, gaps, 0, k - 1), w2 = RowWidth(widths, gaps, k, n - 1);
                if (w1 > cellBudget || w2 > cellBudget) continue;
                int diff = Math.Abs(w1 - w2);
                if (diff < bestDiff) { bestDiff = diff; best = k; }
            }
            if (best > 0)
            {
                for (int i = best; i < n; i++) rowOf[i] = 1;
            }
            else
            {
                // Fallback: greedy pack into as many rows as needed.
                int row = 0, x = padding;
                for (int i = 0; i < n; i++)
                {
                    if (i > 0 && x + gaps[i] + widths[i] > contentRight) { row++; x = padding; }
                    else if (i > 0) x += gaps[i];
                    rowOf[i] = row;
                    x += widths[i];
                }
            }
        }

        var cells = new StripCell[n];
        int currentRow = 0, cx = padding;
        for (int i = 0; i < n; i++)
        {
            if (i > 0)
            {
                if (rowOf[i] != rowOf[i - 1]) { currentRow = rowOf[i]; cx = padding; }
                else cx += gaps[i];
            }
            int top = Pixels(4 + currentRow * RowDip, scale);
            int bottom = Pixels(4 + (currentRow + 1) * RowDip, scale);
            cells[i] = new StripCell { Id = ids[i], Bounds = new Rectangle(cx, top, widths[i], bottom - top) };
            cx += widths[i];
        }

        int rows = rowOf[n - 1] + 1;
        int height = Pixels(8 + rows * RowDip, scale);
        if (height > maxHeight)
            throw new ArgumentException("已选 " + n + " 项需要 " + rows + " 行（" + height +
                " 像素），超过当前显示器可预留的 " + maxHeight + " 像素。请减少指标或更换显示器。");
        return new StripLayoutResult { Cells = cells, Width = availableWidth, Height = height, RowCount = rows };
    }

    private static int RowWidth(int[] widths, int[] gaps, int a, int b)
    {
        int w = 0;
        for (int i = a; i <= b; i++) { if (i > a) w += gaps[i]; w += widths[i]; }
        return w;
    }

    internal static bool SameGroup(string a, string b) { return GroupKey(a) == GroupKey(b); }

    internal static string GroupKey(string id)
    {
        if (string.IsNullOrEmpty(id)) return "";
        if (id.StartsWith("pdh:disk:", StringComparison.OrdinalIgnoreCase)
            || id.StartsWith("volume:", StringComparison.OrdinalIgnoreCase)) return "DISK";
        int dot = id.IndexOf('.');
        string head = (dot > 0 ? id.Substring(0, dot) : id).ToUpperInvariant();
        switch (head)
        {
            case "CPU": return "CPU";
            case "GPU": return "GPU";
            case "MEM": case "MEMORY": return "MEM";
            case "NET": case "NETWORK": case "DATA": case "TRAFFIC": return "NET";
            case "DISK": return "DISK";
            case "BAT": case "BATTERY": return "BAT";
            case "SYS": case "SYSTEM": case "DASH": return "SYS";
            default: return "OTHER";
        }
    }

    // 规范分组键；用户可在设置里调整先后顺序。
    internal static readonly string[] CanonicalGroupOrder = new[]{"CPU","GPU","MEM","DISK","NET","BAT","SYS","OTHER"};

    // 按用户设定顺序返回已知分组键，未列出的一律补在后面，避免升级后丢组。
    internal static string[] OrderGroups(string[] preferred)
    {
        var result=new List<string>();
        if(preferred!=null)
            foreach(string key in preferred)
                if(key!=null&&Array.IndexOf(CanonicalGroupOrder,key)>=0&&!result.Contains(key))result.Add(key);
        foreach(string key in CanonicalGroupOrder)if(!result.Contains(key))result.Add(key);
        return result.ToArray();
    }

    // 分组显示名与组内前缀：横条与设置预览共用，避免两处文案漂移。
    internal static string GroupTitle(string key)
    {
        switch (key)
        {
            case "CPU": return "CPU";
            case "GPU": return "GPU";
            case "MEM": return "内存";
            case "DISK": return "磁盘";
            case "NET": return "网络";
            case "BAT": return "电池";
            case "SYS": return "系统";
            default: return "其他";
        }
    }

    internal static string GroupPrefix(string key, MetricInfo item)
    {
        return GroupPrefix(key, item, null);
    }

    internal static string GroupPrefix(string key, MetricInfo item, MetricStyle style)
    {
        string custom = style == null || string.IsNullOrWhiteSpace(style.Label) ? "" : style.Label.Trim();
        if (key == "NET")
        {
            if (item.Id == "DATA.DayUp" || item.Id == "traffic.daily_up") return custom.Length != 0 ? custom : "日↑";
            if (item.Id == "DATA.DayDown" || item.Id == "traffic.daily_down") return custom.Length != 0 ? custom : "日↓";
            if (custom.Length != 0) return custom;
            return item.ShortName.Contains("下") || item.Id.EndsWith(".Down", StringComparison.OrdinalIgnoreCase)
                || item.Id.EndsWith(".download", StringComparison.OrdinalIgnoreCase) ? "↓" : "↑";
        }
        if (key == "DISK")
        {
            if (item.Id == "DISK.Temp" || item.Unit == "°C") return custom;
            if (custom.Length != 0) return custom;
            if (item.ShortName.Contains("写") || item.Id.EndsWith(".Write", StringComparison.OrdinalIgnoreCase)
                || item.Id.EndsWith(":write", StringComparison.OrdinalIgnoreCase)) return "写";
            if (item.ShortName.Contains("读") || item.Id.EndsWith(".Read", StringComparison.OrdinalIgnoreCase)
                || item.Id.EndsWith(":read", StringComparison.OrdinalIgnoreCase)) return "读";
            return MetricCatalog.DisplayName(item, style ?? new MetricStyle());
        }
        if (key == "CPU")
        {
            if (custom.Length != 0) return custom;
            if (item.Id == "CPU.CoreMax" || item.Id == "system.cpu_coremax") return "峰";
            if (item.Id == "CPU.Pump") return "泵";
            return "";
        }
        if (key == "GPU") return custom;
        if (key == "SYS" || key == "OTHER") return MetricCatalog.DisplayName(item, style ?? new MetricStyle());
        return custom;
    }

    private static int Pixels(int dip, float scale) { return (int)Math.Round(dip * scale); }
}