using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

// Shared capsule measurement and drawing for both the live MonitorBar and StripPreview.
internal static class StripRenderer
{
    private const TextFormatFlags TextFlags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.Left | TextFormatFlags.VerticalCenter;

    public static int TextWidth(IDeviceContext context, string text, Font font)
    {
        const TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
        return context == null ? TextRenderer.MeasureText(text, font, Size.Empty, flags).Width :
            TextRenderer.MeasureText(context, text, font, Size.Empty, flags).Width;
    }

    private static int R(float value) { return (int)Math.Round(value); }

    public static int MeasureFormattedText(IDeviceContext context, string text, string metricUnit, Font valueFont, Font unitFont, float scale)
    {
        if (text == "—" || metricUnit == "s") return TextWidth(context, text, valueFont);
        string number, unit;
        MetricCatalog.SplitValue(text, out number, out unit);
        int width = TextWidth(context, number, valueFont);
        if (unit.Length != 0)
        {
            int gap = (unit == "%" || unit == "°C") ? 0 : R(2.5f * scale);
            width += gap + TextWidth(context, unit, unitFont);
        }
        return width;
    }

    public static int MeasureGroup(
        IDeviceContext context,
        string groupKey,
        string groupTitle,
        IList<MetricInfo> items,
        AppSettings options,
        IDictionary<string, MetricInfo> current,
        IDictionary<string, string> valueReservations,
        bool mutateReservations,
        Font titleFont,
        Font labelFont,
        Font valueFont,
        Font unitFont,
        float scale,
        IDictionary<string, int> allocatedValueWidths = null)
    {
        int barW = Math.Max(2, R(2.5f * scale));
        int width = R(8 * scale) + barW + R(5 * scale) + TextWidth(context, groupTitle, titleFont) + R(7 * scale);
        for (int i = 0; i < items.Count; i++)
        {
            if (i > 0) width += R(8 * scale);
            var item = items[i];
            var style = options.StyleFor(item.Id);
            string prefix = StripLayout.GroupPrefix(groupKey, item, style);
            if (prefix.Length != 0) width += TextWidth(context, prefix, labelFont) + R(3.5f * scale);

            string reserveKey = style.Decimals < 0 ? item.Id : item.Id + "|precision:" + style.Decimals;
            int valueWidth;
            MetricInfo live = null;
            string liveText = null;
            if (current != null)
            {
                if (current.TryGetValue(item.Id, out live))
                {
                    liveText = MetricCatalog.Format(live, style);
                    valueWidth = MeasureFormattedText(context, liveText, item.Unit, valueFont, unitFont, scale);
                }
                else
                {
                    valueWidth = MeasureFormattedText(context, MetricCatalog.Reserve(item, style), item.Unit, valueFont, unitFont, scale);
                }
            }
            else
            {
                if (item.Value.HasValue || !string.IsNullOrEmpty(item.TextValue))
                {
                    liveText = MetricCatalog.Format(item, style);
                    valueWidth = MeasureFormattedText(context, liveText, item.Unit, valueFont, unitFont, scale);
                }
                else
                {
                    valueWidth = MeasureFormattedText(context, MetricCatalog.Reserve(item, style), item.Unit, valueFont, unitFont, scale);
                }
            }

            if (valueReservations != null)
            {
                string reserved;
                if (valueReservations.TryGetValue(reserveKey, out reserved))
                    valueWidth = Math.Max(valueWidth, MeasureFormattedText(context, reserved, item.Unit, valueFont, unitFont, scale));
                if (liveText != null && mutateReservations)
                    valueReservations[reserveKey] = liveText;
            }
            if (allocatedValueWidths != null) allocatedValueWidths[item.Id] = valueWidth;
            width += valueWidth;
        }
        width += R(8 * scale);
        return width;
    }

    public static void DrawGroup(
        Graphics g,
        Rectangle bounds,
        string groupKey,
        string groupTitle,
        IList<MetricInfo> items,
        AppSettings options,
        IDictionary<string, MetricInfo> current,
        Palette colors,
        Font titleFont,
        Font labelFont,
        Font valueFont,
        Font unitFont,
        float scale,
        bool hovered,
        bool samplingError,
        Func<string, MetricInfo, Color> valueColorFor)
    {
        float padY = Math.Max(1.5f, 2f * scale);
        var slab = new RectangleF(bounds.X + 0.5f, bounds.Y + padY, Math.Max(2f, bounds.Width - 1f), Math.Max(4f, bounds.Height - 2f * padY));
        float radius = Math.Max(3f, 7f * scale);

        bool hasWarn = false, hasCrit = false;
        for (int i = 0; i < items.Count; i++)
        {
            MetricInfo item = items[i], live;
            if (current == null) live = item;
            else if (!current.TryGetValue(item.Id, out live)) live = null;
            if (live == null) continue;
            Color vc = valueColorFor(item.Id, live);
            if (vc == colors.Critical) hasCrit = true;
            else if (vc == colors.Warn) hasWarn = true;
        }

        if (!colors.Dark)
        {
            Ui.Stroke(g, Color.FromArgb(14, 15, 23, 42), new RectangleF(slab.X + 0.5f, slab.Y + 1f, slab.Width - 1f, slab.Height), radius, 1f);
        }

        Color fill = hovered ? colors.PillHover : colors.Pill;
        if (hasCrit) fill = Ui.Blend(fill, colors.Critical, colors.Dark ? 0.14f : 0.06f);
        else if (hasWarn) fill = Ui.Blend(fill, colors.Warn, colors.Dark ? 0.12f : 0.05f);
        Ui.Fill(g, fill, slab, radius);

        Color border = hasCrit ? Ui.Blend(colors.Critical, colors.PillBorder, 0.45f)
            : hasWarn ? Ui.Blend(colors.Warn, colors.PillBorder, 0.45f)
            : hovered ? Ui.Blend(colors.Accent, colors.PillBorder, 0.45f)
            : colors.PillBorder;
        Ui.Stroke(g, border, slab, radius, 1f);

        float barW = Math.Max(1.5f, 2.5f * scale);
        float barH = Math.Min(slab.Height - 5f * scale, Math.Max(5f, 11f * scale));
        float barX = bounds.X + R(8 * scale);
        float barY = slab.Y + (slab.Height - barH) / 2f;
        Color accentBar = hasCrit ? colors.Critical : hasWarn ? colors.Warn : colors.GroupAccent(groupKey);
        Ui.Fill(g, accentBar, new RectangleF(barX, barY, barW, barH), barW / 2f);

        int x = R(barX + barW + 5f * scale);
        int titleW = TextWidth(g, groupTitle, titleFont);
        TextRenderer.DrawText(g, groupTitle, titleFont, new Rectangle(x, bounds.Y, titleW, bounds.Height), colors.Muted, TextFlags);
        x += titleW + R(7 * scale);

        for (int i = 0; i < items.Count; i++)
        {
            if (i > 0) x += R(8 * scale);
            var item = items[i];
            var style = options.StyleFor(item.Id);
            string prefix = StripLayout.GroupPrefix(groupKey, item, style);
            if (prefix.Length != 0)
            {
                int prefixW = TextWidth(g, prefix, labelFont);
                TextRenderer.DrawText(g, prefix, labelFont, new Rectangle(x, bounds.Y, prefixW, bounds.Height), colors.Muted, TextFlags);
                x += prefixW + R(3.5f * scale);
            }

            MetricInfo live;
            if (current == null) live = item;
            else if (!current.TryGetValue(item.Id, out live)) live = null;
            string text = live != null ? MetricCatalog.Format(live, style) : "—";
            Color valueColor = samplingError ? colors.Warning : (text == "—" ? colors.Muted : valueColorFor(item.Id, live));

            if (samplingError || text == "—" || item.Unit == "s")
            {
                int w = TextWidth(g, text, valueFont);
                TextRenderer.DrawText(g, text, valueFont, new Rectangle(x, bounds.Y, w, bounds.Height), valueColor, TextFlags);
                x += w;
            }
            else
            {
                string number, unit;
                MetricCatalog.SplitValue(text, out number, out unit);
                int numW = TextWidth(g, number, valueFont);
                TextRenderer.DrawText(g, number, valueFont, new Rectangle(x, bounds.Y, numW, bounds.Height), valueColor, TextFlags);
                x += numW;
                if (unit.Length != 0)
                {
                    int uGap = (unit == "%" || unit == "°C") ? 0 : R(2.5f * scale);
                    x += uGap;
                    int unitW = TextWidth(g, unit, unitFont);
                    TextRenderer.DrawText(g, unit, unitFont, new Rectangle(x, bounds.Y, unitW, bounds.Height), colors.Muted, TextFlags);
                    x += unitW;
                }
            }
        }
    }
}

// Draws the strip at its real width and row count, using the current draft styles and live readings.
internal sealed class StripPreview : Control
{
    public Palette Colors;
    public Func<string, MetricInfo> Lookup;
    public float ScaleFactor = 1;
    private AppSettings draft;
    private int targetWidth;
    private StripLayoutResult layout;
    private string failure;
    private float dpiScale = 1;
    private Font labelFont, valueFont, unitFont, groupTitleFont;
    private string cachedFamily;
    private FontStyle cachedStyle;
    private float cachedLabelSize, cachedValueSize, cachedUnitSize, cachedGroupSize;
    private bool resizing;

    public StripPreview()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        TabStop = false; AccessibleRole = AccessibleRole.Graphic;
    }

    public float RenderScale { get { return layout == null || Width <= 0 ? 0f : Width / (float)layout.Width; } }
    public int MaxHeight;

    public void SetData(AppSettings options, Screen target, float targetScale)
    {
        draft = options == null ? null : options.Copy();
        targetWidth = target == null ? 0 : target.Bounds.Width;
        if (targetScale > 0.1f) dpiScale = targetScale;
        Rebuild();
    }
    public void SetTarget(AppSettings options, DisplayTarget target)
    {
        draft = options == null ? null : options.Copy();
        targetWidth = target == null ? 0 : target.Bounds.Width;
        if (target != null && target.DpiScale > 0.1f) dpiScale = target.DpiScale;
        Rebuild();
    }

    private MetricInfo Find(string id)
    {
        MetricInfo item = Lookup == null ? null : Lookup(id);
        return item ?? MetricCatalog.Unknown(id);
    }

    private sealed class PreviewGroup
    {
        public string Key, Title;
        public readonly List<MetricInfo> Items = new List<MetricInfo>();
    }

    private List<PreviewGroup> Groups()
    {
        var map = new Dictionary<string, PreviewGroup>(StringComparer.Ordinal);
        foreach (string id in draft.MetricIds)
        {
            var item = Find(id); string key = StripLayout.GroupKey(id);
            PreviewGroup group;
            if (!map.TryGetValue(key, out group)) { group = new PreviewGroup { Key = key, Title = StripLayout.GroupTitle(key) }; map[key] = group; }
            group.Items.Add(item);
        }
        var order = StripLayout.OrderGroups(draft.GroupOrder);
        var list = new List<PreviewGroup>();
        foreach (string key in order) { PreviewGroup group; if (map.TryGetValue(key, out group)) list.Add(group); }
        foreach (var pair in map) if (Array.IndexOf(order, pair.Key) < 0) list.Add(pair.Value);
        return list;
    }

    private float ValueSize { get { float size = draft.BarFontSize >= 9 ? draft.BarFontSize : 13.5f; return size * dpiScale; } }
    private float LabelSize { get { float size = draft.BarFontSize >= 9 ? draft.BarFontSize : 13.5f; return Math.Max(8f, size - 2.5f) * dpiScale; } }
    private float UnitSize { get { float size = draft.BarFontSize >= 9 ? draft.BarFontSize : 13.5f; return Math.Max(7f, size - 3f) * dpiScale; } }
    private float GroupSize { get { float size = draft.BarFontSize >= 9 ? draft.BarFontSize : 13.5f; return Math.Max(8f, size - 2f) * dpiScale; } }
    private string ValueFamily { get { return string.IsNullOrEmpty(draft.BarFont) ? "Segoe UI" : draft.BarFont; } }
    private FontStyle ValueStyle { get { return draft.BarFontBold ? FontStyle.Bold : FontStyle.Regular; } }

    private void Rebuild()
    {
        layout = null; failure = null;
        if (draft == null || targetWidth <= 0 || Width <= 0) { UpdateHeight(); Invalidate(); return; }
        string[] ids = draft.MetricIds;
        if (ids == null || ids.Length == 0) { failure = "尚未选择指标"; UpdateHeight(); Invalidate(); return; }
        try
        {
            var groups = Groups();
            var keys = new string[groups.Count];
            var widths = new int[groups.Count];
            using (var context = CreateGraphics())
            using (var titles = new Font("Microsoft YaHei UI", GroupSize, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var labels = new Font("Microsoft YaHei UI", LabelSize, FontStyle.Regular, GraphicsUnit.Pixel))
            using (var values = new Font(ValueFamily, ValueSize, ValueStyle, GraphicsUnit.Pixel))
            using (var units = new Font(ValueFamily, UnitSize, FontStyle.Regular, GraphicsUnit.Pixel))
            {
                for (int i = 0; i < groups.Count; i++)
                {
                    keys[i] = groups[i].Key;
                    widths[i] = StripRenderer.MeasureGroup(context, groups[i].Key, groups[i].Title, groups[i].Items,
                        draft, null, null, false, titles, labels, values, units, dpiScale);
                }
            }
            layout = StripLayout.Create(keys, widths, targetWidth, 5000, dpiScale);
        }
        catch (ArgumentException error) { failure = error.Message; }
        UpdateHeight(); Invalidate();
    }

    private void UpdateHeight()
    {
        if (resizing) return;
        int minH = (int)Math.Round(40 * ScaleFactor);
        int barH = layout == null ? minH : (int)Math.Round(layout.Height * (Width / (float)layout.Width));
        int next = Math.Max(barH, minH);
        next = Math.Min(next, (int)Math.Round(230 * ScaleFactor));
        if (MaxHeight > 0) next = Math.Min(next, MaxHeight);
        if (Height == next) return;
        resizing = true; Height = next; resizing = false;
    }

    private void EnsureFonts(float factor)
    {
        float labelSize = LabelSize * factor;
        float valueSize = ValueSize * factor;
        float unitSize = UnitSize * factor;
        float groupSize = GroupSize * factor;
        string family = ValueFamily;
        FontStyle style = ValueStyle;
        if (labelFont != null && valueFont != null && unitFont != null && groupTitleFont != null
            && cachedFamily == family && cachedStyle == style
            && Math.Abs(cachedLabelSize - labelSize) < 0.05f
            && Math.Abs(cachedValueSize - valueSize) < 0.05f
            && Math.Abs(cachedUnitSize - unitSize) < 0.05f
            && Math.Abs(cachedGroupSize - groupSize) < 0.05f) return;
        if (labelFont != null) labelFont.Dispose();
        if (valueFont != null) valueFont.Dispose();
        if (unitFont != null) unitFont.Dispose();
        if (groupTitleFont != null) groupTitleFont.Dispose();
        labelFont = new Font("Microsoft YaHei UI", Math.Max(6f, labelSize), FontStyle.Regular, GraphicsUnit.Pixel);
        valueFont = new Font(family, Math.Max(6f, valueSize), style, GraphicsUnit.Pixel);
        unitFont = new Font(family, Math.Max(5.5f, unitSize), FontStyle.Regular, GraphicsUnit.Pixel);
        groupTitleFont = new Font("Microsoft YaHei UI", Math.Max(6f, groupSize), FontStyle.Bold, GraphicsUnit.Pixel);
        cachedFamily = family; cachedStyle = style;
        cachedLabelSize = labelSize; cachedValueSize = valueSize;
        cachedUnitSize = unitSize; cachedGroupSize = groupSize;
    }

    protected override void OnSizeChanged(EventArgs e)
    { base.OnSizeChanged(e); if (resizing) return; UpdateHeight(); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.Clear(BackColor);
        if (Colors == null) return;
        if (layout == null || layout.Width <= 0)
        {
            TextRenderer.DrawText(g, failure ?? "暂无预览", Font, ClientRectangle, Colors.Muted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
            return;
        }
        float factor = Width / (float)layout.Width;
        EnsureFonts(factor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var card = new RectangleF(0.5f, 0.5f, Math.Max(1f, Width - 1f), Math.Max(1f, Height - 1f));
        float bezelRadius = 8f * ScaleFactor;
        Ui.Fill(g, Colors.Track, card, bezelRadius);

        int barH = Math.Min(Height, Math.Max(1, (int)Math.Round(layout.Height * factor)));
        int offsetY = Math.Max(0, (Height - barH) / 2);
        var state = g.Save();
        using (var clipPath = Ui.Round(card, bezelRadius))
        {
            g.SetClip(clipPath);
            g.FillRectangle(Ui.BrushOf(Colors.Bar), 0f, offsetY, Width, barH);
            if (offsetY > 0)
            {
                g.DrawLine(Ui.PenOf(Colors.Line, 1f), 0, offsetY, Width, offsetY);
                g.DrawLine(Ui.PenOf(Colors.Line, 1f), 0, offsetY + barH, Width, offsetY + barH);
            }
            var groups = Groups();
            float drawScale = dpiScale * factor;
            for (int i = 0; i < layout.Cells.Length; i++)
            {
                var b = layout.Cells[i].Bounds;
                var scaled = new Rectangle(
                    (int)Math.Round(b.X * factor),
                    offsetY + (int)Math.Round(b.Y * factor),
                    (int)Math.Round(b.Width * factor),
                    (int)Math.Round(b.Height * factor));
                PreviewGroup group = groups[Math.Min(i, groups.Count - 1)];
                StripRenderer.DrawGroup(g, scaled, group.Key, group.Title, group.Items, draft, null,
                    Colors, groupTitleFont, labelFont, valueFont, unitFont, drawScale, false, false, ThresholdColor);
            }
            int icon = (int)Math.Round(16 * drawScale), insetY = offsetY + (int)Math.Round(9 * drawScale);
            Ui.Icon(g, "settings", Colors.Muted, Width - (int)Math.Round(56 * drawScale), insetY, icon);
            Ui.Icon(g, "more", Colors.Muted, Width - (int)Math.Round(26 * drawScale), insetY, icon);
            g.Restore(state);
        }
        Ui.Stroke(g, Colors.Line, card, bezelRadius, 1f);
    }

    private Color ThresholdColor(string id, MetricInfo item)
    {
        MetricThreshold threshold;
        if (draft == null || draft.Thresholds == null || !draft.Thresholds.TryGetValue(id, out threshold)) return Colors.Ink;
        if (item == null || !item.Value.HasValue || item.Unit.Length == 0) return Colors.Ink;
        double value = item.Value.Value;
        if (threshold.Crit > 0 && value >= threshold.Crit) return Colors.Critical;
        if (threshold.Warn > 0 && value >= threshold.Warn) return Colors.Warn;
        return Colors.Ink;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (labelFont != null) labelFont.Dispose();
            if (valueFont != null) valueFont.Dispose();
            if (unitFont != null) unitFont.Dispose();
            if (groupTitleFont != null) groupTitleFont.Dispose();
        }
        base.Dispose(disposing);
    }
}
