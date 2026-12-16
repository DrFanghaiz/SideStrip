using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using Microsoft.Win32;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            // The elevated replacement waits until this process has released the AppBar and mutex.
            int waitIndex=Array.IndexOf(args,"--wait-for-exit");
            if(waitIndex>=0)
            {
                int previousId;
                if(waitIndex+1>=args.Length||!int.TryParse(args[waitIndex+1],out previousId)||previousId<=0)
                    throw new ArgumentException("重启参数中的进程 ID 无效。");
                Process previous=null;
                try { previous=Process.GetProcessById(previousId); }
                catch(ArgumentException) { /* The previous process has already exited. */ }
                if(previous!=null)using(previous)
                    if(!previous.WaitForExit(15000))throw new InvalidOperationException("原 SideStrip 尚未退出，请关闭后重新以管理员身份启动。");
            }
            if (!Native.SetProcessDpiAwarenessContext(new IntPtr(-4)))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "无法启用每显示器 DPI 感知。");
            bool created;
            using (var instance = new Mutex(true, @"Local\SideStrip.PerformanceBar", out created))
            {
                if (!created)
                {
                    var running = Native.FindWindow(null, "SideStrip — 副屏性能监控");
                    if (running != IntPtr.Zero)
                        Native.PostMessage(running, Native.RegisterWindowMessage("SideStrip.ShowSettings"), IntPtr.Zero, IntPtr.Zero);
                    return 0;
                }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
                var settings = AppSettings.Load();
                DisplayTarget initialTarget; bool initialFallback;
                DisplayMonitors.Resolve(settings, out initialTarget, out initialFallback);
                var screen = DisplayMonitors.ScreenFor(initialTarget);
                if (screen == null)
                    throw new InvalidOperationException("未检测到可用显示器。设置文件：" + AppSettings.FilePath);
                using (var bar = new MonitorBar(screen, settings, args.Contains("--settings"))) Application.Run(bar);
            }
            return 0;
        }
        catch (Exception error)
        {
            // Application boundary: display the failure instead of leaving a silent background process.
            MessageBox.Show(error.ToString(), "SideStrip 启动或运行失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }
}

internal sealed class MonitorBar : Form
{
    private readonly uint callback=Native.RegisterWindowMessage("SideStrip.AppBar.Callback"),taskbarCreated=Native.RegisterWindowMessage("TaskbarCreated"),showSettingsMessage=Native.RegisterWindowMessage("SideStrip.ShowSettings");
    private readonly BackgroundWorker worker=new BackgroundWorker{WorkerSupportsCancellation=true,WorkerReportsProgress=true};
    private readonly AutoResetEvent wake=new AutoResetEvent(false);
    private readonly GlyphButton preferences=new GlyphButton{SettingsGlyph=true},more=new GlyphButton{Glyph="more"};
    private readonly ToolTip tip=new ToolTip{AutoPopDelay=15000};
    private readonly NotifyIcon tray=new NotifyIcon();
    private readonly HoverPopover hoverPopover=new HoverPopover();
    private readonly BarShadow shadow=new BarShadow();
    private readonly ContextMenuStrip pillMenu=new ContextMenuStrip{ShowImageMargin=false,Padding=new Padding(5)};
    private readonly ContextMenuStrip trayMenu=new ContextMenuStrip{ShowImageMargin=false,Padding=new Padding(5)};
    private readonly ToolStripMenuItem monitorMenu=new ToolStripMenuItem("停靠显示器");
    private readonly ToolStripMenuItem visibilityItem=new ToolStripMenuItem("隐藏监控栏");
    private readonly ToolStripMenuItem clickThroughItem=new ToolStripMenuItem("开启鼠标穿透");
    private Icon trayIcon;
    private Color trayColor;
    private Font labelFont,valueFont,unitFont,menuFont,groupFont;
    private readonly Dictionary<string,MetricInfo> catalogue=new Dictionary<string,MetricInfo>(StringComparer.Ordinal);
    private readonly Dictionary<string,MetricInfo> current=new Dictionary<string,MetricInfo>(StringComparer.Ordinal);
    private readonly Dictionary<string,string> valueReservations=new Dictionary<string,string>(StringComparer.Ordinal);
    private readonly Dictionary<string,string> hardwareGroups=new Dictionary<string,string>(StringComparer.Ordinal); // Sampling thread only.
    private readonly Dictionary<string,int> allocatedValueWidths=new Dictionary<string,int>(StringComparer.Ordinal);
    private readonly ThresholdTracker thresholdTracker=new ThresholdTracker();
    private readonly Dictionary<string,ThresholdLevel> thresholdLevels=new Dictionary<string,ThresholdLevel>(StringComparer.Ordinal);
    private RenderValue[] lastRenderFingerprint;
    private string lastRenderError,lastTrayText,cachedSignature;
    private AppSettings settings;
    private Palette colors;
    private SettingsForm settingsForm;
    private StripLayoutResult layout;
    private Dictionary<string,BarGroup> layoutGroups=new Dictionary<string,BarGroup>(StringComparer.Ordinal);
    private Dictionary<string,BarGroup> pendingGroups;
    private Work requestedWork;
    private HardwareSensors hardware;
    private SystemMetrics systemMetrics;
    private DiskMetrics diskMetrics;
    private string hardwareKey,samplingError,layoutError,layoutSignature="",hoveredId,pressedPillId,activeDeviceName="";
    private Rectangle activeMonitorBounds;
    private string permissionStatus="等待检查硬件读取权限…";
    private int revision,retryRevision,discoveryRequest=1,completedDiscovery,fallbackGraceChecks;
    private bool fullDiscoveryDone,initialTrimDone;
    private long lastFullscreenCheckTicks;
    private DateTime discoveryStartedUtc=DateTime.UtcNow;
    private readonly System.Windows.Forms.Timer discoveryWatchdog=new System.Windows.Forms.Timer();
    private readonly System.Windows.Forms.Timer displayTimer=new System.Windows.Forms.Timer();
    private readonly System.Windows.Forms.Timer fullscreenTimer=new System.Windows.Forms.Timer{Interval=1000};
    private readonly int ownPid=Native.GetCurrentProcessId();
    private EventHandler displaySettingsChanged;
    private bool registered,positioning,abnFullscreen,detectedFullscreen,fullscreen,hiddenByFullscreen,barHidden,closingRequested,resourcesDisposed,discovering=true,inFallback,fallbackNotified;
    private bool openSettingsOnStart;
    private float scale=1;

    public MonitorBar(Screen screen,AppSettings initial,bool openSettings)
    {
        settings=initial.Copy();openSettingsOnStart=openSettings;colors=Palette.For(settings.Theme,settings.Accent);
        foreach(var metric in MetricCatalog.LiteItems())catalogue.Add(metric.Id,metric);
        foreach(var metric in MetricCatalog.Common())catalogue.Add(metric.Id,metric);
        Text="SideStrip — 副屏性能监控";AccessibleName="SideStrip 副屏性能监控";
        FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.Manual;AutoScaleMode=AutoScaleMode.None;ShowInTaskbar=false;DoubleBuffered=true;
        int initialHeight=StripLayout.SingleRowDip(settings.BarDensity);
        Bounds=new Rectangle(screen.Bounds.Left,settings.DockEdge=="Bottom"?screen.Bounds.Bottom-initialHeight:screen.Bounds.Top,screen.Bounds.Width,initialHeight);
        Opacity=Math.Max(0.6,Math.Min(1.0,settings.BarOpacity/100.0));
        preferences.AccessibleName="打开 SideStrip 设置";more.AccessibleName="SideStrip 菜单：隐藏、恢复或退出";
        preferences.TabIndex=0;more.TabIndex=1;
        preferences.Click+=delegate{OpenSettings();};more.Click+=delegate{
            bool bottom=settings.DockEdge=="Bottom";
            trayMenu.Show(more,new Point(more.Width,bottom?0:more.Height),
                bottom?ToolStripDropDownDirection.AboveLeft:ToolStripDropDownDirection.BelowLeft);
        };
        tip.SetToolTip(preferences,"指标与外观设置");tip.SetToolTip(more,"隐藏或退出 SideStrip");Controls.Add(preferences);Controls.Add(more);
        UpdateTrayText("SideStrip · 等待采样");
        trayMenu.Items.Add("指标与外观…",null,delegate{OpenSettings();});
        monitorMenu.DropDownOpening+=delegate{RebuildMonitorMenu();};
        trayMenu.Opening+=delegate{RebuildMonitorMenu();};
        trayMenu.Items.Add(monitorMenu);
        visibilityItem.Click+=delegate{ToggleVisibility();};trayMenu.Items.Add(visibilityItem);
        clickThroughItem.Click+=delegate{ToggleClickThrough();};trayMenu.Items.Add(clickThroughItem);
        trayMenu.Items.Add(new ToolStripSeparator());trayMenu.Items.Add("退出 SideStrip",null,delegate{Close();});
        // 托盘使用系统菜单循环的 ContextMenuStrip：自绘 PopupMenu 在托盘点击后
        // 拿不到前台激活，会立刻收到 Deactivate 而消失。
        tray.ContextMenuStrip=trayMenu;
        pillMenu.Items.Add("打开任务管理器",null,delegate{OpenSystemTool("taskmgr.exe","任务管理器");});
        pillMenu.Items.Add("打开资源监视器",null,delegate{OpenSystemTool("resmon.exe","资源监视器");});
        pillMenu.Items.Add(new ToolStripSeparator());
        pillMenu.Items.Add("显示内容…",null,delegate{OpenSettings(0);});
        pillMenu.Items.Add("样式与位置…",null,delegate{OpenSettings(1);});
        pillMenu.Items.Add("自定义阈值…",null,delegate{OpenSettings(3);});
        fullscreenTimer.Tick+=delegate{RefreshFullscreen();};
        tray.DoubleClick+=delegate{if(settings.TrayDoubleClick==1)ToggleVisibility();else OpenSettings();};
        worker.DoWork+=Collect;worker.ProgressChanged+=Sampled;worker.RunWorkerCompleted+=Collected;
        // 采集线程若卡死在驱动调用上不会有任何完成事件，看门狗负责把界面从
        // “正在发现…”里解放出来并允许用户重试。
        discoveryWatchdog.Interval=5000;discoveryWatchdog.Tick+=DiscoveryWatchdogTick;discoveryWatchdog.Start();
        displayTimer.Interval=350;displayTimer.Tick+=DisplayTimerTick;
        displaySettingsChanged=delegate{if(!closingRequested)ScheduleDisplayReconcile(350);};
        SystemEvents.DisplaySettingsChanged+=displaySettingsChanged;
        SetFonts(1);UpdateColors();
    }
    protected override bool ShowWithoutActivation{get{return true;}}
    protected override CreateParams CreateParams{get{var p=base.CreateParams;p.ExStyle|=0x80;return p;}}
    protected override void OnHandleCreated(EventArgs e){base.OnHandleCreated(e);if(settings!=null)ApplyClickThrough(settings.ClickThrough);}
    private Native.AppBarData Data(){return new Native.AppBarData{Size=Marshal.SizeOf(typeof(Native.AppBarData)),Window=Handle,Callback=callback,Edge=settings.DockEdge=="Bottom"?3u:1u};}
    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);tray.Visible=settings.ShowTrayIcon||settings.ClickThrough;ApplyStartupSettings();
        // Discovery resolves persisted hardware IDs before measuring their labels.
        Hide();BeginSample();fullscreenTimer.Start();
        fallbackGraceChecks=3;
        if(openSettingsOnStart)BeginInvoke((Action)delegate{OpenSettings();});
    }
    private void SetFonts(float nextScale)
    {
        if(labelFont!=null)labelFont.Dispose();if(valueFont!=null)valueFont.Dispose();if(unitFont!=null)unitFont.Dispose();
        if(groupFont!=null)groupFont.Dispose();
        float size=StripRenderer.ValueFontDip(settings);
        string family=settings!=null&&!string.IsNullOrEmpty(settings.BarFont)?settings.BarFont:"Segoe UI";
        bool bold=settings!=null&&settings.BarFontBold;
        labelFont=new Font("Microsoft YaHei UI",Math.Max(8f,size-2.5f)*nextScale,FontStyle.Regular,GraphicsUnit.Pixel);
        valueFont=new Font(family,size*nextScale,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel);
        unitFont=new Font(family,Math.Max(7f,size-3f)*nextScale,FontStyle.Regular,GraphicsUnit.Pixel);
        groupFont=new Font("Microsoft YaHei UI",Math.Max(8f,size-2f)*nextScale,FontStyle.Bold,GraphicsUnit.Pixel);
        if(menuFont!=null)menuFont.Dispose();
        menuFont=new Font("Microsoft YaHei UI",13*nextScale,FontStyle.Regular,GraphicsUnit.Pixel);
        scale=nextScale;
    }
    private MetricInfo FindMetric(string id){MetricInfo item;return catalogue.TryGetValue(id,out item)?item:MetricCatalog.Unknown(id);}
    private static int TextWidth(IDeviceContext context,string text,Font font)
    {return TextRenderer.MeasureText(context,text,font,Size.Empty,TextFormatFlags.NoPadding|TextFormatFlags.SingleLine).Width;}
    private static int NameWidth(IDeviceContext context,MetricInfo item,Font font,float dpiScale)
    {return Math.Min((int)Math.Round(126*dpiScale),TextWidth(context,item.ShortName,font));}
    private static void DrawValueRight(Graphics g,string text,Font font,Rectangle box,Color color)
    {TextRenderer.DrawText(g,text,font,box,color,TextFormatFlags.NoPadding|TextFormatFlags.SingleLine|TextFormatFlags.Right|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);}
    private int CellWidth(IDeviceContext context,MetricInfo item,Font labels,Font values,float dpiScale)
    {return MeasureCellWidth(context,item,labels,values,dpiScale,settings);}
    private int MeasureCellWidth(IDeviceContext context,MetricInfo item,Font labels,Font values,float dpiScale,AppSettings options)
    {
        var style=options.StyleFor(item.Id);
        var named=item.Copy();named.ShortName=MetricCatalog.DisplayName(item,style);
        string key=style.Decimals<0?item.Id:item.Id+"|precision:"+style.Decimals;
        int valueWidth=TextWidth(context,MetricCatalog.Reserve(item,style),values);string reserved;
        if(valueReservations.TryGetValue(key,out reserved))valueWidth=Math.Max(valueWidth,TextWidth(context,reserved,values));
        MetricInfo live;
        if(current.TryGetValue(item.Id,out live))
        {
            string text=MetricCatalog.Format(live,style);int actualWidth=TextWidth(context,text,values);
            // Reservation follows the last real value instead of the historic maximum, so a
            // rare peak no longer widens the bar until restart. Draft previews never mutate
            // the running strip.
            if(ReferenceEquals(options,settings))valueReservations[key]=text;
            if(actualWidth>valueWidth)valueWidth=actualWidth;
        }
        return NameWidth(context,named,labels,dpiScale)+valueWidth+(int)Math.Round(2*dpiScale)+2*(int)Math.Round(4*dpiScale);
    }
    private StripLayoutResult CalculateLayout(AppSettings options,Screen screen,float dpiScale)
    {
        return CalculateLayoutForBounds(options,screen.Bounds,dpiScale);
    }
    private StripLayoutResult CalculateLayoutForBounds(AppSettings options,Rectangle bounds,float dpiScale)
    {
        float size=StripRenderer.ValueFontDip(options);
        string family=!string.IsNullOrEmpty(options.BarFont)?options.BarFont:"Segoe UI";
        using(var context=CreateGraphics())
        using(var labels=new Font("Microsoft YaHei UI",Math.Max(8f,size-2.5f)*dpiScale,FontStyle.Regular,GraphicsUnit.Pixel))
        using(var values=new Font(family,size*dpiScale,options.BarFontBold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel))
        using(var units=new Font(family,Math.Max(7f,size-3f)*dpiScale,FontStyle.Regular,GraphicsUnit.Pixel))
        using(var titles=new Font("Microsoft YaHei UI",Math.Max(8f,size-2f)*dpiScale,FontStyle.Bold,GraphicsUnit.Pixel))
        {
            var groups=BuildGroups(options);
            if(ReferenceEquals(options,settings))allocatedValueWidths.Clear();
            var ids=groups.Select(g=>g.Key).ToArray();
            var widths=groups.Select(g=>MeasureGroupWidth(context,g,titles,labels,values,units,dpiScale,options)).ToArray();
            // Leave at least one ordinary application row instead of reserving the whole display.
            bool bottom=options.DockEdge=="Bottom";
            int height=(int)Math.Ceiling(StripLayout.SingleRowDip(options.BarDensity)*dpiScale);
            var area=Data();area.Edge=bottom?3u:1u;
            area.Bounds=DockBounds(bounds,height,bottom);
            Native.SHAppBarMessage(2,ref area);
            int available=bottom?area.Bounds.Bottom-bounds.Top:bounds.Bottom-area.Bounds.Top;
            int budget=available-(int)Math.Ceiling(72*dpiScale);
            var result=StripLayout.Create(ids,widths,area.Bounds.Right-area.Bounds.Left,budget,dpiScale,options.BarAlign,options.BarDensity);
            pendingGroups=groups.ToDictionary(g=>g.Key,StringComparer.Ordinal);
            return result;
        }
    }
    private List<BarGroup> BuildGroups(AppSettings options)
    {
        var map=new Dictionary<string,BarGroup>(StringComparer.Ordinal);
        foreach(string id in options.MetricIds)
        {
            var item=FindMetric(id);string key=StripLayout.GroupKey(id);
            BarGroup group;if(!map.TryGetValue(key,out group)){group=new BarGroup{Key=key,Title=StripLayout.GroupTitle(key)};map[key]=group;}
            group.Items.Add(item);group.Ids.Add(id);
        }
        var order=StripLayout.OrderGroups(options.GroupOrder);
        var groups=new List<BarGroup>();
        foreach(string key in order){BarGroup group;if(map.TryGetValue(key,out group))groups.Add(group);}
        foreach(var pair in map){if(Array.IndexOf(order,pair.Key)<0)groups.Add(pair.Value);}
        return groups;
    }
    private void EnsureGroups(){if(layoutGroups.Count==0)layoutGroups=BuildGroups(settings).ToDictionary(g=>g.Key,StringComparer.Ordinal);}
    // 数值按阈值着色：Warning/Critical 只在超限时出现，单位保持弱化色。
    private Color ValueColor(string id,MetricInfo live)
    {
        ThresholdLevel level;
        if(live==null||!thresholdLevels.TryGetValue(id,out level))return colors.Ink;
        return level==ThresholdLevel.Critical?colors.Critical:level==ThresholdLevel.Warn?colors.Warn:colors.Ink;
    }
    private int MeasureGroupWidth(IDeviceContext context,BarGroup group,Font titles,Font labels,Font values,Font units,float dpiScale,AppSettings options)
    {
        return StripRenderer.MeasureGroup(context,group.Key,group.Title,group.Items,options,current,valueReservations,ReferenceEquals(options,settings),titles,labels,values,units,dpiScale,
            ReferenceEquals(options,settings)?allocatedValueWidths:null);
    }
    private string Signature(){return cachedSignature??(cachedSignature=string.Join("|",settings.MetricIds.Select(id=>{var item=FindMetric(id);var style=settings.StyleFor(id);return id+":"+MetricCatalog.DisplayName(item,style)+":"+style.Decimals+":"+item.Unit;}))+(current.Count==0?"|r":"|l")+"|"+settings.BarFont+":"+settings.BarFontSize+":"+settings.BarFontBold+"|g:"+string.Join(",",StripLayout.OrderGroups(settings.GroupOrder)));}
    private void Register()
    {
        var data=Data();if(Native.SHAppBarMessage(0,ref data)==UIntPtr.Zero)throw new InvalidOperationException("Windows 拒绝注册停靠栏。请在普通交互桌面会话中启动 SideStrip。");
        registered=true;PositionBar();
    }
    private static Native.Rect DockBounds(Rectangle bounds,int height,bool bottom)
    {
        return new Native.Rect{Left=bounds.Left,Right=bounds.Right,
            Top=bottom?bounds.Bottom-height:bounds.Top,Bottom=bottom?bounds.Bottom:bounds.Top+height};
    }
    private void PositionBar()
    {
        if(!registered||positioning)return;
        DisplayTarget target;bool fallback;
        if(!DisplayMonitors.Resolve(settings,out target,out fallback)||target==null){Close();return;}
        if(fallback)
        {
            inFallback=true;
            if(!fallbackNotified)
            {
                fallbackNotified=true;
                if(tray!=null)tray.ShowBalloonTip(4000,"SideStrip",
                    DisplayMonitors.IsAuto(settings)
                        ?"未检测到副屏，横条临时停靠到主屏；接入副屏后将自动迁回。"
                        :"所选显示器已断开，横条临时停靠到当前可用屏幕；重连后将自动迁回。",
                    ToolTipIcon.Info);
            }
            if(fallbackGraceChecks>0)ScheduleDisplayReconcile(2000);
        }
        else
        {
            inFallback=false;fallbackNotified=false;fallbackGraceChecks=0;
        }

        bool monitorMoved=activeDeviceName.Length!=0&&!string.Equals(activeDeviceName,target.DeviceName,StringComparison.OrdinalIgnoreCase);
        if(monitorMoved)
        {
            positioning=true;
            try
            {
                Unregister();
                var reg=Data();
                if(Native.SHAppBarMessage(0,ref reg)==UIntPtr.Zero)throw new InvalidOperationException("Windows 拒绝注册停靠栏。请在普通交互桌面会话中启动 SideStrip。");
                registered=true;
            }
            finally{positioning=false;}
        }

        positioning=true;
        try
        {
            float dpi=target.DpiScale>0.1f?target.DpiScale:(Native.GetDpiForWindow(Handle)/96f);
            if(Math.Abs(scale-dpi)>0.001f)SetFonts(dpi);
            var next=CalculateLayoutForBounds(settings,target.Bounds,scale);
            bool bottom=settings.DockEdge=="Bottom";
            var data=Data();data.Bounds=DockBounds(target.Bounds,next.Height,bottom);
            Native.SHAppBarMessage(2,ref data);
            if(bottom)data.Bounds.Top=data.Bounds.Bottom-next.Height;else data.Bounds.Bottom=data.Bounds.Top+next.Height;
            if(bottom?data.Bounds.Top<target.Bounds.Top+P(72):data.Bounds.Bottom>target.Bounds.Bottom-P(72))
                throw new ArgumentException("已选指标需要的高度超过可用屏幕，请减少指标或换用更宽的显示器。");
            Native.SHAppBarMessage(3,ref data);var r=data.Bounds;
            if(r.Right-r.Left!=next.Width||r.Bottom-r.Top!=next.Height)throw new ArgumentException("Windows 分配的停靠空间发生变化，未能完整显示所有指标。请减少指标或更换显示器后重试。");
            var oldHover=hoveredId==null?null:Array.Find(layout.Cells,c=>c.Id==hoveredId);
            var oldAnchor=oldHover==null?Rectangle.Empty:RectangleToScreen(oldHover.Bounds);
            if(!Native.SetWindowPos(Handle,new IntPtr(fullscreen?1:-1),r.Left,r.Top,r.Right-r.Left,r.Bottom-r.Top,0x10))throw new Win32Exception(Marshal.GetLastWin32Error(),"无法定位停靠栏。");
            if(monitorMoved||!activeMonitorBounds.Equals(target.Bounds))abnFullscreen=false;
            activeDeviceName=target.DeviceName;activeMonitorBounds=target.Bounds;
            var liveIds=new HashSet<string>(settings.MetricIds,StringComparer.Ordinal);
            foreach(var stale in valueReservations.Keys.Where(k=>!liveIds.Contains(k.Split('|')[0])).ToList())valueReservations.Remove(stale);
            layout=next;layoutGroups=pendingGroups??layoutGroups;layoutSignature=Signature();layoutError=null;
            int row,padY,padX,innerGap,groupGap,tools;
            StripLayout.DensityMetrics(settings.BarDensity,out row,out padY,out padX,out innerGap,out groupGap,out tools);
            int button=P(28), toolY=Math.Max(P(1),(P(StripLayout.SingleRowDip(settings.BarDensity))-button)/2);
            preferences.SetBounds(ClientSize.Width-P(Math.Max(62,tools-4)),toolY,button,button);
            more.SetBounds(ClientSize.Width-P(Math.Max(32,tools-36)),toolY,button,button);
            preferences.ScaleFactor=more.ScaleFactor=scale;
            if(hoveredId!=null)
            {
                var newHover=Array.Find(next.Cells,c=>c.Id==hoveredId);
                if(newHover==null||oldAnchor!=RectangleToScreen(newHover.Bounds))HideHover();
                else UpdateHoverSnapshot();
            }
            RefreshFullscreen();SyncShadow();Invalidate();
        }
        finally{positioning=false;}
    }
    private void RefreshFullscreen()
    {
        if(!registered||barHidden||closingRequested)return;
        detectedFullscreen=FullscreenDetector.IsFullscreenOnMonitor(Handle,ownPid,activeMonitorBounds);
        bool effectiveFullscreen=abnFullscreen||detectedFullscreen;
        bool hide=effectiveFullscreen&&settings.AutoHideFullscreen;
        if(effectiveFullscreen==fullscreen&&hide==hiddenByFullscreen)return;
        if(effectiveFullscreen){HideHover();pillMenu.Close();}
        uint flags=0x0010|0x0003; // SWP_NOACTIVATE | SWP_NOMOVE | SWP_NOSIZE
        if(hide)flags|=0x0080; // SWP_HIDEWINDOW
        else if(hiddenByFullscreen)flags|=0x0040; // SWP_SHOWWINDOW
        bool previousFullscreen=fullscreen,previousHidden=hiddenByFullscreen;
        fullscreen=effectiveFullscreen;
        hiddenByFullscreen=hide;
        if(!Native.SetWindowPos(Handle,new IntPtr(effectiveFullscreen?1:-1),0,0,0,0,flags))
        {
            int error=Marshal.GetLastWin32Error();
            fullscreen=previousFullscreen;hiddenByFullscreen=previousHidden;
            throw new Win32Exception(error,"无法更新停靠栏的全屏避让状态。");
        }
        SyncShadow();
    }
    private void SyncShadow()
    {
        if(closingRequested)return;
        if(!registered||!Visible||barHidden||hiddenByFullscreen){shadow.Hide();return;}
        shadow.Sync(Bounds,settings.DockEdge=="Bottom",colors.Dark,settings.BarOpacity,scale,fullscreen);
    }
    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        SyncShadow();
    }
    private void Unregister(){if(!registered)return;registered=false;var data=Data();Native.SHAppBarMessage(1,ref data);}
    private void ShowBar()
    {
        if(hiddenByFullscreen||Visible)return;
        Show();
        if(fullscreen&&!Native.SetWindowPos(Handle,new IntPtr(1),0,0,0,0,0x13))
            throw new Win32Exception(Marshal.GetLastWin32Error(),"无法将停靠栏移到全屏窗口后方。");
    }
    private void Reveal()
    {
        if(barHidden||closingRequested)return;
        try{if(!registered)Register();else PositionBar();ShowBar();}
        catch(Exception error){if(error is ArgumentException||error is InvalidOperationException||error is System.ComponentModel.Win32Exception){layoutError=error.Message;Unregister();Hide();OpenSettings();}else{throw;}}
    }
    private void ToggleVisibility()
    {
        HideHover();pillMenu.Close();
        barHidden=!barHidden;
        if(barHidden){Unregister();Hide();abnFullscreen=false;visibilityItem.Text="显示监控栏";if(!tray.Visible){tray.Visible=true;tray.ShowBalloonTip(3000,"SideStrip","横条已隐藏，可从托盘菜单恢复。",ToolTipIcon.Info);}}
        else{Reveal();visibilityItem.Text="隐藏监控栏";if(!settings.ShowTrayIcon&&!settings.ClickThrough)tray.Visible=false;}
        if(barHidden){thresholdTracker.Reset();thresholdLevels.Clear();RefreshRender();}
        BeginSample();UpdateSettings();
    }
    public void OpenSettings(int initialPage=-1)
    {
        if(closingRequested)return;
        // Dock first: Windows moves existing windows when the work area changes.
        if(discovering&&!registered){openSettingsOnStart=true;return;}
        openSettingsOnStart=false;
        if(settingsForm!=null&&!settingsForm.IsDisposed){settingsForm.SelectPage(initialPage);settingsForm.Activate();return;}
        DisplayTarget target;bool fallback;
        DisplayMonitors.Resolve(settings,out target,out fallback);
        var screen=DisplayMonitors.ScreenFor(target);
        settingsForm=new SettingsForm(screen,settings,CatalogueForSettings(),StatusMessage(),ApplySettings,RequestDiscovery,trayMenu,PreviewLayout,initialPage);
        settingsForm.FormClosed+=delegate{
            // 窗口位置随关闭写回配置：这是唯一不需要“应用”的持久化项。
            if(settingsForm!=null&&!settingsForm.IsDisposed)
            {
                settings.WindowX=settingsForm.Location.X;settings.WindowY=settingsForm.Location.Y;
                try{settings.Save();}catch(Exception){}
            }
            settingsForm=null;BeginSample();Native.TrimMemory();};settingsForm.Show();settingsForm.Activate();BeginSample();UpdateSettings();
    }
    private MetricInfo[] CatalogueForSettings()
    {
        return catalogue.Values.Select(m=>{var item=m.Copy();MetricInfo live;
            if(current.TryGetValue(item.Id,out live)){item.Value=live.Value;item.Status=live.Status;}
            else{item.Value=null;item.Status="未选用，当前不采样；"+item.Status;}return item;}).ToArray();
    }
    private string StatusMessage()
    {
        if(layoutError!=null)return layoutError;
        if(samplingError!=null)return "采集已暂停："+samplingError+"。保存设置后可重试。";
        if(discovering)return "正在发现硬件与磁盘指标，界面仍可操作…";
        return "指标库 "+catalogue.Count+" 项；未选硬件组不持续采样。";
    }
    private void UpdateSettings(){if(settingsForm!=null&&settingsForm.Visible){settingsForm.UpdateMetrics(CatalogueForSettings(),StatusMessage(),discovering);settingsForm.UpdatePermission(permissionStatus);}}
    private void RequestDiscovery(){discoveryRequest++;retryRevision++;discovering=true;discoveryStartedUtc=DateTime.UtcNow;discoveryWatchdog.Start();samplingError=null;BeginSample();UpdateSettings();}
    private void DiscoveryWatchdogTick(object sender,EventArgs e)
    {
        if(closingRequested||!discovering){discoveryWatchdog.Stop();return;}
        if((DateTime.UtcNow-discoveryStartedUtc).TotalSeconds<=45)return;
        discovering=false;discoveryWatchdog.Stop();
        samplingError="硬件发现超时：设备或驱动在 45 秒内未响应。检查连接后可点“刷新设备与指标”重试。";
        RefreshRender();UpdateHoverSnapshot();UpdateSettings();
    }
    private string PreviewLayout(AppSettings draft)
    {
        try
        {
            draft.Validate();
            DisplayTarget target;
            if(!DisplayMonitors.TryResolveExplicit(draft,out target)||target==null)
                throw new ArgumentException("所选显示器已断开。");
            var preview=CalculateLayoutForBounds(draft,target.Bounds,target.DpiScale);
            return "预计 "+preview.RowCount+" 行 · "+StripLayout.HeightDip(preview.RowCount,draft.BarDensity)+" DIP 高（"+preview.Height+" px）";
        }
        catch(ArgumentException error){return error.Message;}
    }
    private static bool previousMonitorDiffers(AppSettings a,AppSettings b)
    {
        return !string.Equals(a.MonitorId??"",b.MonitorId??"",StringComparison.OrdinalIgnoreCase)
            ||!string.Equals(a.MonitorPath??"",b.MonitorPath??"",StringComparison.OrdinalIgnoreCase);
    }
    private static float TargetScale(Screen target)
    {
        return DisplayMonitors.ScaleFor(target);
    }
    private void ApplySettings(AppSettings next)
    {
        next.Validate();
        DisplayTarget target;bool fallback;
        if(!DisplayMonitors.Resolve(next,out target,out fallback)||target==null)
            throw new ArgumentException("未检测到可用显示器。");
        if(!DisplayMonitors.IsAuto(next)&&fallback&&
            (previousMonitorDiffers(settings,next)))
            throw new ArgumentException("所选显示器已断开，请重新选择。");
        float targetScale=target.DpiScale>0.1f?target.DpiScale:scale;
        CalculateLayoutForBounds(next,target.Bounds,targetScale);
        var previous=settings;Rectangle previousBounds=Bounds;bool wasRegistered=registered;float previousScale=scale;
        string previousActiveDevice=activeDeviceName;Rectangle previousMonitorBounds=activeMonitorBounds;
        bool monitorChanged=!string.Equals(activeDeviceName,target.DeviceName,StringComparison.OrdinalIgnoreCase)
            ||previous.MonitorId!=next.MonitorId||previous.MonitorPath!=next.MonitorPath;
        try
        {
            HideHover();
            if(monitorChanged||previous.DockEdge!=next.DockEdge)Unregister();settings=next.Copy();cachedSignature=null;UpdateColors();SetFonts(targetScale);ApplySystemSettings(previous.AutoStart!=next.AutoStart);
            if(monitorChanged)
            {
                activeDeviceName="";
                abnFullscreen=false;
                var seed=DockBounds(target.Bounds,(int)Math.Ceiling(StripLayout.SingleRowDip(settings.BarDensity)*targetScale),
                    settings.DockEdge=="Bottom");
                Bounds=Rectangle.FromLTRB(seed.Left,seed.Top,seed.Right,seed.Bottom);
            }
            inFallback=fallback;if(!fallback)fallbackNotified=false;
            if(!barHidden){if(!registered)Register();else PositionBar();ShowBar();}
            next.Save();
        }
        catch(ArgumentException){RestoreSettings(previous,previousBounds,wasRegistered,previousActiveDevice,previousMonitorBounds,previousScale);throw;}
        catch(IOException){RestoreSettings(previous,previousBounds,wasRegistered,previousActiveDevice,previousMonitorBounds,previousScale);throw;}
        catch(UnauthorizedAccessException){RestoreSettings(previous,previousBounds,wasRegistered,previousActiveDevice,previousMonitorBounds,previousScale);throw;}
        catch(Win32Exception){RestoreSettings(previous,previousBounds,wasRegistered,previousActiveDevice,previousMonitorBounds,previousScale);throw;}
        catch(InvalidOperationException){RestoreSettings(previous,previousBounds,wasRegistered,previousActiveDevice,previousMonitorBounds,previousScale);throw;}
        if(samplingError!=null)retryRevision++;
        samplingError=null;layoutError=null;revision++;current.Clear();cachedSignature=null;
        thresholdTracker.Reset();thresholdLevels.Clear();lastRenderFingerprint=null;
        RefreshRender();BeginSample();
    }
    private void RestoreSettings(AppSettings previous,Rectangle previousBounds,bool wasRegistered,string prevDevice,Rectangle prevMonitorBounds,float previousScale)
    {
        bool autoStartChanged=settings.AutoStart!=previous.AutoStart;
        Unregister();settings=previous;cachedSignature=null;Bounds=previousBounds;activeDeviceName=prevDevice;activeMonitorBounds=prevMonitorBounds;UpdateColors();
        try{ApplySystemSettings(autoStartChanged);}catch(Exception){}
        SetFonts(previousScale);
        if(wasRegistered){Register();ShowBar();}else Hide();
    }
    private void ApplySystemSettings(bool applyAutoStart)
    {
        tray.Visible=settings.ShowTrayIcon||settings.ClickThrough;
        Opacity=Math.Max(0.6,Math.Min(1.0,settings.BarOpacity/100.0));
        ApplyClickThrough(settings.ClickThrough);
        SyncShadow();
        if(applyAutoStart)ApplyAutoStart(settings.AutoStart);
    }
    private void ApplyStartupSettings()
    {
        ApplyClickThrough(settings.ClickThrough);
        if(settings.AutoStart){try{ApplyAutoStart(true);}catch(Exception){}}
    }
    private void ApplyClickThrough(bool enabled)
    {
        if(enabled){HideHover();pillMenu.Close();}
        if(!IsHandleCreated)return;
        int style=Native.GetWindowLong(Handle,-20);
        int next=enabled?(style|0x20):(style&~0x20);
        if(next!=style)Native.SetWindowLong(Handle,-20,next);
    }
    // 开机启动改用计划任务：本程序清单要求管理员权限，若写入 HKCU Run，
    // 每次登录都会弹 UAC（或被策略静默拦截）。登录触发的最高权限计划任务
    // 由任务计划服务直接以提权身份启动，不再打扰用户。
    private const string AutoStartTask = "SideStrip";
    private static void ApplyAutoStart(bool enabled)
    {
        if(enabled)
        {
            string argument = "/Create /TN \"" + AutoStartTask + "\" /TR \"\\\"" + Application.ExecutablePath +
                "\\\"\" /SC ONLOGON /RL HIGHEST /F";
            RunSchtasks(argument);
        }
        else
        {
            // 同时清理旧版写入的 HKCU Run 项，避免升级后双份自启。
            using(var key=Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run",true))
                if(key!=null&&key.GetValue(AutoStartTask)!=null)key.DeleteValue(AutoStartTask,false);
            if(TaskExists(AutoStartTask))RunSchtasks("/Delete /TN \"" + AutoStartTask + "\" /F");
        }
    }
    private static bool TaskExists(string name)
    {
        var info=new ProcessStartInfo("schtasks.exe","/Query /TN \"" + name + "\"")
        {
            CreateNoWindow=true,UseShellExecute=false,WindowStyle=ProcessWindowStyle.Hidden,
            RedirectStandardOutput=true,RedirectStandardError=true
        };
        using(var process=Process.Start(info))
        {
            if(process==null||!process.WaitForExit(5000))return false;
            return process.ExitCode==0;
        }
    }
    private static void RunSchtasks(string argument)
    {
        var info=new ProcessStartInfo("schtasks.exe",argument)
        {
            CreateNoWindow=true,UseShellExecute=false,WindowStyle=ProcessWindowStyle.Hidden,
            RedirectStandardOutput=true,RedirectStandardError=true
        };
        using(var process=Process.Start(info))
        {
            if(process==null)throw new InvalidOperationException("无法启动任务计划服务客户端 schtasks.exe。");
            process.WaitForExit(15000);
            if(!process.HasExited)throw new InvalidOperationException("任务计划操作超时（15 秒）。");
            if(process.ExitCode!=0)
            {
                string detail=process.StandardError.ReadToEnd().Trim();
                if(detail.Length==0)detail=process.StandardOutput.ReadToEnd().Trim();
                throw new InvalidOperationException("任务计划操作失败（exit "+process.ExitCode+"）："+detail);
            }
        }
    }
    private void ToggleClickThrough()
    {
        var next=settings.Copy();next.ClickThrough=!next.ClickThrough;if(next.ClickThrough)next.ShowTrayIcon=true;
        try
        {
            next.Validate();settings=next;cachedSignature=null;settings.Save();ApplySystemSettings(false);
            clickThroughItem.Text=settings.ClickThrough?"关闭鼠标穿透":"开启鼠标穿透";
            UpdateTrayText("SideStrip · "+(settings.ClickThrough?"鼠标穿透开":"鼠标穿透关")+" · "+settings.MetricIds.Length+" 项");
        }
        catch(Exception error){tray.ShowBalloonTip(4000,"SideStrip",error.Message,ToolTipIcon.Warning);}
    }
    private void UpdateColors()
    {
        colors=Palette.For(settings.Theme,settings.Accent);BackColor=colors.Bar;ForeColor=colors.Ink;
        if(trayIcon==null||trayColor!=colors.Accent)
        {
            var previous=trayIcon;trayIcon=CreateTrayIcon(colors.Accent);trayColor=colors.Accent;tray.Icon=trayIcon;
            if(previous!=null)previous.Dispose();
        }
        preferences.Colors=more.Colors=colors;preferences.BackColor=more.BackColor=colors.Bar;
        trayMenu.BackColor=colors.Surface;trayMenu.ForeColor=colors.Ink;trayMenu.Renderer=new ToolStripProfessionalRenderer(new MenuPalette(colors));
        pillMenu.BackColor=colors.Surface;pillMenu.ForeColor=colors.Ink;pillMenu.Renderer=new ToolStripProfessionalRenderer(new MenuPalette(colors));
        preferences.Invalidate();more.Invalidate();Invalidate();UpdateHoverSnapshot();
        SyncShadow();
        visibilityItem.Text=barHidden?"显示监控栏":"隐藏监控栏";
        clickThroughItem.Text=settings.ClickThrough?"关闭鼠标穿透":"开启鼠标穿透";
    }
    private void BeginSample()
    {
        if(closingRequested||samplingError!=null)return;
        Interlocked.Exchange(ref requestedWork,new Work{Settings=settings.Copy(),Revision=revision,Retry=retryRevision,Hidden=barHidden,Discovery=discoveryRequest,SettingsOpen=settingsForm!=null&&settingsForm.Visible});
        if(worker.IsBusy)wake.Set();else worker.RunWorkerAsync();
    }
    private void EnsureCollectors(Work work)
    {
        string key=work.Settings.GpuId+"|"+work.Retry;
        if(hardwareKey!=key)
        {
            if(hardware!=null)hardware.Dispose();hardware=new HardwareSensors(false,false,work.Settings.GpuId);hardwareKey=key;
        }
        if(systemMetrics==null)systemMetrics=new SystemMetrics();
    }
    private string[] SelectedGroups(string[] ids)
    {
        var groups=new HashSet<string>(StringComparer.Ordinal);
        foreach(string id in ids)
        {
            if(id=="cpu.temperature")groups.Add("CPU");
            else if(id.StartsWith("gpu.",StringComparison.Ordinal))groups.Add("GPU");
            else
            {
                string[] liteGroups=MetricCatalog.LiteGroups(id);
                if(liteGroups.Length!=0){foreach(string group in liteGroups)groups.Add(group);}
                else{string group;if(hardwareGroups.TryGetValue(id,out group))groups.Add(group);}
            }
        }
        return groups.ToArray();
    }
    private static string[] SystemIdsFor(string[] ids)
    {
        if(ids.Any(id=>id=="NET.Up"||id=="NET.Down"||id=="DATA.DayUp"||id=="DATA.DayDown"||id=="traffic.daily_up"||id=="traffic.daily_down"))
            return ids.Concat(new[]{"network.upload","network.download"}).ToArray();
        return ids;
    }
    internal static MetricInfo[] Combine(MetricInfo[] system,HardwareReading devices,MetricInfo[] disks,
        string[] selected,bool includeCatalogue,bool includeAllHardware)
    {
        var items=new Dictionary<string,MetricInfo>(system.Length+disks.Length+(includeCatalogue||includeAllHardware?40+devices.Sensors.Length:selected.Length),StringComparer.Ordinal);
        for(int i=0;i<system.Length;i++)items[system[i].Id]=system[i];
        var cpuUsage=items["cpu.usage"];var cpuTemp=items["cpu.temperature"];
        cpuTemp.Value=devices.CpuTemperature;cpuTemp.Status=devices.CpuTemperatureStatus;cpuTemp.Source=devices.CpuTemperatureSource;
        cpuUsage.Device=cpuTemp.Device=devices.CpuName??"";cpuUsage.DeviceId=cpuTemp.DeviceId=devices.CpuId??"";
        var gpuUsage=items["gpu.usage"];var gpuTemp=items["gpu.temperature"];
        gpuUsage.Value=devices.GpuLoad;gpuUsage.Status=devices.GpuStatus;gpuUsage.Source=devices.GpuLoadSource;
        gpuTemp.Value=devices.GpuTemperature;gpuTemp.Status=devices.GpuStatus;gpuTemp.Source=devices.GpuTemperatureSource;
        gpuUsage.Device=gpuTemp.Device=devices.ActiveGpuName??"";gpuUsage.DeviceId=gpuTemp.DeviceId=devices.ActiveGpuId??"";
        if(includeCatalogue||includeAllHardware)
            foreach(var item in MetricCatalog.Hardware(devices))items[item.Id]=item;
        for(int i=0;i<disks.Length;i++)items[disks[i].Id]=disks[i];
        MetricCatalog.ResolveLiteItems(items,devices,includeCatalogue?null:selected);
        var result=new MetricInfo[items.Count];
        items.Values.CopyTo(result,0);
        return result;
    }
    private void Collect(object sender,DoWorkEventArgs e)
    {
        try
        {
            Work configured=null;
            bool includeAllHardware=false,needsDisk=false;
            string[] systemIds=null;
            HashSet<string> sensorTypes=null;
            while(!worker.CancellationPending)
            {
                var work=Interlocked.CompareExchange(ref requestedWork,null,null);EnsureCollectors(work);
                var options=work.Settings;
                var selected=options.MetricIds;
                bool needsExplicitDiscovery = work.Discovery > 1 && work.Discovery != completedDiscovery;
                bool needsLegacyLhmDiscovery = !fullDiscoveryDone && selected.Any(id => id.StartsWith("lhm:", StringComparison.Ordinal));
                bool needsSettingsDiscovery = !fullDiscoveryDone && work.SettingsOpen;
                if(needsExplicitDiscovery || needsLegacyLhmDiscovery || needsSettingsDiscovery)
                {
                    var all=hardware.Discover();hardwareGroups.Clear();foreach(var sensor in all.Sensors)hardwareGroups["lhm:"+sensor.Id]=sensor.Group;
                    MetricInfo[] disks;using(var discoveryDisk=new DiskMetrics())disks=discoveryDisk.Read();
                    completedDiscovery=work.Discovery;fullDiscoveryDone=true;
                    worker.ReportProgress(0,new Reading{Revision=work.Revision,Discovery=completedDiscovery,IsCatalogue=true,
                        PermissionStatus=all.PermissionStatus,
                        Metrics=Combine(systemMetrics.Read(selected,true,work.SettingsOpen,options.NetworkMode,options.NetworkAdapterId),
                            all,disks,selected,true,true)});
                    if(worker.CancellationPending)break;
                }
                else if(work.Discovery!=completedDiscovery)
                {
                    // Fast startup: skip probing unselected hardware drivers until Settings opens or user clicks Refresh.
                    completedDiscovery=work.Discovery;
                }
                if(work.Hidden&&!work.SettingsOpen)
                {
                    hardware.Configure(new string[0]);if(diskMetrics!=null){diskMetrics.Dispose();diskMetrics=null;}
                    systemMetrics.Dispose();systemMetrics=null;configured=null;wake.WaitOne();continue;
                }
                if(configured!=work)
                {
                    hardware.Configure(SelectedGroups(selected));
                    includeAllHardware=selected.Any(id=>id.StartsWith("lhm:",StringComparison.Ordinal));
                    needsDisk=work.SettingsOpen||selected.Any(id=>id.StartsWith("pdh:",StringComparison.Ordinal)||MetricCatalog.LiteNeedsDisk(id));
                    systemIds=SystemIdsFor(selected);
                    sensorTypes=work.SettingsOpen||includeAllHardware?null:MetricCatalog.SelectedSensorTypes(selected);
                    configured=work;
                }
                if(needsDisk&&diskMetrics==null)diskMetrics=new DiskMetrics();
                if(!needsDisk&&diskMetrics!=null){diskMetrics.Dispose();diskMetrics=null;}
                var devices=hardware.Read(work.SettingsOpen,work.SettingsOpen||includeAllHardware,sensorTypes);
                var metrics=Combine(systemMetrics.Read(systemIds,false,work.SettingsOpen,options.NetworkMode,options.NetworkAdapterId),
                    devices,diskMetrics==null?new MetricInfo[0]:diskMetrics.Read(selected,false,work.SettingsOpen),
                    selected,work.SettingsOpen,includeAllHardware);
                if(worker.CancellationPending)break;
                worker.ReportProgress(0,new Reading{Revision=work.Revision,Discovery=completedDiscovery,Metrics=metrics,PermissionStatus=devices.PermissionStatus,Ticks=Stopwatch.GetTimestamp()});
                wake.WaitOne(work.Settings.IntervalMs);
            }
        }
        finally
        {
            if(hardware!=null)hardware.Dispose();hardware=null;hardwareKey=null;
            if(systemMetrics!=null)systemMetrics.Dispose();systemMetrics=null;
            if(diskMetrics!=null)diskMetrics.Dispose();diskMetrics=null;
        }
    }
    private void Sampled(object sender,ProgressChangedEventArgs e)
    {
        if(closingRequested)return;var sample=(Reading)e.UserState;
        if(!sample.IsCatalogue&&sample.Revision!=revision)return;
        permissionStatus=sample.PermissionStatus;
        if(sample.IsCatalogue){catalogue.Clear();cachedSignature=null;}
        foreach(var item in sample.Metrics)
        {
            MetricInfo previous;
            if(catalogue.TryGetValue(item.Id,out previous))
            {
                if((previous.ShortName!=item.ShortName||previous.Unit!=item.Unit)&&Array.IndexOf(settings.MetricIds,item.Id)>=0)
                    cachedSignature=null;
                if(string.IsNullOrEmpty(item.Source)&&item.DeviceId==previous.DeviceId)item.Source=previous.Source;
            }
            catalogue[item.Id]=item;
        }
        foreach(string id in settings.MetricIds)if(!catalogue.ContainsKey(id))catalogue[id]=MetricCatalog.Unknown(id);
        if(sample.Discovery>=discoveryRequest){discovering=false;discoveryWatchdog.Stop();}
        if(!sample.IsCatalogue)
        {
            if((current.Count==0)!=(sample.Metrics.Length==0))cachedSignature=null;
            current.Clear();foreach(var item in sample.Metrics)current[item.Id]=item;
            if(!barHidden)
                foreach(string id in settings.MetricIds)
                {
                    MetricInfo live;MetricThreshold threshold;
                    current.TryGetValue(id,out live);
                    settings.Thresholds.TryGetValue(id,out threshold);
                    double? value=live!=null&&live.Unit.Length!=0?live.Value:null;
                    thresholdLevels[id]=thresholdTracker.Evaluate(id,value,threshold,settings.ThresholdHoldSec,sample.Ticks);
                }
        }
        long fsNow=Stopwatch.GetTimestamp();
        if(fsNow-lastFullscreenCheckTicks>=Stopwatch.Frequency/3){lastFullscreenCheckTicks=fsNow;RefreshFullscreen();}
        bool needsWidth=RefreshRender();
        if(!barHidden&&(!registered||layout==null||needsWidth||Signature()!=layoutSignature))Reveal();
        if(!initialTrimDone&&!discovering&&!sample.IsCatalogue){initialTrimDone=true;Native.TrimMemory();}
        UpdateHoverSnapshot();
        if(openSettingsOnStart&&!discovering)BeginInvoke((Action)delegate{OpenSettings();});
        UpdateTrayText("SideStrip · "+settings.MetricIds.Length+" 项 · "+(layout==null?"等待布局":layout.RowCount+" 行"));
        UpdateSettings();
    }
    private void UpdateTrayText(string text)
    {
        if(text==lastTrayText)return;
        tray.Text=text;lastTrayText=text;
    }
    private bool RefreshRender()
    {
        bool changed=lastRenderError!=samplingError,needsWidth=false;
        var ids=settings.MetricIds;
        if(lastRenderFingerprint==null)
        {
            lastRenderFingerprint=new RenderValue[ids.Length];
            changed=true;
        }
        for(int i=0;i<ids.Length;i++)
        {
            string id=ids[i];
            MetricInfo live;
            current.TryGetValue(id,out live);
            string name=live==null?FindMetric(id).Name:live.Name;
            string text=live==null?null:MetricCatalog.Format(live,settings.StyleFor(id));
            ThresholdLevel level;
            thresholdLevels.TryGetValue(id,out level);
            var previous=lastRenderFingerprint[i];
            if(previous.Name==name&&previous.Text==text&&previous.Level==level)continue;
            changed=true;
            int width;
            if(!barHidden&&!needsWidth&&text!=null&&previous.Text!=text&&
                allocatedValueWidths.TryGetValue(id,out width)&&
                StripRenderer.MeasureFormattedText(null,text,live.Unit,valueFont,unitFont,scale)>width)
                needsWidth=true;
            lastRenderFingerprint[i]=new RenderValue{Name=name,Text=text,Level=level};
        }
        if(changed)
        {
            lastRenderError=samplingError;
            var description=new StringBuilder();
            foreach(var value in lastRenderFingerprint)
            {
                if(description.Length!=0)description.Append("；");
                description.Append(value.Name).Append(' ').Append(value.Text??"不可用");
            }
            AccessibleDescription=description.ToString();
            if(!barHidden)Invalidate();
        }
        return needsWidth;
    }
    private void Collected(object sender,RunWorkerCompletedEventArgs e)
    {
        if(closingRequested){if(!IsDisposed)Close();return;}
        if(e.Error!=null)
        {
            current.Clear();cachedSignature=null;thresholdTracker.Reset();thresholdLevels.Clear();
            samplingError=e.Error.GetBaseException().Message;discovering=false;RefreshRender();
        }
        UpdateSettings();if(!barHidden&&!Visible)Reveal();
        if(openSettingsOnStart)OpenSettings();
    }
    private void ScheduleDisplayReconcile(int delayMs)
    {
        if(closingRequested||resourcesDisposed||!IsHandleCreated)return;
        displayTimer.Stop();
        displayTimer.Interval=Math.Max(150,delayMs);
        displayTimer.Start();
    }
    private void DisplayTimerTick(object sender,EventArgs e)
    {
        displayTimer.Stop();
        if(closingRequested||resourcesDisposed||barHidden)return;
        DisplayTarget target;bool fallback;
        if(!DisplayMonitors.Resolve(settings,out target,out fallback)||target==null)return;
        if(fallback&&fallbackGraceChecks>0)fallbackGraceChecks--;
        bool changed=!registered
            ||!string.Equals(activeDeviceName,target.DeviceName,StringComparison.OrdinalIgnoreCase)
            ||activeMonitorBounds!=target.Bounds
            ||Math.Abs(scale-target.DpiScale)>0.01f
            ||Bounds.Location!=target.Bounds.Location
            ||Bounds.Width!=target.Bounds.Width
            ||inFallback!=fallback;
        if(changed)Reveal();
        else if(fallback&&fallbackGraceChecks>0)ScheduleDisplayReconcile(2000);
    }
    private void RebuildMonitorMenu()
    {
        monitorMenu.DropDownItems.Clear();
        bool isAuto=DisplayMonitors.IsAuto(settings);
        var autoItem=new ToolStripMenuItem("自动（优先副屏）"){Checked=isAuto};
        autoItem.Click+=delegate{SwitchMonitorFromMenu("","","");};
        monitorMenu.DropDownItems.Add(autoItem);
        monitorMenu.DropDownItems.Add(new ToolStripSeparator());
        foreach(var d in DisplayMonitors.All())
        {
            var chosen=d;
            var entry=new ToolStripMenuItem(chosen.Caption())
            {
                Checked=!isAuto&&DisplayMonitors.Matches(chosen,settings.MonitorId,settings.MonitorPath)
            };
            entry.Click+=delegate{SwitchMonitorFromMenu(chosen.DeviceName,chosen.MonitorPath,chosen.Summary());};
            monitorMenu.DropDownItems.Add(entry);
        }
    }
    private void SwitchMonitorFromMenu(string monitorId,string monitorPath,string monitorName)
    {
        var next=settings.Copy();
        next.MonitorId=monitorId;
        next.MonitorPath=monitorPath;
        next.MonitorName=monitorName;
        try
        {
            ApplySettings(next);
            if(settingsForm!=null&&!settingsForm.IsDisposed)settingsForm.SyncMonitorFromExternal(settings);
        }
        catch(Exception error)
        {
            if(tray!=null)tray.ShowBalloonTip(4000,"SideStrip",error.Message,ToolTipIcon.Warning);
        }
    }
    protected override void WndProc(ref Message message)
    {
        if(message.Msg==showSettingsMessage)OpenSettings();
        else if(message.Msg==callback)
        {
            if(message.WParam.ToInt32()==1&&!positioning)Reveal();
            if(message.WParam.ToInt32()==2){abnFullscreen=message.LParam!=IntPtr.Zero;RefreshFullscreen();}
        }
        else if(message.Msg==taskbarCreated&&registered){registered=false;Register();}
        else if(message.Msg==0x7E)ScheduleDisplayReconcile(350);
        else if(message.Msg==0x2E0&&!positioning&&registered)ScheduleDisplayReconcile(200);
        else if(message.Msg==0x218)
        {
            int wp=message.WParam.ToInt32();
            if(wp==7||wp==0x12||wp==0x8013)ScheduleDisplayReconcile(600);
        }
        else if(message.Msg==0x1A&&settings!=null&&settings.Theme=="System")UpdateColors();
        else if(message.Msg==0x6&&registered){var data=Data();Native.SHAppBarMessage(6,ref data);}
        else if(message.Msg==0x47&&registered){var data=Data();Native.SHAppBarMessage(9,ref data);}
        base.WndProc(ref message);
    }
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        closingRequested=true;shadow.Hide();HideHover();pillMenu.Close();fullscreenTimer.Stop();worker.CancelAsync();wake.Set();Unregister();tray.Visible=false;
        if(settingsForm!=null&&!settingsForm.IsDisposed)settingsForm.ForceClose();
        if(worker.IsBusy&&e.CloseReason!=CloseReason.WindowsShutDown){e.Cancel=true;Hide();}
        base.OnFormClosing(e);
    }
    protected override void Dispose(bool disposing)
    {
        if(disposing&&!resourcesDisposed)
        {
            resourcesDisposed=true;closingRequested=true;
            if(displaySettingsChanged!=null){SystemEvents.DisplaySettingsChanged-=displaySettingsChanged;displaySettingsChanged=null;}
            shadow.Dispose();hoverPopover.Dispose();pillMenu.Dispose();fullscreenTimer.Dispose();displayTimer.Dispose();discoveryWatchdog.Dispose();Unregister();worker.CancelAsync();wake.Set();
            if(!worker.IsBusy){worker.Dispose();wake.Dispose();}
            tray.Dispose();trayMenu.Dispose();if(trayIcon!=null)trayIcon.Dispose();tip.Dispose();labelFont.Dispose();valueFont.Dispose();unitFont.Dispose();if(menuFont!=null)menuFont.Dispose();if(groupFont!=null)groupFont.Dispose();
        }
        base.Dispose(disposing);
    }
    private int P(float value){return (int)Math.Round(value*scale);}
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);if(layout==null)return;EnsureGroups();
        var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
        string hoverKey=null;
        if(hoveredId!=null){BarGroup hovered;if(layoutGroups.TryGetValue(hoveredId,out hovered))hoverKey=hovered.Key;}
        for(int i=0;i<layout.Cells.Length;i++)
        {
            var cell=layout.Cells[i];BarGroup group;
            if(!layoutGroups.TryGetValue(cell.Id,out group))continue;
            StripRenderer.DrawGroup(g,cell.Bounds,group.Key,group.Title,group.Items,settings,current,
                colors,groupFont,labelFont,valueFont,unitFont,scale,group.Key==hoverKey,samplingError!=null,ValueColor,valueReservations);
        }
        StripRenderer.DrawEdge(g,ClientRectangle,settings.DockEdge=="Bottom",colors,scale);
    }
    private void UpdateHoverSnapshot()
    {
        if(hoverPopover.Visible&&hoveredId!=null)
        {
            BarGroup group=layoutGroups[hoveredId];
            hoverPopover.UpdateSnapshot(HoverGroupSnapshot.Create(group.Key,group.Title,group.Items,
                settings,current,thresholdLevels,samplingError),colors);
        }
    }
    private void HideHover()
    {
        hoverPopover.HideCard();
        if(hoveredId!=null){hoveredId=null;Cursor=Cursors.Default;Invalidate();}
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if(layout==null||settings.ClickThrough||fullscreen||pillMenu.Visible)return;
        var cell=layout.Cells.FirstOrDefault(c=>c.Bounds.Contains(e.Location));
        string id=cell==null?null:cell.Id;
        if(id==hoveredId)return;
        if(cell==null){HideHover();return;}
        hoveredId=id;
        Cursor=settings.PillClickAction=="None"?Cursors.Default:Cursors.Hand;
        BarGroup group=layoutGroups[id];
        hoverPopover.UpdateSnapshot(HoverGroupSnapshot.Create(group.Key,group.Title,group.Items,
            settings,current,thresholdLevels,samplingError),colors);
        hoverPopover.ShowNear(RectangleToScreen(cell.Bounds),activeMonitorBounds,settings.DockEdge=="Bottom",scale);
        Invalidate();
    }
    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        HideHover();
    }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        var cell=settings.ClickThrough||layout==null?null:layout.Cells.FirstOrDefault(c=>c.Bounds.Contains(e.Location));
        pressedPillId=cell==null?null:cell.Id;
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        string id=pressedPillId;pressedPillId=null;
        if(settings.ClickThrough||fullscreen||id==null||layout==null||!layout.Cells.Any(c=>c.Id==id&&c.Bounds.Contains(e.Location)))return;
        if(e.Button==MouseButtons.Right)
        {
            HideHover();pillMenu.Show(this,e.Location,settings.DockEdge=="Bottom"
                ?ToolStripDropDownDirection.AboveRight:ToolStripDropDownDirection.BelowRight);
        }
        else if(e.Button==MouseButtons.Left&&settings.PillClickAction!="None")
        {
            HideHover();
            if(settings.PillClickAction=="TaskManager")OpenSystemTool("taskmgr.exe","任务管理器");
            else OpenSettings(2);
        }
    }
    private void OpenSystemTool(string executable,string label)
    {
        try{using(var process=Process.Start(new ProcessStartInfo(executable){UseShellExecute=true})){}}
        catch(Win32Exception error){tray.ShowBalloonTip(4000,"SideStrip","无法打开"+label+"："+error.Message,ToolTipIcon.Error);}
    }
    private static Icon CreateTrayIcon(Color color)
    {
        // 托盘用 exe 内嵌的应用图标。旧实现按强调色现画一个脉冲圆角块，所以换了 exe 图标后托盘不会变。
        try
        {
            using(var associated=Icon.ExtractAssociatedIcon(Application.ExecutablePath))
            {
                if(associated!=null)return new Icon(associated,new Size(32,32));
            }
        }
        catch(Exception){}
        using(var bitmap=new Bitmap(32,32))using(var g=Graphics.FromImage(bitmap))
        {
            g.SmoothingMode=SmoothingMode.AntiAlias;Ui.Fill(g,color,new RectangleF(0,0,31,31),10);Ui.Pulse(g,Color.White,5,5,0.85f);
            IntPtr handle=bitmap.GetHicon();try{using(var borrowed=Icon.FromHandle(handle))return (Icon)borrowed.Clone();}finally{Native.DestroyIcon(handle);}
        }
    }
    private sealed class BarGroup{public string Key,Title;public List<MetricInfo> Items=new List<MetricInfo>();public List<string> Ids=new List<string>();}
    private sealed class Work{public AppSettings Settings;public int Revision,Retry,Discovery;public bool Hidden,SettingsOpen;}
    private sealed class Reading{public MetricInfo[] Metrics;public int Revision,Discovery;public bool IsCatalogue;public string PermissionStatus;public long Ticks;}
    private struct RenderValue{public string Name,Text;public ThresholdLevel Level;}
}
