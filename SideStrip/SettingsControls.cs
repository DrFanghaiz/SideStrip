// Controls that exist only to compose the settings window: the sidebar item, the
// card container, the grid's category band tag and the fading page host. They are
// public to the assembly so the synthetic checks can drive them directly.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

// Tag object for a non-selectable category band inside the metric grid.
internal sealed class GroupHeaderInfo
{
    public readonly string Group;
    public readonly int Count;
    public GroupHeaderInfo(string group,int count){Group=group;Count=count;}
}

// A keyboard-operable page item in the sidebar. The icon and text are drawn, not composed from extra controls.
internal sealed class NavItem : Control
{
    public Palette Colors;
    public float ScaleFactor=1;
    public string Glyph="chart";
    private readonly MotionValue hover;
    private bool selected;
    public bool Selected
    {
        get{return selected;}
        set{if(selected==value)return;selected=value;Invalidate();}
    }
    public NavItem()
    {
        SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.Selectable,true);
        TabStop=true;Cursor=Cursors.Hand;AccessibleRole=AccessibleRole.PushButton;
        hover=new MotionValue(this,0);
    }
    protected override void OnMouseEnter(EventArgs e){hover.Set(1,false);base.OnMouseEnter(e);}
    protected override void OnMouseLeave(EventArgs e){hover.Set(0,true);base.OnMouseLeave(e);}
    protected override void OnMouseUp(MouseEventArgs e){if(e.Button==MouseButtons.Left)OnClick(EventArgs.Empty);base.OnMouseUp(e);}
    protected override bool IsInputKey(Keys keyData)
    {var key=keyData&Keys.KeyCode;return key==Keys.Return||key==Keys.Space||base.IsInputKey(keyData);}
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if(e.KeyCode==Keys.Return||e.KeyCode==Keys.Space){OnClick(EventArgs.Empty);e.Handled=true;e.SuppressKeyPress=true;return;}
        base.OnKeyDown(e);
    }
    protected override void OnGotFocus(EventArgs e){base.OnGotFocus(e);Invalidate();}
    protected override void OnLostFocus(EventArgs e){hover.Set(0,false);base.OnLostFocus(e);Invalidate();}
    protected override void OnPaint(PaintEventArgs e)
    {
        if(Colors==null)return;
        var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;g.Clear(BackColor);
        var bounds=new RectangleF(0,0,Width,Height);
        if(selected)Ui.Fill(g,Colors.Hover,bounds,4*ScaleFactor);
        else if(hover.Value>0)Ui.Fill(g,Ui.Blend(BackColor,Colors.Hover,hover.Value*0.6f),bounds,4*ScaleFactor);
        Ui.Icon(g,Glyph??"chart",selected?Colors.Accent:Colors.Muted,16*ScaleFactor,(Height-18*ScaleFactor)/2f,18*ScaleFactor);
        var textRect=new Rectangle((int)Math.Round(48*ScaleFactor),0,Width-(int)Math.Round(56*ScaleFactor),Height);
        TextRenderer.DrawText(g,Text,Font,textRect,selected?Colors.Accent:Colors.Ink,
            TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPadding);
        if(Focused&&ShowFocusCues)Ui.Focus(g,ClientRectangle,Colors.Accent,ScaleFactor);
    }
    protected override void Dispose(bool disposing){if(disposing)hover.Dispose();base.Dispose(disposing);}
}

// v2.1 设置页卡片容器：Surface 圆角 10 DIP、1px Line 发丝边框、无阴影；内边距 24 DIP。
// 可选卡头：13 Bold Ink 标题（+可选 11 Muted 说明），标题到内容间距 10 DIP；深浅色全部来自 Palette。
internal sealed class SettingCard : Control
{
    public Palette Colors;
    public float ScaleFactor=1;
    public string CardTitle;
    public Font TitleFont;
    public SettingCard()
    {
        SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
        TabStop=false;
    }
    private float opacity=1f;
    public void SetCardOpacity(float value){opacity=Math.Max(0f,Math.Min(1f,value));}
    public float CardOpacity{get{return opacity;}}
    private int Pad{get{return (int)Math.Round(16*ScaleFactor);}}
    // 卡头总高度：上内边距 + 标题行 + 标题到内容的间距；无标题时为 0。
    public int HeaderHeight()
    {
        if(string.IsNullOrEmpty(CardTitle))return 0;
        return Pad+(int)Math.Round(16*ScaleFactor)+(int)Math.Round(8*ScaleFactor);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        if(Colors==null){base.OnPaint(e);return;}
        var g=e.Graphics;g.Clear(BackColor);g.SmoothingMode=SmoothingMode.AntiAlias;
        // Material 3 elevated surface: 4 DIP radius, soft shadow in light, hairline in dark.
        var bounds=new RectangleF(0,1,Width-1,Height-2);
        if(!Colors.Dark)Ui.Lift(g,bounds,4*ScaleFactor,26);
        Ui.Fill(g,Colors.Surface,bounds,4*ScaleFactor);
        if(Colors.CardBorder.A>0)using(var path=Ui.Round(bounds,4*ScaleFactor))using(var pen=new Pen(Colors.CardBorder,1f))g.DrawPath(pen,path);
        int pad=Pad,titleH=(int)Math.Round(16*ScaleFactor);
        if(!string.IsNullOrEmpty(CardTitle))
            TextRenderer.DrawText(g,CardTitle,TitleFont??Font,new Rectangle(pad,pad,Width-2*pad,titleH),Colors.Ink,
                TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.NoPadding|TextFormatFlags.EndEllipsis);
    }
}

// 页面容器：整页按 alpha 重绘，用于切换页时的淡入。
internal sealed class PagePanel : Panel
{
    private float opacity=1f;
    public PagePanel()
    {
        SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
        DoubleBuffered=true;
    }
    public float Opacity
    {
        get{return opacity;}
        set
        {
            value=Math.Max(0f,Math.Min(1f,value));
            if(Math.Abs(opacity-value)<0.004f)return;
            opacity=value;Invalidate();
        }
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        if(opacity>=0.999f){base.OnPaint(e);return;}
        var g=e.Graphics;
        using(var bmp=new Bitmap(Math.Max(1,Width),Math.Max(1,Height)))
        {
            DrawToBitmap(bmp,new Rectangle(0,0,bmp.Width,bmp.Height));
            var matrix=new System.Drawing.Imaging.ColorMatrix();
            matrix.Matrix33=opacity;
            using(var attrs=new System.Drawing.Imaging.ImageAttributes())
            {
                attrs.SetColorMatrix(matrix,System.Drawing.Imaging.ColorMatrixFlag.Default,System.Drawing.Imaging.ColorAdjustType.Bitmap);
                g.DrawImage(bmp,new Rectangle(0,0,Width,Height),0,0,bmp.Width,bmp.Height,GraphicsUnit.Pixel,attrs);
            }
        }
    }
}
