using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using Microsoft.Win32;

internal sealed class Palette
{
    public Color Background, Surface, Ink, Muted, Line, Accent, Hover, Selected, Warning;
    public bool Dark;

    public static Palette For(string theme)
    {
        bool dark = theme == "Dark";
        if (theme == "System")
        {
            using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                dark = key != null && Convert.ToInt32(key.GetValue("AppsUseLightTheme", 1)) == 0;
        }
        return dark ? new Palette {
            Dark = true, Background = Color.FromArgb(28, 29, 32), Surface = Color.FromArgb(39, 41, 45),
            Ink = Color.FromArgb(245, 246, 248), Muted = Color.FromArgb(173, 179, 189),
            Line = Color.FromArgb(66, 69, 76), Accent = Color.FromArgb(133, 187, 255),
            Hover = Color.FromArgb(57, 61, 68), Selected = Color.FromArgb(47, 65, 89), Warning = Color.FromArgb(248, 198, 113)
        } : new Palette {
            Background = Color.FromArgb(249, 250, 252), Surface = Color.White,
            Ink = Color.FromArgb(29, 33, 40), Muted = Color.FromArgb(99, 107, 119),
            Line = Color.FromArgb(220, 224, 230), Accent = Color.FromArgb(0, 100, 205),
            Hover = Color.FromArgb(234, 238, 244), Selected = Color.FromArgb(226, 239, 255), Warning = Color.FromArgb(151, 92, 9)
        };
    }
}

internal static class Ui
{
    public static GraphicsPath Round(RectangleF r, float radius)
    {
        float d = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(r.Left, r.Top, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Top, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static void Pulse(Graphics g, Color color, float x, float y, float scale)
    {
        using (var pen = new Pen(color, 2.2f * scale))
        {
            pen.StartCap = pen.EndCap = LineCap.Round;
            g.DrawLines(pen, new[] { new PointF(x, y + 12 * scale), new PointF(x + 5 * scale, y + 12 * scale),
                new PointF(x + 9 * scale, y + 3 * scale), new PointF(x + 14 * scale, y + 22 * scale),
                new PointF(x + 19 * scale, y + 9 * scale), new PointF(x + 25 * scale, y + 9 * scale) });
        }
    }

    public static void Text(Graphics g, string text, Font font, Color color, RectangleF rect)
    {
        using (var brush = new SolidBrush(color))
        using (var format = new StringFormat(StringFormat.GenericTypographic))
        {
            format.FormatFlags |= StringFormatFlags.NoWrap;
            format.Trimming = StringTrimming.EllipsisCharacter;
            g.DrawString(text, font, brush, rect, format);
        }
    }
}

internal sealed class GlyphButton : Button
{
    public Palette Colors;
    public bool SettingsGlyph;
    private bool hovered;

    public GlyphButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        Cursor = Cursors.Hand;
    }
    protected override void OnMouseEnter(EventArgs e) { hovered = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hovered = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override void OnPaint(PaintEventArgs e)
    {
        if (Colors == null) return;
        var g = e.Graphics;
        g.Clear(Colors.Background);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float scale = Width / 30f;
        if (hovered || Focused)
            using (var shape = Ui.Round(new RectangleF(0, 0, Width - 1, Height - 1), 8 * scale))
            using (var fill = new SolidBrush(Colors.Hover)) g.FillPath(fill, shape);
        float c = Width / 2f;
        using (var pen = new Pen(Colors.Muted, 1.5f * scale))
        {
            if (SettingsGlyph)
            {
                for (int row = 0; row < 3; row++)
                {
                    float y = c + (row - 1) * 5 * scale;
                    float knob = c + (row == 1 ? -3 : 3) * scale;
                    g.DrawLine(pen, c - 7 * scale, y, knob - 2 * scale, y);
                    g.DrawLine(pen, knob + 2 * scale, y, c + 7 * scale, y);
                    g.DrawEllipse(pen, knob - 2 * scale, y - 2 * scale, 4 * scale, 4 * scale);
                }
            }
            else
            {
                g.DrawLine(pen, c - 4 * scale, c - 4 * scale, c + 4 * scale, c + 4 * scale);
                g.DrawLine(pen, c + 4 * scale, c - 4 * scale, c - 4 * scale, c + 4 * scale);
            }
        }
        if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, new Rectangle(3, 3, Width - 6, Height - 6), Colors.Accent, Colors.Background);
    }
}

internal sealed class SwitchRow : CheckBox
{
    public Palette Colors;
    public float ScaleFactor = 1;
    public SwitchRow()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        Cursor = Cursors.Hand;
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        if (Colors == null) return;
        var g = e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float s = ScaleFactor, h = 19 * s, w = 33 * s, x = Width - w - 2 * s, y = (Height - h) / 2;
        using (var shape = Ui.Round(new RectangleF(x, y, w, h), h / 2))
        using (var fill = new SolidBrush(Checked ? Colors.Accent : Colors.Line)) g.FillPath(fill, shape);
        using (var fill = new SolidBrush(Colors.Dark && Checked ? Color.FromArgb(20, 30, 42) : Color.White))
            g.FillEllipse(fill, x + (Checked ? w - h + 2 * s : 2 * s), y + 2 * s, h - 4 * s, h - 4 * s);
        TextRenderer.DrawText(g, Text, Font, new Rectangle(0, 0, (int)(x - 8 * s), Height), Colors.Ink,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, new Rectangle(1, 1, Width - 3, Height - 3), Colors.Accent, BackColor);
    }
}

internal sealed class ThemedComboBox : ComboBox
{
    public Palette Colors;
    public float ScaleFactor = 1;
    public ThemedComboBox()
    {
        DropDownStyle = ComboBoxStyle.DropDownList;
        DrawMode = DrawMode.OwnerDrawFixed;
        FlatStyle = FlatStyle.Flat;
    }
    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if (Colors == null) { base.OnDrawItem(e); return; }
        bool selected = (e.State & DrawItemState.Selected) != 0;
        using (var brush = new SolidBrush(selected ? Colors.Selected : Colors.Surface)) e.Graphics.FillRectangle(brush, e.Bounds);
        string text = e.Index >= 0 ? Items[e.Index].ToString() : Text;
        var rect = e.Bounds;
        rect.X += (int)(6 * ScaleFactor); rect.Width -= (int)(10 * ScaleFactor);
        TextRenderer.DrawText(e.Graphics, text, Font, rect, Colors.Ink, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        if ((e.State & DrawItemState.Focus) != 0) e.DrawFocusRectangle();
    }
}
