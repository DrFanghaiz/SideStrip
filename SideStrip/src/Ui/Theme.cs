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
    public Color Background, Sidebar, Surface, SurfaceSubtle, Bar, BarEdge, Pill, PillHover, PillBorder;
    public Color Ink, Muted, Line, BorderStrong, Accent, Action, ActionHover, ActionPressed, ActionInk;
    public Color Hover, Selected, SwitchOff, Warning, Warn, Critical, Success, CardBorder, Track;
    public bool Dark;

    public static Palette For(string theme, string accent)
    {
        bool dark = theme == "Dark";
        if (theme == "System")
            using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                dark = key != null && Convert.ToInt32(key.GetValue("AppsUseLightTheme", 1)) == 0;
        // Refined v5 calm neutral + cobalt accent palette; Bar/BarEdge preserved for live strip continuity.
        return dark ? new Palette {
            Dark = true,
            Background = Color.FromArgb(18, 19, 22),
            Sidebar = Color.FromArgb(22, 24, 29),
            Surface = Color.FromArgb(27, 29, 34),
            SurfaceSubtle = Color.FromArgb(35, 38, 46),
            Bar = Color.FromArgb(14, 17, 22),
            BarEdge = Color.FromArgb(37, 44, 56),
            Pill = Color.FromArgb(29, 34, 43),
            PillHover = Color.FromArgb(37, 44, 56),
            PillBorder = Color.FromArgb(44, 51, 64),
            Ink = Color.FromArgb(240, 242, 246),
            Muted = Color.FromArgb(152, 161, 178),
            Line = Color.FromArgb(39, 43, 52),
            BorderStrong = Color.FromArgb(55, 61, 74),
            Accent = Color.FromArgb(91, 155, 255),
            Action = Color.FromArgb(37, 99, 235),
            ActionHover = Color.FromArgb(29, 86, 216),
            ActionPressed = Color.FromArgb(29, 78, 216),
            ActionInk = Color.White,
            Hover = Color.FromArgb(42, 46, 56),
            Selected = Color.FromArgb(28, 42, 68),
            SwitchOff = Color.FromArgb(58, 64, 78),
            Warning = Color.FromArgb(245, 158, 11),
            Warn = Color.FromArgb(245, 158, 11),
            Critical = Color.FromArgb(248, 113, 113),
            Success = Color.FromArgb(52, 211, 153),
            CardBorder = Color.FromArgb(42, 46, 56),
            Track = Color.FromArgb(35, 38, 46)
        } : new Palette {
            Dark = false,
            Background = Color.FromArgb(245, 246, 248),
            Sidebar = Color.FromArgb(240, 242, 245),
            Surface = Color.White,
            SurfaceSubtle = Color.FromArgb(240, 242, 245),
            Bar = Color.FromArgb(238, 241, 246),
            BarEdge = Color.FromArgb(220, 226, 236),
            Pill = Color.White,
            PillHover = Color.FromArgb(240, 246, 255),
            PillBorder = Color.FromArgb(223, 228, 236),
            Ink = Color.FromArgb(21, 24, 32),
            Muted = Color.FromArgb(92, 100, 116),
            Line = Color.FromArgb(232, 235, 240),
            BorderStrong = Color.FromArgb(210, 215, 224),
            Accent = Color.FromArgb(18, 86, 232),
            Action = Color.FromArgb(18, 86, 232),
            ActionHover = Color.FromArgb(14, 72, 204),
            ActionPressed = Color.FromArgb(10, 56, 170),
            ActionInk = Color.White,
            Hover = Color.FromArgb(233, 236, 241),
            Selected = Color.FromArgb(237, 243, 255),
            SwitchOff = Color.FromArgb(210, 215, 226),
            Warning = Color.FromArgb(151, 73, 0),
            Warn = Color.FromArgb(151, 73, 0),
            Critical = Color.FromArgb(182, 34, 34),
            Success = Color.FromArgb(13, 138, 88),
            CardBorder = Color.FromArgb(232, 235, 240),
            Track = Color.FromArgb(240, 242, 245)
        };
    }

    public Color SegmentFill { get { return Dark ? Color.FromArgb(46, 51, 63) : Surface; } }
    public Color SegmentInk { get { return Dark ? Color.White : Ink; } }

    public Color PillFill(bool hovered, ThresholdLevel severity)
    {
        Color fill = hovered ? PillHover : Pill;
        if (severity == ThresholdLevel.Critical) return Ui.Blend(fill, Critical, Dark ? 0.065f : 0.06f);
        if (severity == ThresholdLevel.Warn) return Ui.Blend(fill, Warn, Dark ? 0.065f : 0.05f);
        return fill;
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
    // Drawing callers borrow these objects only for the current draw operation.
    internal const int DrawingCacheLimit = 256;
    private static void MakeRoom<TKey, TValue>(Dictionary<TKey, TValue> cache) where TValue : IDisposable
    {
        if (cache.Count < DrawingCacheLimit) return;
        foreach (var resource in cache.Values) resource.Dispose();
        cache.Clear();
    }

    private static readonly Dictionary<int, SolidBrush> brushCache = new Dictionary<int, SolidBrush>();
    private static readonly Dictionary<long, Pen> penCache = new Dictionary<long, Pen>();
    public static SolidBrush BrushOf(Color color)
    {
        int key = color.ToArgb(); SolidBrush brush;
        if (!brushCache.TryGetValue(key, out brush))
        {
            MakeRoom(brushCache);
            brush = new SolidBrush(color);
            brushCache[key] = brush;
        }
        return brush;
    }
    public static Pen PenOf(Color color, float width)
    {
        uint scaled = (uint)Math.Max(1, (int)Math.Round(width * 100f));
        long key = ((long)(uint)color.ToArgb() << 32) | scaled;
        Pen pen;
        if (!penCache.TryGetValue(key, out pen))
        {
            MakeRoom(penCache);
            pen = new Pen(color, width);
            penCache[key] = pen;
        }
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
            else if (name == "search") { g.DrawEllipse(p, 4, 4, 11, 11); g.DrawLine(p, 14, 14, 20, 20); }
            else if (name == "left" || name == "right")
            {
                int tip = name == "left" ? 5 : 19, wing = name == "left" ? 10 : 14;
                g.DrawLine(p, 5, 12, 19, 12);
                g.DrawLines(p, new[] { new PointF(wing, 7), new PointF(tip, 12), new PointF(wing, 17) });
            }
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
