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
    public Color Background, Surface, Bar, Ink, Muted, Line, Accent, Blue, Hover, Selected, SwitchOff, Warning;
    public bool Dark;
    public static Palette For(string theme)
    {
        bool dark = theme == "Dark";
        if (theme == "System")
            using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                dark = key != null && Convert.ToInt32(key.GetValue("AppsUseLightTheme", 1)) == 0;
        return dark ? new Palette {
            Dark = true, Background = Color.FromArgb(38,40,44), Surface = Color.FromArgb(48,50,55), Bar = Color.FromArgb(29,31,34),
            Ink = Color.FromArgb(242,243,245), Muted = Color.FromArgb(176,181,190), Line = Color.FromArgb(61,64,71),
            Accent = Color.FromArgb(125,183,255), Blue = Color.FromArgb(0,101,214), Hover = Color.FromArgb(53,56,62),
            Selected = Color.FromArgb(83,88,99), SwitchOff = Color.FromArgb(93,98,108), Warning = Color.FromArgb(255,180,169)
        } : new Palette {
            Background = Color.FromArgb(247,247,249), Surface = Color.White, Bar = Color.FromArgb(253,253,254),
            Ink = Color.FromArgb(36,38,43), Muted = Color.FromArgb(100,104,112), Line = Color.FromArgb(222,223,227),
            Accent = Color.FromArgb(0,101,214), Blue = Color.FromArgb(0,101,214), Hover = Color.FromArgb(233,234,238),
            Selected = Color.White, SwitchOff = Color.FromArgb(172,177,186), Warning = Color.FromArgb(160,46,37)
        };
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
                double progress = (Stopwatch.GetTimestamp() - item.started) / (double)Stopwatch.Frequency / 0.18;
                if (progress >= 1 || !item.owner.Visible || item.owner.IsDisposed)
                {
                    item.Value = item.target;
                    active.RemoveAt(i);
                }
                else item.Value = item.from + (item.target - item.from) * (float)(1 - Math.Pow(1 - progress, 3));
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
        float d = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(r.Left,r.Top,d,d,180,90); path.AddArc(r.Right-d,r.Top,d,d,270,90);
        path.AddArc(r.Right-d,r.Bottom-d,d,d,0,90); path.AddArc(r.Left,r.Bottom-d,d,d,90,90);
        path.CloseFigure(); return path;
    }
    public static Color Blend(Color a, Color b, float amount)
    {
        return Color.FromArgb((int)(a.R+(b.R-a.R)*amount),(int)(a.G+(b.G-a.G)*amount),(int)(a.B+(b.B-a.B)*amount));
    }
    public static void Fill(Graphics g, Color color, RectangleF bounds, float radius)
    {
        using(var path=Round(bounds,radius)) using(var brush=new SolidBrush(color)) g.FillPath(brush,path);
    }
    public static void Focus(Graphics g, Rectangle bounds, Color color, float scale)
    {
        using(var path=Round(new RectangleF(bounds.X+2*scale,bounds.Y+2*scale,bounds.Width-4*scale,bounds.Height-4*scale),6*scale))
        using(var pen=new Pen(color,1.5f*scale)) g.DrawPath(pen,path);
    }
    public static void Text(Graphics g,string text,Font font,Color color,RectangleF rect)
    {
        using(var brush=new SolidBrush(color)) using(var format=new StringFormat(StringFormat.GenericTypographic))
        {
            format.FormatFlags|=StringFormatFlags.NoWrap; format.Trimming=StringTrimming.EllipsisCharacter;
            g.DrawString(text,font,brush,rect,format);
        }
    }
    public static void Pulse(Graphics g,Color color,float x,float y,float scale)
    {
        using(var pen=new Pen(color,1.7f*scale))
        {
            pen.StartCap=pen.EndCap=LineCap.Round;
            g.DrawLines(pen,new[]{new PointF(x,y+12*scale),new PointF(x+5*scale,y+12*scale),new PointF(x+9*scale,y+3*scale),
                new PointF(x+14*scale,y+22*scale),new PointF(x+19*scale,y+9*scale),new PointF(x+25*scale,y+9*scale)});
        }
    }
    public static void Icon(Graphics g,string name,Color color,float x,float y,float size)
    {
        var state=g.Save(); g.TranslateTransform(x,y); g.ScaleTransform(size/24,size/24);
        using(var p=new Pen(color,1.45f))
        {
            p.StartCap=p.EndCap=LineCap.Round; p.LineJoin=LineJoin.Round;
            if(name=="cpu" || name=="gpu")
            {
                g.DrawRectangle(p,5,5,14,14); g.DrawRectangle(p,9,9,6,6);
                for(int j=8;j<=16;j+=4) {g.DrawLine(p,j,2,j,5);g.DrawLine(p,j,19,j,22);g.DrawLine(p,2,j,5,j);g.DrawLine(p,19,j,22,j);}
                if(name=="gpu") {g.DrawLine(p,21,9,23,9);g.DrawLine(p,21,15,23,15);}
            }
            else if(name=="memory")
            {
                g.DrawRectangle(p,3,6,18,11);
                for(int j=6;j<=18;j+=6) g.DrawRectangle(p,j,9,3,5);
                for(int j=6;j<=18;j+=3) g.DrawLine(p,j,17,j,20);
            }
            else if(name=="network")
            {
                g.DrawLine(p,7,3,7,21);g.DrawLines(p,new[]{new PointF(3,17),new PointF(7,21),new PointF(11,17)});
                g.DrawLine(p,17,21,17,3);g.DrawLines(p,new[]{new PointF(13,7),new PointF(17,3),new PointF(21,7)});
            }
            else if(name=="temperature")
            {
                g.DrawArc(p,8,2,8,8,180,180);g.DrawLine(p,8,6,8,14);g.DrawLine(p,16,6,16,14);g.DrawArc(p,6,12,12,10,330,240);g.DrawLine(p,12,7,12,17);
            }
            else if(name=="chart")
            {
                g.DrawLines(p,new[]{new PointF(3,16),new PointF(8,10),new PointF(12,13),new PointF(17,5),new PointF(21,8)});g.DrawLine(p,3,21,21,21);
            }
            else if(name=="settings")
            {
                for(int j=0;j<3;j++) {float yy=6+j*6,xx=j==1?9:15;g.DrawLine(p,3,yy,xx-2,yy);g.DrawLine(p,xx+2,yy,21,yy);g.DrawEllipse(p,xx-2,yy-2,4,4);}
            }
            else if(name=="more")
                using(var brush=new SolidBrush(color)) for(int j=5;j<22;j+=7) g.FillEllipse(brush,j-1.5f,10.5f,3,3);
            else if(name=="close") {g.DrawLine(p,7,7,17,17);g.DrawLine(p,17,7,7,17);}
            else if(name=="down") g.DrawLines(p,new[]{new PointF(7,10),new PointF(12,15),new PointF(17,10)});
            else if(name=="info") {g.DrawEllipse(p,3,3,18,18);g.DrawLine(p,12,11,12,17);g.DrawEllipse(p,11.5f,7,1,1);}
            else if(name=="sun") {g.DrawEllipse(p,8,8,8,8);for(int i=0;i<8;i++){double a=i*Math.PI/4;g.DrawLine(p,12+(float)Math.Cos(a)*8,12+(float)Math.Sin(a)*8,12+(float)Math.Cos(a)*10,12+(float)Math.Sin(a)*10);}}
            else if(name=="moon") {g.DrawArc(p,4,3,17,18,60,260);g.DrawArc(p,9,0,14,17,90,190);}
            else if(name=="system") {g.DrawEllipse(p,3,3,18,18);using(var b=new SolidBrush(color)) g.FillPie(b,3,3,18,18,90,180);}
            else Pulse(g,color,1,1,0.86f);
        }
        g.Restore(state);
    }
}

internal class ActionButton : Button
{
    public Palette Colors;
    public bool Primary, Quiet;
    public float ScaleFactor=1;
    private readonly MotionValue hover;
    private bool pressed;
    public ActionButton()
    {
        SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);
        FlatStyle=FlatStyle.Flat; FlatAppearance.BorderSize=0; Cursor=Cursors.Hand;
        hover=new MotionValue(this,0);
    }
    protected override void OnMouseEnter(EventArgs e) {hover.Set(1,false);base.OnMouseEnter(e);}
    protected override void OnMouseLeave(EventArgs e) {pressed=false;hover.Set(0,true);base.OnMouseLeave(e);}
    protected override void OnMouseDown(MouseEventArgs e) {pressed=e.Button==MouseButtons.Left;Invalidate();base.OnMouseDown(e);}
    protected override void OnMouseUp(MouseEventArgs e) {pressed=false;Invalidate();base.OnMouseUp(e);}
    protected override void OnGotFocus(EventArgs e) {base.OnGotFocus(e);Invalidate();}
    protected override void OnLostFocus(EventArgs e) {pressed=false;base.OnLostFocus(e);Invalidate();}
    protected virtual Color Face { get { return Primary?Colors.Blue:Quiet?BackColor:Colors.Hover; } }
    protected override void OnPaint(PaintEventArgs e)
    {
        if(Colors==null)return;
        var g=e.Graphics;g.Clear(BackColor);g.SmoothingMode=SmoothingMode.AntiAlias;
        var face=Face;
        if(Enabled) face=Ui.Blend(face,Primary?Color.FromArgb(0,74,174):Colors.Dark?Color.FromArgb(73,77,85):Color.FromArgb(214,217,223),pressed?1:hover.Value*0.6f);
        Ui.Fill(g,face,new RectangleF(0,0,Width-1,Height-1),8*ScaleFactor);
        DrawContent(g,Enabled?(Primary?Color.White:Colors.Ink):Colors.Muted);
        if(Focused&&ShowFocusCues)Ui.Focus(g,ClientRectangle,Colors.Accent,ScaleFactor);
    }
    protected virtual void DrawContent(Graphics g,Color color)
    {TextRenderer.DrawText(g,Text,Font,ClientRectangle,color,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);}
    protected override void OnVisibleChanged(EventArgs e) {base.OnVisibleChanged(e);if(!Visible&&hover!=null)hover.Set(0,false);}
    protected override void Dispose(bool disposing) {if(disposing)hover.Dispose();base.Dispose(disposing);}
}

internal sealed class GlyphButton : ActionButton
{
    public bool SettingsGlyph,RoundBackground;
    public string Glyph;
    public GlyphButton() {Quiet=true;}
    protected override Color Face {get{return RoundBackground?Colors.Hover:BackColor;}}
    protected override void DrawContent(Graphics g,Color color)
    {
        float s=Width/32f;
        Ui.Icon(g,Glyph??(SettingsGlyph?"settings":"close"),Colors.Muted,(Width-18*s)/2,(Height-18*s)/2,18*s);
    }
}

internal sealed class SwitchRow : CheckBox
{
    public Palette Colors;
    public float ScaleFactor=1;
    public string IconName,Hint;
    private readonly MotionValue position;
    private bool pointer;
    public SwitchRow()
    {
        SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);
        Cursor=Cursors.Hand;position=new MotionValue(this,0);
    }
    protected override void OnMouseUp(MouseEventArgs e) {pointer=e.Button==MouseButtons.Left;base.OnMouseUp(e);pointer=false;}
    protected override void OnCheckedChanged(EventArgs e) {position.Set(Checked?1:0,pointer);base.OnCheckedChanged(e);}
    protected override void OnGotFocus(EventArgs e) {base.OnGotFocus(e);Invalidate();}
    protected override void OnLostFocus(EventArgs e) {base.OnLostFocus(e);Invalidate();}
    protected override void OnPaint(PaintEventArgs e)
    {
        if(Colors==null)return;
        var g=e.Graphics;g.Clear(BackColor);g.SmoothingMode=SmoothingMode.AntiAlias;
        float s=ScaleFactor,w=34*s,h=21*s,x=Width-w-3*s,y=(Height-h)/2;
        Ui.Fill(g,Ui.Blend(Colors.SwitchOff,Colors.Blue,position.Value),new RectangleF(x,y,w,h),h/2);
        using(var b=new SolidBrush(Color.FromArgb(30,0,0,0)))g.FillEllipse(b,x+2*s+13*s*position.Value,y+3*s,17*s,17*s);
        using(var b=new SolidBrush(Color.White))g.FillEllipse(b,x+2*s+13*s*position.Value,y+2*s,17*s,17*s);
        int textX=0;
        if(!string.IsNullOrEmpty(IconName)){Ui.Icon(g,IconName,Colors.Muted,2*s,(Height-18*s)/2,18*s);textX=(int)(34*s);}
        TextRenderer.DrawText(g,Text,Font,new Rectangle(textX,0,(int)(x-8*s)-textX,Height),Enabled?Colors.Ink:Colors.Muted,
            TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
        if(!string.IsNullOrEmpty(Hint))
            using(var small=new Font(Font.FontFamily,11*s,FontStyle.Regular,GraphicsUnit.Pixel))
                TextRenderer.DrawText(g,Hint,small,new Rectangle((int)(x-145*s),0,(int)(132*s),Height),Colors.Muted,
                    TextFormatFlags.Right|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
        if(Focused&&ShowFocusCues)Ui.Focus(g,ClientRectangle,Colors.Accent,s);
    }
    protected override void OnVisibleChanged(EventArgs e) {base.OnVisibleChanged(e);if(!Visible&&position!=null)position.Set(Checked?1:0,false);}
    protected override void Dispose(bool disposing) {if(disposing)position.Dispose();base.Dispose(disposing);}
}

internal sealed class SegmentedChoice : Control
{
    public Palette Colors;
    public float ScaleFactor=1;
    private readonly SegmentOption[] options;
    private readonly MotionValue indicator;
    private int selected;
    private bool updating;
    public event EventHandler SelectedIndexChanged;
    public int SelectedIndex
    {
        get{return selected;}
        set{Select(value,false);}
    }
    public SegmentedChoice(string[] labels)
    {
        SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);
        TabStop=false;AccessibleRole=AccessibleRole.Grouping;
        indicator=new MotionValue(this,0);options=new SegmentOption[labels.Length];
        for(int i=0;i<labels.Length;i++)
        {
            var option=new SegmentOption(this,i){Text=labels[i],AccessibleName=labels[i],TabIndex=i,TabStop=i==0};
            options[i]=option;Controls.Add(option);
        }
        options[0].Checked=true;
    }
    private void Select(int value,bool animate)
    {
        if(value<0||value>=options.Length)throw new ArgumentOutOfRangeException("value");
        bool changed=selected!=value;selected=value;updating=true;
        for(int i=0;i<options.Length;i++){options[i].Checked=i==value;options[i].TabStop=i==value;}
        updating=false;indicator.Set(value,animate);
        if(changed&&SelectedIndexChanged!=null)SelectedIndexChanged(this,EventArgs.Empty);
    }
    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);if(options==null)return;
        int inset=(int)(3*ScaleFactor),width=ClientSize.Width-2*inset;
        for(int i=0;i<options.Length;i++)options[i].SetBounds(inset+width*i/options.Length,inset,
            width*(i+1)/options.Length-width*i/options.Length,Height-2*inset);
    }
    private void DrawTrack(Graphics g)
    {
        if(Colors==null)return;g.SmoothingMode=SmoothingMode.AntiAlias;
        using(var b=new SolidBrush(BackColor))g.FillRectangle(b,ClientRectangle);
        Ui.Fill(g,Colors.Hover,new RectangleF(0,0,Width-1,Height-1),9*ScaleFactor);
        float inset=3*ScaleFactor,width=(Width-2*inset)/options.Length;
        Ui.Fill(g,Colors.Selected,new RectangleF(inset+indicator.Value*width,inset,width,Height-2*inset),6*ScaleFactor);
    }
    protected override void OnPaint(PaintEventArgs e){DrawTrack(e.Graphics);}
    protected override void OnInvalidated(InvalidateEventArgs e){base.OnInvalidated(e);if(options!=null)foreach(var option in options)option.Invalidate();}
    protected override void OnVisibleChanged(EventArgs e){base.OnVisibleChanged(e);if(!Visible&&indicator!=null)indicator.Set(selected,false);}
    protected override void Dispose(bool disposing){if(disposing)indicator.Dispose();base.Dispose(disposing);}
    private sealed class SegmentOption : RadioButton
    {
        private readonly SegmentedChoice group;
        private readonly int index;
        private bool pointer;
        public SegmentOption(SegmentedChoice owner,int item)
        {
            group=owner;index=item;AutoCheck=false;Cursor=Cursors.Hand;
            SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);
        }
        protected override void OnMouseUp(MouseEventArgs e){pointer=e.Button==MouseButtons.Left;base.OnMouseUp(e);pointer=false;}
        protected override void OnClick(EventArgs e){if(!group.updating)group.Select(index,pointer);base.OnClick(e);}
        protected override bool IsInputKey(Keys keyData)
        {var key=keyData&Keys.KeyCode;return key==Keys.Left||key==Keys.Right||key==Keys.Up||key==Keys.Down||key==Keys.Home||key==Keys.End||base.IsInputKey(keyData);}
        protected override void OnKeyDown(KeyEventArgs e)
        {
            int next=index;
            if(e.KeyCode==Keys.Left||e.KeyCode==Keys.Up)next=(index+group.options.Length-1)%group.options.Length;
            else if(e.KeyCode==Keys.Right||e.KeyCode==Keys.Down)next=(index+1)%group.options.Length;
            else if(e.KeyCode==Keys.Home)next=0;else if(e.KeyCode==Keys.End)next=group.options.Length-1;
            else{base.OnKeyDown(e);return;}
            group.Select(next,false);group.options[next].Focus();e.Handled=true;e.SuppressKeyPress=true;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            if(group.Colors==null)return;
            var state=e.Graphics.Save();e.Graphics.TranslateTransform(-Left,-Top);group.DrawTrack(e.Graphics);e.Graphics.Restore(state);
            TextRenderer.DrawText(e.Graphics,Text,group.Font,ClientRectangle,Checked?group.Colors.Ink:group.Colors.Muted,
                TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
            if(Focused&&ShowFocusCues)Ui.Focus(e.Graphics,ClientRectangle,group.Colors.Accent,group.ScaleFactor);
        }
        protected override void OnGotFocus(EventArgs e){base.OnGotFocus(e);Invalidate();}
        protected override void OnLostFocus(EventArgs e){base.OnLostFocus(e);Invalidate();}
    }
}

internal sealed class ThemedComboBox : ActionButton
{
    public readonly List<object> Items = new List<object>();
    private readonly ContextMenuStrip menu = new ContextMenuStrip { ShowImageMargin=false, ShowCheckMargin=true, Padding=new Padding(4) };
    private int selected=-1;
    public event EventHandler SelectionChangeCommitted;
    public ThemedComboBox() {Quiet=true;AccessibleRole=AccessibleRole.ComboBox;}
    public int SelectedIndex
    {
        get{return selected;}
        set
        {
            if(value < -1 || value>=Items.Count)throw new ArgumentOutOfRangeException("value");
            selected=value;Text=SelectedItem==null?"":SelectedItem.ToString();Invalidate();
            AccessibilityNotifyClients(AccessibleEvents.ValueChange,-1);
        }
    }
    public object SelectedItem {get{return selected>=0&&selected<Items.Count?Items[selected]:null;}}
    protected override void OnClick(EventArgs e)
    {
        base.OnClick(e);
        menu.Items.Clear();menu.Font=Font;menu.BackColor=Colors.Background;menu.ForeColor=Colors.Ink;
        menu.Renderer=new ToolStripProfessionalRenderer(new MenuPalette(Colors));
        for(int i=0;i<Items.Count;i++)
        {
            int index=i;
            var item=new ToolStripMenuItem(Items[i].ToString()){Checked=i==selected,Padding=new Padding(4,5,8,5)};
            item.Click+=delegate {SelectedIndex=index;if(SelectionChangeCommitted!=null)SelectionChangeCommitted(this,EventArgs.Empty);Focus();};
            menu.Items.Add(item);
        }
        menu.Show(this,new Point(Width,Height),ToolStripDropDownDirection.BelowLeft);
        if(selected>=0&&selected<menu.Items.Count)menu.Items[selected].Select();
    }
    protected override bool IsInputKey(Keys keyData)
    {var key=keyData&Keys.KeyCode;return key==Keys.Return||key==Keys.Up||key==Keys.Down||key==Keys.Home||key==Keys.End||base.IsInputKey(keyData);}
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if(e.KeyCode==Keys.Return||e.KeyCode==Keys.F4||(e.Alt&&e.KeyCode==Keys.Down)){OnClick(EventArgs.Empty);e.Handled=true;e.SuppressKeyPress=true;return;}
        int next=selected;
        if(e.KeyCode==Keys.Up)next=Math.Max(0,selected-1);
        else if(e.KeyCode==Keys.Down)next=Math.Min(Items.Count-1,selected+1);
        else if(e.KeyCode==Keys.Home)next=0;
        else if(e.KeyCode==Keys.End)next=Items.Count-1;
        else{base.OnKeyDown(e);return;}
        if(Items.Count>0&&next!=selected){SelectedIndex=next;if(SelectionChangeCommitted!=null)SelectionChangeCommitted(this,EventArgs.Empty);}
        e.Handled=true;e.SuppressKeyPress=true;
    }
    protected override void DrawContent(Graphics g,Color color)
    {
        int arrow=(int)(23*ScaleFactor);
        TextRenderer.DrawText(g,Text,Font,new Rectangle((int)(4*ScaleFactor),0,Width-arrow,Height),Enabled?Colors.Ink:Colors.Muted,
            TextFormatFlags.Right|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
        Ui.Icon(g,"down",Colors.Muted,Width-19*ScaleFactor,(Height-15*ScaleFactor)/2,15*ScaleFactor);
    }
    protected override AccessibleObject CreateAccessibilityInstance(){return new SelectionAccessibleObject(this);}
    protected override void Dispose(bool disposing){if(disposing)menu.Dispose();base.Dispose(disposing);}
    private sealed class SelectionAccessibleObject : ControlAccessibleObject
    {
        private readonly ThemedComboBox selector;
        public SelectionAccessibleObject(ThemedComboBox control):base(control){selector=control;}
        public override AccessibleRole Role{get{return AccessibleRole.ComboBox;}}
        public override string Value{get{return selector.Text;}}
        public override string DefaultAction{get{return "打开选项";}}
        public override void DoDefaultAction(){selector.PerformClick();}
        public override AccessibleStates State{get{return base.State|AccessibleStates.HasPopup|(selector.menu.Visible?AccessibleStates.Expanded:AccessibleStates.Collapsed);}}
    }
}

internal sealed class MenuPalette : ProfessionalColorTable
{
    private readonly Palette palette;
    public MenuPalette(Palette colors){palette=colors;UseSystemColors=false;}
    public override Color ToolStripDropDownBackground{get{return palette.Background;}}
    public override Color MenuBorder{get{return palette.Line;}}
    public override Color MenuItemBorder{get{return palette.Hover;}}
    public override Color MenuItemSelected{get{return palette.Hover;}}
    public override Color SeparatorDark{get{return palette.Line;}}
    public override Color SeparatorLight{get{return palette.Line;}}
    public override Color CheckBackground{get{return palette.Hover;}}
    public override Color CheckSelectedBackground{get{return palette.Selected;}}
    public override Color CheckPressedBackground{get{return palette.Selected;}}
    public override Color ImageMarginGradientBegin{get{return palette.Background;}}
    public override Color ImageMarginGradientMiddle{get{return palette.Background;}}
    public override Color ImageMarginGradientEnd{get{return palette.Background;}}
}
