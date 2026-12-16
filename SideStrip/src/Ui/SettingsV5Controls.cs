// Custom GDI+ controls powering the SideStrip v5 minimal high-whitespace settings interface.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

// Clean custom-drawn range slider for opacity and font size.
internal sealed class SmoothSlider : Control
{
    public Palette Colors;
    public float ScaleFactor = 1f;
    public int Minimum = 60, Maximum = 100, Step = 5;
    private int val = 100;
    private bool dragging, hovered;
    public event EventHandler ValueChanged;

    public int Value
    {
        get { return val; }
        set
        {
            int clamped = Math.Max(Minimum, Math.Min(Maximum, value));
            if (clamped == val) return;
            val = clamped;
            Invalidate();
            if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
        }
    }

    public SmoothSlider()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true);
        Cursor = Cursors.Hand; TabStop = true; AccessibleRole = AccessibleRole.Slider;
    }

    private float TrackLeft { get { return 8f * ScaleFactor; } }
    private float TrackRight { get { return Math.Max(TrackLeft + 1f, Width - 8f * ScaleFactor); } }

    private void UpdateFromX(int x)
    {
        if (Maximum <= Minimum) return;
        float t = Math.Max(0f, Math.Min(1f, (x - TrackLeft) / (TrackRight - TrackLeft)));
        int raw = Minimum + (int)Math.Round(t * (Maximum - Minimum));
        if (Step > 1) raw = Minimum + (int)Math.Round((raw - Minimum) / (double)Step) * Step;
        Value = raw;
    }

    protected override void OnMouseEnter(EventArgs e) { hovered = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hovered = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        Focus(); dragging = true; Capture = true; UpdateFromX(e.X);
    }
    protected override void OnMouseMove(MouseEventArgs e) { if (dragging) UpdateFromX(e.X); base.OnMouseMove(e); }
    protected override void OnMouseUp(MouseEventArgs e) { dragging = false; Capture = false; base.OnMouseUp(e); }
    protected override bool IsInputKey(Keys keyData)
    {
        var k = keyData & Keys.KeyCode;
        return k == Keys.Left || k == Keys.Right || k == Keys.Home || k == Keys.End || base.IsInputKey(keyData);
    }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Left) { Value = val - Math.Max(1, Step); e.Handled = true; }
        else if (e.KeyCode == Keys.Right) { Value = val + Math.Max(1, Step); e.Handled = true; }
        else if (e.KeyCode == Keys.Home) { Value = Minimum; e.Handled = true; }
        else if (e.KeyCode == Keys.End) { Value = Maximum; e.Handled = true; }
        else base.OnKeyDown(e);
    }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Colors == null) return;
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.Clear(BackColor);
        float left = TrackLeft, right = TrackRight;
        float trackH = Math.Max(3f, 4f * ScaleFactor);
        float cy = Height / 2f;
        float ratio = Maximum > Minimum ? (val - Minimum) / (float)(Maximum - Minimum) : 0f;
        float knobX = left + ratio * (right - left);

        Ui.Fill(g, Colors.SwitchOff, new RectangleF(left, cy - trackH / 2f, right - left, trackH), trackH / 2f);
        if (knobX > left)
            Ui.Fill(g, Colors.Accent, new RectangleF(left, cy - trackH / 2f, knobX - left, trackH), trackH / 2f);

        float knobD = (hovered || dragging ? 15f : 13.5f) * ScaleFactor;
        var kr = new RectangleF(knobX - knobD / 2f, cy - knobD / 2f, knobD, knobD);
        g.FillEllipse(Ui.BrushOf(Color.FromArgb(Colors.Dark ? 65 : 34, 0, 0, 0)), kr.X, kr.Y + 1f * ScaleFactor, kr.Width, kr.Height);
        g.FillEllipse(Ui.BrushOf(Color.White), kr);
        g.DrawEllipse(Ui.PenOf(Colors.Accent, Math.Max(1.4f, 1.8f * ScaleFactor)), kr);
        if (Focused && ShowFocusCues) Ui.Focus(g, ClientRectangle, Colors.Accent, ScaleFactor, 6f);
    }
}

// Interactive live strip preview: renders real grouped capsules, supports dragging groups to reorder
// and clicking any metric value inside a capsule to customize short name & precision.
internal sealed class InteractiveStripCanvas : Control
{
    private sealed class PillHit
    {
        public string GroupKey;
        public Rectangle Bounds;
        public readonly List<ItemHit> Items = new List<ItemHit>();
    }
    private sealed class ItemHit
    {
        public string MetricId;
        public Rectangle Bounds;
    }

    public Palette Colors;
    public Func<string, MetricInfo> Lookup;
    public float ScaleFactor = 1f;
    public event Action<string> MetricClicked;
    public event Action<string, string> GroupReordered;

    private AppSettings draft;
    private readonly List<PillHit> pills = new List<PillHit>();
    private string hoverMetricId;
    private int hoverPill = -1, pressedPill = -1, dragPill = -1, dropSlot = -1;
    private string pressedMetricId;
    private Point dragStart;
    private Font groupFont, prefixFont, valueFont, valueBoldFont, unitFont, emptyFont;
    private string cachedFamily;
    private float cachedScale;

    public InteractiveStripCanvas()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        TabStop = false;
    }

    public int ContentHeight { get; private set; }

    public void SetDraft(AppSettings options)
    {
        draft = options == null ? null : options.Copy();
        EnsureFonts();
        LayoutPills();
        Invalidate();
    }

    private void EnsureFonts()
    {
        string family = draft != null && !string.IsNullOrEmpty(draft.BarFont) ? draft.BarFont : "Segoe UI";
        if (valueFont != null && cachedFamily == family && Math.Abs(cachedScale - ScaleFactor) < 0.01f) return;
        DisposeFonts();
        cachedFamily = family; cachedScale = ScaleFactor;
        groupFont = new Font("Microsoft YaHei UI", 10.5f * ScaleFactor, FontStyle.Bold, GraphicsUnit.Pixel);
        prefixFont = new Font("Microsoft YaHei UI", 10f * ScaleFactor, FontStyle.Regular, GraphicsUnit.Pixel);
        valueFont = new Font(family, 12f * ScaleFactor, FontStyle.Bold, GraphicsUnit.Pixel);
        valueBoldFont = new Font(family, 12.5f * ScaleFactor, FontStyle.Bold, GraphicsUnit.Pixel);
        unitFont = new Font(family, 10f * ScaleFactor, FontStyle.Regular, GraphicsUnit.Pixel);
        emptyFont = new Font("Microsoft YaHei UI", 12f * ScaleFactor, FontStyle.Regular, GraphicsUnit.Pixel);
    }

    private void DisposeFonts()
    {
        if (groupFont != null) { groupFont.Dispose(); groupFont = null; }
        if (prefixFont != null) { prefixFont.Dispose(); prefixFont = null; }
        if (valueFont != null) { valueFont.Dispose(); valueFont = null; }
        if (valueBoldFont != null) { valueBoldFont.Dispose(); valueBoldFont = null; }
        if (unitFont != null) { unitFont.Dispose(); unitFont = null; }
        if (emptyFont != null) { emptyFont.Dispose(); emptyFont = null; }
    }

    private int S(float v) { return (int)Math.Round(v * ScaleFactor); }

    private List<KeyValuePair<string, List<MetricInfo>>> BuildGroups()
    {
        var result = new List<KeyValuePair<string, List<MetricInfo>>>();
        if (draft == null || draft.MetricIds == null || Lookup == null) return result;
        var map = new Dictionary<string, List<MetricInfo>>(StringComparer.Ordinal);
        foreach (string id in draft.MetricIds)
        {
            var m = Lookup(id);
            string key = StripLayout.GroupKey(id);
            List<MetricInfo> list;
            if (!map.TryGetValue(key, out list)) { list = new List<MetricInfo>(); map[key] = list; }
            list.Add(m);
        }
        foreach (string key in StripLayout.OrderGroups(draft.GroupOrder))
        {
            List<MetricInfo> list;
            if (map.TryGetValue(key, out list) && list.Count > 0)
                result.Add(new KeyValuePair<string, List<MetricInfo>>(key, list));
        }
        return result;
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        LayoutPills();
    }

    private void LayoutPills()
    {
        pills.Clear();
        int padX = S(9), padY = S(7), gapX = S(6), gapY = S(6);
        int pillH = draft != null && draft.BarDensity == "Compact" ? S(23)
            : draft != null && draft.BarDensity == "Comfortable" ? S(30) : S(26);
        if (Width <= 20 || draft == null || Lookup == null)
        {
            ContentHeight = pillH + 2 * padY;
            return;
        }
        EnsureFonts();
        var groups = BuildGroups();
        if (groups.Count == 0)
        {
            ContentHeight = pillH + 2 * padY;
            return;
        }

        int maxW = Math.Max(40, Width - 2 * padX);
        var rows = new List<List<PillHit>>();
        var currentRow = new List<PillHit>();
        int rowX = 0;

        using (var g = IsHandleCreated ? CreateGraphics() : null)
        {
            var vf = draft.BarFontBold ? valueBoldFont : valueFont;
            foreach (var entry in groups)
            {
                string gTitle = StripLayout.GroupTitle(entry.Key);
                int x = S(12) + StripRenderer.TextWidth(g, gTitle, groupFont) + S(6);
                var hit = new PillHit { GroupKey = entry.Key };
                foreach (var item in entry.Value)
                {
                    var style = draft.StyleFor(item.Id);
                    string prefix = StripLayout.GroupPrefix(entry.Key, item, style);
                    string text = MetricCatalog.Format(item, style);
                    string num = text, unit = "";
                    if (item.Unit != "s") MetricCatalog.SplitValue(text, out num, out unit);
                    int iw = S(4);
                    if (prefix.Length > 0) iw += StripRenderer.TextWidth(g, prefix, prefixFont) + S(3);
                    iw += StripRenderer.TextWidth(g, num, vf);
                    if (unit.Length > 0) iw += (unit == "%" || unit == "°C" ? S(1) : S(2.5f)) + StripRenderer.TextWidth(g, unit, unitFont);
                    iw += S(4);
                    hit.Items.Add(new ItemHit { MetricId = item.Id, Bounds = new Rectangle(x, S(2), iw, pillH - S(4)) });
                    x += iw + S(4);
                }
                int pillW = Math.Min(maxW, x + S(4));
                if (currentRow.Count > 0 && rowX + pillW > maxW)
                {
                    rows.Add(currentRow);
                    currentRow = new List<PillHit>();
                    rowX = 0;
                }
                hit.Bounds = new Rectangle(rowX, 0, pillW, pillH);
                currentRow.Add(hit);
                rowX += pillW + gapX;
            }
            if (currentRow.Count > 0) rows.Add(currentRow);
        }

        int y = padY;
        string align = draft.BarAlign ?? "Left";
        foreach (var row in rows)
        {
            int totalW = row.Sum(p => p.Bounds.Width) + Math.Max(0, row.Count - 1) * gapX;
            int offsetX = padX;
            int extraGap = 0;
            if (align == "Center") offsetX = padX + Math.Max(0, (maxW - totalW) / 2);
            else if (align == "Spread" && row.Count > 1) extraGap = Math.Max(0, (maxW - totalW) / (row.Count - 1));
            else if (align == "Spread" && row.Count == 1) offsetX = padX + Math.Max(0, (maxW - totalW) / 2);

            int cx = offsetX;
            for (int i = 0; i < row.Count; i++)
            {
                var p = row[i];
                p.Bounds = new Rectangle(cx, y, p.Bounds.Width, p.Bounds.Height);
                foreach (var it in p.Items)
                    it.Bounds = new Rectangle(cx + it.Bounds.X, y + it.Bounds.Y, it.Bounds.Width, it.Bounds.Height);
                pills.Add(p);
                cx += p.Bounds.Width + gapX + extraGap;
            }
            y += pillH + gapY;
        }
        ContentHeight = Math.Max(pillH + 2 * padY, y - gapY + padY);
    }

    private int HitPill(Point pt)
    {
        for (int i = 0; i < pills.Count; i++) if (pills[i].Bounds.Contains(pt)) return i;
        return -1;
    }

    private string HitMetric(Point pt, int pillIdx)
    {
        if (pillIdx < 0 || pillIdx >= pills.Count) return null;
        foreach (var it in pills[pillIdx].Items) if (it.Bounds.Contains(pt)) return it.MetricId;
        return null;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        pressedPill = HitPill(e.Location);
        pressedMetricId = HitMetric(e.Location, pressedPill);
        dragStart = e.Location;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (pressedPill >= 0)
        {
            int dx = e.X - dragStart.X, dy = e.Y - dragStart.Y;
            if (dragPill < 0 && dx * dx + dy * dy >= 36 * ScaleFactor * ScaleFactor)
            {
                dragPill = pressedPill;
                Cursor = Cursors.SizeWE;
            }
            if (dragPill >= 0)
            {
                int slot = 0;
                while (slot < pills.Count)
                {
                    var r = pills[slot].Bounds;
                    if (e.Y < r.Top || (e.Y < r.Bottom && e.X < r.Left + r.Width / 2)) break;
                    slot++;
                }
                dropSlot = slot;
                Invalidate();
                base.OnMouseMove(e);
                return;
            }
        }
        int nextP = HitPill(e.Location);
        string nextM = HitMetric(e.Location, nextP);
        if (nextP != hoverPill || nextM != hoverMetricId)
        {
            hoverPill = nextP; hoverMetricId = nextM;
            Cursor = nextP >= 0 ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            int from = dragPill, slot = dropSlot;
            string clickedMetric = pressedMetricId;
            int hitP = HitPill(e.Location);
            string hitM = HitMetric(e.Location, hitP);
            pressedPill = dragPill = dropSlot = -1;
            pressedMetricId = null;
            Cursor = hitP >= 0 ? Cursors.Hand : Cursors.Default;

            if (from >= 0 && slot >= 0 && pills.Count > 1)
            {
                int target = slot > from ? slot - 1 : slot;
                target = Math.Max(0, Math.Min(pills.Count - 1, target));
                if (target != from && GroupReordered != null)
                    GroupReordered(pills[from].GroupKey, pills[target].GroupKey);
            }
            else if (clickedMetric != null && clickedMetric == hitM && MetricClicked != null)
            {
                MetricClicked(clickedMetric);
            }
            Invalidate();
        }
        base.OnMouseUp(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        if (hoverPill != -1 || hoverMetricId != null) { hoverPill = -1; hoverMetricId = null; Invalidate(); }
        base.OnMouseLeave(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Colors == null) return;
        EnsureFonts();
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.Clear(BackColor);
        var bgRect = new RectangleF(0.5f, 0.5f, Math.Max(1f, Width - 1f), Math.Max(1f, Height - 1f));
        float bgR = 8f * ScaleFactor;
        Ui.Fill(g, Colors.Bar, bgRect, bgR);

        if (pills.Count == 0)
        {
            TextRenderer.DrawText(g, "打开下方任意模块以显示监控项", emptyFont, ClientRectangle, Colors.Muted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            return;
        }

        float opacityAlpha = draft == null ? 1f : Math.Max(0.6f, Math.Min(1f, draft.BarOpacity / 100f));
        Color barBlend = Colors.Surface;
        var vf = draft != null && draft.BarFontBold ? valueBoldFont : valueFont;
        const TextFormatFlags tf = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.Left | TextFormatFlags.VerticalCenter;

        for (int pi = 0; pi < pills.Count; pi++)
        {
            var p = pills[pi];
            var pr = new RectangleF(p.Bounds.X + 0.5f, p.Bounds.Y + 0.5f, Math.Max(2f, p.Bounds.Width - 1f), Math.Max(2f, p.Bounds.Height - 1f));
            float r = 6.5f * ScaleFactor;
            bool isDragged = pi == dragPill;
            Color pillFill = Ui.Blend(barBlend, Colors.Pill, opacityAlpha);
            if (isDragged) pillFill = Ui.Blend(pillFill, Colors.Selected, 0.6f);
            Color pillBorder = pi == hoverPill || isDragged ? Colors.BorderStrong : Colors.PillBorder;
            Ui.Fill(g, pillFill, pr, r);
            Ui.Stroke(g, pillBorder, pr, r, 1f);

            Color accent = Colors.GroupAccent(p.GroupKey);
            float barW = Math.Max(2f, 2.5f * ScaleFactor);
            float barH = Math.Min(pr.Height - 6f * ScaleFactor, 11f * ScaleFactor);
            Ui.Fill(g, accent, new RectangleF(pr.X + 5.5f * ScaleFactor, pr.Y + (pr.Height - barH) / 2f, barW, barH), barW / 2f);

            string gTitle = StripLayout.GroupTitle(p.GroupKey);
            int tx = p.Bounds.X + S(12);
            int tw = StripRenderer.TextWidth(g, gTitle, groupFont);
            TextRenderer.DrawText(g, gTitle, groupFont, new Rectangle(tx, p.Bounds.Y, tw, p.Bounds.Height), Colors.Muted, pillFill, tf);

            double? microPct = null;
            foreach (var ih in p.Items)
            {
                var item = Lookup(ih.MetricId);
                var style = draft.StyleFor(ih.MetricId);
                string prefix = StripLayout.GroupPrefix(p.GroupKey, item, style);
                string text = MetricCatalog.Format(item, style);
                string num = text, unit = "";
                if (item.Unit != "s") MetricCatalog.SplitValue(text, out num, out unit);
                if (!microPct.HasValue && item.Unit == "%" && item.Value.HasValue) microPct = item.Value.Value;

                Color itemBg = pillFill;
                if (ih.MetricId == hoverMetricId && dragPill < 0)
                {
                    itemBg = Colors.SurfaceSubtle;
                    Ui.Fill(g, itemBg, new RectangleF(ih.Bounds.X, ih.Bounds.Y, ih.Bounds.Width, ih.Bounds.Height), 4f * ScaleFactor);
                }

                Color valColor = Colors.Ink;
                MetricThreshold th;
                if (item.Value.HasValue && draft.Thresholds != null && draft.Thresholds.TryGetValue(ih.MetricId, out th))
                {
                    if (th.Crit > 0 && item.Value.Value >= th.Crit) valColor = Colors.Critical;
                    else if (th.Warn > 0 && item.Value.Value >= th.Warn) valColor = Colors.Warn;
                }
                if (num == "—") valColor = Colors.Muted;

                int ix = ih.Bounds.X + S(4);
                if (prefix.Length > 0)
                {
                    int pw = StripRenderer.TextWidth(g, prefix, prefixFont);
                    TextRenderer.DrawText(g, prefix, prefixFont, new Rectangle(ix, p.Bounds.Y, pw, p.Bounds.Height), Colors.Muted, itemBg, tf);
                    ix += pw + S(3);
                }
                int nw = StripRenderer.TextWidth(g, num, vf);
                TextRenderer.DrawText(g, num, vf, new Rectangle(ix, p.Bounds.Y, nw, p.Bounds.Height), valColor, itemBg, tf);
                if (unit.Length > 0)
                {
                    int ug = unit == "%" || unit == "°C" ? S(1) : S(2.5f);
                    int uw = StripRenderer.TextWidth(g, unit, unitFont);
                    TextRenderer.DrawText(g, unit, unitFont, new Rectangle(ix + nw + ug, p.Bounds.Y, uw, p.Bounds.Height), Colors.Muted, itemBg, tf);
                }
            }

            if (draft != null && draft.ShowMicroBars && microPct.HasValue)
            {
                float mw = (float)(Math.Max(0.06, Math.Min(1.0, microPct.Value / 100.0)) * (pr.Width - 2f));
                float mh = Math.Max(1.8f, 2f * ScaleFactor);
                using (var clip = Ui.Round(pr, r))
                {
                    var st = g.Save();
                    g.SetClip(clip);
                    g.FillRectangle(Ui.BrushOf(Ui.Blend(accent, pillFill, 0.25f)), pr.X, pr.Bottom - mh, mw, mh);
                    g.Restore(st);
                }
            }
        }

        if (dragPill >= 0 && dropSlot >= 0 && pills.Count > 0)
        {
            int idx = Math.Min(dropSlot, pills.Count - 1);
            var target = pills[idx].Bounds;
            float lineX = dropSlot >= pills.Count ? target.Right + 2.5f * ScaleFactor : target.Left - 2.5f * ScaleFactor;
            Ui.Fill(g, Colors.Accent, new RectangleF(lineX - 1f * ScaleFactor, target.Top + 2f * ScaleFactor, 2f * ScaleFactor, target.Height - 4f * ScaleFactor), 1f * ScaleFactor);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) DisposeFonts();
        base.Dispose(disposing);
    }
}

// High-whitespace v5 module card: dot + name + animated switch, bold tabular hero value + secondary reading,
// single crisp row of core toggle pills + dashed "+N" sensor popover trigger.
internal sealed class ModuleCard : Control
{
    public sealed class ChipEntry
    {
        public string Id, Label;
        public bool On;
    }

    public Palette Colors;
    public float ScaleFactor = 1f;
    public string ModuleKey, ModuleName;
    public Color DotColor;
    public string HeroNumber = "—", HeroUnit = "", ExtraText = "";
    public bool HeroIsText;
    public bool ModuleOn;
    public ChipEntry[] CoreChips = new ChipEntry[0];
    public int MoreTotalCount, MoreSelectedCount;

    public event Action<string> ModuleSwitchClicked;
    public event Action<string> ChipClicked;
    public event Action<string> MoreClicked;

    private readonly MotionValue switchAnim;
    private Rectangle switchRect, moreRect;
    private Rectangle[] chipRects = new Rectangle[0];
    private int hoverChip = -1;
    private bool hoverSwitch, hoverMore;
    private Font nameFont, heroFont, heroTextFont, unitFont, extraFont, chipFont, chipBoldFont;
    private float cachedScale;

    public ModuleCard()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        TabStop = true; AccessibleRole = AccessibleRole.Grouping;
        switchAnim = new MotionValue(this, 0);
    }

    public void SetState(bool on, bool animate)
    {
        ModuleOn = on;
        switchAnim.Set(on ? 1f : 0f, animate);
        LayoutHitRects();
        Invalidate();
    }

    private void EnsureFonts()
    {
        if (nameFont != null && Math.Abs(cachedScale - ScaleFactor) < 0.01f) return;
        DisposeFonts();
        cachedScale = ScaleFactor;
        nameFont = new Font("Microsoft YaHei UI", 13.5f * ScaleFactor, FontStyle.Bold, GraphicsUnit.Pixel);
        heroFont = new Font("Segoe UI", 24f * ScaleFactor, FontStyle.Bold, GraphicsUnit.Pixel);
        heroTextFont = new Font("Segoe UI", 19.5f * ScaleFactor, FontStyle.Bold, GraphicsUnit.Pixel);
        unitFont = new Font("Segoe UI", 12f * ScaleFactor, FontStyle.Regular, GraphicsUnit.Pixel);
        extraFont = new Font("Segoe UI", 11.5f * ScaleFactor, FontStyle.Regular, GraphicsUnit.Pixel);
        chipFont = new Font("Microsoft YaHei UI", 11f * ScaleFactor, FontStyle.Regular, GraphicsUnit.Pixel);
        chipBoldFont = new Font("Microsoft YaHei UI", 11f * ScaleFactor, FontStyle.Bold, GraphicsUnit.Pixel);
    }

    private void DisposeFonts()
    {
        foreach (var f in new[] { nameFont, heroFont, heroTextFont, unitFont, extraFont, chipFont, chipBoldFont })
            if (f != null) f.Dispose();
        nameFont = heroFont = heroTextFont = unitFont = extraFont = chipFont = chipBoldFont = null;
    }

    private int S(float v) { return (int)Math.Round(v * ScaleFactor); }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        LayoutHitRects();
    }

    public void LayoutHitRects()
    {
        EnsureFonts();
        int padX = S(14), padTop = S(13);
        int swW = S(36), swH = S(20);
        switchRect = new Rectangle(Width - padX - swW, padTop, swW, swH);

        int chipH = S(24);
        int chipY = Height - S(13) - chipH;
        int x = padX;
        int gap = S(4);
        chipRects = new Rectangle[CoreChips.Length];
        using (var g = IsHandleCreated ? CreateGraphics() : null)
        {
            for (int i = 0; i < CoreChips.Length; i++)
            {
                var c = CoreChips[i];
                int tw = StripRenderer.TextWidth(g, c.Label, c.On ? chipBoldFont : chipFont);
                int w = tw + S(15);
                chipRects[i] = new Rectangle(x, chipY, w, chipH);
                x += w + gap;
            }
            if (MoreTotalCount > 0)
            {
                string moreLabel = "+" + (MoreSelectedCount > 0 ? MoreSelectedCount : MoreTotalCount);
                int mw = StripRenderer.TextWidth(g, moreLabel, MoreSelectedCount > 0 ? chipBoldFont : chipFont) + S(13);
                if (x + mw > Width - padX + S(4)) mw = Math.Max(S(24), Width - padX - x);
                moreRect = new Rectangle(x, chipY, mw, chipH);
            }
            else moreRect = Rectangle.Empty;
        }
    }

    private int HitChip(Point pt)
    {
        for (int i = 0; i < chipRects.Length; i++) if (chipRects[i].Contains(pt)) return i;
        return -1;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        bool sw = switchRect.Contains(e.Location);
        bool mo = !moreRect.IsEmpty && moreRect.Contains(e.Location);
        int ch = HitChip(e.Location);
        if (sw != hoverSwitch || mo != hoverMore || ch != hoverChip)
        {
            hoverSwitch = sw; hoverMore = mo; hoverChip = ch;
            Cursor = (sw || mo || ch >= 0) ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        if (hoverSwitch || hoverMore || hoverChip != -1)
        {
            hoverSwitch = hoverMore = false; hoverChip = -1; Cursor = Cursors.Default; Invalidate();
        }
        base.OnMouseLeave(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left) return;
        if (switchRect.Contains(e.Location))
        {
            if (ModuleSwitchClicked != null) ModuleSwitchClicked(ModuleKey);
            return;
        }
        int ch = HitChip(e.Location);
        if (ch >= 0 && ch < CoreChips.Length)
        {
            if (ChipClicked != null) ChipClicked(CoreChips[ch].Id);
            return;
        }
        if (!moreRect.IsEmpty && moreRect.Contains(e.Location) && MoreClicked != null)
            MoreClicked(ModuleKey);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Colors == null) return;
        EnsureFonts();
        if (chipRects.Length != CoreChips.Length) LayoutHitRects();
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.Clear(BackColor);

        var cardRect = new RectangleF(0.5f, 0.5f, Math.Max(1f, Width - 1f), Math.Max(1f, Height - 1f));
        float r = 12f * ScaleFactor;
        Color cardFill = ModuleOn ? Colors.Surface : Ui.Blend(Colors.Surface, Colors.Background, Colors.Dark ? 0.32f : 0.35f);
        Ui.Fill(g, cardFill, cardRect, r);
        Ui.Stroke(g, Colors.Line, cardRect, r, 1f);

        int padX = S(14), padTop = S(13);
        float dotD = S(8);
        Color dotCol = ModuleOn ? DotColor : Ui.Blend(DotColor, Colors.Muted, 0.55f);
        g.FillEllipse(Ui.BrushOf(dotCol), padX, padTop + (S(20) - dotD) / 2f, dotD, dotD);

        Color titleCol = ModuleOn ? Colors.Ink : Colors.Muted;
        const TextFormatFlags tf = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.Left | TextFormatFlags.VerticalCenter;
        TextRenderer.DrawText(g, ModuleName ?? "", nameFont, new Rectangle(padX + S(14), padTop, switchRect.Left - padX - S(18), S(20)), titleCol, cardFill, tf);

        // Toggle switch
        var sr = new RectangleF(switchRect.X, switchRect.Y, switchRect.Width, switchRect.Height);
        Color activeTrack = Colors.Dark ? Colors.Action : Colors.Accent;
        Color trackCol = Ui.Blend(Colors.SwitchOff, activeTrack, switchAnim.Value);
        if (hoverSwitch) trackCol = Ui.Blend(trackCol, Colors.Ink, Colors.Dark ? 0.1f : 0.06f);
        Ui.Fill(g, trackCol, sr, sr.Height / 2f);
        float knobInset = 2.2f * ScaleFactor;
        float knobD = sr.Height - 2f * knobInset;
        float kx = sr.X + knobInset + switchAnim.Value * (sr.Width - knobD - 2f * knobInset);
        g.FillEllipse(Ui.BrushOf(Color.FromArgb(Colors.Dark ? 55 : 30, 0, 0, 0)), kx, sr.Y + knobInset + 0.8f * ScaleFactor, knobD, knobD);
        g.FillEllipse(Ui.BrushOf(Color.White), kx, sr.Y + knobInset, knobD, knobD);

        // Hero live reading
        int heroY = padTop + S(29);
        int heroH = S(30);
        var hf = HeroIsText ? heroTextFont : heroFont;
        Color heroCol = ModuleOn ? Colors.Ink : Colors.Muted;
        int numW = StripRenderer.TextWidth(g, HeroNumber, hf);
        TextRenderer.DrawText(g, HeroNumber, hf, new Rectangle(padX, heroY, numW + S(2), heroH), heroCol, cardFill, tf);
        if (!string.IsNullOrEmpty(HeroUnit))
        {
            int uw = StripRenderer.TextWidth(g, HeroUnit, unitFont);
            int uGap = HeroUnit == "%" || HeroUnit == "°C" ? S(2) : S(3);
            TextRenderer.DrawText(g, HeroUnit, unitFont, new Rectangle(padX + numW + uGap, heroY + S(5), uw + S(2), heroH - S(5)), Colors.Muted, cardFill, tf);
        }
        if (!string.IsNullOrEmpty(ExtraText))
        {
            int ew = StripRenderer.TextWidth(g, ExtraText, extraFont);
            TextRenderer.DrawText(g, ExtraText, extraFont, new Rectangle(Width - padX - ew - S(2), heroY + S(5), ew + S(2), heroH - S(5)),
                Ui.Blend(Colors.Muted, cardFill, 0.12f), cardFill, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
        }

        // Core toggle pills
        for (int i = 0; i < CoreChips.Length && i < chipRects.Length; i++)
        {
            var c = CoreChips[i];
            var cr = chipRects[i];
            var rf = new RectangleF(cr.X + 0.5f, cr.Y + 0.5f, cr.Width - 1f, cr.Height - 1f);
            float crRad = rf.Height / 2f;
            Color bg = c.On ? Colors.Selected : (i == hoverChip ? Colors.Hover : Colors.SurfaceSubtle);
            Color fg = c.On ? Colors.Accent : (i == hoverChip ? Colors.Ink : Colors.Muted);
            Ui.Fill(g, bg, rf, crRad);
            if (!c.On) Ui.Stroke(g, i == hoverChip ? Colors.BorderStrong : Colors.Line, rf, crRad, 1f);
            TextRenderer.DrawText(g, c.Label, c.On ? chipBoldFont : chipFont, cr, fg, bg,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
        }

        // Dashed "+N" pill
        if (!moreRect.IsEmpty && MoreTotalCount > 0)
        {
            var rf = new RectangleF(moreRect.X + 0.5f, moreRect.Y + 0.5f, moreRect.Width - 1f, moreRect.Height - 1f);
            float mrRad = rf.Height / 2f;
            bool activeMore = MoreSelectedCount > 0;
            Color bg = activeMore ? Colors.Selected : (hoverMore ? Colors.SurfaceSubtle : cardFill);
            Color fg = activeMore ? Colors.Accent : (hoverMore ? Colors.Ink : Colors.Muted);
            Ui.Fill(g, bg, rf, mrRad);
            if (!activeMore)
            {
                using (var path = Ui.Round(rf, mrRad))
                using (var pen = new Pen(hoverMore ? Colors.BorderStrong : Ui.Blend(Colors.BorderStrong, Colors.Line, 0.35f), 1f))
                {
                    if (!hoverMore) pen.DashStyle = DashStyle.Dash;
                    g.DrawPath(pen, path);
                }
            }
            string label = "+" + (activeMore ? MoreSelectedCount : MoreTotalCount);
            TextRenderer.DrawText(g, label, activeMore ? chipBoldFont : chipFont, moreRect, fg, bg,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { switchAnim.Dispose(); DisposeFonts(); }
        base.Dispose(disposing);
    }
}

// Visual dual/multi-monitor dock selector: click top or bottom edge bar of any monitor directly.
internal sealed class MonitorDockVisual : Control
{
    public sealed class DisplayOption
    {
        public string MonitorId, MonitorPath, MonitorName, ShortLabel;
        public bool IsAuto, IsPrimary, IsPortrait, IsOffline;
        public Rectangle FrameRect, TopEdge, BottomEdge, LabelRect;
    }

    public Palette Colors;
    public float ScaleFactor = 1f;
    public event Action<string, string, string, string> DockPicked; // monitorId, monitorPath, monitorName, edge

    private readonly List<DisplayOption> options = new List<DisplayOption>();
    private int selectedIndex;
    private string selectedEdge = "Top";
    private int hoverMonitor = -1;
    private string hoverEdge = "";
    private Font labelFont, labelBoldFont, autoBadgeFont;
    private float cachedScale;

    public MonitorDockVisual()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        TabStop = false; Cursor = Cursors.Hand;
    }

    private void EnsureFonts()
    {
        if (labelFont != null && Math.Abs(cachedScale - ScaleFactor) < 0.01f) return;
        DisposeFonts();
        cachedScale = ScaleFactor;
        labelFont = new Font("Microsoft YaHei UI", 11f * ScaleFactor, FontStyle.Regular, GraphicsUnit.Pixel);
        labelBoldFont = new Font("Microsoft YaHei UI", 11f * ScaleFactor, FontStyle.Bold, GraphicsUnit.Pixel);
        autoBadgeFont = new Font("Microsoft YaHei UI", 10f * ScaleFactor, FontStyle.Bold, GraphicsUnit.Pixel);
    }

    private void DisposeFonts()
    {
        foreach (var f in new[] { labelFont, labelBoldFont, autoBadgeFont }) if (f != null) f.Dispose();
        labelFont = labelBoldFont = autoBadgeFont = null;
    }

    private int S(float v) { return (int)Math.Round(v * ScaleFactor); }

    public void SetMonitors(IList<DisplayTarget> displays, string monitorId, string monitorPath, string monitorName, string edge)
    {
        options.Clear();
        selectedEdge = edge == "Bottom" ? "Bottom" : "Top";
        bool isAuto = string.IsNullOrEmpty(monitorId);
        var list = displays == null ? new List<DisplayTarget>() : new List<DisplayTarget>(displays);

        int autoSubIndex = -1;
        for (int i = 0; i < list.Count; i++) if (!list[i].Primary) { autoSubIndex = i; break; }
        if (autoSubIndex < 0 && list.Count > 0) autoSubIndex = 0;

        selectedIndex = -1;
        for (int i = 0; i < list.Count; i++)
        {
            var d = list[i];
            bool portrait = d.Bounds.Height > d.Bounds.Width;
            bool isAutoSlot = isAuto && i == autoSubIndex;
            string lbl = d.Primary ? "主屏" : (list.Count == 2 ? "副屏" : d.DisplayNumberLabel());
            if (isAutoSlot) lbl += " (自动)";
            options.Add(new DisplayOption {
                MonitorId = isAutoSlot ? "" : d.DeviceName,
                MonitorPath = isAutoSlot ? "" : d.MonitorPath,
                MonitorName = isAutoSlot ? "" : d.Summary(),
                ShortLabel = lbl,
                IsAuto = isAutoSlot,
                IsPrimary = d.Primary,
                IsPortrait = portrait
            });
            if (isAutoSlot || (!isAuto && DisplayMonitors.Matches(d, monitorId, monitorPath)))
                selectedIndex = options.Count - 1;
        }

        if (!isAuto && selectedIndex < 0)
        {
            options.Add(new DisplayOption {
                MonitorId = monitorId, MonitorPath = monitorPath ?? "", MonitorName = monitorName ?? "",
                ShortLabel = "已保存 (离线)", IsOffline = true
            });
            selectedIndex = options.Count - 1;
        }
        if (selectedIndex < 0 && options.Count > 0) selectedIndex = 0;

        LayoutMonitors();
        Invalidate();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        LayoutMonitors();
    }

    private void LayoutMonitors()
    {
        if (options.Count == 0 || Width <= 20) return;
        int gap = S(14);
        int maxH = Math.Max(S(64), Height - S(28));
        int totalW = 0;
        var sizes = new Size[options.Count];
        for (int i = 0; i < options.Count; i++)
        {
            bool p = options[i].IsPortrait;
            int w = p ? S(68) : (options.Count > 2 ? S(92) : S(120));
            int h = p ? Math.Min(maxH, S(92)) : Math.Min(maxH, S(74));
            sizes[i] = new Size(w, h);
            totalW += w;
        }
        totalW += Math.Max(0, options.Count - 1) * gap;
        int x = Math.Max(S(6), (Width - totalW) / 2);
        int baseBottom = Height - S(22);

        for (int i = 0; i < options.Count; i++)
        {
            var sz = sizes[i];
            int y = baseBottom - sz.Height;
            var frame = new Rectangle(x, y, sz.Width, sz.Height);
            int pad = S(4), edgeH = S(12);
            options[i].FrameRect = frame;
            options[i].TopEdge = new Rectangle(frame.X + pad, frame.Y + pad, frame.Width - 2 * pad, edgeH);
            options[i].BottomEdge = new Rectangle(frame.X + pad, frame.Bottom - pad - edgeH, frame.Width - 2 * pad, edgeH);
            options[i].LabelRect = new Rectangle(frame.X - S(10), frame.Bottom + S(4), frame.Width + S(20), S(16));
            x += sz.Width + gap;
        }
    }

    private void Hit(Point pt, out int idx, out string edge)
    {
        idx = -1; edge = "";
        for (int i = 0; i < options.Count; i++)
        {
            var o = options[i];
            if (o.TopEdge.Contains(pt)) { idx = i; edge = "Top"; return; }
            if (o.BottomEdge.Contains(pt)) { idx = i; edge = "Bottom"; return; }
            if (o.FrameRect.Contains(pt) || o.LabelRect.Contains(pt))
            {
                idx = i;
                edge = pt.Y > o.FrameRect.Top + o.FrameRect.Height / 2 ? "Bottom" : "Top";
                return;
            }
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int idx; string ed; Hit(e.Location, out idx, out ed);
        if (idx != hoverMonitor || ed != hoverEdge)
        {
            hoverMonitor = idx; hoverEdge = ed;
            Cursor = idx >= 0 ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        if (hoverMonitor != -1) { hoverMonitor = -1; hoverEdge = ""; Invalidate(); }
        base.OnMouseLeave(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left) return;
        int idx; string ed; Hit(e.Location, out idx, out ed);
        if (idx < 0 || idx >= options.Count) return;
        var opt = options[idx];
        // Clicking an already-auto secondary monitor keeps auto binding; clicking a specific monitor binds it.
        if (DockPicked != null)
            DockPicked(opt.MonitorId, opt.MonitorPath, opt.MonitorName, ed);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Colors == null) return;
        EnsureFonts();
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.Clear(BackColor);

        for (int i = 0; i < options.Count; i++)
        {
            var o = options[i];
            bool sel = i == selectedIndex;
            bool hov = i == hoverMonitor;
            var fr = new RectangleF(o.FrameRect.X + 0.5f, o.FrameRect.Y + 0.5f, o.FrameRect.Width - 1f, o.FrameRect.Height - 1f);
            float rad = 7f * ScaleFactor;

            if (sel)
            {
                var ring = new RectangleF(fr.X - 2f * ScaleFactor, fr.Y - 2f * ScaleFactor, fr.Width + 4f * ScaleFactor, fr.Height + 4f * ScaleFactor);
                Ui.Fill(g, Colors.Selected, ring, rad + 2f * ScaleFactor);
            }
            Ui.Fill(g, sel ? Colors.Surface : Colors.SurfaceSubtle, fr, rad);
            Ui.Stroke(g, sel ? Colors.Accent : (hov ? Colors.BorderStrong : Colors.Line), fr, rad, sel ? 1.5f * ScaleFactor : 1.2f * ScaleFactor);

            DrawEdgeSlot(g, o.TopEdge, sel && selectedEdge == "Top", hov && hoverEdge == "Top", hov || sel);
            DrawEdgeSlot(g, o.BottomEdge, sel && selectedEdge == "Bottom", hov && hoverEdge == "Bottom", hov || sel);

            TextRenderer.DrawText(g, o.ShortLabel, sel ? labelBoldFont : labelFont, o.LabelRect,
                sel ? Colors.Accent : Colors.Muted, BackColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
        }
    }

    private void DrawEdgeSlot(Graphics g, Rectangle r, bool active, bool hovered, bool showHint)
    {
        var rf = new RectangleF(r.X, r.Y, r.Width, r.Height);
        float rad = 3f * ScaleFactor;
        if (active)
        {
            Ui.Fill(g, Colors.Accent, rf, rad);
        }
        else if (hovered)
        {
            Ui.Fill(g, Ui.Blend(Colors.Accent, Colors.SurfaceSubtle, 0.72f), rf, rad);
        }
        else if (showHint)
        {
            using (var path = Ui.Round(rf, rad))
            using (var pen = new Pen(Colors.BorderStrong, 1f))
            {
                pen.DashStyle = DashStyle.Dash;
                g.DrawPath(pen, path);
            }
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) DisposeFonts();
        base.Dispose(disposing);
    }
}

// Visual Light / Dark / System theme swatch selector cards.
internal sealed class ThemeSwatchPicker : Control
{
    public Palette Colors;
    public float ScaleFactor = 1f;
    public event Action<int> ThemeSelected; // 0=Light, 1=Dark, 2=System

    private int selectedIndex, hoverIndex = -1;
    private readonly Rectangle[] rects = new Rectangle[3];
    private static readonly string[] Labels = { "浅色", "深色", "跟随系统" };
    private Font labelFont, labelBoldFont;
    private float cachedScale;

    public int SelectedIndex
    {
        get { return selectedIndex; }
        set { int v = Math.Max(0, Math.Min(2, value)); if (selectedIndex != v) { selectedIndex = v; Invalidate(); } }
    }

    public ThemeSwatchPicker()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        TabStop = false; Cursor = Cursors.Hand;
    }

    private void EnsureFonts()
    {
        if (labelFont != null && Math.Abs(cachedScale - ScaleFactor) < 0.01f) return;
        if (labelFont != null) labelFont.Dispose();
        if (labelBoldFont != null) labelBoldFont.Dispose();
        cachedScale = ScaleFactor;
        labelFont = new Font("Microsoft YaHei UI", 11.5f * ScaleFactor, FontStyle.Regular, GraphicsUnit.Pixel);
        labelBoldFont = new Font("Microsoft YaHei UI", 11.5f * ScaleFactor, FontStyle.Bold, GraphicsUnit.Pixel);
    }

    private int S(float v) { return (int)Math.Round(v * ScaleFactor); }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        int gap = S(9);
        int cardW = Math.Max(10, (Width - 2 * gap) / 3);
        int cardH = Math.Max(10, Height - S(4));
        for (int i = 0; i < 3; i++) rects[i] = new Rectangle(i * (cardW + gap), S(2), cardW, cardH);
    }

    private int Hit(Point pt) { for (int i = 0; i < 3; i++) if (rects[i].Contains(pt)) return i; return -1; }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        int h = Hit(e.Location);
        if (h != hoverIndex) { hoverIndex = h; Invalidate(); }
        base.OnMouseMove(e);
    }
    protected override void OnMouseLeave(EventArgs e) { if (hoverIndex != -1) { hoverIndex = -1; Invalidate(); } base.OnMouseLeave(e); }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left) return;
        int h = Hit(e.Location);
        if (h >= 0) { selectedIndex = h; Invalidate(); if (ThemeSelected != null) ThemeSelected(h); }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Colors == null) return;
        EnsureFonts();
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.Clear(BackColor);

        for (int i = 0; i < 3; i++)
        {
            var r = rects[i];
            if (r.Width <= 4) continue;
            bool sel = i == selectedIndex, hov = i == hoverIndex;
            var rf = new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1f, r.Height - 1f);
            float rad = 9f * ScaleFactor;
            if (sel) Ui.Fill(g, Colors.Selected, new RectangleF(rf.X - 1.5f, rf.Y - 1.5f, rf.Width + 3f, rf.Height + 3f), rad + 1.5f);
            Ui.Fill(g, Colors.Surface, rf, rad);
            Ui.Stroke(g, sel ? Colors.Accent : (hov ? Colors.BorderStrong : Colors.Line), rf, rad, sel ? 1.5f * ScaleFactor : 1f);

            int pad = S(6);
            var sw = new RectangleF(r.X + pad, r.Y + pad, r.Width - 2 * pad, Math.Max(S(24), r.Height - pad * 2 - S(20)));
            float swR = 5.5f * ScaleFactor;
            using (var clip = Ui.Round(sw, swR))
            {
                var st = g.Save();
                g.SetClip(clip);
                if (i == 0) DrawMiniUi(g, sw, false);
                else if (i == 1) DrawMiniUi(g, sw, true);
                else
                {
                    DrawMiniUi(g, sw, false);
                    using (var half = new GraphicsPath())
                    {
                        half.AddPolygon(new[] {
                            new PointF(sw.X + sw.Width * 0.58f, sw.Top),
                            new PointF(sw.Right, sw.Top),
                            new PointF(sw.Right, sw.Bottom),
                            new PointF(sw.X + sw.Width * 0.42f, sw.Bottom)
                        });
                        g.SetClip(half, CombineMode.Intersect);
                        DrawMiniUi(g, sw, true);
                    }
                }
                g.Restore(st);
            }
            Ui.Stroke(g, Color.FromArgb(35, 128, 128, 128), sw, swR, 1f);

            var lblRect = new Rectangle(r.X, (int)sw.Bottom + S(3), r.Width, Math.Max(S(14), r.Bottom - (int)sw.Bottom - S(5)));
            TextRenderer.DrawText(g, Labels[i], sel ? labelBoldFont : labelFont, lblRect, sel ? Colors.Ink : Colors.Muted, Colors.Surface,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
        }
    }

    private void DrawMiniUi(Graphics g, RectangleF sw, bool dark)
    {
        Color bg = dark ? Color.FromArgb(20, 22, 27) : Color.FromArgb(245, 246, 248);
        Color card = dark ? Color.FromArgb(35, 39, 50) : Color.White;
        Color line = dark ? Color.FromArgb(50, 56, 70) : Color.FromArgb(221, 226, 235);
        g.FillRectangle(Ui.BrushOf(bg), sw);
        float p = 5f * ScaleFactor;
        var bar = new RectangleF(sw.X + p, sw.Y + p, sw.Width - 2 * p, 8f * ScaleFactor);
        Ui.Fill(g, card, bar, 2.5f * ScaleFactor);
        Ui.Stroke(g, line, bar, 2.5f * ScaleFactor, 1f);
        var c1 = new RectangleF(sw.X + p, bar.Bottom + 5f * ScaleFactor, (sw.Width - 2 * p - 4f * ScaleFactor) * 0.52f, Math.Max(8f, sw.Bottom - bar.Bottom - 9f * ScaleFactor));
        Ui.Fill(g, card, c1, 3f * ScaleFactor);
        Ui.Stroke(g, line, c1, 3f * ScaleFactor, 1f);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { if (labelFont != null) labelFont.Dispose(); if (labelBoldFont != null) labelBoldFont.Dispose(); }
        base.Dispose(disposing);
    }
}

// Clean rounded 12 DIP white/dark surface container with optional inner horizontal dividers.
internal sealed class CleanCard : Panel
{
    public Palette Colors;
    public float ScaleFactor = 1f;
    public int[] DividerYs;
    public int DividerInset = 0;

    public CleanCard()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        TabStop = false;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Colors == null) { base.OnPaint(e); return; }
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.Clear(BackColor);
        var rf = new RectangleF(0.5f, 0.5f, Math.Max(1f, Width - 1f), Math.Max(1f, Height - 1f));
        float r = 12f * ScaleFactor;
        Ui.Fill(g, Colors.Surface, rf, r);
        Ui.Stroke(g, Colors.Line, rf, r, 1f);
        if (DividerYs != null)
        {
            int inset = (int)Math.Round(DividerInset * ScaleFactor);
            var pen = Ui.PenOf(Colors.Line, 1f);
            foreach (int y in DividerYs)
                if (y > 2 && y < Height - 2) g.DrawLine(pen, Math.Max(1, inset), y, Width - Math.Max(1, inset) - 1, y);
        }
        base.OnPaint(e);
    }
}

// Clickable single row inside a CleanCard (for drill-in subviews & collapsible disclosures).
internal sealed class DrillRow : Control
{
    public Palette Colors;
    public float ScaleFactor = 1f;
    public string Title = "", RightText = "", Chevron = "›";
    public Color? StatusDot, TitleColor, RightColor;
    public Font RightFont;
    private bool hovered;

    public DrillRow()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true);
        Cursor = Cursors.Hand; TabStop = true; AccessibleRole = AccessibleRole.PushButton;
    }

    protected override void OnMouseEnter(EventArgs e) { hovered = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hovered = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Return || e.KeyCode == Keys.Space) { OnClick(EventArgs.Empty); e.Handled = true; }
        else base.OnKeyDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Colors == null) return;
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        Color fill = hovered ? Colors.SurfaceSubtle : Colors.Surface;
        g.Clear(fill);
        int pad = (int)Math.Round(16 * ScaleFactor);
        const TextFormatFlags lf = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis;
        const TextFormatFlags rf = TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;

        int rightEnd = Width - pad;
        if (!string.IsNullOrEmpty(Chevron))
        {
            int cw = (int)Math.Round(12 * ScaleFactor);
            TextRenderer.DrawText(g, Chevron, Font, new Rectangle(rightEnd - cw, 0, cw, Height), Colors.Muted, fill, rf);
            rightEnd -= cw + (int)Math.Round(6 * ScaleFactor);
        }
        if (!string.IsNullOrEmpty(RightText))
        {
            var rFont = RightFont ?? Font;
            int rw = StripRenderer.TextWidth(g, RightText, rFont) + (int)Math.Round(4 * ScaleFactor);
            TextRenderer.DrawText(g, RightText, rFont, new Rectangle(rightEnd - rw, 0, rw, Height), RightColor ?? Colors.Muted, fill, rf);
            rightEnd -= rw + (int)Math.Round(6 * ScaleFactor);
            if (StatusDot.HasValue)
            {
                float d = 6f * ScaleFactor;
                g.FillEllipse(Ui.BrushOf(StatusDot.Value), rightEnd - d, (Height - d) / 2f, d, d);
                rightEnd -= (int)Math.Round(d + 6 * ScaleFactor);
            }
        }
        TextRenderer.DrawText(g, Title, Font, new Rectangle(pad, 0, Math.Max(10, rightEnd - pad), Height), TitleColor ?? Colors.Ink, fill, lf);
    }
}

// Inverted dark floating pill shown at bottom center ONLY when draft has unapplied changes or errors.
internal sealed class FloatingSavePill : Control
{
    public Palette Colors;
    public float ScaleFactor = 1f;
    public string Message = "更改待应用";
    public bool IsError;
    public bool ApplyEnabled = true;
    public event EventHandler DiscardClicked;
    public event EventHandler ApplyClicked;

    private Rectangle discardRect, applyRect;
    private bool hoverDiscard, hoverApply;
    private Font boldFont;
    private float cachedScale;

    public FloatingSavePill()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        TabStop = false;
    }

    private void EnsureFonts()
    {
        if (boldFont != null && Math.Abs(cachedScale - ScaleFactor) < 0.01f) return;
        if (boldFont != null) boldFont.Dispose();
        cachedScale = ScaleFactor;
        boldFont = new Font("Microsoft YaHei UI", 11.5f * ScaleFactor, FontStyle.Bold, GraphicsUnit.Pixel);
    }

    private int S(float v) { return (int)Math.Round(v * ScaleFactor); }

    public int ComputePreferredWidth(Graphics g)
    {
        EnsureFonts();
        int msgW = StripRenderer.TextWidth(g, Message ?? "", Font);
        return Math.Min(S(640), Math.Max(S(240), msgW + S(186)));
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        int pad = S(6);
        int btnH = Height - 2 * pad;
        int applyW = S(86), discardW = S(46);
        applyRect = new Rectangle(Width - pad - applyW, pad, applyW, btnH);
        discardRect = new Rectangle(applyRect.Left - S(4) - discardW, pad, discardW, btnH);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        bool hd = discardRect.Contains(e.Location);
        bool ha = ApplyEnabled && applyRect.Contains(e.Location);
        if (hd != hoverDiscard || ha != hoverApply)
        {
            hoverDiscard = hd; hoverApply = ha;
            Cursor = (hd || ha) ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        if (hoverDiscard || hoverApply) { hoverDiscard = hoverApply = false; Cursor = Cursors.Default; Invalidate(); }
        base.OnMouseLeave(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left) return;
        if (discardRect.Contains(e.Location) && DiscardClicked != null) DiscardClicked(this, EventArgs.Empty);
        else if (ApplyEnabled && applyRect.Contains(e.Location) && ApplyClicked != null) ApplyClicked(this, EventArgs.Empty);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Colors == null) return;
        EnsureFonts();
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.Clear(BackColor);

        var rf = new RectangleF(1f, 1f, Math.Max(2f, Width - 2f), Math.Max(2f, Height - 4f));
        float rad = rf.Height / 2f;
        Ui.Lift(g, rf, rad, Colors.Dark ? 55 : 28);
        Color pillBg = Colors.Dark ? Color.FromArgb(35, 39, 48) : Color.FromArgb(21, 24, 32);
        Color pillFg = Color.White;
        Ui.Fill(g, pillBg, rf, rad);
        if (Colors.Dark) Ui.Stroke(g, Colors.BorderStrong, rf, rad, 1f);

        int msgLeft = S(16);
        int msgW = Math.Max(10, discardRect.Left - msgLeft - S(6));
        Color msgCol = IsError ? Color.FromArgb(253, 164, 175) : pillFg;
        TextRenderer.DrawText(g, Message ?? "", Font, new Rectangle(msgLeft, 0, msgW, Height - S(2)), msgCol, pillBg,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);

        Color discardCol = hoverDiscard ? Color.White : Color.FromArgb(195, 202, 214);
        TextRenderer.DrawText(g, "还原", boldFont, new Rectangle(discardRect.X, discardRect.Y, discardRect.Width, discardRect.Height - S(1)), discardCol, pillBg,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);

        var ar = new RectangleF(applyRect.X, applyRect.Y, applyRect.Width, applyRect.Height - S(2));
        Color applyBg = !ApplyEnabled ? Color.FromArgb(75, 82, 96) : (hoverApply ? Colors.ActionHover : Colors.Action);
        Ui.Fill(g, applyBg, ar, ar.Height / 2f);
        TextRenderer.DrawText(g, "应用到横条", boldFont, new Rectangle(applyRect.X, applyRect.Y, applyRect.Width, applyRect.Height - S(2)),
            ApplyEnabled ? Color.White : Color.FromArgb(180, 186, 198), applyBg,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && boldFont != null) boldFont.Dispose();
        base.Dispose(disposing);
    }
}

// Flicker-free in-window dimmed backdrop hosting a centered rounded popover dialog.
internal sealed class OverlayHost : Panel
{
    public Palette Colors;
    public float ScaleFactor = 1f;
    public event EventHandler Dismissed;
    private Bitmap backdrop;

    public OverlayHost()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        Visible = false;
    }

    public void ShowOver(Control form)
    {
        if (backdrop != null) { backdrop.Dispose(); backdrop = null; }
        Bounds = form.ClientRectangle;
        if (Width > 0 && Height > 0)
        {
            backdrop = new Bitmap(Width, Height);
            form.DrawToBitmap(backdrop, new Rectangle(0, 0, Width, Height));
            using (var g = Graphics.FromImage(backdrop))
                g.FillRectangle(Ui.BrushOf(Color.FromArgb(Colors != null && Colors.Dark ? 125 : 68, 15, 23, 42)), 0, 0, Width, Height);
        }
        Visible = true;
        BringToFront();
        Invalidate();
    }

    public void HideOverlay()
    {
        Visible = false;
        if (backdrop != null) { backdrop.Dispose(); backdrop = null; }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button == MouseButtons.Left && Dismissed != null) Dismissed(this, EventArgs.Empty);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (backdrop != null) e.Graphics.DrawImageUnscaled(backdrop, 0, 0);
        else e.Graphics.Clear(Colors != null ? Colors.Background : SystemColors.Control);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && backdrop != null) { backdrop.Dispose(); backdrop = null; }
        base.Dispose(disposing);
    }
}
