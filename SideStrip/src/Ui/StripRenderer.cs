using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

// Shared capsule measurement and drawing for both the live MonitorBar and StripPreview.
internal static class StripRenderer
{
    private const TextFormatFlags TextFlags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.Left | TextFormatFlags.VerticalCenter;

    public static void DrawEdge(Graphics g, Rectangle bar, bool dockBottom, Palette colors, float scale)
    {
        int edge = dockBottom ? bar.Top : bar.Bottom - 1;
        int depth = Math.Min(bar.Height - 1, Math.Max(1, (int)Math.Round(3.5f * scale)));
        Color shade = colors.Dark ? Color.FromArgb(26, 0, 0, 0) : Color.FromArgb(12, 15, 23, 42);
        // Antialiasing would split each scanline across two physical pixels.
        var smoothing = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.None;
        for (int i = 0; i < depth; i++)
        {
            int alpha = (int)Math.Round(shade.A * (1.0 - (double)i / depth));
            g.FillRectangle(Ui.BrushOf(Color.FromArgb(alpha, shade)), bar.X, edge + (dockBottom ? i + 1 : -i - 1), bar.Width, 1);
        }
        g.FillRectangle(Ui.BrushOf(colors.BarEdge), bar.X, edge, bar.Width, 1);
        g.SmoothingMode = smoothing;
    }

    private sealed class FontSig
    {
        public readonly string Name;
        public readonly float Size;
        public readonly FontStyle Style;
        public readonly GraphicsUnit Unit;
        public FontSig(Font f) { Name = f.Name; Size = f.Size; Style = f.Style; Unit = f.Unit; }
        public bool Equals(FontSig other) { return Name == other.Name && Size == other.Size && Style == other.Style && Unit == other.Unit; }
    }

    private sealed class FontWidthBucket
    {
        public FontSig Sig;
        public readonly Dictionary<string, int> Widths = new Dictionary<string, int>(128, StringComparer.Ordinal);
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Font, FontSig> FontSignatures =
        new System.Runtime.CompilerServices.ConditionalWeakTable<Font, FontSig>();
    private static readonly object WidthCacheGate = new object();
    private static readonly List<FontWidthBucket> WidthBuckets = new List<FontWidthBucket>(8);

    public static int TextWidth(IDeviceContext context, string text, Font font)
    {
        if (string.IsNullOrEmpty(text)) return 0;
        var sig = FontSignatures.GetValue(font, f => new FontSig(f));
        lock (WidthCacheGate)
        {
            FontWidthBucket bucket = null;
            for (int i = 0; i < WidthBuckets.Count; i++)
            {
                if (WidthBuckets[i].Sig.Equals(sig)) { bucket = WidthBuckets[i]; break; }
            }
            if (bucket != null)
            {
                int cached;
                if (bucket.Widths.TryGetValue(text, out cached)) return cached;
            }
            const TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
            int measured = context == null
                ? TextRenderer.MeasureText(text, font, Size.Empty, flags).Width
                : TextRenderer.MeasureText(context, text, font, Size.Empty, flags).Width;
            if (bucket == null)
            {
                if (WidthBuckets.Count >= 12) WidthBuckets.RemoveAt(0);
                bucket = new FontWidthBucket { Sig = sig };
                WidthBuckets.Add(bucket);
            }
            if (bucket.Widths.Count >= 384) bucket.Widths.Clear();
            bucket.Widths[text] = measured;
            return measured;
        }
    }

    internal static float ValueFontDip(AppSettings options)
    {
        float size = options.BarFontSize;
        if (!options.ShowMicroBars) return size;
        // Keep the maximum font size above the meter at each density.
        if (options.BarDensity == "Compact") return Math.Min(size, 18f);
        if (options.BarDensity == "Standard") return Math.Min(size, 22f);
        return size;
    }

    private static int R(float value) { return (int)Math.Round(value); }

    private struct ValueLayout
    {
        public string Number, Unit;
        public int NumberWidth, UnitGap, UnitWidth;
        public int Width { get { return NumberWidth + UnitGap + UnitWidth; } }
    }

    private struct ItemLayout
    {
        public string Prefix;
        public int PrefixWidth, PrefixGap, SlotWidth;
        public MetricInfo Live;
        public ValueLayout Value;
        public int Width { get { return PrefixWidth + PrefixGap + SlotWidth; } }
    }

    private static ValueLayout MeasureValue(IDeviceContext context, string text, string metricUnit,
        Font valueFont, Font unitFont, float scale)
    {
        string number = text, unit = "";
        if (metricUnit != "s") MetricCatalog.SplitValue(text, out number, out unit);
        return new ValueLayout {
            Number = number, Unit = unit, NumberWidth = TextWidth(context, number, valueFont),
            UnitGap = unit.Length == 0 || unit == "%" || unit == "°C" ? 0 : R(2.5f * scale),
            UnitWidth = unit.Length == 0 ? 0 : TextWidth(context, unit, unitFont)
        };
    }

    public static int MeasureFormattedText(IDeviceContext context, string text, string metricUnit, Font valueFont, Font unitFont, float scale)
    {
        return MeasureValue(context, text, metricUnit, valueFont, unitFont, scale).Width;
    }

    private static ItemLayout ComputeItemLayout(IDeviceContext context, string groupKey, MetricInfo item,
        AppSettings options, IDictionary<string, MetricInfo> current, IDictionary<string, string> valueReservations,
        bool mutateReservations, Font labelFont, Font valueFont, Font unitFont, float scale)
    {
        var style = options.StyleFor(item.Id);
        string prefix = StripLayout.GroupPrefix(groupKey, item, style);
        MetricInfo live;
        if (current == null) live = item;
        else current.TryGetValue(item.Id, out live);
        string text = live == null ? "—" : MetricCatalog.Format(live, style);
        var value = MeasureValue(context, text, item.Unit, valueFont, unitFont, scale);
        int reservedWidth = MeasureFormattedText(context, MetricCatalog.StripReserve(item, style), item.Unit, valueFont, unitFont, scale);
        if (valueReservations != null)
        {
            string key = style.Decimals < 0 ? item.Id : item.Id + "|precision:" + style.Decimals;
            string reserved;
            if (valueReservations.TryGetValue(key, out reserved))
                reservedWidth = Math.Max(reservedWidth, MeasureFormattedText(context, reserved, item.Unit, valueFont, unitFont, scale));
            // Grow only when a reading exceeds its reserved slot.
            if (mutateReservations && value.Width > reservedWidth) valueReservations[key] = text;
        }
        return new ItemLayout {
            Prefix = prefix, PrefixWidth = prefix.Length == 0 ? 0 : TextWidth(context, prefix, labelFont),
            PrefixGap = prefix.Length == 0 ? 0 : R(3.5f * scale),
            SlotWidth = Math.Max(reservedWidth, value.Width), Live = live, Value = value
        };
    }

    private static int TitleX(float scale) { return R(8 * scale) + Math.Max(2, R(2.5f * scale)) + R(5 * scale); }

    private static float TitleGapDip(AppSettings options)
    {
        if (options != null && options.BarDensity == "Compact") return 5.5f;
        if (options != null && options.BarDensity == "Comfortable") return 8.5f;
        return 7f;
    }

    private static float ItemGapDip(AppSettings options)
    {
        if (options != null && options.BarDensity == "Compact") return 6f;
        if (options != null && options.BarDensity == "Comfortable") return 10f;
        return 8f;
    }

    internal static int[] MeasureItemPositions(IDeviceContext context, string groupKey, string groupTitle,
        IList<MetricInfo> items, AppSettings options, IDictionary<string, MetricInfo> current,
        IDictionary<string, string> valueReservations, Font titleFont, Font labelFont, Font valueFont, Font unitFont, float scale)
    {
        var positions = new int[items.Count];
        int itemGap = R(ItemGapDip(options) * scale);
        int x = TitleX(scale) + TextWidth(context, groupTitle, titleFont) + R(TitleGapDip(options) * scale);
        for (int i = 0; i < items.Count; i++)
        {
            positions[i] = x;
            x += ComputeItemLayout(context, groupKey, items[i], options, current, valueReservations,
                false, labelFont, valueFont, unitFont, scale).Width + itemGap;
        }
        return positions;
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
        int itemGap = R(ItemGapDip(options) * scale);
        int width = TitleX(scale) + TextWidth(context, groupTitle, titleFont) + R(TitleGapDip(options) * scale);
        for (int i = 0; i < items.Count; i++)
        {
            var entry = ComputeItemLayout(context, groupKey, items[i], options, current, valueReservations,
                mutateReservations, labelFont, valueFont, unitFont, scale);
            if (allocatedValueWidths != null) allocatedValueWidths[items[i].Id] = entry.SlotWidth;
            width += entry.Width + itemGap;
        }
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
        Func<string, MetricInfo, Color> valueColorFor,
        IDictionary<string, string> valueReservations = null)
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

        Color fill = colors.PillFill(hovered, hasCrit ? ThresholdLevel.Critical : hasWarn ? ThresholdLevel.Warn : ThresholdLevel.Normal);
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

        int itemGap = R(ItemGapDip(options) * scale);
        int x = bounds.X + TitleX(scale);
        int titleW = TextWidth(g, groupTitle, titleFont);
        TextRenderer.DrawText(g, groupTitle, titleFont, new Rectangle(x, bounds.Y, titleW, bounds.Height), colors.Muted, fill, TextFlags);
        x += titleW + R(TitleGapDip(options) * scale);

        for (int i = 0; i < items.Count; i++)
        {
            var item = items[i];
            var entry = ComputeItemLayout(g, groupKey, item, options, current, valueReservations,
                false, labelFont, valueFont, unitFont, scale);
            var value = entry.Value;
            var live = entry.Live;
            int itemRight = x + entry.Width;
            int maxContentRight = bounds.Right - R(Math.Min(6f, ItemGapDip(options)) * scale);
            if (itemRight > maxContentRight) itemRight = Math.Max(x + entry.PrefixWidth + entry.PrefixGap + value.Width, maxContentRight);
            bool microBar = options.ShowMicroBars && item.Unit == "%" && live != null && live.Value.HasValue && !samplingError;
            int textY = bounds.Y - (microBar ? R(scale) : 0);
            if (entry.PrefixWidth > 0)
                TextRenderer.DrawText(g, entry.Prefix, labelFont, new Rectangle(x, textY, entry.PrefixWidth, bounds.Height), colors.Muted, fill, TextFlags);

            Color valueColor = samplingError ? colors.Warning : value.Number == "—" ? colors.Muted : valueColorFor(item.Id, live);
            int valueX = itemRight - value.Width;
            TextRenderer.DrawText(g, value.Number, valueFont, new Rectangle(valueX, textY, value.NumberWidth, bounds.Height), valueColor, fill, TextFlags);
            if (value.UnitWidth > 0)
                TextRenderer.DrawText(g, value.Unit, unitFont,
                    new Rectangle(valueX + value.NumberWidth + value.UnitGap, textY, value.UnitWidth, bounds.Height), colors.Muted, fill, TextFlags);

            if (microBar)
            {
                float height = Math.Max(1.5f, 2f * scale), y = slab.Bottom - Math.Max(2.5f, 3.5f * scale);
                Color track = Ui.Blend(colors.Line, fill, colors.Dark ? 0.35f : 0.45f);
                Color progress = valueColor == colors.Critical || valueColor == colors.Warn ? valueColor
                    : Ui.Blend(colors.GroupAccent(groupKey), fill, colors.Dark ? 0.15f : 0.22f);
                Ui.Fill(g, track, new RectangleF(x, y, entry.Width, height), height / 2f);
                float width = (float)(Math.Max(0, Math.Min(100, live.Value.Value)) / 100.0 * entry.Width);
                if (width > 0) Ui.Fill(g, progress, new RectangleF(x, y, width, height), height / 2f);
            }
            x = itemRight + itemGap;
        }
    }
}

// Draws the strip at its real width and row count, using the current draft styles and live readings.
internal sealed class StripPreview : Control
{
    public Palette Colors = null;
    public Func<string, MetricInfo> Lookup = null;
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
    private int ShadowHeight { get { return Math.Max(2, (int)Math.Round(7f * dpiScale * RenderScale)); } }
    public int MaxHeight = 0;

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

    private float ValueSize { get { return StripRenderer.ValueFontDip(draft) * dpiScale; } }
    private float LabelSize { get { return Math.Max(8f, StripRenderer.ValueFontDip(draft) - 2.5f) * dpiScale; } }
    private float UnitSize { get { return Math.Max(7f, StripRenderer.ValueFontDip(draft) - 3f) * dpiScale; } }
    private float GroupSize { get { return Math.Max(8f, StripRenderer.ValueFontDip(draft) - 2f) * dpiScale; } }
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
            layout = StripLayout.Create(keys, widths, targetWidth, 5000, dpiScale, draft.BarAlign, draft.BarDensity);
        }
        catch (ArgumentException error) { failure = error.Message; }
        UpdateHeight(); Invalidate();
    }

    private void UpdateHeight()
    {
        if (resizing) return;
        int minH = (int)Math.Round(40 * ScaleFactor);
        int barH = layout == null ? 0 : (int)Math.Round(layout.Height * RenderScale);
        int next = Math.Max(barH + ShadowHeight, minH);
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

        if (draft.BarOpacity == 100) DrawStrip(g, card, bezelRadius, factor);
        else using (var bitmap = new Bitmap(Width, Height))
        using (var layer = Graphics.FromImage(bitmap))
        using (var attributes = new ImageAttributes())
        {
            layer.SmoothingMode = SmoothingMode.AntiAlias;
            DrawStrip(layer, card, bezelRadius, factor);
            attributes.SetColorMatrix(new ColorMatrix { Matrix33 = draft.BarOpacity / 100f });
            g.DrawImage(bitmap, ClientRectangle, 0, 0, Width, Height, GraphicsUnit.Pixel, attributes);
        }
        Ui.Stroke(g, Colors.Line, card, bezelRadius, 1f);
    }

    private void DrawStrip(Graphics g, RectangleF card, float bezelRadius, float factor)
    {
        int barH = Math.Min(Height, Math.Max(1, (int)Math.Round(layout.Height * factor)));
        bool dockBottom = draft.DockEdge == "Bottom";
        int offsetY = dockBottom ? Height - barH : 0;
        var state = g.Save();
        using (var clipPath = Ui.Round(card, bezelRadius))
        {
            g.SetClip(clipPath);
            g.FillRectangle(Ui.BrushOf(Colors.Bar), 0f, offsetY, Width, barH);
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
            int icon = (int)Math.Round(16 * drawScale), insetY = offsetY + (int)Math.Round((StripLayout.SingleRowDip(draft.BarDensity) - 16) * drawScale / 2f);
            Ui.Icon(g, "settings", Colors.Muted, Width - (int)Math.Round(56 * drawScale), insetY, icon);
            Ui.Icon(g, "more", Colors.Muted, Width - (int)Math.Round(26 * drawScale), insetY, icon);
            var bar = new Rectangle(0, offsetY, Width, barH);
            g.SmoothingMode = SmoothingMode.None;
            StripRenderer.DrawEdge(g, bar, dockBottom, Colors, drawScale);
            int shadowH = ShadowHeight;
            BarShadow.Draw(g, new Rectangle(0, dockBottom ? bar.Top - shadowH : bar.Bottom, Width, shadowH),
                dockBottom, Colors.Dark, 100);
            g.Restore(state);
        }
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
