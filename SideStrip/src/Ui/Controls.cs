using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

internal class ActionButton : Button
{
    public Palette Colors;
    public bool Primary, Tinted, Quiet, DangerHover;
    public float ScaleFactor = 1;
    protected readonly MotionValue hover;
    protected bool pressed;

    public ActionButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0; Cursor = Cursors.Hand;
        hover = new MotionValue(this, 0);
    }
    protected override void OnMouseEnter(EventArgs e) { hover.Set(1, false); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { pressed = false; hover.Set(0, true); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { pressed = e.Button == MouseButtons.Left; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { pressed = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { pressed = false; base.OnLostFocus(e); Invalidate(); }
    protected virtual Color Face { get { return Primary ? Colors.Action : Tinted ? Colors.Selected : Quiet ? BackColor : Colors.Surface; } }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Colors == null) return;
        var g = e.Graphics; g.Clear(BackColor); g.SmoothingMode = SmoothingMode.AntiAlias;
        float radius = 6f * ScaleFactor;
        var rect = new RectangleF(0.5f, 0.5f, Math.Max(1f, Width - 1f), Math.Max(1f, Height - 1f));
        Color textColor;

        if (Primary)
        {
            Color baseFace = Enabled ? Colors.Action : Ui.Blend(Colors.Action, Colors.Background, Colors.Dark ? 0.72f : 0.65f);
            Color targetFace = pressed ? Colors.ActionPressed : Colors.ActionHover;
            Color face = Enabled ? Ui.Blend(baseFace, targetFace, pressed ? 1f : hover.Value) : baseFace;
            Ui.Fill(g, face, rect, radius);
            textColor = Enabled ? Colors.ActionInk : Colors.Muted;
        }
        else if (Tinted)
        {
            Color baseFace = Enabled ? Colors.Selected : Colors.SurfaceSubtle;
            Color hoverFace = Ui.Blend(Colors.Selected, Colors.Accent, Colors.Dark ? 0.18f : 0.12f);
            Color pressFace = Ui.Blend(Colors.Selected, Colors.Accent, 0.26f);
            Color face = Enabled ? Ui.Blend(baseFace, pressed ? pressFace : hoverFace, pressed ? 1f : hover.Value) : baseFace;
            Ui.Fill(g, face, rect, radius);
            Color border = Enabled ? Ui.Blend(Colors.Accent, Colors.Selected, Colors.Dark ? 0.48f : 0.55f) : Colors.Line;
            Ui.Stroke(g, border, rect, radius, 1f);
            textColor = Enabled ? Colors.Accent : Colors.Muted;
        }
        else if (Quiet)
        {
            Color rest = BackColor;
            Color hoverFill = DangerHover ? Ui.Blend(Colors.Critical, BackColor, Colors.Dark ? 0.80f : 0.88f) : Colors.Hover;
            Color pressFill = DangerHover ? Ui.Blend(Colors.Critical, BackColor, Colors.Dark ? 0.68f : 0.78f) : Colors.Selected;
            Color face = Enabled ? Ui.Blend(rest, pressed ? pressFill : hoverFill, pressed ? 1f : hover.Value) : rest;
            if (hover.Value > 0.01f || pressed) Ui.Fill(g, face, rect, radius);
            textColor = !Enabled ? Colors.Muted
                : (DangerHover && (hover.Value > 0.2f || pressed) ? Colors.Critical
                : Ui.Blend(Colors.Muted, Colors.Ink, Math.Max(0.35f, hover.Value)));
        }
        else
        {
            Color baseFace = Enabled ? Colors.Surface : Colors.SurfaceSubtle;
            Color targetFace = pressed ? Colors.Selected : Colors.Hover;
            Color face = Enabled ? Ui.Blend(baseFace, targetFace, pressed ? 1f : hover.Value * 0.75f) : baseFace;
            Ui.Fill(g, face, rect, radius);
            Color border = Enabled ? Ui.Blend(Colors.BorderStrong, Colors.Accent, pressed ? 0.5f : hover.Value * 0.35f) : Colors.Line;
            Ui.Stroke(g, border, rect, radius, 1f);
            textColor = Enabled ? Colors.Ink : Colors.Muted;
        }

        DrawContent(g, textColor);
        if (Focused && ShowFocusCues) Ui.Focus(g, ClientRectangle, Colors.Accent, ScaleFactor, 6f);
    }
    protected virtual void DrawContent(Graphics g, Color color)
    { TextRenderer.DrawText(g, Text, Font, ClientRectangle, color, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis); }
    protected override void OnVisibleChanged(EventArgs e) { base.OnVisibleChanged(e); if (!Visible && hover != null) hover.Set(0, false); }
    protected override void Dispose(bool disposing) { if (disposing) hover.Dispose(); base.Dispose(disposing); }
}

internal sealed class GlyphButton : ActionButton
{
    public bool SettingsGlyph, Bordered;
    public string Glyph;
    public GlyphButton() { Quiet = true; }
    protected override Color Face { get { return Bordered ? Colors.Surface : BackColor; } }
    protected override void OnPaint(PaintEventArgs e)
    {
        if (Colors == null) return;
        Quiet = !Bordered;
        base.OnPaint(e);
    }
    protected override void DrawContent(Graphics g, Color color)
    {
        float iconSize = Math.Min(Math.Min(Width, Height) * 0.58f, 16.5f * (ScaleFactor > 0.1f ? ScaleFactor : Width / 28f));
        Color ink = !Enabled ? Colors.Muted : (DangerHover && (hover.Value > 0.2f || pressed) ? Colors.Critical
            : Ui.Blend(Colors.Muted, Colors.Ink, Bordered ? (0.85f + hover.Value * 0.15f) : (0.15f + hover.Value * 0.85f)));
        Ui.Icon(g, Glyph ?? (SettingsGlyph ? "settings" : "close"), ink, (Width - iconSize) / 2f, (Height - iconSize) / 2f, iconSize);
    }
}

internal sealed class SegmentedChoice : Control
{
    public Palette Colors;
    public float ScaleFactor = 1;
    public bool SwitchMode;
    private SegmentOption[] options;
    private readonly MotionValue indicator;
    private int selected, hoveredIndex = -1;
    private bool updating, pointerHovered;
    private Font boldFont;
    public event EventHandler SelectedIndexChanged;
    public int SelectedIndex
    {
        get { return selected; }
        set { Select(value, false); }
    }
    public SegmentedChoice(string[] labels)
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        TabStop = false; AccessibleRole = AccessibleRole.Grouping;
        indicator = new MotionValue(this, 0);
        SetLabels(labels);
    }

    internal void SetLabels(string[] labels)
    {
        if (options != null) foreach (var option in options) option.Dispose();
        options = new SegmentOption[labels.Length];
        for (int i = 0; i < labels.Length; i++)
        {
            var option = new SegmentOption(this, i) { Text = labels[i], AccessibleName = labels[i], TabIndex = i, TabStop = i == 0 };
            options[i] = option; Controls.Add(option);
        }
        Select(0, false);
        LayoutOptions();
    }
    private Font BoldFont
    {
        get
        {
            if (boldFont == null || Math.Abs(boldFont.Size - Font.Size) > 0.05f || boldFont.Name != Font.Name)
            {
                if (boldFont != null) boldFont.Dispose();
                boldFont = new Font(Font, FontStyle.Bold);
            }
            return boldFont;
        }
    }
    private void Select(int value, bool animate)
    {
        if (value < 0 || value >= options.Length) throw new ArgumentOutOfRangeException("value");
        bool changed = selected != value; selected = value; updating = true;
        for (int i = 0; i < options.Length; i++) { options[i].Checked = i == value; options[i].TabStop = i == value; }
        updating = false; indicator.Set(value, animate);
        if (changed && SelectedIndexChanged != null) SelectedIndexChanged(this, EventArgs.Empty);
    }
    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        LayoutOptions();
    }
    private void LayoutOptions()
    {
        if (options == null) return;
        int inset = SwitchMode ? 0 : (int)Math.Round(3 * ScaleFactor);
        int width = Math.Max(0, ClientSize.Width - 2 * inset);
        for (int i = 0; i < options.Length; i++)
            options[i].SetBounds(inset + width * i / options.Length, inset,
                Math.Max(1, width * (i + 1) / options.Length - width * i / options.Length), Math.Max(1, Height - 2 * inset));
    }
    private void DrawTrack(Graphics g)
    {
        if (Colors == null) return;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.FillRectangle(Ui.BrushOf(BackColor), ClientRectangle);

        if (SwitchMode)
        {
            float trackW = Math.Min(Width - 2f * ScaleFactor, 42f * ScaleFactor);
            float trackH = Math.Min(Height - 2f * ScaleFactor, 22f * ScaleFactor);
            float tx = Math.Max(1f * ScaleFactor, Width - trackW - 1f * ScaleFactor);
            float ty = (Height - trackH) / 2f;
            var trackRect = new RectangleF(tx, ty, trackW, trackH);
            Color activeTrack = Colors.Dark ? Colors.Action : Colors.Accent;
            Color trackColor = Ui.Blend(Colors.SwitchOff, activeTrack, indicator.Value);
            if (pointerHovered && Enabled) trackColor = Ui.Blend(trackColor, Colors.Ink, Colors.Dark ? 0.08f : 0.05f);
            float trackRadius = trackH / 2f;
            Ui.Fill(g, trackColor, trackRect, trackRadius);
            if (indicator.Value < 0.5f)
                Ui.Stroke(g, Ui.Blend(Colors.BorderStrong, Colors.SwitchOff, 0.4f), trackRect, trackRadius, 1f);
            float inset = 3f * ScaleFactor;
            float knobD = Math.Max(4f, trackH - 2f * inset);
            float travel = Math.Max(0f, trackW - knobD - 2f * inset);
            float kx = tx + inset + indicator.Value * travel;
            float ky = ty + inset;
            g.FillEllipse(Ui.BrushOf(Color.FromArgb(Colors.Dark ? 55 : 36, 0, 0, 0)), kx, ky + 1f * ScaleFactor, knobD, knobD);
            g.FillEllipse(Ui.BrushOf(Color.White), kx, ky, knobD, knobD);
            bool focused = false;
            if (options != null) for (int i = 0; i < options.Length; i++) if (options[i].WantsFocusCue) { focused = true; break; }
            if (focused)
            {
                var ring = new RectangleF(trackRect.X - 0.5f, trackRect.Y - 0.5f, trackRect.Width + 1f, trackRect.Height + 1f);
                float ringRadius = trackRadius + 0.5f;
                using (var glowPath = Ui.Round(ring, ringRadius))
                using (var glow = new Pen(Color.FromArgb(42, Colors.Accent), 2.5f * ScaleFactor)) g.DrawPath(glow, glowPath);
                Ui.Stroke(g, Colors.Accent, ring, ringRadius, 1.5f * ScaleFactor);
            }
            return;
        }

        float radius = 7f * ScaleFactor;
        var track = new RectangleF(0.5f, 0.5f, Math.Max(1f, Width - 1f), Math.Max(1f, Height - 1f));
        Ui.Fill(g, Colors.Track, track, radius);
        Ui.Stroke(g, Colors.Line, track, radius, 1f);
        float segInset = 3f * ScaleFactor;
        float segW = Math.Max(1f, (Width - 2f * segInset) / options.Length);
        var thumb = new RectangleF(segInset + indicator.Value * segW, segInset, segW, Math.Max(1f, Height - 2f * segInset));
        float thumbRadius = 5f * ScaleFactor;
        if (!Colors.Dark) Ui.Lift(g, thumb, thumbRadius, 12);
        Ui.Fill(g, Colors.SegmentFill, thumb, thumbRadius);
        Ui.Stroke(g, Ui.Blend(Colors.Accent, Colors.Line, Colors.Dark ? 0.35f : 0.55f), thumb, thumbRadius, 1f);
    }
    protected override void OnPaint(PaintEventArgs e) { DrawTrack(e.Graphics); }
    protected override void OnInvalidated(InvalidateEventArgs e) { base.OnInvalidated(e); if (options != null) foreach (var option in options) option.Invalidate(); }
    protected override void OnVisibleChanged(EventArgs e) { base.OnVisibleChanged(e); if (!Visible && indicator != null) indicator.Set(selected, false); }
    protected override void Dispose(bool disposing)
    {
        if (disposing) { indicator.Dispose(); if (boldFont != null) boldFont.Dispose(); }
        base.Dispose(disposing);
    }
    private sealed class SegmentOption : RadioButton
    {
        private readonly SegmentedChoice group;
        private readonly int index;
        private bool pointer;
        public SegmentOption(SegmentedChoice owner, int item)
        {
            group = owner; index = item; AutoCheck = false; Cursor = Cursors.Hand;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }
        protected override void OnMouseEnter(EventArgs e) { group.hoveredIndex = index; group.pointerHovered = true; group.Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { if (group.hoveredIndex == index) group.hoveredIndex = -1; group.pointerHovered = false; group.Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseUp(MouseEventArgs e) { pointer = e.Button == MouseButtons.Left; base.OnMouseUp(e); pointer = false; }
        protected override void OnClick(EventArgs e)
        {
            if (!group.updating)
            {
                int target = group.SwitchMode && group.options.Length == 2 ? (group.selected == 0 ? 1 : 0) : index;
                group.Select(target, pointer);
            }
            base.OnClick(e);
        }
        protected override bool IsInputKey(Keys keyData)
        { var key = keyData & Keys.KeyCode; return key == Keys.Left || key == Keys.Right || key == Keys.Up || key == Keys.Down || key == Keys.Home || key == Keys.End || base.IsInputKey(keyData); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            int next = index;
            if (e.KeyCode == Keys.Left || e.KeyCode == Keys.Up) next = group.SwitchMode ? 0 : (index + group.options.Length - 1) % group.options.Length;
            else if (e.KeyCode == Keys.Right || e.KeyCode == Keys.Down) next = group.SwitchMode ? Math.Min(1, group.options.Length - 1) : (index + 1) % group.options.Length;
            else if (e.KeyCode == Keys.Home) next = 0;
            else if (e.KeyCode == Keys.End) next = group.options.Length - 1;
            else { base.OnKeyDown(e); return; }
            group.Select(next, false); group.options[next].Focus(); e.Handled = true; e.SuppressKeyPress = true;
        }
        internal bool WantsFocusCue { get { return Focused && ShowFocusCues; } }
        protected override void OnPaint(PaintEventArgs e)
        {
            if (group.Colors == null) return;
            var state = e.Graphics.Save(); e.Graphics.TranslateTransform(-Left, -Top); group.DrawTrack(e.Graphics); e.Graphics.Restore(state);
            if (!group.SwitchMode)
            {
                Color textColor = Checked
                    ? group.Colors.SegmentInk
                    : (group.hoveredIndex == index ? group.Colors.Ink : group.Colors.Muted);
                TextRenderer.DrawText(e.Graphics, Text, Checked ? group.BoldFont : group.Font, ClientRectangle, textColor,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
                if (Focused && ShowFocusCues) Ui.Focus(e.Graphics, ClientRectangle, group.Colors.Accent, group.ScaleFactor, 5f);
            }
        }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); if (group.SwitchMode) group.Invalidate(); else Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); if (group.SwitchMode) group.Invalidate(); else Invalidate(); }
    }
}

internal sealed class ThemedComboBox : ActionButton
{
    public readonly List<object> Items = new List<object>();
    private ChoicePopup popup;
    private int selected = -1;
    public event EventHandler SelectionChangeCommitted;
    public ThemedComboBox() { Quiet = true; AccessibleRole = AccessibleRole.ComboBox; }
    public int SelectedIndex
    {
        get { return selected; }
        set
        {
            if (value < -1 || value >= Items.Count) throw new ArgumentOutOfRangeException("value");
            selected = value; Text = SelectedItem == null ? "" : SelectedItem.ToString(); Invalidate();
            AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
        }
    }
    public object SelectedItem { get { return selected >= 0 && selected < Items.Count ? Items[selected] : null; } }
    protected override void OnClick(EventArgs e)
    {
        base.OnClick(e);
        OpenPopup();
    }
    private void OpenPopup()
    {
        if (Items.Count == 0 || Colors == null) return;
        if (popup != null && !popup.IsDisposed && popup.Visible) { popup.Close(); return; }
        var labels = new string[Items.Count];
        for (int i = 0; i < Items.Count; i++) labels[i] = Items[i].ToString();
        var next = new ChoicePopup(labels, selected);
        next.Chosen += delegate(int index) { SelectedIndex = index; if (SelectionChangeCommitted != null) SelectionChangeCommitted(this, EventArgs.Empty); Focus(); };
        next.FormClosed += delegate { popup = null; };
        popup = next;
        next.ShowAt(this, FindForm(), Colors, ScaleFactor, Font);
    }
    protected override bool IsInputKey(Keys keyData)
    { var key = keyData & Keys.KeyCode; return key == Keys.Return || key == Keys.Up || key == Keys.Down || key == Keys.Home || key == Keys.End || base.IsInputKey(keyData); }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Return || e.KeyCode == Keys.F4 || (e.Alt && e.KeyCode == Keys.Down)) { OnClick(EventArgs.Empty); e.Handled = true; e.SuppressKeyPress = true; return; }
        int next = selected;
        if (e.KeyCode == Keys.Up) next = Math.Max(0, selected - 1);
        else if (e.KeyCode == Keys.Down) next = Math.Min(Items.Count - 1, selected + 1);
        else if (e.KeyCode == Keys.Home) next = 0;
        else if (e.KeyCode == Keys.End) next = Items.Count - 1;
        else { base.OnKeyDown(e); return; }
        if (Items.Count > 0 && next != selected) { SelectedIndex = next; if (SelectionChangeCommitted != null) SelectionChangeCommitted(this, EventArgs.Empty); }
        e.Handled = true; e.SuppressKeyPress = true;
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        if (Colors == null) return;
        var g = e.Graphics; g.Clear(BackColor); g.SmoothingMode = SmoothingMode.AntiAlias;
        var bounds = new RectangleF(0.5f, 0.5f, Math.Max(1f, Width - 1f), Math.Max(1f, Height - 1f));
        float radius = 6f * ScaleFactor;
        Color fill = Enabled ? Ui.Blend(Colors.Surface, Colors.Hover, hover.Value * 0.45f) : Colors.SurfaceSubtle;
        Ui.Fill(g, fill, bounds, radius);
        if (Focused)
        {
            using (var glowPath = Ui.Round(bounds, radius))
            using (var glow = new Pen(Color.FromArgb(34, Colors.Accent), 3f * ScaleFactor)) g.DrawPath(glow, glowPath);
            Ui.Stroke(g, Colors.Accent, new RectangleF(1f, 1f, Math.Max(1f, Width - 2f), Math.Max(1f, Height - 2f)), Math.Max(2f, radius - 1f), 1.5f);
        }
        else
        {
            Color border = Enabled ? Ui.Blend(Colors.BorderStrong, Colors.Accent, hover.Value * 0.3f) : Colors.Line;
            Ui.Stroke(g, border, bounds, radius, 1f);
        }
        DrawContent(g, Enabled ? Colors.Ink : Colors.Muted);
    }
    protected override void DrawContent(Graphics g, Color color)
    {
        int pad = (int)Math.Round(10 * ScaleFactor), arrow = (int)Math.Round(24 * ScaleFactor);
        TextRenderer.DrawText(g, Text, Font, new Rectangle(pad, 0, Math.Max(1, Width - pad - arrow), Height), color,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        Ui.Icon(g, "down", Colors.Muted, Width - (int)Math.Round(23 * ScaleFactor), (Height - (int)Math.Round(15 * ScaleFactor)) / 2f, 15 * ScaleFactor);
    }
    protected override AccessibleObject CreateAccessibilityInstance() { return new SelectionAccessibleObject(this); }
    protected override void Dispose(bool disposing) { if (disposing && popup != null && !popup.IsDisposed) popup.Close(); base.Dispose(disposing); }
    private sealed class SelectionAccessibleObject : ControlAccessibleObject
    {
        private readonly ThemedComboBox selector;
        public SelectionAccessibleObject(ThemedComboBox control) : base(control) { selector = control; }
        public override AccessibleRole Role { get { return AccessibleRole.ComboBox; } }
        public override string Value { get { return selector.Text; } }
        public override string DefaultAction { get { return "打开选项"; } }
        public override void DoDefaultAction() { selector.PerformClick(); }
        public override AccessibleStates State { get { return base.State | AccessibleStates.HasPopup | (selector.popup != null && !selector.popup.IsDisposed && selector.popup.Visible ? AccessibleStates.Expanded : AccessibleStates.Collapsed); } }
    }
}

internal sealed class ChoicePopup : Form
{
    private readonly string[] labels;
    private readonly int selected;
    private int hover, scroll, rowHeight, padding, radius;
    private bool choosing;
    public Palette Colors;
    public float ScaleFactor = 1;
    public event Action<int> Chosen;

    public ChoicePopup(string[] items, int selectedIndex)
    {
        labels = items; selected = selectedIndex; hover = selectedIndex;
        FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false; AutoScaleMode = AutoScaleMode.None; DoubleBuffered = true; KeyPreview = true; TopMost = true;
    }
    protected override CreateParams CreateParams
    { get { var cp = base.CreateParams; cp.ClassStyle |= 0x20000; cp.ExStyle |= 0x80; return cp; } }
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        int round = 2; Native.DwmSetWindowAttribute(Handle, 33, ref round, sizeof(int));
    }
    public void ShowAt(Control anchor, Form owner, Palette colors, float scale, Font font)
    { ShowAt(anchor.RectangleToScreen(anchor.ClientRectangle), owner, colors, scale, font); }
    public void ShowAt(Rectangle anchor, Form owner, Palette colors, float scale, Font font)
    {
        Colors = colors; ScaleFactor = scale; Font = font; BackColor = colors.Surface;
        padding = (int)Math.Round(6 * scale); rowHeight = (int)Math.Round(32 * scale); radius = (int)Math.Round(6 * scale);
        var area = owner == null ? Screen.FromPoint(new Point(anchor.Left, anchor.Top)).WorkingArea : Screen.FromControl(owner).WorkingArea;
        int widest = 0;
        foreach (string label in labels)
        {
            int w = TextRenderer.MeasureText(label ?? "", font, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
            if (w > widest) widest = w;
        }
        int areaMax = Math.Max((int)Math.Round(176 * scale), area.Width - (int)Math.Round(16 * scale));
        int width = Math.Min(areaMax, Math.Max(anchor.Width, Math.Max((int)Math.Round(176 * scale), widest + padding * 2 + (int)Math.Round(52 * scale))));
        int height = Math.Min(padding * 2 + labels.Length * rowHeight, (int)Math.Round(320 * scale));
        int top = anchor.Bottom + (int)Math.Round(6 * scale);
        if (top + height > area.Bottom) top = anchor.Top - height - (int)Math.Round(6 * scale);
        int left = Math.Min(Math.Max(anchor.Left, area.Left), area.Right - width);
        top = Math.Min(Math.Max(top, area.Top), area.Bottom - height);
        Bounds = new Rectangle(left, top, width, height);
        int borderColor = ColorTranslator.ToWin32(colors.BorderStrong);
        Native.DwmSetWindowAttribute(Handle, 34, ref borderColor, sizeof(int));
        if (owner != null) Show(owner); else Show();
        Activate();
    }
    private int VisibleRows() { return Math.Max(1, (Height - padding * 2) / rowHeight); }
    private int RowAt(int y)
    {
        int row = (y - padding) / rowHeight;
        if (y < padding || row < 0 || row >= VisibleRows()) return -1;
        int index = scroll + row;
        return index >= 0 && index < labels.Length ? index : -1;
    }
    private void MoveHover(int index)
    {
        if (labels.Length == 0) return;
        hover = Math.Max(0, Math.Min(labels.Length - 1, index));
        int visible = VisibleRows();
        if (hover < scroll) scroll = hover; else if (hover >= scroll + visible) scroll = hover - visible + 1;
        scroll = Math.Max(0, Math.Min(scroll, Math.Max(0, labels.Length - visible)));
        Invalidate();
    }
    private void Choose(int index)
    {
        if (choosing || index < 0 || index >= labels.Length) return;
        choosing = true;
        if (Chosen != null) Chosen(index);
        Close();
    }
    protected override void OnShown(EventArgs e) { base.OnShown(e); MoveHover(selected); }
    protected override void OnDeactivate(EventArgs e) { base.OnDeactivate(e); if (!choosing) Close(); }
    protected override void OnPaint(PaintEventArgs e)
    {
        if (Colors == null) return;
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.Clear(Colors.Surface);
        Ui.Stroke(g, Colors.BorderStrong, new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f), 8f * ScaleFactor, 1f);
        int visible = VisibleRows();
        for (int i = scroll; i < labels.Length && i < scroll + visible; i++)
        {
            int row = i - scroll;
            var bounds = new Rectangle(padding, padding + row * rowHeight, Width - padding * 2, rowHeight);
            if (i == selected) Ui.Fill(g, i == hover ? Ui.Blend(Colors.Selected, Colors.Hover, 0.35f) : Colors.Selected, bounds, radius);
            else if (i == hover) Ui.Fill(g, Colors.Hover, bounds, radius);
            var textRect = new Rectangle(bounds.X + (int)Math.Round(12 * ScaleFactor), bounds.Y, bounds.Width - (int)Math.Round(38 * ScaleFactor), bounds.Height);
            Color textColor = i == selected ? Colors.Accent : Colors.Ink;
            TextRenderer.DrawText(g, labels[i], Font, textRect, textColor,
                TextFormatFlags.NoPadding | TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
            if (i == selected) Ui.Icon(g, "check", Colors.Accent, Width - padding - (int)Math.Round(24 * ScaleFactor),
                bounds.Y + (bounds.Height - (int)Math.Round(15 * ScaleFactor)) / 2f, 15 * ScaleFactor);
        }
        if (labels.Length > visible)
        {
            int track = Height - padding * 2, thumb = Math.Max((int)Math.Round(24 * ScaleFactor), track * visible / labels.Length);
            int offset = (int)Math.Round((track - thumb) * (scroll / (double)Math.Max(1, labels.Length - visible)));
            g.FillRectangle(Ui.BrushOf(Ui.Blend(Colors.Line, Colors.Muted, 0.45f)), Width - (int)Math.Round(5 * ScaleFactor), padding + offset, (int)Math.Round(2 * ScaleFactor), thumb);
        }
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        int index = RowAt(e.Y);
        if (index != hover) { hover = index; Invalidate(); }
        base.OnMouseMove(e);
    }
    protected override void OnMouseLeave(EventArgs e) { hover = -1; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left) Choose(RowAt(e.Y));
        base.OnMouseUp(e);
    }
    protected override void OnMouseWheel(MouseEventArgs e)
    {
        int visible = VisibleRows();
        if (labels.Length > visible)
        {
            scroll = Math.Max(0, Math.Min(labels.Length - visible, scroll - (e.Delta > 0 ? 1 : -1)));
            hover = Math.Max(scroll, Math.Min(hover, scroll + visible - 1));
            Invalidate();
        }
        base.OnMouseWheel(e);
    }
    protected override bool ProcessDialogKey(Keys keyData)
    {
        if (keyData == Keys.Down) { MoveHover(hover + 1); return true; }
        if (keyData == Keys.Up) { MoveHover(hover - 1); return true; }
        if (keyData == Keys.Home) { MoveHover(0); return true; }
        if (keyData == Keys.End) { MoveHover(labels.Length - 1); return true; }
        if (keyData == Keys.Enter) { Choose(hover); return true; }
        if (keyData == Keys.Escape) { Close(); return true; }
        return base.ProcessDialogKey(keyData);
    }
}

internal sealed class PopupMenu : Form
{
    internal sealed class Item
    {
        public readonly string Text;
        public readonly Action Action;
        public readonly bool Separator;
        public Item(string text, Action action, bool separator)
        { Text = text ?? ""; Action = action; Separator = separator; }
        public static Item Line() { return new Item("", null, true); }
    }
    private readonly List<Item> items;
    private readonly List<Rectangle> rowBounds = new List<Rectangle>();
    private int hover = -1, rowHeight, padding, separatorHeight, radius;
    private bool choosing;
    public Palette Colors;
    public float ScaleFactor = 1;

    public PopupMenu(IEnumerable<Item> entries)
    {
        items = new List<Item>(entries);
        FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false; AutoScaleMode = AutoScaleMode.None; DoubleBuffered = true; KeyPreview = true; TopMost = true;
    }
    protected override CreateParams CreateParams
    { get { var cp = base.CreateParams; cp.ClassStyle |= 0x20000; cp.ExStyle |= 0x80; return cp; } }
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        int round = 2; Native.DwmSetWindowAttribute(Handle, 33, ref round, sizeof(int));
    }
    public void ShowAt(Control anchor, Form owner, Palette colors, float scale, Font font)
    { ShowAt(anchor.RectangleToScreen(anchor.ClientRectangle), owner, colors, scale, font); }
    public void ShowAt(Rectangle anchor, Form owner, Palette colors, float scale, Font font)
    {
        Colors = colors; ScaleFactor = scale; Font = font; BackColor = colors.Surface;
        padding = (int)Math.Round(6 * scale); rowHeight = (int)Math.Round(32 * scale);
        separatorHeight = (int)Math.Round(8 * scale); radius = (int)Math.Round(6 * scale);
        int width = Math.Max(anchor.Width, (int)Math.Round(176 * scale)), height = padding * 2;
        foreach (var item in items) height += item.Separator ? separatorHeight : rowHeight;
        if (items.Count == 0) height += rowHeight;
        var area = owner == null ? Screen.FromPoint(new Point(anchor.Left, anchor.Top)).WorkingArea : Screen.FromControl(owner).WorkingArea;
        int top = anchor.Bottom + (int)Math.Round(6 * scale);
        if (top + height > area.Bottom) top = anchor.Top - height - (int)Math.Round(6 * scale);
        int left = Math.Min(Math.Max(anchor.Left, area.Left), area.Right - width);
        top = Math.Min(Math.Max(top, area.Top), area.Bottom - height);
        Bounds = new Rectangle(left, top, width, height);
        int borderColor = ColorTranslator.ToWin32(colors.BorderStrong);
        Native.DwmSetWindowAttribute(Handle, 34, ref borderColor, sizeof(int));
        if (owner != null) Show(owner); else Show();
        Activate();
    }
    private void LayoutRows()
    {
        rowBounds.Clear();
        int y = padding;
        foreach (var item in items)
        {
            int height = item.Separator ? separatorHeight : rowHeight;
            rowBounds.Add(new Rectangle(padding, y, Width - padding * 2, height));
            y += height;
        }
    }
    private int RowAt(int y)
    {
        for (int i = 0; i < rowBounds.Count; i++) if (!items[i].Separator && rowBounds[i].Contains(Width / 2, y)) return i;
        return -1;
    }
    private void MoveHover(int direction)
    {
        if (items.Count == 0) return;
        int start = hover < 0 ? (direction > 0 ? -1 : 0) : hover;
        for (int step = 1; step <= items.Count; step++)
        {
            int next = (start + direction * step + items.Count * 2) % items.Count;
            if (!items[next].Separator) { hover = next; Invalidate(); return; }
        }
    }
    private void Choose(int index)
    {
        if (choosing || index < 0 || index >= items.Count || items[index].Separator) return;
        choosing = true;
        if (items[index].Action != null) items[index].Action();
        Close();
    }
    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e); LayoutRows(); MoveHover(1);
    }
    protected override void OnDeactivate(EventArgs e) { base.OnDeactivate(e); if (!choosing) Close(); }
    protected override void OnPaint(PaintEventArgs e)
    {
        if (Colors == null) return;
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.Clear(Colors.Surface);
        Ui.Stroke(g, Colors.BorderStrong, new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f), 8f * ScaleFactor, 1f);
        LayoutRows();
        for (int i = 0; i < items.Count; i++)
        {
            var item = items[i]; var bounds = rowBounds[i];
            if (item.Separator)
            {
                g.DrawLine(Ui.PenOf(Colors.Line, 1f), padding + (int)Math.Round(8 * ScaleFactor), bounds.Y + bounds.Height / 2f, Width - padding - (int)Math.Round(8 * ScaleFactor), bounds.Y + bounds.Height / 2f);
                continue;
            }
            if (i == hover) Ui.Fill(g, Colors.Hover, bounds, radius);
            var textRect = new Rectangle(bounds.X + (int)Math.Round(12 * ScaleFactor), bounds.Y, bounds.Width - (int)Math.Round(24 * ScaleFactor), bounds.Height);
            TextRenderer.DrawText(g, item.Text, Font, textRect, Colors.Ink,
                TextFormatFlags.NoPadding | TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
        }
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        int index = RowAt(e.Y);
        if (index != hover) { hover = index; Invalidate(); }
        base.OnMouseMove(e);
    }
    protected override void OnMouseLeave(EventArgs e) { hover = -1; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left) Choose(RowAt(e.Y));
        base.OnMouseUp(e);
    }
    protected override bool ProcessDialogKey(Keys keyData)
    {
        if (keyData == Keys.Down) { MoveHover(1); return true; }
        if (keyData == Keys.Up) { MoveHover(-1); return true; }
        if (keyData == Keys.Home) { hover = -1; MoveHover(1); return true; }
        if (keyData == Keys.Enter) { Choose(hover); return true; }
        if (keyData == Keys.Escape) { Close(); return true; }
        return base.ProcessDialogKey(keyData);
    }
}
