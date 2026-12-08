using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

internal sealed class Palette
{
    public Color Background, Sidebar, Surface, SurfaceSubtle, Bar, Pill, PillHover, PillBorder;
    public Color Ink, Muted, Line, BorderStrong, Accent, Action, ActionHover, ActionPressed, ActionInk;
    public Color Hover, Selected, SwitchOff, Warning, Warn, Critical, Success, CardBorder, Track;
    public bool Dark;

    public static Palette For(string theme, string accent)
    {
        bool dark = theme == "Dark";
        if (theme == "System")
            using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                dark = key != null && Convert.ToInt32(key.GetValue("AppsUseLightTheme", 1)) == 0;
        // Single refined cobalt + neutral palette; the legacy accent parameter is retained
        // only for settings schema compatibility.
        return dark ? new Palette {
            Dark = true,
            Background = Color.FromArgb(18, 20, 24),
            Sidebar = Color.FromArgb(22, 25, 31),
            Surface = Color.FromArgb(28, 32, 40),
            SurfaceSubtle = Color.FromArgb(34, 39, 50),
            Bar = Color.FromArgb(18, 21, 26),
            Pill = Color.FromArgb(29, 34, 43),
            PillHover = Color.FromArgb(37, 44, 56),
            PillBorder = Color.FromArgb(44, 51, 64),
            Ink = Color.FromArgb(236, 239, 244),
            Muted = Color.FromArgb(148, 159, 177),
            Line = Color.FromArgb(41, 48, 60),
            BorderStrong = Color.FromArgb(58, 67, 84),
            Accent = Color.FromArgb(91, 155, 255),
            Action = Color.FromArgb(37, 99, 235),
            ActionHover = Color.FromArgb(59, 130, 246),
            ActionPressed = Color.FromArgb(29, 78, 216),
            ActionInk = Color.White,
            Hover = Color.FromArgb(35, 42, 54),
            Selected = Color.FromArgb(30, 46, 74),
            SwitchOff = Color.FromArgb(59, 67, 82),
            Warning = Color.FromArgb(245, 158, 11),
            Warn = Color.FromArgb(245, 158, 11),
            Critical = Color.FromArgb(248, 113, 113),
            Success = Color.FromArgb(52, 211, 153),
            CardBorder = Color.FromArgb(43, 50, 64),
            Track = Color.FromArgb(21, 24, 31)
        } : new Palette {
            Dark = false,
            Background = Color.FromArgb(245, 247, 250),
            Sidebar = Color.FromArgb(238, 241, 246),
            Surface = Color.White,
            SurfaceSubtle = Color.FromArgb(247, 248, 250),
            Bar = Color.FromArgb(247, 248, 250),
            Pill = Color.White,
            PillHover = Color.FromArgb(240, 246, 255),
            PillBorder = Color.FromArgb(227, 232, 240),
            Ink = Color.FromArgb(24, 28, 36),
            Muted = Color.FromArgb(92, 101, 119),
            Line = Color.FromArgb(228, 232, 240),
            BorderStrong = Color.FromArgb(205, 213, 226),
            Accent = Color.FromArgb(0, 82, 217),
            Action = Color.FromArgb(0, 82, 217),
            ActionHover = Color.FromArgb(0, 60, 171),
            ActionPressed = Color.FromArgb(0, 47, 135),
            ActionInk = Color.White,
            Hover = Color.FromArgb(237, 243, 255),
            Selected = Color.FromArgb(227, 238, 255),
            SwitchOff = Color.FromArgb(199, 207, 217),
            Warning = Color.FromArgb(199, 106, 0),
            Warn = Color.FromArgb(199, 106, 0),
            Critical = Color.FromArgb(213, 43, 43),
            Success = Color.FromArgb(13, 138, 88),
            CardBorder = Color.FromArgb(228, 232, 240),
            Track = Color.FromArgb(234, 239, 245)
        };
    }

    public Color GroupAccent(string key)
    {
        switch (key)
        {
            case "CPU": return Dark ? Color.FromArgb(96, 165, 250) : Color.FromArgb(0, 82, 217);
            case "GPU": return Dark ? Color.FromArgb(52, 211, 153) : Color.FromArgb(13, 138, 88);
            case "MEM": return Dark ? Color.FromArgb(129, 140, 248) : Color.FromArgb(79, 70, 229);
            case "DISK": return Dark ? Color.FromArgb(251, 191, 36) : Color.FromArgb(217, 119, 6);
            case "NET": return Dark ? Color.FromArgb(56, 189, 248) : Color.FromArgb(2, 132, 199);
            case "BAT": return Dark ? Color.FromArgb(74, 222, 128) : Color.FromArgb(22, 163, 74);
            default: return Dark ? Color.FromArgb(148, 163, 184) : Color.FromArgb(100, 116, 139);
        }
    }
}

// One clock for all short feedback animations; no timer runs between interactions.
internal sealed class MotionValue : IDisposable
{
    private static readonly Timer clock = new Timer { Interval = 15 };
    private static readonly List<MotionValue> active = new List<MotionValue>();
    private readonly Control owner;
    private float from, target;
    private long started;
    public float Value { get; private set; }
    internal static int ActiveCount { get { return active.Count; } }
    internal static bool ClockRunning { get { return clock.Enabled; } }
    static MotionValue()
    {
        clock.Tick += delegate {
            for (int i = active.Count - 1; i >= 0; i--)
            {
                var item = active[i];
                double progress = (Stopwatch.GetTimestamp() - item.started) / (double)Stopwatch.Frequency / 0.22;
                if (progress >= 1 || !item.owner.Visible || item.owner.IsDisposed)
                {
                    item.Value = item.target;
                    active.RemoveAt(i);
                }
                else item.Value = item.from + (item.target - item.from) * (float)(1 - Math.Pow(1 - progress, 4));
                if (!item.owner.IsDisposed) item.owner.Invalidate();
            }
            if (active.Count == 0) clock.Stop();
        };
    }
    public MotionValue(Control ownerControl, float initial)
    {
        owner = ownerControl; Value = target = initial;
    }
    public void Set(float next, bool animate)
    {
        if (animate && owner.Visible)
        {
            int allowed;
            if (!Native.SystemParametersInfo(0x1042, 0, out allowed, 0)) throw new Win32Exception(Marshal.GetLastWin32Error());
            animate = allowed != 0;
        }
        if (!animate || !owner.Visible)
        {
            Value = target = next;
            active.Remove(this);
            if (active.Count == 0) clock.Stop();
        }
        else if (next != target || !active.Contains(this))
        {
            from = Value; target = next; started = Stopwatch.GetTimestamp();
            if (from != target)
            {
                if (!active.Contains(this)) active.Add(this);
                clock.Start();
            }
        }
        owner.Invalidate();
    }
    public void Dispose() { active.Remove(this); if (active.Count == 0) clock.Stop(); }
}

internal static class Ui
{
    public static GraphicsPath Round(RectangleF r, float radius)
    {
        var path = new GraphicsPath();
        if (r.Width <= 0 || r.Height <= 0) { path.AddRectangle(r); return path; }
        float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        if (d <= 0.1f) { path.AddRectangle(r); return path; }
        path.AddArc(r.Left, r.Top, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Top, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
    public static Color Blend(Color a, Color b, float amount)
    {
        amount = Math.Max(0f, Math.Min(1f, amount));
        return Color.FromArgb(
            (int)Math.Round(a.R + (b.R - a.R) * amount),
            (int)Math.Round(a.G + (b.G - a.G) * amount),
            (int)Math.Round(a.B + (b.B - a.B) * amount));
    }
    public static void Fill(Graphics g, Color color, RectangleF bounds, float radius)
    {
        using (var path = Round(bounds, radius)) g.FillPath(BrushOf(color), path);
    }
    public static void Stroke(Graphics g, Color color, RectangleF bounds, float radius, float width = 1f)
    {
        using (var path = Round(bounds, radius)) g.DrawPath(PenOf(color, width), path);
    }
    // Reuse GDI+ brushes and pens across frequent grid/card paints instead of allocating every frame.
    private static readonly Dictionary<int, SolidBrush> brushCache = new Dictionary<int, SolidBrush>();
    private static readonly Dictionary<long, Pen> penCache = new Dictionary<long, Pen>();
    public static SolidBrush BrushOf(Color color)
    {
        int key = color.ToArgb(); SolidBrush brush;
        if (!brushCache.TryGetValue(key, out brush)) { brush = new SolidBrush(color); brushCache[key] = brush; }
        return brush;
    }
    public static Pen PenOf(Color color, float width)
    {
        uint scaled = (uint)Math.Max(1, (int)Math.Round(width * 100f));
        long key = ((long)(uint)color.ToArgb() << 32) | scaled;
        Pen pen;
        if (!penCache.TryGetValue(key, out pen)) { pen = new Pen(color, width); penCache[key] = pen; }
        return pen;
    }
    // DataGridView.DoubleBuffered is protected; enable via reflection to keep table updates flicker-free.
    public static void EnableDoubleBuffer(Control control)
    {
        if (control == null) return;
        var property = typeof(Control).GetProperty("DoubleBuffered", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        if (property != null) property.SetValue(control, true, null);
    }
    public static void Lift(Graphics g, RectangleF bounds, float radius, int alpha)
    {
        if (alpha <= 0) return;
        using (var path = Round(new RectangleF(bounds.X - 0.5f, bounds.Y + 1f, bounds.Width + 1f, bounds.Height), radius))
        using (var brush = new SolidBrush(Color.FromArgb(alpha, 0, 0, 0))) g.FillPath(brush, path);
        using (var path = Round(new RectangleF(bounds.X - 1f, bounds.Y + 2.5f, bounds.Width + 2f, bounds.Height + 1f), radius + 1f))
        using (var brush = new SolidBrush(Color.FromArgb(Math.Max(1, alpha / 3), 0, 0, 0))) g.FillPath(brush, path);
    }
    public static void Focus(Graphics g, Rectangle bounds, Color color, float scale, float radius = 6f)
    {
        var rect = new RectangleF(bounds.X + 1.5f * scale, bounds.Y + 1.5f * scale, bounds.Width - 3f * scale, bounds.Height - 3f * scale);
        float r = radius * scale;
        using (var glowPath = Round(rect, r))
        using (var glow = new Pen(Color.FromArgb(38, color), 3.5f * scale)) g.DrawPath(glow, glowPath);
        using (var path = Round(rect, r))
        using (var pen = new Pen(color, 1.5f * scale)) g.DrawPath(pen, path);
    }
    public static void Check(Graphics g, Rectangle box, bool on, Color surface, Color action, Color line, Color muted, float scale)
    {
        float radius = 4.5f * scale;
        int size = Math.Min(box.Width, box.Height);
        var target = new RectangleF(box.X + (box.Width - size) / 2f, box.Y + (box.Height - size) / 2f, size, size);
        if (on)
        {
            Fill(g, action, target, radius);
            Color mark = (action.R * 0.299f + action.G * 0.587f + action.B * 0.114f) > 150f ? Color.FromArgb(24, 28, 36) : Color.White;
            using (var pen = new Pen(mark, 1.55f * scale))
            {
                pen.StartCap = pen.EndCap = LineCap.Round; pen.LineJoin = LineJoin.Round;
                float x = target.X, y = target.Y, s = target.Width / 14f;
                g.DrawLines(pen, new[] { new PointF(x + 3.4f * s, y + 7.4f * s), new PointF(x + 6.2f * s, y + 10.3f * s), new PointF(x + 11.2f * s, y + 4.3f * s) });
            }
        }
        else
        {
            Fill(g, surface, target, radius);
            Stroke(g, Blend(line, muted, 0.45f), new RectangleF(target.X + 0.5f, target.Y + 0.5f, target.Width - 1f, target.Height - 1f), radius, 1f);
        }
    }
    public static void BrandMark(Graphics g, RectangleF bounds, Palette colors, float scale)
    {
        float radius = Math.Min(bounds.Width, bounds.Height) * 0.28f;
        Color bg = colors != null ? colors.Action : Color.FromArgb(0, 82, 217);
        Fill(g, bg, bounds, radius);
        if (colors != null && colors.Dark)
            Stroke(g, Color.FromArgb(40, 255, 255, 255), bounds, radius, 1f);
        float s = bounds.Width / 28f;
        float x = bounds.X + 2.5f * s, y = bounds.Y + 2f * s;
        using (var pen = new Pen(Color.White, Math.Max(1.6f, 1.9f * s)))
        {
            pen.StartCap = pen.EndCap = LineCap.Round; pen.LineJoin = LineJoin.Round;
            g.DrawLines(pen, new[] {
                new PointF(x + 1.5f * s, y + 12f * s),
                new PointF(x + 6f * s, y + 12f * s),
                new PointF(x + 9.2f * s, y + 5.2f * s),
                new PointF(x + 13.6f * s, y + 19.2f * s),
                new PointF(x + 17.5f * s, y + 9.5f * s),
                new PointF(x + 21.8f * s, y + 9.5f * s)
            });
        }
    }
    public static void Text(Graphics g, string text, Font font, Color color, RectangleF rect)
    {
        using (var format = new StringFormat(StringFormat.GenericTypographic))
        {
            format.FormatFlags |= StringFormatFlags.NoWrap; format.Trimming = StringTrimming.EllipsisCharacter;
            g.DrawString(text, font, BrushOf(color), rect, format);
        }
    }
    // DataGridView scrollbars are child windows, so the grid handle alone is not enough.
    public static void ThemeScrollbars(Control control, bool dark)
    {
        if (control == null) return;
        Native.SetWindowTheme(control.Handle, dark ? "DarkMode_Explorer" : null, null);
        foreach (Control child in control.Controls) Native.SetWindowTheme(child.Handle, dark ? "DarkMode_Explorer" : null, null);
    }
    public static void Pulse(Graphics g, Color color, float x, float y, float scale)
    {
        using (var pen = new Pen(color, 1.7f * scale))
        {
            pen.StartCap = pen.EndCap = LineCap.Round;
            g.DrawLines(pen, new[] { new PointF(x, y + 12 * scale), new PointF(x + 5 * scale, y + 12 * scale), new PointF(x + 9 * scale, y + 3 * scale),
                new PointF(x + 14 * scale, y + 22 * scale), new PointF(x + 19 * scale, y + 9 * scale), new PointF(x + 25 * scale, y + 9 * scale) });
        }
    }
    public static void Icon(Graphics g, string name, Color color, float x, float y, float size)
    {
        var state = g.Save(); g.TranslateTransform(x, y); g.ScaleTransform(size / 24, size / 24);
        using (var p = new Pen(color, 1.55f))
        {
            p.StartCap = p.EndCap = LineCap.Round; p.LineJoin = LineJoin.Round;
            if (name == "cpu" || name == "gpu")
            {
                g.DrawRectangle(p, 5, 5, 14, 14); g.DrawRectangle(p, 9, 9, 6, 6);
                for (int j = 8; j <= 16; j += 4) { g.DrawLine(p, j, 2, j, 5); g.DrawLine(p, j, 19, j, 22); g.DrawLine(p, 2, j, 5, j); g.DrawLine(p, 19, j, 22, j); }
                if (name == "gpu") { g.DrawLine(p, 21, 9, 23, 9); g.DrawLine(p, 21, 15, 23, 15); }
            }
            else if (name == "memory")
            {
                g.DrawRectangle(p, 3, 6, 18, 11);
                for (int j = 6; j <= 18; j += 6) g.DrawRectangle(p, j, 9, 3, 5);
                for (int j = 6; j <= 18; j += 3) g.DrawLine(p, j, 17, j, 20);
            }
            else if (name == "network")
            {
                g.DrawLine(p, 7, 3, 7, 21); g.DrawLines(p, new[] { new PointF(3, 17), new PointF(7, 21), new PointF(11, 17) });
                g.DrawLine(p, 17, 21, 17, 3); g.DrawLines(p, new[] { new PointF(13, 7), new PointF(17, 3), new PointF(21, 7) });
            }
            else if (name == "temperature")
            {
                g.DrawArc(p, 8, 2, 8, 8, 180, 180); g.DrawLine(p, 8, 6, 8, 14); g.DrawLine(p, 16, 6, 16, 14); g.DrawArc(p, 6, 12, 12, 10, 330, 240); g.DrawLine(p, 12, 7, 12, 17);
            }
            else if (name == "chart")
            {
                g.DrawLines(p, new[] { new PointF(3, 16), new PointF(8, 10), new PointF(12, 13), new PointF(17, 5), new PointF(21, 8) }); g.DrawLine(p, 3, 21, 21, 21);
            }
            else if (name == "settings")
            {
                for (int j = 0; j < 3; j++) { float yy = 6 + j * 6, xx = j == 1 ? 9 : 15; g.DrawLine(p, 3, yy, xx - 2, yy); g.DrawLine(p, xx + 2, yy, 21, yy); g.DrawEllipse(p, xx - 2, yy - 2, 4, 4); }
            }
            else if (name == "more")
                for (int j = 5; j < 22; j += 7) g.FillEllipse(BrushOf(color), j - 1.5f, 10.5f, 3, 3);
            else if (name == "close") { g.DrawLine(p, 7, 7, 17, 17); g.DrawLine(p, 17, 7, 7, 17); }
            else if (name == "check")
            {
                using (var tick = new Pen(color, 2.1f))
                {
                    tick.StartCap = tick.EndCap = LineCap.Round; tick.LineJoin = LineJoin.Round;
                    g.DrawLines(tick, new[] { new PointF(5, 12.5f), new PointF(9.8f, 17.3f), new PointF(19, 7.2f) });
                }
            }
            else if (name == "down") g.DrawLines(p, new[] { new PointF(7, 10), new PointF(12, 15), new PointF(17, 10) });
            else if (name == "up") g.DrawLines(p, new[] { new PointF(7, 14), new PointF(12, 9), new PointF(17, 14) });
            else if (name == "info") { g.DrawEllipse(p, 3, 3, 18, 18); g.DrawLine(p, 12, 11, 12, 17); g.DrawEllipse(p, 11.5f, 7, 1, 1); }
            else if (name == "sun") { g.DrawEllipse(p, 8, 8, 8, 8); for (int i = 0; i < 8; i++) { double a = i * Math.PI / 4; g.DrawLine(p, 12 + (float)Math.Cos(a) * 8, 12 + (float)Math.Sin(a) * 8, 12 + (float)Math.Cos(a) * 10, 12 + (float)Math.Sin(a) * 10); } }
            else if (name == "moon") { g.DrawArc(p, 4, 3, 17, 18, 60, 260); g.DrawArc(p, 9, 0, 14, 17, 90, 190); }
            else if (name == "system") { g.DrawEllipse(p, 3, 3, 18, 18); g.FillPie(BrushOf(color), 3, 3, 18, 18, 90, 180); }
            else Pulse(g, color, 1, 1, 0.86f);
        }
        g.Restore(state);
    }
}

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
    private readonly SegmentOption[] options;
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
        indicator = new MotionValue(this, 0); options = new SegmentOption[labels.Length];
        for (int i = 0; i < labels.Length; i++)
        {
            var option = new SegmentOption(this, i) { Text = labels[i], AccessibleName = labels[i], TabIndex = i, TabStop = i == 0 };
            options[i] = option; Controls.Add(option);
        }
        options[0].Checked = true;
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
        base.OnResize(e); if (options == null) return;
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
        Color thumbFill = Colors.Dark ? Ui.Blend(Colors.Surface, Colors.Ink, 0.08f) : Colors.Surface;
        Ui.Fill(g, thumbFill, thumb, thumbRadius);
        Ui.Stroke(g, Colors.Dark ? Colors.BorderStrong : Colors.Line, thumb, thumbRadius, 1f);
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
                    ? (group.Colors.Dark ? group.Colors.Ink : group.Colors.Accent)
                    : (group.hoveredIndex == index ? group.Colors.Ink : group.Colors.Muted);
                TextRenderer.DrawText(e.Graphics, Text, Checked ? group.BoldFont : group.Font, ClientRectangle, textColor,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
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

// Shared capsule measurement and drawing for both the live MonitorBar and StripPreview.
internal static class StripRenderer
{
    private const TextFormatFlags TextFlags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.Left | TextFormatFlags.VerticalCenter;

    public static int TextWidth(IDeviceContext context, string text, Font font)
    {
        return TextRenderer.MeasureText(context, text, font, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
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
        float scale)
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

internal sealed class MenuPalette : ProfessionalColorTable
{
    private readonly Palette palette;
    public MenuPalette(Palette colors) { palette = colors; UseSystemColors = false; }
    public override Color ToolStripDropDownBackground { get { return palette.Surface; } }
    public override Color MenuBorder { get { return palette.BorderStrong; } }
    public override Color MenuItemBorder { get { return palette.Hover; } }
    public override Color MenuItemSelected { get { return palette.Hover; } }
    public override Color SeparatorDark { get { return palette.Line; } }
    public override Color SeparatorLight { get { return palette.Line; } }
    public override Color CheckBackground { get { return palette.Hover; } }
    public override Color CheckSelectedBackground { get { return palette.Selected; } }
    public override Color CheckPressedBackground { get { return palette.Selected; } }
    public override Color ImageMarginGradientBegin { get { return palette.Surface; } }
    public override Color ImageMarginGradientMiddle { get { return palette.Surface; } }
    public override Color ImageMarginGradientEnd { get { return palette.Surface; } }
}
