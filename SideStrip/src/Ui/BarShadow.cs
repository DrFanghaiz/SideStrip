using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// A separate, non-interactive window. Only MonitorBar reserves desktop space.
internal sealed class BarShadow : Form
{
    private Size renderedSize;
    private bool renderedBottom, renderedDark, behindFullscreen;
    private int renderedOpacity;

    public BarShadow()
    {
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        ShowInTaskbar = false;
    }

    protected override bool ShowWithoutActivation { get { return true; } }
    protected override CreateParams CreateParams
    {
        get
        {
            var p = base.CreateParams;
            // WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE
            p.ExStyle |= 0x80000 | 0x20 | 0x80 | 0x08000000;
            return p;
        }
    }

    protected override void WndProc(ref Message message)
    {
        if (message.Msg == 0x84) { message.Result = new IntPtr(-1); return; } // HTTRANSPARENT
        base.WndProc(ref message);
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        renderedSize = Size.Empty;
        base.OnHandleDestroyed(e);
    }

    public void Sync(Rectangle bar, bool dockBottom, bool dark, int opacityPercent, float scale, bool fullscreen)
    {
        int height = Math.Max(5, (int)Math.Round(7f * scale));
        var bounds = new Rectangle(bar.Left, dockBottom ? bar.Top - height : bar.Bottom, bar.Width, height);
        bool reorder = !Visible || behindFullscreen != fullscreen;
        if (renderedSize != bounds.Size || renderedBottom != dockBottom || renderedDark != dark || renderedOpacity != opacityPercent)
        {
            using (var image = new Bitmap(bounds.Width, height, PixelFormat.Format32bppPArgb))
            {
                using (var g = Graphics.FromImage(image))
                    Draw(g, new Rectangle(Point.Empty, bounds.Size), dockBottom, dark, opacityPercent);
                Upload(image, bounds.Location);
            }
            renderedSize = bounds.Size;
            renderedBottom = dockBottom;
            renderedDark = dark;
            renderedOpacity = opacityPercent;
        }
        // Preserve the order of an open hover card during theme and layout updates.
        if (!reorder && Bounds == bounds) return;
        if (!Visible) Show();
        uint flags = 0x0010u | (reorder ? 0u : 0x0004u); // SWP_NOACTIVATE, optionally SWP_NOZORDER
        if (!Native.SetWindowPos(Handle, new IntPtr(fullscreen ? 1 : -1), bounds.X, bounds.Y, bounds.Width, height, flags))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "无法定位横条阴影。");
        behindFullscreen = fullscreen;
    }

    internal static void Draw(Graphics g, Rectangle bounds, bool dockBottom, bool dark, int opacityPercent)
    {
        double peak = (dark ? 56 : 24) * opacityPercent / 100.0;
        for (int i = 0; i < bounds.Height; i++)
        {
            double t = i / (bounds.Height - 1.0);
            int alpha = (int)Math.Round(peak * Math.Pow(1 - t, 2.2));
            Color color = dark ? Color.FromArgb(alpha, 0, 0, 0) : Color.FromArgb(alpha, 15, 23, 42);
            g.FillRectangle(Ui.BrushOf(color), bounds.Left, dockBottom ? bounds.Bottom - 1 - i : bounds.Top + i, bounds.Width, 1);
        }
    }

    private void Upload(Bitmap image, Point destination)
    {
        IntPtr screen = Native.GetDC(IntPtr.Zero);
        if (screen == IntPtr.Zero) throw new InvalidOperationException("无法获取屏幕设备上下文。");
        IntPtr dc = IntPtr.Zero, bitmap = IntPtr.Zero, previous = IntPtr.Zero;
        try
        {
            dc = Native.CreateCompatibleDC(screen);
            if (dc == IntPtr.Zero) throw new InvalidOperationException("无法创建阴影设备上下文。");
            bitmap = image.GetHbitmap(Color.FromArgb(0));
            previous = Native.SelectObject(dc, bitmap);
            if (previous == IntPtr.Zero) throw new InvalidOperationException("无法选入阴影位图。");
            var source = Point.Empty;
            var size = image.Size;
            var blend = new Native.BlendFunction { SourceConstantAlpha = 255, AlphaFormat = 1 }; // AC_SRC_ALPHA
            if (!Native.UpdateLayeredWindow(Handle, screen, ref destination, ref size, dc, ref source, 0, ref blend, 2))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "无法更新横条阴影。");
        }
        finally
        {
            if (previous != IntPtr.Zero) Native.SelectObject(dc, previous);
            if (bitmap != IntPtr.Zero) Native.DeleteObject(bitmap);
            if (dc != IntPtr.Zero) Native.DeleteDC(dc);
            Native.ReleaseDC(IntPtr.Zero, screen);
        }
    }
}
