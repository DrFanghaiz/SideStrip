// Controls that compose the settings window: sidebar nav item, elevated card container,
// grid category band tag, group order chip strip, and page panel.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

// Tag object for a non-selectable category band inside the metric grid.
internal sealed class GroupHeaderInfo
{
    public readonly string Group;
    public readonly int Count;
    public GroupHeaderInfo(string group, int count) { Group = group; Count = count; }
}

// A keyboard-operable page item in the sidebar.
internal sealed class NavItem : Control
{
    public Palette Colors = null;
    public float ScaleFactor = 1;
    public string Glyph = "chart";
    public Font SelectedFont = null;
    private readonly MotionValue hover, indicator;
    private Font fallbackBold;
    private bool selected;

    public bool Selected
    {
        get { return selected; }
        set { if (selected == value) return; selected = value; indicator.Set(value ? 1 : 0, Visible); Invalidate(); }
    }

    public NavItem()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true);
        TabStop = true; Cursor = Cursors.Hand; AccessibleRole = AccessibleRole.PushButton;
        hover = new MotionValue(this, 0);
        indicator = new MotionValue(this, 0);
    }

    private Font ActiveFont
    {
        get
        {
            if (SelectedFont != null) return SelectedFont;
            if (fallbackBold == null || Math.Abs(fallbackBold.Size - Font.Size) > 0.05f || fallbackBold.Name != Font.Name)
            {
                if (fallbackBold != null) fallbackBold.Dispose();
                fallbackBold = new Font(Font, FontStyle.Bold);
            }
            return fallbackBold;
        }
    }

    protected override void OnMouseEnter(EventArgs e) { hover.Set(1, false); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover.Set(0, true); base.OnMouseLeave(e); }
    protected override void OnMouseUp(MouseEventArgs e) { if (e.Button == MouseButtons.Left) OnClick(EventArgs.Empty); base.OnMouseUp(e); }
    protected override bool IsInputKey(Keys keyData)
    { var key = keyData & Keys.KeyCode; return key == Keys.Return || key == Keys.Space || base.IsInputKey(keyData); }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Return || e.KeyCode == Keys.Space) { OnClick(EventArgs.Empty); e.Handled = true; e.SuppressKeyPress = true; return; }
        base.OnKeyDown(e);
    }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { hover.Set(0, false); base.OnLostFocus(e); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Colors == null) return;
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.Clear(BackColor);
        float radius = 8f * ScaleFactor;
        var bounds = new RectangleF(0.5f, 0.5f, Math.Max(1f, Width - 1f), Math.Max(1f, Height - 1f));
        if (selected)
        {
            if (!Colors.Dark)
            {
                Ui.Lift(g, bounds, radius, 10);
                Ui.Fill(g, Colors.Surface, bounds, radius);
                Ui.Stroke(g, Colors.Line, bounds, radius, 1f);
            }
            else
            {
                Ui.Fill(g, Colors.Selected, bounds, radius);
                Ui.Stroke(g, Ui.Blend(Colors.Accent, Colors.Selected, 0.72f), bounds, radius, 1f);
            }
        }
        else if (hover.Value > 0.01f)
        {
            Color hoverFill = Colors.Dark ? Colors.Hover : Ui.Blend(BackColor, Colors.Surface, 0.78f);
            Ui.Fill(g, Ui.Blend(BackColor, hoverFill, hover.Value), bounds, radius);
        }

        if (indicator.Value > 0.01f)
        {
            float markH = 18f * ScaleFactor * indicator.Value;
            Ui.Fill(g, Colors.Accent, new RectangleF(4f * ScaleFactor, (Height - markH) / 2f,
                3f * ScaleFactor, markH), 1.5f * ScaleFactor);
        }
        Color iconColor = selected ? Colors.Accent : Ui.Blend(Colors.Muted, Colors.Ink, hover.Value * 0.45f);
        Color textColor = selected ? (Colors.Dark ? Colors.Ink : Colors.Accent) : Ui.Blend(Colors.Ink, Colors.Muted, Colors.Dark ? 0.12f : 0.08f);
        if (!selected && hover.Value > 0.01f) textColor = Colors.Ink;
        float iconSize = 17f * ScaleFactor;
        Ui.Icon(g, Glyph ?? "chart", iconColor, 14f * ScaleFactor, (Height - iconSize) / 2f, iconSize);
        var textRect = new Rectangle((int)Math.Round(42 * ScaleFactor), 0, Math.Max(1, Width - (int)Math.Round(50 * ScaleFactor)), Height);
        TextRenderer.DrawText(g, Text, selected ? ActiveFont : Font, textRect, textColor,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        if (Focused && ShowFocusCues) Ui.Focus(g, ClientRectangle, Colors.Accent, ScaleFactor, 8f);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            hover.Dispose(); indicator.Dispose();
            if (fallbackBold != null) fallbackBold.Dispose();
        }
        base.Dispose(disposing);
    }
}

// Elevated card container with cached soft light shadow, crisp 1px border, and optional row dividers.
internal sealed class SettingCard : Control
{
    public Palette Colors = null;
    public float ScaleFactor = 1;
    public string CardTitle = null;
    public Font TitleFont = null;
    public int[] DividerYs = null;
    private float opacity = 1f;
    private Bitmap shadowBitmap;
    private Size shadowSize;
    private float shadowScale;
    private bool shadowDark;

    public SettingCard()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        TabStop = false;
    }

    public void SetCardOpacity(float value) { opacity = Math.Max(0f, Math.Min(1f, value)); }
    public float CardOpacity { get { return opacity; } }
    private int Pad { get { return (int)Math.Round(20 * ScaleFactor); } }

    // Two-layer anti-aliased shadow is expensive per frame; cache by size, scale and theme polarity.
    private Bitmap ShadowFor(int width, int height, bool dark)
    {
        if (width <= 0 || height <= 0 || dark) return null;
        var size = new Size(width, height);
        if (shadowBitmap != null && shadowSize == size && Math.Abs(shadowScale - ScaleFactor) < 0.001f && shadowDark == dark)
            return shadowBitmap;
        if (shadowBitmap != null) { shadowBitmap.Dispose(); shadowBitmap = null; }
        var bitmap = new Bitmap(width, height);
        using (var graphics = Graphics.FromImage(bitmap))
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Ui.Lift(graphics, new RectangleF(0.5f, 1f, width - 1f, height - 3f), 10f * ScaleFactor, 14);
        }
        shadowBitmap = bitmap; shadowSize = size; shadowScale = ScaleFactor; shadowDark = dark;
        return shadowBitmap;
    }

    public int HeaderHeight()
    {
        if (string.IsNullOrEmpty(CardTitle)) return 0;
        return (int)Math.Round(16 * ScaleFactor) + (int)Math.Round(18 * ScaleFactor) + (int)Math.Round(8 * ScaleFactor);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Colors == null) { base.OnPaint(e); return; }
        var g = e.Graphics; g.Clear(BackColor); g.SmoothingMode = SmoothingMode.AntiAlias;
        float radius = 10f * ScaleFactor;
        var bounds = new RectangleF(0.5f, 0.5f, Math.Max(1f, Width - 1f), Math.Max(1f, Height - 2.5f));
        if (!Colors.Dark)
        {
            var shadow = ShadowFor(Width, Height, Colors.Dark);
            if (shadow != null) g.DrawImageUnscaled(shadow, 0, 0);
        }
        Ui.Fill(g, Colors.Surface, bounds, radius);
        Color border = Colors.Dark ? Colors.CardBorder : Colors.Line;
        if (border.A > 0) Ui.Stroke(g, border, bounds, radius, 1f);
        if (Colors.Dark && Width > 24)
            g.DrawLine(Ui.PenOf(Color.FromArgb(18, 255, 255, 255), 1f), radius, 1.5f, Width - radius, 1.5f);

        int pad = Pad;
        if (!string.IsNullOrEmpty(CardTitle))
        {
            int top = (int)Math.Round(16 * ScaleFactor);
            int titleH = (int)Math.Round(18 * ScaleFactor);
            TextRenderer.DrawText(g, CardTitle, TitleFont ?? Font, new Rectangle(pad, top, Math.Max(1, Width - 2 * pad), titleH), Colors.Ink,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        }

        if (DividerYs != null && Width > 2 * pad)
        {
            var pen = Ui.PenOf(Ui.Blend(Colors.Line, Colors.Surface, 0.28f), 1f);
            for (int i = 0; i < DividerYs.Length; i++)
            {
                int y = DividerYs[i];
                if (y > 4 && y < Height - 4) g.DrawLine(pen, pad, y, Width - pad, y);
            }
        }
        base.OnPaint(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && shadowBitmap != null) { shadowBitmap.Dispose(); shadowBitmap = null; }
        base.Dispose(disposing);
    }
}

// Compact interactive strip showing the live group order; clicking a chip selects it for reordering.
internal sealed class GroupOrderStrip : Control
{
    public Palette Colors = null;
    public float ScaleFactor = 1;
    public event Action<string> GroupSelected;
    public event Action<int, int> GroupReordered;

    private string[] order = new string[0];
    private string selectedKey = "";
    private readonly List<Rectangle> chipBounds = new List<Rectangle>();
    private int hoverIndex = -1, pressedIndex = -1, draggingIndex = -1, dropIndex = -1;
    private Point dragStart;

    public GroupOrderStrip()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        TabStop = false; Cursor = Cursors.Hand;
    }

    public void SetOrder(string[] groups, string activeKey)
    {
        order = groups ?? new string[0];
        selectedKey = activeKey ?? "";
        LayoutChips();
        Invalidate();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        LayoutChips();
    }

    private void LayoutChips()
    {
        chipBounds.Clear();
        if (order == null || order.Length == 0 || Width <= 0) return;
        int padL = (int)Math.Round(5.5f * ScaleFactor);
        int dotD = Math.Max(4, (int)Math.Round(4.5f * ScaleFactor));
        int dotGap = (int)Math.Round(3.5f * ScaleFactor);
        int padR = (int)Math.Round(5.5f * ScaleFactor);
        int gap = Math.Max(2, (int)Math.Round(3f * ScaleFactor));
        int rowGap = (int)Math.Round(4 * ScaleFactor);
        int chipH = Math.Max(18, (int)Math.Round(22 * ScaleFactor));
        int x = 0, y = 0;
        using (var g = IsHandleCreated ? CreateGraphics() : null)
        {
            for (int i = 0; i < order.Length; i++)
            {
                string title = StripLayout.GroupTitle(order[i]);
                int textW = g != null
                    ? TextRenderer.MeasureText(g, title, Font, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width
                    : title.Length * (int)Math.Round(10 * ScaleFactor);
                int w = padL + dotD + dotGap + textW + padR;
                if (x > 0 && x + w > Width) { x = 0; y += chipH + rowGap; }
                chipBounds.Add(new Rectangle(x, y, Math.Min(w, Width), chipH));
                x += w + gap;
            }
        }
    }

    public int ContentHeight { get { return chipBounds.Count == 0 ? 0 : chipBounds[chipBounds.Count - 1].Bottom; } }

    private int HitTest(Point pt)
    {
        for (int i = 0; i < chipBounds.Count; i++)
            if (chipBounds[i].Contains(pt)) return i;
        return -1;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        pressedIndex = HitTest(e.Location);
        dragStart = e.Location;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (pressedIndex >= 0)
        {
            int dx = e.X - dragStart.X, dy = e.Y - dragStart.Y;
            if (draggingIndex < 0 && dx * dx + dy * dy >= 25 * ScaleFactor * ScaleFactor)
            {
                draggingIndex = pressedIndex;
                Cursor = Cursors.SizeWE;
            }
            if (draggingIndex >= 0)
            {
                int slot = 0;
                while (slot < chipBounds.Count)
                {
                    var chip = chipBounds[slot];
                    if (e.Y < chip.Top || (e.Y < chip.Bottom && e.X < chip.Left + chip.Width / 2)) break;
                    slot++;
                }
                dropIndex = slot > draggingIndex ? slot - 1 : slot;
                Invalidate();
                base.OnMouseMove(e);
                return;
            }
        }
        int next = HitTest(e.Location);
        if (next != hoverIndex) { hoverIndex = next; Invalidate(); }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        if (hoverIndex != -1) { hoverIndex = -1; Invalidate(); }
        base.OnMouseLeave(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            int from = draggingIndex, to = dropIndex, hit = HitTest(e.Location), pressed = pressedIndex;
            ClearDrag();
            if (from >= 0) MoveChipForTest(from, to);
            else if (hit >= 0 && hit == pressed && GroupSelected != null) GroupSelected(order[hit]);
        }
        base.OnMouseUp(e);
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        if (!Capture) ClearDrag();
        base.OnMouseCaptureChanged(e);
    }

    private void ClearDrag()
    {
        pressedIndex = draggingIndex = dropIndex = -1;
        Cursor = Cursors.Hand;
        Invalidate();
    }

    internal void MoveChipForTest(int fromIndex, int toIndex)
    {
        if (fromIndex >= 0 && toIndex >= 0 && fromIndex < order.Length && toIndex < order.Length
            && fromIndex != toIndex && GroupReordered != null)
            GroupReordered(fromIndex, toIndex);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Colors == null) return;
        var g = e.Graphics; g.Clear(BackColor); g.SmoothingMode = SmoothingMode.AntiAlias;
        if (chipBounds.Count != order.Length) LayoutChips();

        float radius = 6f * ScaleFactor;
        int padL = (int)Math.Round(5.5f * ScaleFactor);
        float dotD = Math.Max(4f, 4.5f * ScaleFactor);
        int dotGap = (int)Math.Round(3.5f * ScaleFactor);

        for (int i = 0; i < order.Length && i < chipBounds.Count; i++)
        {
            string key = order[i];
            var rect = chipBounds[i];
            var rf = new RectangleF(rect.X + 0.5f, rect.Y + 0.5f, Math.Max(1f, rect.Width - 1f), Math.Max(1f, rect.Height - 1f));
            bool active = string.Equals(key, selectedKey, StringComparison.Ordinal);
            bool hovered = i == hoverIndex;

            Color fill = active ? Colors.Selected : hovered ? Colors.Hover : Colors.SurfaceSubtle;
            Color border = active ? Ui.Blend(Colors.Accent, Colors.Line, 0.35f) : hovered ? Colors.BorderStrong : Colors.Line;
            Color ink = active ? (Colors.Dark ? Colors.Ink : Colors.Accent) : hovered ? Colors.Ink : Colors.Muted;

            bool dragged = i == draggingIndex;
            if (dragged)
            {
                fill = Ui.Blend(fill, BackColor, 0.55f);
                border = Ui.Blend(border, BackColor, 0.55f);
                ink = Ui.Blend(ink, BackColor, 0.55f);
            }
            Ui.Fill(g, fill, rf, radius);
            Ui.Stroke(g, border, rf, radius, 1f);

            float dx = rect.X + padL;
            float dy = rect.Y + (rect.Height - dotD) / 2f;
            g.FillEllipse(Ui.BrushOf(dragged ? Ui.Blend(Colors.GroupAccent(key), BackColor, 0.55f) : Colors.GroupAccent(key)), dx, dy, dotD, dotD);

            int textX = (int)Math.Round(dx + dotD + dotGap);
            var textRect = new Rectangle(textX, rect.Y, Math.Max(1, rect.Right - textX - (int)Math.Round(4 * ScaleFactor)), rect.Height);
            TextRenderer.DrawText(g, StripLayout.GroupTitle(key), Font, textRect, ink,
                TextFormatFlags.NoPadding | TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        }
        if (dropIndex >= 0 && dropIndex != draggingIndex)
        {
            var target = chipBounds[dropIndex];
            float w = 2.5f * ScaleFactor;
            float x = dropIndex > draggingIndex ? target.Right : target.Left - w;
            Ui.Fill(g, Colors.Accent, new RectangleF(Math.Max(0, Math.Min(Width - w, x)),
                target.Y + ScaleFactor, w, target.Height - 2 * ScaleFactor), w / 2f);
        }
    }
}

// Page container.
internal sealed class PagePanel : Panel
{
    private float opacity = 1f;
    public PagePanel()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        DoubleBuffered = true;
    }
    public float Opacity
    {
        get { return opacity; }
        set
        {
            value = Math.Max(0f, Math.Min(1f, value));
            if (Math.Abs(opacity - value) < 0.004f) return;
            opacity = value; Invalidate();
        }
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
    }
}
