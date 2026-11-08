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
    public Color Background, Surface, Bar, Ink, Muted, Line, Accent, Action, Hover, Selected, SwitchOff, Warning, Warn, Critical;
    // Material 3 roles that have no Apple/Claude counterpart.
    public Color AppBar, AppBarInk, CardBorder, Track;
    public bool Dark;
    public static Palette For(string theme,string accent)
    {
        bool dark = theme == "Dark";
        if (theme == "System")
            using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                dark = key != null && Convert.ToInt32(key.GetValue("AppsUseLightTheme", 1)) == 0;
        // Single Material palette: the legacy accent argument is accepted for settings
        // compatibility but no longer changes any colour.
        return dark ? new Palette {
            Dark = true, Background = Color.FromArgb(18,18,18), Surface = Color.FromArgb(30,30,30), Bar = Color.FromArgb(30,30,30),
            Ink = Color.FromArgb(230,224,233), Muted = Color.FromArgb(160,160,160), Line = Color.FromArgb(44,44,44),
            Accent = Color.FromArgb(144,202,249), Action = Color.FromArgb(144,202,249), Hover = Color.FromArgb(32,40,48),
            Selected = Color.FromArgb(30,58,95), SwitchOff = Color.FromArgb(74,74,74), Warning = Color.FromArgb(255,183,77),
            Warn = Color.FromArgb(255,183,77), Critical = Color.FromArgb(239,83,80),
            AppBar = Color.FromArgb(30,30,30), AppBarInk = Color.FromArgb(230,224,233),
            CardBorder = Color.FromArgb(31,255,255,255), Track = Color.FromArgb(58,58,58)
        } : new Palette {
            Background = Color.FromArgb(245,245,245), Surface = Color.White, Bar = Color.White,
            Ink = Color.FromArgb(33,33,33), Muted = Color.FromArgb(102,102,102), Line = Color.FromArgb(224,224,224),
            Accent = Color.FromArgb(25,118,210), Action = Color.FromArgb(21,101,192), Hover = Color.FromArgb(237,244,252),
            Selected = Color.FromArgb(227,242,253), SwitchOff = Color.FromArgb(189,189,189), Warning = Color.FromArgb(237,108,2),
            Warn = Color.FromArgb(237,108,2), Critical = Color.FromArgb(211,47,47),
            AppBar = Color.FromArgb(25,118,210), AppBarInk = Color.White,
            CardBorder = Color.Transparent, Track = Color.FromArgb(224,224,224)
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
    // A one-pixel soft edge instead of a stroke: separation through elevation, not borders.
    public static void Lift(Graphics g, RectangleF bounds, float radius, int alpha)
    {
        if(alpha<=0)return;
        using(var path=Round(new RectangleF(bounds.X-0.5f,bounds.Y+1,bounds.Width+1,bounds.Height),radius))
        using(var brush=new SolidBrush(Color.FromArgb(alpha,0,0,0))) g.FillPath(brush,path);
        using(var path=Round(new RectangleF(bounds.X-1,bounds.Y+2.5f,bounds.Width+2,bounds.Height+1),radius+1))
        using(var brush=new SolidBrush(Color.FromArgb(Math.Max(1,alpha/3),0,0,0))) g.FillPath(brush,path);
    }
    public static void Focus(Graphics g, Rectangle bounds, Color color, float scale)
    {
        var rect=new RectangleF(bounds.X+2*scale,bounds.Y+2*scale,bounds.Width-4*scale,bounds.Height-4*scale);
        using(var glowPath=Round(rect,8*scale))
        using(var glow=new Pen(Color.FromArgb(42,color),4.5f*scale)) g.DrawPath(glow,glowPath);
        using(var path=Round(rect,8*scale))
        using(var pen=new Pen(color,1.5f*scale)) g.DrawPath(pen,path);
    }
    // The checked square is shared by the metric table and the add-metric dialog.
    public static void Check(Graphics g, Rectangle box, bool on, Color surface, Color action, Color line, Color muted, float scale)
    {
        int radius=(int)Math.Round(3*scale),size=Math.Min(box.Width,box.Height);
        var target=new Rectangle(box.X+(box.Width-size)/2,box.Y+(box.Height-size)/2,size,size);
        if(on)
        {
            Fill(g,action,target,radius);
            // Material check mark: dark tick on a light (dark-theme) primary, white otherwise.
            Color mark=(action.R*0.299f+action.G*0.587f+action.B*0.114f)>150f?Color.FromArgb(30,30,30):Color.White;
            using(var pen=new Pen(mark,1.35f*scale))
            {
                pen.StartCap=pen.EndCap=LineCap.Round;pen.LineJoin=LineJoin.Round;
                float x=target.X,y=target.Y,s=target.Width/14f;
                g.DrawLines(pen,new[]{new PointF(x+3.5f*s,y+7.6f*s),new PointF(x+6.3f*s,y+10.4f*s),new PointF(x+11.3f*s,y+4.3f*s)});
            }
        }
        else
        {
            Fill(g,surface,target,radius);
            using(var path=Round(target,radius))using(var pen=new Pen(Blend(line,muted,0.35f),1f*scale))g.DrawPath(pen,path);
        }
    }
    public static void Text(Graphics g,string text,Font font,Color color,RectangleF rect)
    {
        using(var brush=new SolidBrush(color)) using(var format=new StringFormat(StringFormat.GenericTypographic))
        {
            format.FormatFlags|=StringFormatFlags.NoWrap; format.Trimming=StringTrimming.EllipsisCharacter;
            g.DrawString(text,font,brush,rect,format);
        }
    }
    // DataGridView scrollbars are child windows, so the grid handle alone is not enough.
    public static void ThemeScrollbars(Control control,bool dark)
    {
        if(control==null)return;
        Native.SetWindowTheme(control.Handle,dark?"DarkMode_Explorer":null,null);
        foreach(Control child in control.Controls)Native.SetWindowTheme(child.Handle,dark?"DarkMode_Explorer":null,null);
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
            else if(name=="check")
            {
                using(var tick=new Pen(color,2.1f))
                {
                    tick.StartCap=tick.EndCap=LineCap.Round;tick.LineJoin=LineJoin.Round;
                    g.DrawLines(tick,new[]{new PointF(5,12.5f),new PointF(9.8f,17.3f),new PointF(19,7.2f)});
                }
            }
            else if(name=="down") g.DrawLines(p,new[]{new PointF(7,10),new PointF(12,15),new PointF(17,10)});
            else if(name=="up") g.DrawLines(p,new[]{new PointF(7,14),new PointF(12,9),new PointF(17,14)});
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
    protected readonly MotionValue hover;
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
    protected virtual Color Face { get { return Primary?Colors.Action:Quiet?BackColor:Colors.Hover; } }
    protected override void OnPaint(PaintEventArgs e)
    {
        if(Colors==null)return;
        var g=e.Graphics;g.Clear(BackColor);g.SmoothingMode=SmoothingMode.AntiAlias;
        var face=Face;
        if(Enabled) face=Ui.Blend(face,Primary?Color.FromArgb(174,70,28):Colors.Dark?Color.FromArgb(44,44,42):Color.FromArgb(225,224,217),pressed?1:hover.Value*0.6f);
        else if(Primary) face=Ui.Blend(face,Colors.Background,0.65f);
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
    public bool SettingsGlyph;
    public string Glyph;
    // Optional explicit tint for glyphs that sit on a coloured surface (the app bar).
    public Color? Tint;
    public GlyphButton() {Quiet=true;}
    protected override Color Face {get{return BackColor;}}
    protected override void DrawContent(Graphics g,Color color)
    {
        float s=Width/32f;
        Ui.Icon(g,Glyph??(SettingsGlyph?"settings":"close"),Tint??Colors.Muted,(Width-18*s)/2,(Height-18*s)/2,18*s);
    }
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
        // Material 3 segmented button: outlined track, filled primary segment, 4 DIP radius.
        float radius=4*ScaleFactor;
        var track=new RectangleF(0.5f,0.5f,Width-1,Height-1);
        Ui.Fill(g,Colors.Surface,track,radius);
        using(var path=Ui.Round(track,radius))using(var pen=new Pen(Ui.Blend(Colors.Line,Colors.Muted,0.3f),1f))g.DrawPath(pen,path);
        float inset=2*ScaleFactor,width=(Width-2*inset)/options.Length;
        var thumb=new RectangleF(inset+indicator.Value*width,inset,width,Height-2*inset);
        Ui.Fill(g,Colors.Accent,thumb,radius);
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
            var textColor=group.Colors.Ink;
            if(Checked){var accent=group.Colors.Accent;textColor=(accent.R*0.299f+accent.G*0.587f+accent.B*0.114f)>150f?Color.FromArgb(30,30,30):Color.White;}
            TextRenderer.DrawText(e.Graphics,Text,group.Font,ClientRectangle,textColor,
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
    private ChoicePopup popup;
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
        OpenPopup();
    }
    private void OpenPopup()
    {
        if(Items.Count==0||Colors==null)return;
        if(popup!=null&&!popup.IsDisposed&&popup.Visible){popup.Close();return;}
        var labels=new string[Items.Count];
        for(int i=0;i<Items.Count;i++)labels[i]=Items[i].ToString();
        var next=new ChoicePopup(labels,selected);
        next.Chosen+=delegate(int index){SelectedIndex=index;if(SelectionChangeCommitted!=null)SelectionChangeCommitted(this,EventArgs.Empty);Focus();};
        next.FormClosed+=delegate{popup=null;};
        popup=next;
        next.ShowAt(this,FindForm(),Colors,ScaleFactor,Font);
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
    protected override void OnPaint(PaintEventArgs e)
    {
        if(Colors==null)return;
        var g=e.Graphics;g.Clear(BackColor);g.SmoothingMode=SmoothingMode.AntiAlias;
        var bounds=new RectangleF(0,0,Width-1,Height-1);
        Ui.Lift(g,bounds,8*ScaleFactor,Enabled?14:0);
        Ui.Fill(g,Ui.Blend(Colors.Surface,Colors.Hover,hover.Value*0.45f),bounds,8*ScaleFactor);
        if(Focused)
        {
            using(var glowPath=Ui.Round(bounds,8*ScaleFactor))using(var glow=new Pen(Color.FromArgb(36,Colors.Accent),4f*ScaleFactor))g.DrawPath(glow,glowPath);
            using(var path=Ui.Round(new RectangleF(1,1,bounds.Width-2,bounds.Height-2),7*ScaleFactor))using(var pen=new Pen(Colors.Accent,1.5f))g.DrawPath(pen,path);
        }
        else
        {
            using(var path=Ui.Round(bounds,8*ScaleFactor))using(var pen=new Pen(Colors.Line,1f))g.DrawPath(pen,path);
        }
        DrawContent(g,Enabled?Colors.Ink:Colors.Muted);
    }
    protected override void DrawContent(Graphics g,Color color)
    {
        int pad=(int)(8*ScaleFactor),arrow=(int)(24*ScaleFactor);
        TextRenderer.DrawText(g,Text,Font,new Rectangle(pad,0,Width-pad-arrow,Height),color,
            TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
        Ui.Icon(g,"down",Colors.Muted,Width-(int)(24*ScaleFactor),(Height-(int)(16*ScaleFactor))/2,16*ScaleFactor);
    }
    protected override AccessibleObject CreateAccessibilityInstance(){return new SelectionAccessibleObject(this);}
    protected override void Dispose(bool disposing){if(disposing&&popup!=null&&!popup.IsDisposed)popup.Close();base.Dispose(disposing);}
    private sealed class SelectionAccessibleObject : ControlAccessibleObject
    {
        private readonly ThemedComboBox selector;
        public SelectionAccessibleObject(ThemedComboBox control):base(control){selector=control;}
        public override AccessibleRole Role{get{return AccessibleRole.ComboBox;}}
        public override string Value{get{return selector.Text;}}
        public override string DefaultAction{get{return "打开选项";}}
        public override void DoDefaultAction(){selector.PerformClick();}
        public override AccessibleStates State{get{return base.State|AccessibleStates.HasPopup|(selector.popup!=null&&!selector.popup.IsDisposed&&selector.popup.Visible?AccessibleStates.Expanded:AccessibleStates.Collapsed);}}
    }
}

// A Claude-style dropdown: rounded surface, hairline ring, soft shadow, 32 DIP rows and a trailing check.
internal sealed class ChoicePopup : Form
{
    private readonly string[] labels;
    private readonly int selected;
    private int hover,scroll,rowHeight,padding,radius;
    private bool choosing;
    public Palette Colors;
    public float ScaleFactor=1;
    public event Action<int> Chosen;

    public ChoicePopup(string[] items,int selectedIndex)
    {
        labels=items;selected=selectedIndex;hover=selectedIndex;
        FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.Manual;
        ShowInTaskbar=false;AutoScaleMode=AutoScaleMode.None;DoubleBuffered=true;KeyPreview=true;TopMost=true;
    }
    protected override CreateParams CreateParams
    {get{var cp=base.CreateParams;cp.ClassStyle|=0x20000;cp.ExStyle|=0x80;return cp;}}
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        int round=2;Native.DwmSetWindowAttribute(Handle,33,ref round,sizeof(int));
    }
    public void ShowAt(Control anchor,Form owner,Palette colors,float scale,Font font)
    {ShowAt(anchor.RectangleToScreen(anchor.ClientRectangle),owner,colors,scale,font);}
    public void ShowAt(Rectangle anchor,Form owner,Palette colors,float scale,Font font)
    {
        Colors=colors;ScaleFactor=scale;Font=font;BackColor=colors.Surface;
        padding=(int)Math.Round(8*scale);rowHeight=(int)Math.Round(32*scale);radius=(int)Math.Round(8*scale);
        int width=Math.Max(anchor.Width,(int)Math.Round(176*scale));
        int height=Math.Min(padding*2+labels.Length*rowHeight,(int)Math.Round(320*scale));
        var area=owner==null?Screen.FromPoint(new Point(anchor.Left,anchor.Top)).WorkingArea:Screen.FromControl(owner).WorkingArea;
        int top=anchor.Bottom+(int)Math.Round(8*scale);
        if(top+height>area.Bottom)top=anchor.Top-height-(int)Math.Round(8*scale);
        int left=Math.Min(Math.Max(anchor.Left,area.Left),area.Right-width);
        top=Math.Min(Math.Max(top,area.Top),area.Bottom-height);
        Bounds=new Rectangle(left,top,width,height);
        if(owner!=null)Show(owner);else Show();
        Activate();
    }
    private int VisibleRows(){return Math.Max(1,(Height-padding*2)/rowHeight);}
    private int RowAt(int y)
    {
        int row=(y-padding)/rowHeight;
        if(y<padding||row<0||row>=VisibleRows())return -1;
        int index=scroll+row;
        return index>=0&&index<labels.Length?index:-1;
    }
    private void MoveHover(int index)
    {
        if(labels.Length==0)return;
        hover=Math.Max(0,Math.Min(labels.Length-1,index));
        int visible=VisibleRows();
        if(hover<scroll)scroll=hover;else if(hover>=scroll+visible)scroll=hover-visible+1;
        scroll=Math.Max(0,Math.Min(scroll,Math.Max(0,labels.Length-visible)));
        Invalidate();
    }
    private void Choose(int index)
    {
        if(choosing||index<0||index>=labels.Length)return;
        choosing=true;
        if(Chosen!=null)Chosen(index);
        Close();
    }
    protected override void OnShown(EventArgs e){base.OnShown(e);MoveHover(selected);}
    protected override void OnDeactivate(EventArgs e){base.OnDeactivate(e);if(!choosing)Close();}
    protected override void OnPaint(PaintEventArgs e)
    {
        if(Colors==null)return;
        var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;g.Clear(Colors.Surface);
        using(var path=Ui.Round(new RectangleF(0.5f,0.5f,Width-1.5f,Height-1.5f),8*ScaleFactor))
        using(var pen=new Pen(Colors.Line,1f))g.DrawPath(pen,path);
        int visible=VisibleRows();
        for(int i=scroll;i<labels.Length&&i<scroll+visible;i++)
        {
            int row=i-scroll;
            var bounds=new Rectangle(padding,padding+row*rowHeight,Width-padding*2,rowHeight);
            if(i==hover)Ui.Fill(g,Colors.Hover,bounds,radius);
            var textRect=new Rectangle(bounds.X+(int)Math.Round(16*ScaleFactor),bounds.Y,bounds.Width-(int)Math.Round(48*ScaleFactor),bounds.Height);
            TextRenderer.DrawText(g,labels[i],Font,textRect,Colors.Ink,
                TextFormatFlags.NoPadding|TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis);
            if(i==selected)Ui.Icon(g,"check",Colors.Accent,Width-padding-(int)Math.Round(24*ScaleFactor),
                bounds.Y+(bounds.Height-(int)Math.Round(16*ScaleFactor))/2,16*ScaleFactor);
        }
        if(labels.Length>visible)
        {
            int track=Height-padding*2,thumb=Math.Max((int)Math.Round(24*ScaleFactor),track*visible/labels.Length);
            int offset=(int)Math.Round((track-thumb)*(scroll/(double)Math.Max(1,labels.Length-visible)));
            using(var brush=new SolidBrush(Ui.Blend(Colors.Line,Colors.Muted,0.4f)))
                g.FillRectangle(brush,Width-(int)Math.Round(5*ScaleFactor),padding+offset,(int)Math.Round(2*ScaleFactor),thumb);
        }
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        int index=RowAt(e.Y);
        if(index!=hover){hover=index;Invalidate();}
        base.OnMouseMove(e);
    }
    protected override void OnMouseLeave(EventArgs e){hover=-1;Invalidate();base.OnMouseLeave(e);}
    protected override void OnMouseUp(MouseEventArgs e)
    {
        if(e.Button==MouseButtons.Left)Choose(RowAt(e.Y));
        base.OnMouseUp(e);
    }
    protected override void OnMouseWheel(MouseEventArgs e)
    {
        int visible=VisibleRows();
        if(labels.Length>visible)
        {
            scroll=Math.Max(0,Math.Min(labels.Length-visible,scroll-(e.Delta>0?1:-1)));
            hover=Math.Max(scroll,Math.Min(hover,scroll+visible-1));
            Invalidate();
        }
        base.OnMouseWheel(e);
    }
    protected override bool ProcessDialogKey(Keys keyData)
    {
        if(keyData==Keys.Down){MoveHover(hover+1);return true;}
        if(keyData==Keys.Up){MoveHover(hover-1);return true;}
        if(keyData==Keys.Home){MoveHover(0);return true;}
        if(keyData==Keys.End){MoveHover(labels.Length-1);return true;}
        if(keyData==Keys.Enter){Choose(hover);return true;}
        if(keyData==Keys.Escape){Close();return true;}
        return base.ProcessDialogKey(keyData);
    }
}

// The same dropdown language as ChoicePopup, for command menus: rounded surface, hairline ring,
// 32 DIP rows and a hover capsule, with no selection check.
internal sealed class PopupMenu : Form
{
    internal sealed class Item
    {
        public readonly string Text;
        public readonly Action Action;
        public readonly bool Separator;
        public Item(string text,Action action,bool separator)
        {Text=text??"";Action=action;Separator=separator;}
        public static Item Line(){return new Item("",null,true);}
    }
    private readonly List<Item> items;
    private readonly List<Rectangle> rowBounds=new List<Rectangle>();
    private int hover=-1,rowHeight,padding,separatorHeight,radius;
    private bool choosing;
    public Palette Colors;
    public float ScaleFactor=1;

    public PopupMenu(IEnumerable<Item> entries)
    {
        items=new List<Item>(entries);
        FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.Manual;
        ShowInTaskbar=false;AutoScaleMode=AutoScaleMode.None;DoubleBuffered=true;KeyPreview=true;TopMost=true;
    }
    protected override CreateParams CreateParams
    {get{var cp=base.CreateParams;cp.ClassStyle|=0x20000;cp.ExStyle|=0x80;return cp;}}
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        int round=2;Native.DwmSetWindowAttribute(Handle,33,ref round,sizeof(int));
    }
    public void ShowAt(Control anchor,Form owner,Palette colors,float scale,Font font)
    {ShowAt(anchor.RectangleToScreen(anchor.ClientRectangle),owner,colors,scale,font);}
    public void ShowAt(Rectangle anchor,Form owner,Palette colors,float scale,Font font)
    {
        Colors=colors;ScaleFactor=scale;Font=font;BackColor=colors.Surface;
        padding=(int)Math.Round(8*scale);rowHeight=(int)Math.Round(32*scale);
        separatorHeight=(int)Math.Round(8*scale);radius=(int)Math.Round(8*scale);
        int width=Math.Max(anchor.Width,(int)Math.Round(176*scale)),height=padding*2;
        foreach(var item in items)height+=item.Separator?separatorHeight:rowHeight;
        if(items.Count==0)height+=rowHeight;
        var area=owner==null?Screen.FromPoint(new Point(anchor.Left,anchor.Top)).WorkingArea:Screen.FromControl(owner).WorkingArea;
        int top=anchor.Bottom+(int)Math.Round(8*scale);
        if(top+height>area.Bottom)top=anchor.Top-height-(int)Math.Round(8*scale);
        int left=Math.Min(Math.Max(anchor.Left,area.Left),area.Right-width);
        top=Math.Min(Math.Max(top,area.Top),area.Bottom-height);
        Bounds=new Rectangle(left,top,width,height);
        if(owner!=null)Show(owner);else Show();
        Activate();
    }
    private void LayoutRows()
    {
        rowBounds.Clear();
        int y=padding;
        foreach(var item in items)
        {
            int height=item.Separator?separatorHeight:rowHeight;
            rowBounds.Add(new Rectangle(padding,y,Width-padding*2,height));
            y+=height;
        }
    }
    private int RowAt(int y)
    {
        for(int i=0;i<rowBounds.Count;i++)if(!items[i].Separator&&rowBounds[i].Contains(Width/2,y))return i;
        return -1;
    }
    private void MoveHover(int direction)
    {
        if(items.Count==0)return;
        int start=hover<0?(direction>0?-1:0):hover;
        for(int step=1;step<=items.Count;step++)
        {
            int next=(start+direction*step+items.Count*2)%items.Count;
            if(!items[next].Separator){hover=next;Invalidate();return;}
        }
    }
    private void Choose(int index)
    {
        if(choosing||index<0||index>=items.Count||items[index].Separator)return;
        choosing=true;
        if(items[index].Action!=null)items[index].Action();
        Close();
    }
    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);LayoutRows();MoveHover(1);
    }
    protected override void OnDeactivate(EventArgs e){base.OnDeactivate(e);if(!choosing)Close();}
    protected override void OnPaint(PaintEventArgs e)
    {
        if(Colors==null)return;
        var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;g.Clear(Colors.Surface);
        using(var path=Ui.Round(new RectangleF(0.5f,0.5f,Width-1.5f,Height-1.5f),8*ScaleFactor))
        using(var pen=new Pen(Colors.Line,1f))g.DrawPath(pen,path);
        LayoutRows();
        for(int i=0;i<items.Count;i++)
        {
            var item=items[i];var bounds=rowBounds[i];
            if(item.Separator)
            {
                using(var pen=new Pen(Ui.Blend(Colors.Line,Colors.Surface,0.2f),1f))
                    g.DrawLine(pen,padding+(int)Math.Round(8*ScaleFactor),bounds.Y+bounds.Height/2f,Width-padding-(int)Math.Round(8*ScaleFactor),bounds.Y+bounds.Height/2f);
                continue;
            }
            if(i==hover)Ui.Fill(g,Colors.Hover,bounds,radius);
            var textRect=new Rectangle(bounds.X+(int)Math.Round(16*ScaleFactor),bounds.Y,bounds.Width-(int)Math.Round(32*ScaleFactor),bounds.Height);
            TextRenderer.DrawText(g,item.Text,Font,textRect,Colors.Ink,
                TextFormatFlags.NoPadding|TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis);
        }
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        int index=RowAt(e.Y);
        if(index!=hover){hover=index;Invalidate();}
        base.OnMouseMove(e);
    }
    protected override void OnMouseLeave(EventArgs e){hover=-1;Invalidate();base.OnMouseLeave(e);}
    protected override void OnMouseUp(MouseEventArgs e)
    {
        if(e.Button==MouseButtons.Left)Choose(RowAt(e.Y));
        base.OnMouseUp(e);
    }
    protected override bool ProcessDialogKey(Keys keyData)
    {
        if(keyData==Keys.Down){MoveHover(1);return true;}
        if(keyData==Keys.Up){MoveHover(-1);return true;}
        if(keyData==Keys.Home){hover=-1;MoveHover(1);return true;}
        if(keyData==Keys.Enter){Choose(hover);return true;}
        if(keyData==Keys.Escape){Close();return true;}
        return base.ProcessDialogKey(keyData);
    }
}

// Draws the strip at its real width and row count, using the current draft styles and live readings.
internal sealed class StripPreview : Control
{
    public Palette Colors;
    public Func<string,MetricInfo> Lookup;
    public float ScaleFactor=1;
    private AppSettings draft;
    private Screen screen;
    private StripLayoutResult layout;
    private string failure;
    private float dpiScale=1;
    private Font labelFont,valueFont,unitFont,groupTitleFont;
    private bool resizing;

    public StripPreview()
    {
        SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);
        TabStop=false;AccessibleRole=AccessibleRole.Graphic;
    }

    public float RenderScale{get{return layout==null||Width<=0?0f:Width/(float)layout.Width;}}
    // 设置页卡片内的可用高度上限；超出时按上限裁剪，避免预览把卡片撑出页脚。
    public int MaxHeight;

    public void SetData(AppSettings options,Screen target,float targetScale)
    {
        draft=options==null?null:options.Copy();screen=target;
        if(targetScale>0.1f)dpiScale=targetScale;
        Rebuild();
    }

    private MetricInfo Find(string id)
    {
        MetricInfo item=Lookup==null?null:Lookup(id);
        return item??MetricCatalog.Unknown(id);
    }

    private static int TextWidth(IDeviceContext context,string text,Font font)
    {return TextRenderer.MeasureText(context,text,font,Size.Empty,TextFormatFlags.NoPadding|TextFormatFlags.SingleLine).Width;}

    // 与正式横条同构：按分组拼连续 id（组头 + 组内数值），用真实布局算法逐组测量。
    private sealed class PreviewGroup
    {
        public string Key,Title;
        public readonly List<MetricInfo> Items=new List<MetricInfo>();
    }

    private List<PreviewGroup> Groups()
    {
        var map=new Dictionary<string,PreviewGroup>(StringComparer.Ordinal);
        foreach(string id in draft.MetricIds)
        {
            var item=Find(id);string key=StripLayout.GroupKey(id);
            PreviewGroup group;
            if(!map.TryGetValue(key,out group)){group=new PreviewGroup{Key=key,Title=StripLayout.GroupTitle(key)};map[key]=group;}
            group.Items.Add(item);
        }
        var order=StripLayout.OrderGroups(draft.GroupOrder);
        var list=new List<PreviewGroup>();
        foreach(string key in order){PreviewGroup group;if(map.TryGetValue(key,out group))list.Add(group);}
        foreach(var pair in map)if(Array.IndexOf(order,pair.Key)<0)list.Add(pair.Value);
        return list;
    }

    private void Rebuild()
    {
        layout=null;failure=null;
        if(draft==null||screen==null||Width<=0){UpdateHeight();Invalidate();return;}
        string[] ids=draft.MetricIds;
        if(ids==null||ids.Length==0){failure="尚未选择指标";UpdateHeight();Invalidate();return;}
        try
        {
            var groups=Groups();
            var keys=new string[groups.Count];
            var widths=new int[groups.Count];
            using(var context=CreateGraphics())
            using(var titles=new Font("Microsoft YaHei UI",GroupSize,FontStyle.Bold,GraphicsUnit.Pixel))
            using(var labels=new Font("Microsoft YaHei UI",LabelSize,FontStyle.Regular,GraphicsUnit.Pixel))
            using(var values=new Font(ValueFamily,ValueSize,ValueStyle,GraphicsUnit.Pixel))
            {
                for(int i=0;i<groups.Count;i++)
                {
                    keys[i]=groups[i].Key;
                    widths[i]=MeasureGroup(context,groups[i],titles,labels,values);
                }
            }
            layout=StripLayout.Create(keys,widths,screen.Bounds.Width,5000,dpiScale);
        }
        catch(ArgumentException error){failure=error.Message;}
        UpdateHeight();Invalidate();
    }

    // 与 SideStrip.SetFonts 相同的派生规则：标签=字号-2.5、单位=字号-3、组标题=字号-2。
    private float ValueSize{get{float size=draft.BarFontSize>=9?draft.BarFontSize:13.5f;return size*dpiScale;}}
    private float LabelSize{get{float size=draft.BarFontSize>=9?draft.BarFontSize:13.5f;return Math.Max(8f,size-2.5f)*dpiScale;}}
    private float UnitSize{get{float size=draft.BarFontSize>=9?draft.BarFontSize:13.5f;return Math.Max(7f,size-3f)*dpiScale;}}
    private float GroupSize{get{float size=draft.BarFontSize>=9?draft.BarFontSize:13.5f;return Math.Max(8f,size-2f)*dpiScale;}}
    private string ValueFamily{get{return string.IsNullOrEmpty(draft.BarFont)?"Segoe UI":draft.BarFont;}}
    private FontStyle ValueStyle{get{return draft.BarFontBold?FontStyle.Bold:FontStyle.Regular;}}

    private int MeasureGroup(IDeviceContext context,PreviewGroup group,Font titles,Font labels,Font values)
    {
        int width=(int)Math.Round(TextWidth(context,group.Title,titles)+12*dpiScale);
        foreach(var item in group.Items)
        {
            var style=draft.StyleFor(item.Id);
            string prefix=StripLayout.GroupPrefix(group.Key,item);
            if(prefix.Length!=0)width+=(int)Math.Round(TextWidth(context,prefix,labels)+4*dpiScale);
            int valueWidth=Math.Max(TextWidth(context,MetricCatalog.Reserve(item,style),values),TextWidth(context,MetricCatalog.Format(item,style),values));
            width+=valueWidth+(int)Math.Round(8*dpiScale);
        }
        return width;
    }

    private void UpdateHeight()
    {
        if(resizing)return;
        int next=layout==null?(int)Math.Round(44*ScaleFactor):(int)Math.Round(layout.Height*(Width/(float)layout.Width));
        next=Math.Max(next,(int)Math.Round(32*ScaleFactor));
        next=Math.Min(next,(int)Math.Round(230*ScaleFactor));
        if(MaxHeight>0)next=Math.Min(next,MaxHeight);
        if(Height==next)return;
        resizing=true;Height=next;resizing=false;
    }

    private void EnsureFonts(float factor)
    {
        float labelSize=11*dpiScale*factor,valueSize=13.5f*dpiScale*factor,unitSize=10.5f*dpiScale*factor;
        if(labelFont!=null&&valueFont!=null&&unitFont!=null&&Math.Abs(labelFont.Size-labelSize)<0.05f&&Math.Abs(valueFont.Size-valueSize)<0.05f&&Math.Abs(unitFont.Size-unitSize)<0.05f)return;
        if(labelFont!=null)labelFont.Dispose();if(valueFont!=null)valueFont.Dispose();if(unitFont!=null)unitFont.Dispose();
        labelFont=new Font("Microsoft YaHei UI",labelSize,FontStyle.Regular,GraphicsUnit.Pixel);
        valueFont=new Font(ValueFamily,valueSize,ValueStyle,GraphicsUnit.Pixel);
        unitFont=new Font(ValueFamily,unitSize,FontStyle.Regular,GraphicsUnit.Pixel);
        if(groupTitleFont!=null)groupTitleFont.Dispose();
        groupTitleFont=new Font("Microsoft YaHei UI",Math.Max(8f,draft.BarFontSize-2f)*dpiScale*factor,FontStyle.Bold,GraphicsUnit.Pixel);
    }

    protected override void OnSizeChanged(EventArgs e)
    {base.OnSizeChanged(e);if(resizing)return;UpdateHeight();Invalidate();}

    protected override void OnPaint(PaintEventArgs e)
    {
        // 背景取 BackColor：页面上为页面底色，卡片内由 CardColors 设为 Surface，圆角外不露底色。
        var g=e.Graphics;g.Clear(BackColor);
        if(Colors==null)return;
        if(layout==null||layout.Width<=0)
        {
            TextRenderer.DrawText(g,failure??"暂无预览",Font,ClientRectangle,Colors.Muted,
                TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.WordBreak);
            return;
        }
        float factor=Width/(float)layout.Width;
        EnsureFonts(factor);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        var card=new RectangleF(0,0,Width-1,Math.Max(1,Height-1));
        Ui.Lift(g,card,10*ScaleFactor,16);
        Ui.Fill(g,Colors.Bar,card,10*ScaleFactor);
        using(var path=Ui.Round(card,10*ScaleFactor))using(var pen=new Pen(Colors.Line,1f))g.DrawPath(pen,path);
        var flags=TextFormatFlags.NoPadding|TextFormatFlags.SingleLine|TextFormatFlags.Left|TextFormatFlags.VerticalCenter;
        // 分组绘制：组标题 + 组内「前缀 数值 单位」，组间发丝线；与正式横条同一数据源与配色。
        var groups=Groups();
        int gi=0;
        for(int i=0;i<layout.Cells.Length;i++)
        {
            var cell=layout.Cells[i];var b=cell.Bounds;
            int x=(int)Math.Round(b.X*factor),y=(int)Math.Round(b.Y*factor);
            int w=(int)Math.Round(b.Width*factor),h=(int)Math.Round(b.Height*factor);
            PreviewGroup group=groups[Math.Min(gi,groups.Count-1)];
            // Mirror the running strip: a soft pill behind each group.
            var slab=new RectangleF(x+(int)Math.Round(4*dpiScale*factor),y+(int)Math.Round(4*dpiScale*factor),
                w-(int)Math.Round(8*dpiScale*factor),h-(int)Math.Round(8*dpiScale*factor));
            Ui.Fill(g,Ui.Blend(Colors.Ink,Colors.Bar,0.955f),slab,8*dpiScale*factor);
            int px=x+(int)Math.Round(9*dpiScale*factor);
            int titleWidth=TextWidth(g,group.Title,groupTitleFont);
            TextRenderer.DrawText(g,group.Title,groupTitleFont,new Rectangle(px,y,titleWidth,h),Colors.Muted,flags);
            px+=titleWidth+(int)Math.Round(8*dpiScale*factor);
            foreach(var item in group.Items)
            {
                var style=draft.StyleFor(item.Id);
                string prefix=StripLayout.GroupPrefix(group.Key,item);
                if(prefix.Length!=0)
                {
                    int prefixWidth=TextWidth(g,prefix,labelFont);
                    TextRenderer.DrawText(g,prefix,labelFont,new Rectangle(px,y,prefixWidth,h),Colors.Muted,flags);
                    px+=prefixWidth+(int)Math.Round(4*dpiScale*factor);
                }
                string text=MetricCatalog.Format(item,style);
                Color valueColor=ThresholdColor(item);
                if(text=="—"){int tw=TextWidth(g,text,valueFont);TextRenderer.DrawText(g,text,valueFont,new Rectangle(px,y,tw,h),Colors.Muted,flags);px+=tw;}
                else if(item.Unit=="s"){int tw=TextWidth(g,text,valueFont);TextRenderer.DrawText(g,text,valueFont,new Rectangle(px,y,tw,h),valueColor,flags);px+=tw;}
                else
                {
                    string number,unit;MetricCatalog.SplitValue(text,out number,out unit);
                    int numberWidth=TextWidth(g,number,valueFont);
                    TextRenderer.DrawText(g,number,valueFont,new Rectangle(px,y,numberWidth,h),valueColor,flags);
                    px+=numberWidth;
                    if(unit.Length!=0)
                    {
                        int unitGap=unit=="%"||unit=="°C"?0:(int)Math.Round(3*dpiScale*factor);
                        px+=unitGap;
                        int unitWidth=TextWidth(g,unit,unitFont);
                        TextRenderer.DrawText(g,unit,unitFont,new Rectangle(px,y,unitWidth,h),Colors.Muted,flags);
                        px+=unitWidth;
                    }
                }
                px+=(int)Math.Round(7*dpiScale*factor);
            }
            gi++;
            bool hasNext=i+1<layout.Cells.Length&&layout.Cells[i+1].Bounds.Top==b.Top;
            if(hasNext)
            {
                int mx=x+w;
                using(var pen=new Pen(Colors.Line))
                    g.DrawLine(pen,mx,y+(int)Math.Round(11*dpiScale*factor),mx,y+h-(int)Math.Round(11*dpiScale*factor));
            }
        }
        int icon=(int)Math.Round(18*dpiScale*factor),inset=(int)Math.Round(9*dpiScale*factor);
        Ui.Icon(g,"settings",Colors.Muted,Width-(int)Math.Round(59*dpiScale*factor),inset,icon);
        Ui.Icon(g,"more",Colors.Muted,Width-(int)Math.Round(27*dpiScale*factor),inset,icon);
    }

    // 预览与正式横条共用同一阈值语义：>=Warn 用警告色、>=Crit 用严重色。
    private Color ThresholdColor(MetricInfo item)
    {
        MetricThreshold threshold;
        if(draft==null||draft.Thresholds==null||!draft.Thresholds.TryGetValue(item.Id,out threshold))return Colors.Ink;
        if(!item.Value.HasValue||item.Unit.Length==0)return Colors.Ink;
        double value=item.Value.Value;
        if(threshold.Crit>0&&value>=threshold.Crit)return Colors.Critical;
        if(threshold.Warn>0&&value>=threshold.Warn)return Colors.Warn;
        return Colors.Ink;
    }

    protected override void Dispose(bool disposing)
    {
        if(disposing){if(labelFont!=null)labelFont.Dispose();if(valueFont!=null)valueFont.Dispose();if(unitFont!=null)unitFont.Dispose();if(groupTitleFont!=null)groupTitleFont.Dispose();}
        base.Dispose(disposing);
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
