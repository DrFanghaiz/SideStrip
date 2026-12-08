using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

internal sealed class HoverMetricSnapshot
{
    public string Name, FormattedValue, StatusText;
    public double? PercentValue;
    public ThresholdLevel Severity;
}

internal sealed class HoverGroupSnapshot
{
    public string GroupKey, GroupTitle, DeviceName, HintText;
    public HoverMetricSnapshot[] Items;

    public static HoverGroupSnapshot Create(string key, string title, IList<MetricInfo> items, AppSettings settings,
        IDictionary<string, MetricInfo> current, IDictionary<string, ThresholdLevel> levels, string samplingError)
    {
        string hint = settings.PillClickAction == "TaskManager" ? "左键打开任务管理器 · "
            : settings.PillClickAction == "Settings" ? "左键管理监控项 · " : "";
        var snapshot = new HoverGroupSnapshot {
            GroupKey = key, GroupTitle = title, DeviceName = "", HintText = hint + "右键更多操作",
            Items = new HoverMetricSnapshot[items.Count]
        };
        for (int i = 0; i < items.Count; i++)
        {
            var item = items[i];
            MetricInfo live;
            current.TryGetValue(item.Id, out live);
            var metric = live ?? item;
            if (snapshot.DeviceName.Length == 0 && !string.IsNullOrEmpty(metric.Device))
                snapshot.DeviceName = metric.Device;
            bool available = live != null && samplingError == null;
            ThresholdLevel severity = ThresholdLevel.Normal;
            if (available) levels.TryGetValue(item.Id, out severity);
            snapshot.Items[i] = new HoverMetricSnapshot {
                Name = metric.Name,
                FormattedValue = available ? MetricCatalog.Format(live, settings.StyleFor(item.Id)) : "—",
                PercentValue = available && metric.Unit == "%" ? live.Value : null,
                Severity = severity,
                StatusText = samplingError ?? metric.Status
            };
        }
        return snapshot;
    }
}

internal sealed class HoverPopover : Form
{
    private const int CardWidth = 328, HeaderHeight = 43, RowHeight = 37, FooterHeight = 33;
    private const TextFormatFlags TextFlags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix
        | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis;
    private readonly Timer fade = new Timer { Interval = 15 };
    private long fadeStart;
    private HoverGroupSnapshot snapshot;
    private Palette palette;
    private float scale = 1f;

    public HoverPopover()
    {
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        ShowInTaskbar = false;
        TopMost = true;
        DoubleBuffered = true;
        TransparencyKey = Color.Magenta;
        fade.Tick += delegate {
            Opacity = Math.Min(1.0, (Stopwatch.GetTimestamp() - fadeStart) * 1000.0 / Stopwatch.Frequency / 140);
            if (Opacity >= 1.0) fade.Stop();
        };
    }

    protected override bool ShowWithoutActivation { get { return true; } }
    protected override CreateParams CreateParams
    {
        get { var p = base.CreateParams; p.ExStyle |= 0x80 | 0x08000000 | 0x20; return p; }
    }

    public void UpdateSnapshot(HoverGroupSnapshot next, Palette colors)
    {
        bool paletteChanged = palette != colors;
        snapshot = next;
        palette = colors;
        AccessibleName = next.GroupTitle + " 监控详情";
        if (paletteChanged && IsHandleCreated) ApplyDwm();
        Invalidate();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (palette != null) ApplyDwm();
    }

    private void ApplyDwm()
    {
        int round = 2;
        Native.DwmSetWindowAttribute(Handle, 33, ref round, sizeof(int));
        var color = palette.CardBorder;
        int border = color.R | (color.G << 8) | (color.B << 16);
        Native.DwmSetWindowAttribute(Handle, 34, ref border, sizeof(int));
    }

    public void ShowNear(Rectangle anchorScreenRect, Rectangle monitorBounds, bool dockBottom, float scale)
    {
        this.scale = scale;
        int inset = Px(8, scale), gap = Px(6, scale);
        var card = CardSize(snapshot, scale);
        int width = Math.Min(card.Width, monitorBounds.Width - 2 * inset);
        int x = Math.Max(monitorBounds.Left + inset, Math.Min(anchorScreenRect.Left, monitorBounds.Right - width - inset));
        int y = dockBottom ? anchorScreenRect.Top - gap - card.Height : anchorScreenRect.Bottom + gap;
        Bounds = new Rectangle(x, y, width, card.Height);
        using (var shape = Ui.Round(new RectangleF(0, 0, Width, Height), 10 * scale))
            Region = new Region(shape);
        Invalidate();

        if (Visible) return;
        int allowed;
        bool animate = Native.SystemParametersInfo(0x1042, 0, out allowed, 0) && allowed != 0;
        Opacity = animate ? 0 : 1;
        Show();
        if (animate) { fadeStart = Stopwatch.GetTimestamp(); fade.Start(); }
    }

    public void HideCard()
    {
        fade.Stop();
        Hide();
    }

    protected override void WndProc(ref Message message)
    {
        if (message.Msg == 0x84) { message.Result = new IntPtr(-1); return; } // HTTRANSPARENT
        base.WndProc(ref message);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) fade.Dispose();
        base.Dispose(disposing);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (snapshot != null) PaintCard(e.Graphics, ClientSize, snapshot, palette, scale, palette.Surface);
    }

    internal static Bitmap RenderToBitmap(HoverGroupSnapshot snapshot, Palette palette, float scale)
    {
        var size = CardSize(snapshot, scale);
        var bitmap = new Bitmap(size.Width, size.Height, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
        using (var graphics = Graphics.FromImage(bitmap))
            PaintCard(graphics, size, snapshot, palette, scale, palette.Bar);
        return bitmap;
    }

    private static int Px(float dip, float scale) { return (int)Math.Round(dip * scale); }

    private static Size CardSize(HoverGroupSnapshot snapshot, float scale)
    {
        return new Size(Px(CardWidth, scale), Px(HeaderHeight + RowHeight * snapshot.Items.Length + FooterHeight, scale));
    }

    private static void PaintCard(Graphics g, Size size, HoverGroupSnapshot snapshot, Palette colors, float scale, Color outside)
    {
        g.Clear(outside);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var surface = new RectangleF(0.5f, 0.5f, size.Width - 1f, size.Height - 1f);
        Ui.Fill(g, colors.Surface, surface, 10 * scale);
        Ui.Stroke(g, colors.CardBorder, surface, 10 * scale);

        int pad = Px(14, scale), right = size.Width - pad, width = right - pad;
        Color groupAccent = colors.GroupAccent(snapshot.GroupKey);
        using (var title = new Font("Microsoft YaHei UI", 14 * scale, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var label = new Font("Microsoft YaHei UI", 12 * scale, FontStyle.Regular, GraphicsUnit.Pixel))
        using (var value = new Font("Microsoft YaHei UI", 14 * scale, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var small = new Font("Microsoft YaHei UI", 11 * scale, FontStyle.Regular, GraphicsUnit.Pixel))
        {
            int titleX = pad + Px(14, scale), header = Px(HeaderHeight, scale);
            int titleWidth = StripRenderer.TextWidth(g, snapshot.GroupTitle, title);
            int deviceX = titleX + titleWidth + Px(10, scale);
            g.FillEllipse(Ui.BrushOf(groupAccent), pad, Px(18, scale), Px(7, scale), Px(7, scale));
            TextRenderer.DrawText(g, snapshot.GroupTitle, title, new Rectangle(titleX, 0, titleWidth, header),
                colors.Ink, colors.Surface, TextFlags);
            TextRenderer.DrawText(g, snapshot.DeviceName, small, new Rectangle(deviceX, 0, right - deviceX, header),
                colors.Muted, colors.Surface, TextFlags);
            g.DrawLine(Ui.PenOf(colors.Line, 1f), pad, header, right, header);

            for (int i = 0; i < snapshot.Items.Length; i++)
            {
                var item = snapshot.Items[i];
                int y = Px(HeaderHeight + i * RowHeight + 4, scale), line = Px(21, scale);
                int valueWidth = Px(112, scale), badgeWidth = Px(33, scale);
                int measured = TextRenderer.MeasureText(g, item.FormattedValue, value, Size.Empty,
                    TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
                int valueX = right - Math.Min(valueWidth, measured);
                int badgeX = valueX - badgeWidth - Px(8, scale);
                int nameRight = item.Severity == ThresholdLevel.Normal ? valueX : badgeX;
                Color valueColor = item.Severity == ThresholdLevel.Critical ? colors.Critical
                    : item.Severity == ThresholdLevel.Warn ? colors.Warn : colors.Ink;
                TextRenderer.DrawText(g, item.Name, label, new Rectangle(pad, y, nameRight - pad - Px(8, scale), line),
                    colors.Muted, colors.Surface, TextFlags);
                TextRenderer.DrawText(g, item.FormattedValue, value, new Rectangle(valueX, y, Math.Max(1, right - valueX), line),
                    valueColor, colors.Surface, TextFlags | TextFormatFlags.Right);

                if (item.Severity != ThresholdLevel.Normal)
                {
                    string badge = item.Severity == ThresholdLevel.Critical ? "严重" : "警告";
                    var box = new Rectangle(badgeX, y + Px(3, scale), badgeWidth, Px(16, scale));
                    Color tint = Ui.Blend(colors.Surface, valueColor, 0.09f);
                    Ui.Fill(g, tint, box, Px(5, scale));
                    TextRenderer.DrawText(g, badge, small, box, valueColor, tint, TextFlags | TextFormatFlags.HorizontalCenter);
                }
                if (item.PercentValue.HasValue)
                {
                    float meterHeight = 3.5f * scale;
                    int meterY = y + Px(24, scale);
                    Ui.Fill(g, colors.Track, new RectangleF(pad, meterY, width, meterHeight), meterHeight / 2);
                    float progress = (float)(Math.Max(0, Math.Min(100, item.PercentValue.Value)) / 100 * width);
                    if (progress > 0)
                        Ui.Fill(g, item.Severity == ThresholdLevel.Normal ? groupAccent : valueColor,
                            new RectangleF(pad, meterY, progress, meterHeight), meterHeight / 2);
                }
                else if (item.FormattedValue == "—")
                    TextRenderer.DrawText(g, item.StatusText, small, new Rectangle(pad, y + line, width, Px(12, scale)),
                        colors.Muted, colors.Surface, TextFlags);
            }
            int footer = Px(HeaderHeight + snapshot.Items.Length * RowHeight, scale);
            g.DrawLine(Ui.PenOf(colors.Line, 1f), pad, footer, right, footer);
            TextRenderer.DrawText(g, snapshot.HintText, small, new Rectangle(pad, footer, width, size.Height - footer),
                colors.Muted, colors.Surface, TextFlags);
        }
    }
}
