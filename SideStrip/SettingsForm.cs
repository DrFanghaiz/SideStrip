using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Windows.Forms;

internal sealed class SettingsForm : Form
{
    private static readonly string[] Themes={"Light","Dark","System"};
    private static readonly int[] Intervals={500,1000,2000,5000};
    private static readonly string[] Everyday={"cpu.usage","cpu.temperature","gpu.usage","gpu.temperature","memory.used","network.download","network.upload"};
    private static readonly string[] GroupOrder={"DASH","CPU","GPU","HOST","BAT","DISK","NET","DATA"};
    private const string OtherGroup="OTHER";
    private static readonly Dictionary<string,string> GroupTitles=new Dictionary<string,string>(StringComparer.Ordinal){
        {"DASH","系统信息"},{"CPU","处理器"},{"GPU","显卡"},{"HOST","主机"},
        {"BAT","电池"},{"DISK","磁盘"},{"NET","网络"},{"DATA","数据"},
        {OtherGroup,"其他已选"}
    };
    private readonly Action<AppSettings> apply;
    private readonly Action requestDiscovery;
    private readonly Func<AppSettings,string> previewLayout;
    private readonly ContextMenuStrip monitorMenu;
    private AppSettings original,draft;
    private readonly List<string> selectedIds;
    private readonly Dictionary<string,MetricInfo> catalogue=new Dictionary<string,MetricInfo>(StringComparer.Ordinal);
    private readonly HashSet<string> commonIds=new HashSet<string>(MetricCatalog.LiteItems().Select(m=>m.Id),StringComparer.Ordinal);
    private readonly Dictionary<string,List<string>> groupRows=new Dictionary<string,List<string>>(StringComparer.Ordinal);
    private readonly List<string> otherRows=new List<string>();
    private readonly float scale;
    private readonly Font bodyFont,smallFont,navFont,titleFont;
    private Palette colors;
    private readonly Panel sidebar=new Panel(),content=new Panel(),actionBar=new Panel(),pageHost=new Panel();
    private readonly Panel mainPage=new Panel(),metricPage=new Panel(),appearancePage=new Panel(),thresholdPage=new Panel(),collectionPage=new Panel(),aboutPage=new Panel();
    private readonly Panel summary=new Panel(),detailPanel=new Panel(),gridHost=new Panel(),legacy=new Panel(),searchFrame=new Panel();
    private readonly Label[] pageTitles=new Label[6],pageDescs=new Label[6];
    private readonly Label layoutPreview=new Label(),resultCount=new Label(),emptyState=new Label(),status=new Label(),discoveryStatus=new Label(),context=new Label();
    private readonly Label themeLabel,accentLabel,appearanceHint,monitorLabel,monitorHint,previewHeading;
    private readonly Label intervalLabel,gpuLabel,gpuHint,hardwareLabel,permissionHint,collectionNote,detailHint,version;
    private Label previewCaption,searchHint;
    private readonly SegmentedChoice pageChoice=new SegmentedChoice(new[]{"横条指标","外观","采集"});
    private readonly SegmentedChoice scope=new SegmentedChoice(new[]{"已显示","常用","全部"});
    private readonly SegmentedChoice themeChoice=new SegmentedChoice(new[]{"浅色","深色","跟随系统"});
    private static readonly float[] BarSizes={11,12,13,13.5f,14,15,16};
    private readonly SegmentedChoice accentChoice=new SegmentedChoice(new[]{"Apple 蓝","Claude 陶土"});
    private readonly SegmentedChoice barSize=new SegmentedChoice(new[]{"11","12","13","13.5","14","15","16"});
    private readonly SegmentedChoice barWeight=new SegmentedChoice(new[]{"常规","加粗"});
    private readonly ThemedComboBox barFont=new ThemedComboBox();
    private readonly Label fontLabel,sizeLabel,weightLabel;
    private readonly SegmentedChoice autoStartChoice=new SegmentedChoice(new[]{"关","开"});
    private readonly SegmentedChoice trayIconChoice=new SegmentedChoice(new[]{"关","开"});
    private readonly SegmentedChoice trayDoubleChoice=new SegmentedChoice(new[]{"打开设置","显示或隐藏横条"});
    private readonly SegmentedChoice clickThroughChoice=new SegmentedChoice(new[]{"关","开"});
    private readonly Label autoStartLabel,trayIconLabel,trayDoubleLabel,clickThroughLabel;
    private readonly SegmentedChoice intervalChoice=new SegmentedChoice(new[]{"0.5 秒","1 秒","2 秒","5 秒"});
    private readonly ThemedComboBox groupFilter=new ThemedComboBox(),deviceFilter=new ThemedComboBox(),monitor=new ThemedComboBox(),gpu=new ThemedComboBox();
    private readonly TextBox search=new TextBox(),details=new TextBox(),permission=new TextBox();
    private readonly DataGridView grid=new DataGridView(),thresholdGrid=new DataGridView();
    private readonly ActionButton addEveryday=new ActionButton(),addResults=new ActionButton(),removeResults=new ActionButton(),clearFilters=new ActionButton();
    private readonly ActionButton detailToggle=new ActionButton(),resetStyle=new ActionButton(),discover=new ActionButton();
    private readonly ActionButton more=new ActionButton(),cancel=new ActionButton(),applyButton=new ActionButton(),done=new ActionButton();
    private readonly GlyphButton dismiss=new GlyphButton();
    private readonly NavItem[] navItems;
    private readonly ToolTip tips=new ToolTip{AutoPopDelay=20000};
    private readonly StripPreview preview=new StripPreview();
    private readonly Dictionary<string,float> screenScales=new Dictionary<string,float>(StringComparer.Ordinal);
    private string formError,lastMessage="",lastDefinition="";
    private bool updating,discovering,initialized;
    private int hoverRow=-1;
    private int lastMetricRow=-1;
    private bool redirectingSelection;

    public SettingsForm(Screen screen,AppSettings current,MetricInfo[] metrics,string message,
        Action<AppSettings> applySettings,Action requestDiscovery,ContextMenuStrip monitorMenu,Func<AppSettings,string> previewLayout=null)
    {
        original=current.Copy();draft=current.Copy();selectedIds=new List<string>(current.MetricIds);
        apply=applySettings;this.requestDiscovery=requestDiscovery;this.monitorMenu=monitorMenu;this.previewLayout=previewLayout;
        Text="SideStrip 设置";AccessibleName="SideStrip 监控设置";FormBorderStyle=FormBorderStyle.None;
        AutoScaleMode=AutoScaleMode.None;StartPosition=FormStartPosition.Manual;ShowInTaskbar=true;TopMost=true;DoubleBuffered=true;KeyPreview=true;
        Bounds=new Rectangle(screen.Bounds.Right-834,screen.Bounds.Top+14,820,680);
        scale=Native.GetDpiForWindow(Handle)/96f;
        var area=screen.WorkingArea;
        if(area.Width<P(820)+P(28)||area.Height<P(680)+P(28))area=screen.Bounds;
        Size=new Size(Math.Min(P(820),area.Width-P(28)),Math.Min(P(680),area.Height-P(28)));
        Location=new Point(area.Right-Width-P(14),area.Top+P(14));
        bodyFont=new Font("Microsoft YaHei UI",13*scale,FontStyle.Regular,GraphicsUnit.Pixel);
        smallFont=new Font("Microsoft YaHei UI",11*scale,FontStyle.Regular,GraphicsUnit.Pixel);
        navFont=new Font("Microsoft YaHei UI",13*scale,FontStyle.Regular,GraphicsUnit.Pixel);
        titleFont=new Font("Microsoft YaHei UI",22*scale,FontStyle.Bold,GraphicsUnit.Pixel);
        Font=bodyFont;colors=Palette.For(current.Theme,current.Accent);
        int round=2;Native.DwmSetWindowAttribute(Handle,33,ref round,sizeof(int));

        // Left navigation rail: title, three keyboard-operable pages and a quiet version stamp.
        sidebar.Name="settingsSidebar";sidebar.TabIndex=0;sidebar.BackColor=colors.Background;Controls.Add(sidebar);
        sidebar.Paint+=delegate(object sender,PaintEventArgs e){if(colors==null)return;using(var pen=new Pen(Ui.Blend(colors.Line,colors.Background,0.55f),1f))e.Graphics.DrawLine(pen,sidebar.Width-1,0,sidebar.Width-1,sidebar.Height);};
        var navTitle=LabelAt(sidebar,"SideStrip",24,24,128,32,titleFont);navTitle.Name="sidebarTitle";navTitle.MouseDown+=DragWindow;
        var navSubtitle=LabelAt(sidebar,"副屏性能监控",24,56,128,16,smallFont);navSubtitle.Name="sidebarSubtitle";navSubtitle.MouseDown+=DragWindow;
        navItems=new NavItem[6];
        string[] navLabels={"主界面","横条","监控项","阈值","硬件","关于"},navGlyphs={"settings","sun","chart","temperature","cpu","info"};
        for(int i=0;i<6;i++)
        {
            int pageIndex=i;
            var item=new NavItem{Text=navLabels[i],Glyph=navGlyphs[i],Colors=colors,ScaleFactor=scale,Font=navFont};
            item.Name="settingsNav"+i;item.AccessibleName="设置页："+navLabels[i];item.TabIndex=i;
            item.Click+=delegate{SelectPage(pageIndex);};
            sidebar.Controls.Add(item);navItems[i]=item;
        }
        version=LabelAt(sidebar,"v0.7",24,0,128,16,smallFont);version.Name="sidebarVersion";version.MouseDown+=DragWindow;
        sidebar.MouseDown+=DragWindow;

        content.Name="settingsContent";content.TabIndex=1;Controls.Add(content);
        dismiss.Name="dismiss";dismiss.Glyph="close";dismiss.AccessibleName="关闭设置，丢弃未应用的更改";dismiss.ScaleFactor=scale;
        dismiss.Click+=delegate{Close();};Controls.Add(dismiss);
        pageHost.Name="settingsPages";pageHost.TabIndex=0;content.Controls.Add(pageHost);
        actionBar.Name="settingsActions";actionBar.TabIndex=1;content.Controls.Add(actionBar);
        actionBar.Paint+=delegate(object sender,PaintEventArgs e){if(colors==null)return;using(var pen=new Pen(Ui.Blend(colors.Line,colors.Background,0.35f),1f))e.Graphics.DrawLine(pen,0,0,actionBar.Width,0);};
        foreach(var page in new[]{mainPage,metricPage,appearancePage,thresholdPage,collectionPage,aboutPage}){page.BackColor=colors.Background;pageHost.Controls.Add(page);}
        mainPage.Name="mainPage";metricPage.Name="metricsPage";appearancePage.Name="appearancePage";thresholdPage.Name="thresholdPage";collectionPage.Name="collectionPage";aboutPage.Name="aboutPage";
        mainPage.Visible=true;metricPage.Visible=appearancePage.Visible=thresholdPage.Visible=collectionPage.Visible=aboutPage.Visible=false;

        // 指标页: all LiteMonitor catalogue rows, grouped headers, summary and optional details.
        BuildGroupRows();
        pageTitles[2]=LabelAt(metricPage,"监控项",24,24,320,32,titleFont);pageTitles[2].Name="metricsTitle";
        pageDescs[2]=LabelAt(metricPage,"按 LiteMonitor 分类列出全部可选指标；勾选即加入横条，简称、精度和顺序在行内完成。",24,56,512,16,smallFont);
        metricPage.Controls.Add(gridHost);gridHost.Name="metricGridHost";
        ConfigureGrid();gridHost.Controls.Add(grid);
        emptyState.Name="emptyState";emptyState.Font=bodyFont;emptyState.TextAlign=ContentAlignment.MiddleCenter;emptyState.Dock=DockStyle.Fill;
        gridHost.Controls.Add(emptyState);emptyState.Visible=false;
        summary.Name="metricSummary";metricPage.Controls.Add(summary);
        PlaceLabel(summary,layoutPreview,"",0,8,384,24,bodyFont);layoutPreview.Name="layoutPreview";
        PlaceLabel(summary,resultCount,"",0,32,384,16,smallFont);resultCount.Name="resultCount";
        ButtonAt(summary,detailToggle,"detailToggle","来源与读取状态",0,16,128);detailToggle.Quiet=true;
        detailToggle.Click+=delegate{detailPanel.Visible=!detailPanel.Visible;detailToggle.Text=detailPanel.Visible?"收起详情":"来源与读取状态";Arrange();UpdateDetail();};
        detailPanel.Name="detailPanel";detailPanel.Visible=false;metricPage.Controls.Add(detailPanel);
        ReadOnlyAt(detailPanel,details,"metricDetail","当前指标的设备、来源、状态及完整 ID",8,8,400,80);
        ButtonAt(detailPanel,resetStyle,"resetStyle","恢复此项默认显示",8,88,160);resetStyle.Quiet=true;
        resetStyle.Click+=delegate{if(CurrentId==null||!FinishEdit())return;draft.MetricStyles.Remove(CurrentId);updating=true;SyncRow(grid.CurrentRow,true);updating=false;Changed();UpdateDetail();};
        detailHint=LabelAt(detailPanel,"只恢复当前指标的简称与精度。",176,96,304,16,smallFont);

        // 横条页: theme, accent, monitor and the live strip preview.
        pageTitles[1]=LabelAt(appearancePage,"横条",24,24,320,32,titleFont);pageTitles[1].Name="appearanceTitle";
        pageDescs[1]=LabelAt(appearancePage,"主题、配色、字体和停靠显示器；主题与配色即时预览，字体应用后生效。",24,56,512,16,smallFont);
        themeLabel=LabelAt(appearancePage,"主题",24,88,128,32,bodyFont);
        SegmentAt(appearancePage,themeChoice,"themeChoice","外观主题",168,88,400,32);themeChoice.SelectedIndex=Array.IndexOf(Themes,current.Theme);
        accentLabel=LabelAt(appearancePage,"配色",24,144,128,32,bodyFont);
        SegmentAt(appearancePage,accentChoice,"accentChoice","配色主题",168,144,400,32);accentChoice.SelectedIndex=current.Accent=="Claude"?1:0;
        appearanceHint=LabelAt(appearancePage,"Apple 蓝为默认，Claude 陶土可选；配色会即时反映在下方预览。",24,200,512,16,smallFont);
        monitorLabel=LabelAt(appearancePage,"停靠显示器",24,240,128,32,bodyFont);
        ComboAt(appearancePage,monitor,"monitor","停靠显示器",168,240,400);
        foreach(var display in Screen.AllScreens)monitor.Items.Add(new Choice(display.DeviceName,display.DeviceName.Replace(@"\\.\DISPLAY","显示器 ")+(display.Primary?" · 主屏":" · 副屏")));
        SelectChoice(monitor,current.MonitorId);
        monitorHint=LabelAt(appearancePage,"横条固定在所选屏幕顶部，普通最大化窗口会自动让出空间。\n显示项较多时自动增加行数，隐藏或退出后归还空间。",24,272,512,32,smallFont);
        fontLabel=LabelAt(appearancePage,"数值字体",24,312,128,32,bodyFont);
        ComboAt(appearancePage,barFont,"barFont","横条数值字体",168,312,400);
        var families=FontFamily.Families.Select(f=>f.Name).Where(n=>!n.StartsWith("@")).Distinct(StringComparer.Ordinal).OrderBy(n=>n,StringComparer.Ordinal).ToList();
        if(!families.Contains(current.BarFont,StringComparer.Ordinal))families.Insert(0,current.BarFont);
        foreach(var family in families)barFont.Items.Add(new Choice(family,family));
        SelectChoice(barFont,current.BarFont);
        sizeLabel=LabelAt(appearancePage,"数值字号",24,360,128,32,bodyFont);
        SegmentAt(appearancePage,barSize,"barSize","横条数值字号",168,360,400,32);
        barSize.SelectedIndex=Math.Max(0,Array.IndexOf(BarSizes,current.BarFontSize));
        weightLabel=LabelAt(appearancePage,"数值粗细",24,408,128,32,bodyFont);
        SegmentAt(appearancePage,barWeight,"barWeight","横条数值粗细",168,408,400,32);
        barWeight.SelectedIndex=current.BarFontBold?1:0;
        barFont.SelectionChangeCommitted+=delegate{if(initialized)Changed();};
        barSize.SelectedIndexChanged+=delegate{if(initialized)Changed();};
        barWeight.SelectedIndexChanged+=delegate{if(initialized)Changed();};
        previewHeading=LabelAt(appearancePage,"横条预览",24,456,512,24,bodyFont);
        preview.Name="stripPreview";preview.AccessibleName="横条外观预览";preview.Lookup=Find;preview.ScaleFactor=scale;preview.Colors=colors;
        preview.SetBounds(P(24),P(504),P(512),P(64));appearancePage.Controls.Add(preview);
        previewCaption=LabelAt(appearancePage,"按实际宽度缩放；显示当前读数。",24,0,512,16,smallFont);
        preview.SizeChanged+=delegate{previewCaption.Top=PreviewCaptionTop();};

        // 采集页: interval, default GPU, permission and discovery.
        pageTitles[4]=LabelAt(collectionPage,"硬件",24,24,320,32,titleFont);pageTitles[4].Name="collectionTitle";
        pageDescs[4]=LabelAt(collectionPage,"刷新频率、默认显卡与硬件读取权限。",24,56,512,16,smallFont);
        intervalLabel=LabelAt(collectionPage,"刷新间隔",24,88,128,32,bodyFont);
        SegmentAt(collectionPage,intervalChoice,"intervalChoice","刷新间隔",168,88,400,32);intervalChoice.SelectedIndex=Array.IndexOf(Intervals,current.IntervalMs);
        gpuLabel=LabelAt(collectionPage,"默认显卡",24,144,128,32,bodyFont);
        ComboAt(collectionPage,gpu,"gpu","常用 GPU 指标的默认显卡",168,144,400);
        gpu.Items.Add(new Choice("","自动选择"));if(current.GpuId.Length!=0)gpu.Items.Add(new Choice(current.GpuId,"已保存显卡 · 暂不可用"));SelectChoice(gpu,current.GpuId);
        gpuHint=LabelAt(collectionPage,"默认显卡用于常用 GPU 指标。选择设备专属传感器时，始终读取对应设备。",24,200,512,16,smallFont);
        hardwareLabel=LabelAt(collectionPage,"硬件读取",24,240,128,40,bodyFont);hardwareLabel.TextAlign=ContentAlignment.TopLeft;
        ReadOnlyAt(collectionPage,permission,"permissionStatus","硬件读取权限",168,240,400,40);
        permissionHint=LabelAt(collectionPage,"启动时由 Windows 请求管理员权限，用于读取温度、频率与功耗。",24,288,512,16,smallFont);
        ButtonAt(collectionPage,discover,"discover","刷新设备与指标",24,328,176);
        discover.Click+=delegate{discovering=true;formError=null;UpdateStatus();requestDiscovery();};
        PlaceLabel(collectionPage,discoveryStatus,"",208,328,360,32,smallFont);discoveryStatus.Name="discoveryStatus";
        collectionNote=LabelAt(collectionPage,"未选用的硬件组不持续采样；隐藏横条会暂停周期采样。",24,384,512,16,smallFont);

        // 主界面：启动、托盘与交互行为。
        pageTitles[0]=LabelAt(mainPage,"主界面",24,24,320,32,titleFont);pageTitles[0].Name="mainTitle";
        pageDescs[0]=LabelAt(mainPage,"启动、托盘与交互行为；应用后立即生效。",24,56,512,16,smallFont);
        LabelAt(mainPage,"启动",24,88,128,20,bodyFont);
        autoStartLabel=LabelAt(mainPage,"开机启动",24,120,128,32,bodyFont);
        SegmentAt(mainPage,autoStartChoice,"autoStart","开机启动",168,120,400,32);
        autoStartChoice.SelectedIndex=current.AutoStart?1:0;
        LabelAt(mainPage,"托盘与窗口",24,184,160,20,bodyFont);
        trayIconLabel=LabelAt(mainPage,"显示托盘图标",24,216,128,32,bodyFont);
        SegmentAt(mainPage,trayIconChoice,"trayIcon","显示托盘图标",168,216,400,32);
        trayIconChoice.SelectedIndex=current.ShowTrayIcon?1:0;
        trayDoubleLabel=LabelAt(mainPage,"双击托盘",24,272,128,32,bodyFont);
        SegmentAt(mainPage,trayDoubleChoice,"trayDouble","双击托盘动作",168,272,400,32);
        trayDoubleChoice.SelectedIndex=current.TrayDoubleClick;
        clickThroughLabel=LabelAt(mainPage,"鼠标穿透",24,328,128,32,bodyFont);
        SegmentAt(mainPage,clickThroughChoice,"clickThrough","鼠标穿透",168,328,400,32);
        clickThroughChoice.SelectedIndex=current.ClickThrough?1:0;
        LabelAt(mainPage,"置顶",24,384,128,32,bodyFont);LabelAt(mainPage,"始终置顶（AppBar）",168,384,400,32,smallFont);
        LabelAt(mainPage,"开启鼠标穿透后横条不接收鼠标；可从托盘菜单关闭。穿透时强制保留托盘图标。",24,440,512,32,smallFont);
        autoStartChoice.SelectedIndexChanged+=delegate{if(initialized)Changed();};
        trayIconChoice.SelectedIndexChanged+=delegate{if(initialized){if(trayIconChoice.SelectedIndex==0&&clickThroughChoice.SelectedIndex==1)clickThroughChoice.SelectedIndex=0;Changed();}};
        trayDoubleChoice.SelectedIndexChanged+=delegate{if(initialized)Changed();};
        clickThroughChoice.SelectedIndexChanged+=delegate{if(initialized){if(clickThroughChoice.SelectedIndex==1&&trayIconChoice.SelectedIndex==0)trayIconChoice.SelectedIndex=1;Changed();}};

        pageTitles[3]=LabelAt(thresholdPage,"阈值",24,24,320,32,titleFont);pageTitles[3].Name="thresholdTitle";
        pageDescs[3]=LabelAt(thresholdPage,"为数值指标设置警告与严重阈值；显示 — 表示未设置。",24,56,512,16,smallFont);
        ConfigureThresholdGrid();
        thresholdGrid.Name="thresholdGrid";thresholdPage.Controls.Add(thresholdGrid);
        thresholdGrid.CellEndEdit+=ThresholdEdited;
        LabelAt(thresholdPage,"双击单元格填写数字；到达阈值后横条数值变色；严重阈值必须大于警告阈值。",24,568,512,16,smallFont);
        RefreshThresholds();

        pageTitles[5]=LabelAt(aboutPage,"关于",24,24,320,32,titleFont);pageTitles[5].Name="aboutTitle";
        pageDescs[5]=LabelAt(aboutPage,"版本、数据来源与设计参考。",24,56,512,16,smallFont);
        LabelAt(aboutPage,"版本",24,88,128,20,bodyFont);LabelAt(aboutPage,"v0.7（开发中）",280,88,256,20,smallFont);
        LabelAt(aboutPage,"运行时",24,128,128,20,bodyFont);LabelAt(aboutPage,".NET Framework 4.x",280,128,256,20,smallFont);
        LabelAt(aboutPage,"数据来源",24,168,128,20,bodyFont);LabelAt(aboutPage,"LibreHardwareMonitor · Windows PDH",280,168,256,20,smallFont);
        LabelAt(aboutPage,"设计参考",24,208,128,20,bodyFont);LabelAt(aboutPage,"Apple HIG · Claude Design System · LiteMonitor",280,208,320,20,smallFont);
        LabelAt(aboutPage,"许可",24,248,128,20,bodyFont);LabelAt(aboutPage,"内部构建，未发布",280,248,256,20,smallFont);
        LabelAt(aboutPage,"SideStrip · 副屏性能监控",24,296,320,20,smallFont);

        // Fixed action bar shared by all pages.
        ButtonAt(actionBar,more,"barMenu","更多",24,16,64);more.Quiet=true;more.AccessibleName="SideStrip 菜单：隐藏或退出";
        more.Click+=delegate{ShowMoreMenu();};
        PlaceLabel(actionBar,status,"",104,24,200,16,smallFont);status.Name="draftStatus";status.TextAlign=ContentAlignment.MiddleLeft;
        ButtonAt(actionBar,cancel,"cancel","取消",0,16,80);cancel.Click+=delegate{Close();};
        ButtonAt(actionBar,applyButton,"apply","应用",0,16,80);applyButton.Click+=delegate{Save(false);};
        ButtonAt(actionBar,done,"save","完成",0,16,88);done.Primary=true;done.Click+=delegate{Save(true);};
        more.Enabled=monitorMenu!=null&&monitorMenu.Items.Count>0;
        tips.SetToolTip(more,"隐藏、恢复或退出 SideStrip");
        CancelButton=cancel;
        // Enter belongs to the row editor; completing an edit must not close settings.

        // Reflection-compatible legacy controls stay alive but are never laid out on a visible page.
        legacy.Name="legacyControls";legacy.Visible=false;legacy.SetBounds(0,0,P(8),P(8));Controls.Add(legacy);
        SegmentAt(legacy,pageChoice,"settingsPage","设置分类",0,0,320,32);
        SegmentAt(legacy,scope,"metricScope","指标范围",0,40,320,32);
        ButtonAt(legacy,addEveryday,"addEveryday","添加常用 7 项",0,80,160);
        addEveryday.AccessibleDescription="追加 CPU、CPU 温度、GPU、GPU 温度、内存、下载和上传；保留现有指标。";
        addEveryday.Click+=delegate{if(!FinishEdit())return;foreach(string id in Everyday)if(!selectedIds.Contains(id))selectedIds.Add(id);NormalizeSelectedOrder();ShowSelected();Changed();};
        ButtonAt(legacy,addResults,"addResults","勾选结果",0,120,160);
        ButtonAt(legacy,removeResults,"removeResults","取消勾选",0,160,160);
        addResults.Click+=delegate{if(!FinishEdit())return;foreach(var metric in Filtered())if(!selectedIds.Contains(metric.Id))selectedIds.Add(metric.Id);NormalizeSelectedOrder();RebuildGrid();Changed();};
        removeResults.Click+=delegate{if(!FinishEdit())return;var ids=new HashSet<string>(Filtered().Select(m=>m.Id),StringComparer.Ordinal);selectedIds.RemoveAll(ids.Contains);NormalizeSelectedOrder();RebuildGrid();Changed();};
        searchFrame.SetBounds(P(0),P(200),P(264),P(32));legacy.Controls.Add(searchFrame);
        searchFrame.Paint+=delegate(object sender,PaintEventArgs e){
            if(colors==null)return;
            var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
            var r=new RectangleF(0,0,searchFrame.Width-1,searchFrame.Height-1);
            Ui.Lift(g,r,P(8),12);Ui.Fill(g,colors.Surface,r,P(8));
            if(search.Focused)
            {
                using(var glow=new Pen(Color.FromArgb(36,colors.Accent),P(4)))using(var path=Ui.Round(r,P(8)))g.DrawPath(glow,path);
                using(var path=Ui.Round(new RectangleF(1,1,r.Width-2,r.Height-2),P(8)))using(var pen=new Pen(colors.Accent,1.5f))g.DrawPath(pen,path);
            }
            else using(var path=Ui.Round(r,P(8)))using(var pen=new Pen(colors.Line,1f))g.DrawPath(pen,path);
            using(var pen=new Pen(colors.Muted,1.4f)){pen.StartCap=pen.EndCap=LineCap.Round;g.DrawEllipse(pen,P(16),P(8),P(16),P(16));g.DrawLine(pen,P(28),P(20),P(32),P(24));}
        };
        search.Name="metricSearch";search.AccessibleName="搜索指标或设备";search.BorderStyle=BorderStyle.None;search.Font=bodyFont;
        search.SetBounds(P(40),P(8),P(208),P(16));searchFrame.Controls.Add(search);
        searchHint=LabelAt(searchFrame,"搜索指标或设备",40,8,208,16,bodyFont);
        searchHint.Cursor=Cursors.IBeam;searchHint.Click+=delegate{search.Focus();};searchFrame.Click+=delegate{search.Focus();};
        search.GotFocus+=delegate{searchFrame.Invalidate();searchHint.Visible=false;};
        search.LostFocus+=delegate{searchFrame.Invalidate();searchHint.Visible=search.Text.Length==0;};
        search.TextChanged+=delegate{searchHint.Visible=search.Text.Length==0&&!search.Focused;};
        ComboAt(legacy,groupFilter,"groupFilter","指标分类",0,240,320);
        ComboAt(legacy,deviceFilter,"deviceFilter","设备筛选",0,280,320);
        ButtonAt(legacy,clearFilters,"clearFilters","清除",0,320,80);clearFilters.Quiet=true;
        clearFilters.Click+=delegate{search.Text="";groupFilter.SelectedIndex=deviceFilter.SelectedIndex=0;RebuildGrid();};
        groupFilter.Items.Add(new Choice("","全部分类"));groupFilter.SelectedIndex=0;
        deviceFilter.Items.Add(new Choice("","全部设备"));deviceFilter.SelectedIndex=0;
        PlaceLabel(legacy,context,"",0,352,160,16,smallFont);context.Name="monitorContext";

        pageChoice.SelectedIndexChanged+=delegate{ShowPage();};
        scope.SelectedIndexChanged+=delegate{if(!initialized)return;if(scope.SelectedIndex==0){search.Text="";groupFilter.SelectedIndex=deviceFilter.SelectedIndex=0;}RebuildGrid();};
        search.TextChanged+=delegate{if(initialized)RebuildGrid();};
        groupFilter.SelectionChangeCommitted+=delegate{if(initialized)RebuildGrid();};deviceFilter.SelectionChangeCommitted+=delegate{if(initialized)RebuildGrid();};
        themeChoice.SelectedIndexChanged+=delegate{ApplyPalette();Changed();};
        accentChoice.SelectedIndexChanged+=delegate{ApplyPalette();Changed();};
        intervalChoice.SelectedIndexChanged+=delegate{if(initialized)Changed();};
        monitor.SelectionChangeCommitted+=delegate{if(initialized)Changed();};
        gpu.SelectionChangeCommitted+=delegate{if(initialized)Changed();};
        Resize+=delegate{if(initialized)Arrange();};

        initialized=true;Arrange();ShowPage();ApplyPalette();UpdateMetrics(metrics,message,false);UpdatePreview();UpdateStatus();
    }

    private int P(float value){return (int)Math.Round(value*scale);}
    private Label LabelAt(Control parent,string text,int x,int y,int w,int h,Font font)
    {var label=new Label();PlaceLabel(parent,label,text,x,y,w,h,font);return label;}
    private void PlaceLabel(Control parent,Label label,string text,int x,int y,int w,int h,Font font)
    {label.Text=text;label.Font=font;label.AutoEllipsis=true;label.TextAlign=ContentAlignment.MiddleLeft;label.SetBounds(P(x),P(y),P(w),P(h));parent.Controls.Add(label);}
    private void ButtonAt(Control parent,ActionButton button,string name,string text,int x,int y,int width)
    {button.Name=name;button.Text=text;button.AccessibleName=text;button.Font=bodyFont;button.ScaleFactor=scale;button.SetBounds(P(x),P(y),P(width),P(32));parent.Controls.Add(button);}
    private void ComboAt(Control parent,ThemedComboBox box,string name,string accessible,int x,int y,int width)
    {box.Name=name;box.AccessibleName=accessible;box.Font=bodyFont;box.ScaleFactor=scale;box.SetBounds(P(x),P(y),P(width),P(32));parent.Controls.Add(box);}
    private void SegmentAt(Control parent,SegmentedChoice choice,string name,string accessible,int x,int y,int width,int height)
    {choice.Name=name;choice.AccessibleName=accessible;choice.Font=bodyFont;choice.ScaleFactor=scale;choice.SetBounds(P(x),P(y),P(width),P(height));parent.Controls.Add(choice);}
    private void ReadOnlyAt(Control parent,TextBox box,string name,string accessible,int x,int y,int width,int height)
    {box.Name=name;box.AccessibleName=accessible;box.Font=smallFont;box.Multiline=true;box.ReadOnly=true;box.BorderStyle=BorderStyle.None;box.ScrollBars=ScrollBars.Vertical;box.SetBounds(P(x),P(y),P(width),P(height));parent.Controls.Add(box);}

    private void BuildGroupRows()
    {
        groupRows.Clear();
        foreach(string group in GroupOrder)groupRows[group]=new List<string>();
        foreach(var item in MetricCatalog.LiteItems())
        {
            List<string> rows;
            if(groupRows.TryGetValue(item.Group,out rows))rows.Add(item.Id);
        }
    }
    private bool IsGroupedView
    {get{return scope.SelectedIndex==0&&search.Text.Trim().Length==0&&SelectedKey(groupFilter).Length==0&&SelectedKey(deviceFilter).Length==0;}}
    private static bool IsGroupRow(DataGridViewRow row){return row!=null&&row.Tag is GroupHeaderInfo;}
    private bool IsGroupRow(int index){return index>=0&&index<grid.Rows.Count&&IsGroupRow(grid.Rows[index]);}
    private string ActiveIdForLite(string liteId)
    {
        if(string.IsNullOrEmpty(liteId))return null;
        if(selectedIds.Contains(liteId))return liteId;
        string alias=MetricCatalog.LiteLegacyId(liteId);
        return alias.Length!=0&&selectedIds.Contains(alias)?alias:liteId;
    }
    private bool IsLiteChecked(string liteId)
    {
        if(MetricCatalog.LiteIsUnsupported(liteId))return false;
        if(selectedIds.Contains(liteId))return true;
        string alias=MetricCatalog.LiteLegacyId(liteId);
        return alias.Length!=0&&selectedIds.Contains(alias);
    }
    // Older settings can contain ids that are not part of the fixed Lite catalogue
    // (memory.used, raw lhm: sensors, removed metrics). They stay fully manageable
    // in a trailing "other" group instead of becoming invisible in the grouped view.
    private void RefreshOtherRows()
    {
        var represented=new HashSet<string>(StringComparer.Ordinal);
        foreach(string group in GroupOrder)
        {
            List<string> rows;
            if(!groupRows.TryGetValue(group,out rows))continue;
            foreach(string id in rows)
            {
                represented.Add(id);
                string alias=MetricCatalog.LiteLegacyId(id);
                if(alias.Length!=0)represented.Add(alias);
            }
        }
        var order=new List<string>();
        foreach(string id in otherRows)
            if(selectedIds.Contains(id)&&!represented.Contains(id))order.Add(id);
        foreach(string id in selectedIds)
            if(!represented.Contains(id)&&!order.Contains(id))order.Add(id);
        otherRows.Clear();otherRows.AddRange(order);
    }
    private void NormalizeSelectedOrder()
    {
        var order=new List<string>();
        var represented=new HashSet<string>(StringComparer.Ordinal);
        foreach(string group in GroupOrder)
        {
            List<string> rows;
            if(!groupRows.TryGetValue(group,out rows))continue;
            foreach(string liteId in rows)
            {
                represented.Add(liteId);
                string alias=MetricCatalog.LiteLegacyId(liteId);
                if(alias.Length!=0)represented.Add(alias);
                if(MetricCatalog.LiteIsUnsupported(liteId))continue;
                if(selectedIds.Contains(liteId))order.Add(liteId);
                else if(alias.Length!=0&&selectedIds.Contains(alias))order.Add(alias);
            }
        }
        RefreshOtherRows();
        foreach(string id in otherRows)
        {
            represented.Add(id);
            if(selectedIds.Contains(id))order.Add(id);
        }
        foreach(string id in selectedIds.ToArray())
            if(!represented.Contains(id)&&!order.Contains(id))order.Add(id);
        selectedIds.Clear();selectedIds.AddRange(order);
    }
    private bool GroupPosition(string id,out int index,out int count)
    {
        index=-1;count=0;
        if(string.IsNullOrEmpty(id))return false;
        foreach(string group in GroupOrder)
        {
            List<string> rows;
            if(!groupRows.TryGetValue(group,out rows))continue;
            int found=rows.IndexOf(id);
            if(found<0)continue;
            index=found;count=rows.Count;return true;
        }
        int other=otherRows.IndexOf(id);
        if(other>=0){index=other;count=otherRows.Count;return true;}
        return false;
    }
    private string GroupText(string group,int count)
    {
        string title;
        return GroupTitles.TryGetValue(group,out title)?group+" · "+title+" · "+count+" 项":group+" · "+count+" 项";
    }
    private int NextMetricRow(int from,int direction)
    {
        for(int index=from+direction;index>=0&&index<grid.Rows.Count;index+=direction)
            if(!IsGroupRow(index))return index;
        return -1;
    }
    private void EnsureMetricSelection()
    {
        if(updating||redirectingSelection||grid.CurrentCell==null)return;
        int from=grid.CurrentCell.RowIndex;
        if(!IsGroupRow(from)){lastMetricRow=from;return;}
        if(!IsHandleCreated)return;
        redirectingSelection=true;
        try
        {
            BeginInvoke((Action)delegate
            {
                try
                {
                    if(IsDisposed||updating||grid.CurrentCell==null)return;
                    int current=grid.CurrentCell.RowIndex;
                    if(!IsGroupRow(current))return;
                    int direction=lastMetricRow>=0&&current>lastMetricRow?1:-1;
                    int target=NextMetricRow(current,direction);
                    if(target<0)target=NextMetricRow(current,-direction);
                    if(target>=0){grid.CurrentCell=grid.Rows[target].Cells["metric"];lastMetricRow=target;}
                }
                finally{redirectingSelection=false;}
            });
        }
        catch(InvalidOperationException){redirectingSelection=false;}
    }
    private int FirstMetricRow()
    {
        for(int index=0;index<grid.Rows.Count;index++)if(!IsGroupRow(index))return index;
        return -1;
    }
    private DataGridViewRow RowForMetricId(string id)
    {
        if(string.IsNullOrEmpty(id))return null;
        foreach(DataGridViewRow row in grid.Rows)
        {
            if(IsGroupRow(row))continue;
            string tag=row.Tag as string;
            if(tag==null)continue;
            if(tag==id)return row;
            if(MetricCatalog.IsLite(tag)&&ActiveIdForLite(tag)==id)return row;
        }
        return null;
    }

    private void Arrange()
    {
        if(!initialized)return;
        int clientW=ClientSize.Width,clientH=ClientSize.Height;
        int sideW=P(176),actionH=P(64);
        int contentW=Math.Max(P(320),clientW-sideW);
        int pageW=contentW,pageH=Math.Max(P(200),clientH-actionH);
        sidebar.SetBounds(0,0,sideW,clientH);
        content.SetBounds(sideW,0,contentW,clientH);
        actionBar.SetBounds(0,clientH-actionH,contentW,actionH);
        pageHost.SetBounds(0,0,contentW,clientH-actionH);
        foreach(var page in new[]{mainPage,metricPage,appearancePage,thresholdPage,collectionPage,aboutPage})page.SetBounds(0,0,pageW,pageH);
        int m=P(24),inner=Math.Max(P(120),pageW-P(48));
        for(int i=0;i<navItems.Length;i++)navItems[i].SetBounds(P(8),P(112)+i*P(48),P(160),P(40));
        version.SetBounds(P(24),clientH-P(24)-P(16),P(128),P(16));

        more.SetBounds(m,P(16),P(64),P(32));
        done.SetBounds(pageW-m-P(88),P(16),P(88),P(32));
        applyButton.SetBounds(done.Left-P(8)-P(80),P(16),P(80),P(32));
        cancel.SetBounds(applyButton.Left-P(8)-P(80),P(16),P(80),P(32));
        int statusLeft=m+P(64)+P(16);
        status.SetBounds(statusLeft,P(24),Math.Max(P(64),cancel.Left-statusLeft-P(16)),P(16));

        int titleWidth=Math.Max(P(128),pageW-P(208));
        for(int i=0;i<pageTitles.Length;i++)
        {
            pageTitles[i].SetBounds(m,P(24),titleWidth,P(32));
            pageDescs[i].SetBounds(m,P(56),inner,P(16));
        }
        dismiss.SetBounds(ClientSize.Width-P(48),P(16),P(24),P(24));dismiss.BringToFront();

        int summaryH=P(56),detailH=P(128);
        int summaryTop=pageH-summaryH;
        summary.SetBounds(m,summaryTop,inner,summaryH);
        int gridTop=P(88);
        int gridBottom=detailPanel.Visible?summaryTop-detailH:summaryTop;
        detailPanel.SetBounds(m,summaryTop-detailH,inner,detailH);
        gridHost.SetBounds(m,gridTop,inner,Math.Max(P(120),gridBottom-gridTop));
        int summaryText=Math.Max(P(64),inner-P(128)-P(16));
        layoutPreview.SetBounds(0,P(8),summaryText,P(24));
        resultCount.SetBounds(0,P(32),summaryText,P(16));
        detailToggle.SetBounds(inner-P(128),P(16),P(128),P(32));
        details.SetBounds(P(8),P(8),inner-P(16),P(80));
        resetStyle.SetBounds(P(8),P(88),P(160),P(32));
        detailHint.SetBounds(P(176),P(96),Math.Max(P(64),inner-P(176)-P(8)),P(16));

        int labelW=P(128),fieldX=P(168),fieldW=Math.Max(P(160),pageW-P(192));
        autoStartLabel.SetBounds(m,P(120),labelW,P(32));autoStartChoice.SetBounds(fieldX,P(120),fieldW,P(32));
        trayIconLabel.SetBounds(m,P(216),labelW,P(32));trayIconChoice.SetBounds(fieldX,P(216),fieldW,P(32));
        trayDoubleLabel.SetBounds(m,P(272),labelW,P(32));trayDoubleChoice.SetBounds(fieldX,P(272),fieldW,P(32));
        clickThroughLabel.SetBounds(m,P(328),labelW,P(32));clickThroughChoice.SetBounds(fieldX,P(328),fieldW,P(32));
        themeLabel.SetBounds(m,P(88),labelW,P(32));
        themeChoice.SetBounds(fieldX,P(88),fieldW,P(32));
        accentLabel.SetBounds(m,P(144),labelW,P(32));
        accentChoice.SetBounds(fieldX,P(144),fieldW,P(32));
        appearanceHint.SetBounds(m,P(200),inner,P(16));
        monitorLabel.SetBounds(m,P(240),labelW,P(32));
        monitor.SetBounds(fieldX,P(240),fieldW,P(32));
        monitorHint.SetBounds(m,P(272),inner,P(32));
        fontLabel.SetBounds(m,P(312),labelW,P(32));
        barFont.SetBounds(fieldX,P(312),fieldW,P(32));
        sizeLabel.SetBounds(m,P(360),labelW,P(32));
        barSize.SetBounds(fieldX,P(360),fieldW,P(32));
        weightLabel.SetBounds(m,P(408),labelW,P(32));
        barWeight.SetBounds(fieldX,P(408),fieldW,P(32));
        thresholdGrid.SetBounds(m,P(88),inner,P(464));
        previewHeading.SetBounds(m,P(456),inner,P(24));
        preview.SetBounds(m,P(504),inner,P(64));
        previewCaption.SetBounds(m,PreviewCaptionTop(),inner,P(16));

        intervalLabel.SetBounds(m,P(88),labelW,P(32));
        intervalChoice.SetBounds(fieldX,P(88),fieldW,P(32));
        gpuLabel.SetBounds(m,P(144),labelW,P(32));
        gpu.SetBounds(fieldX,P(144),fieldW,P(32));
        gpuHint.SetBounds(m,P(200),inner,P(16));
        hardwareLabel.SetBounds(m,P(240),labelW,P(40));
        permission.SetBounds(fieldX,P(240),fieldW,P(40));
        permissionHint.SetBounds(m,P(288),inner,P(16));
        discover.SetBounds(m,P(328),P(176),P(32));
        discoveryStatus.SetBounds(P(208),P(328),Math.Max(P(64),pageW-P(232)),P(32));
        collectionNote.SetBounds(m,P(384),inner,P(16));
        UpdateGridColumnWidth();
        ThemeGridScrollbars();
    }
    private void ThemeGridScrollbars()
    {
        if(!initialized||colors==null)return;
        Ui.ThemeScrollbars(grid,colors.Dark);
    }
    // The metric column is the elastic one: keep all seven columns visible on the
    // 1200px/144% secondary display, where the fixed 48/96/80/96/40/40 columns
    // plus the native vertical scrollbar would otherwise clip the last buttons.
    private void UpdateGridColumnWidth()
    {
        if(!initialized||IsDisposed||grid.IsDisposed)return;
        var column=grid.Columns["metric"];if(column==null)return;
        int fixedWidth=P(48)+P(96)+P(80)+P(96)+P(40)+P(40);
        int rowsHeight=grid.ColumnHeadersHeight;
        foreach(DataGridViewRow row in grid.Rows)rowsHeight+=row.Height;
        int scrollbar=rowsHeight>grid.ClientSize.Height?SystemInformation.VerticalScrollBarWidth:0;
        int available=grid.ClientSize.Width-scrollbar;
        if(available<=0)return;
        column.Width=Math.Max(P(120),available-fixedWidth);
    }

    private void ConfigureGrid()
    {
        grid.Name="metricGrid";grid.AccessibleName="指标列表，直接修改简称、精度、显示开关和顺序";grid.Dock=DockStyle.Fill;
        grid.Font=bodyFont;grid.AutoGenerateColumns=false;grid.AllowUserToAddRows=false;grid.AllowUserToDeleteRows=false;grid.AllowUserToResizeRows=false;
        grid.AllowUserToResizeColumns=false;grid.RowHeadersVisible=false;grid.MultiSelect=false;grid.SelectionMode=DataGridViewSelectionMode.FullRowSelect;
        grid.EditMode=DataGridViewEditMode.EditOnEnter;grid.BorderStyle=BorderStyle.None;grid.CellBorderStyle=DataGridViewCellBorderStyle.SingleHorizontal;
        grid.ColumnHeadersBorderStyle=DataGridViewHeaderBorderStyle.None;grid.EnableHeadersVisualStyles=false;grid.ScrollBars=ScrollBars.Vertical;
        grid.ColumnHeadersHeightSizeMode=DataGridViewColumnHeadersHeightSizeMode.DisableResizing;grid.ColumnHeadersHeight=P(32);grid.RowTemplate.Height=P(40);
        grid.DefaultCellStyle.Padding=new Padding(P(8),0,P(8),0);
        grid.ColumnHeadersDefaultCellStyle.Padding=new Padding(P(8),0,P(8),0);
        grid.Columns.Add(new DataGridViewCheckBoxColumn{Name="enabled",HeaderText="显示",Width=P(48),SortMode=DataGridViewColumnSortMode.NotSortable});
        grid.Columns["enabled"].HeaderCell.Style.Alignment=DataGridViewContentAlignment.MiddleCenter;
        grid.Columns.Add(new DataGridViewTextBoxColumn{Name="metric",HeaderText="指标 / 设备",ReadOnly=true,AutoSizeMode=DataGridViewAutoSizeColumnMode.None,Width=P(148),MinimumWidth=P(120),SortMode=DataGridViewColumnSortMode.NotSortable});
        grid.Columns["metric"].DefaultCellStyle.WrapMode=DataGridViewTriState.True;
        grid.Columns.Add(new DataGridViewTextBoxColumn{Name="label",HeaderText="横条简称",Width=P(96),MaxInputLength=24,SortMode=DataGridViewColumnSortMode.NotSortable});
        grid.Columns.Add(new DataGridViewTextBoxColumn{Name="precision",HeaderText="精度",Width=P(80),ReadOnly=true,SortMode=DataGridViewColumnSortMode.NotSortable});
        grid.Columns.Add(new DataGridViewTextBoxColumn{Name="value",HeaderText="显示效果",ReadOnly=true,Width=P(96),SortMode=DataGridViewColumnSortMode.NotSortable});
        grid.Columns["value"].DefaultCellStyle.Alignment=DataGridViewContentAlignment.MiddleRight;
        foreach(string name in new[]{"up","down"})grid.Columns.Add(new DataGridViewButtonColumn{Name=name,HeaderText=name=="up"?"排序":"",Text=name=="up"?"上移":"下移",UseColumnTextForButtonValue=true,Width=P(40),FlatStyle=FlatStyle.Flat,SortMode=DataGridViewColumnSortMode.NotSortable});
        grid.CurrentCellDirtyStateChanged+=delegate{if(grid.IsCurrentCellDirty&&(grid.CurrentCell is DataGridViewCheckBoxCell||grid.CurrentCell is DataGridViewComboBoxCell))grid.CommitEdit(DataGridViewDataErrorContexts.Commit);else{formError=null;UpdateStatus();}};
        grid.CellValueChanged+=GridValueChanged;
        grid.CellValidating+=delegate(object sender,DataGridViewCellValidatingEventArgs e){if(e.RowIndex<0||IsGroupRow(e.RowIndex)||grid.Columns[e.ColumnIndex].Name!="label")return;string label=Convert.ToString(e.FormattedValue);if(label.Length>24||label.Any(char.IsControl)){e.Cancel=true;ShowError("简称最多 24 个字符，不能包含换行或控制字符。");}};
        grid.CellBeginEdit+=delegate(object sender,DataGridViewCellCancelEventArgs e){if(IsGroupRow(e.RowIndex)){e.Cancel=true;return;}string id=grid.Rows[e.RowIndex].Tag as string;if(MetricCatalog.LiteIsUnsupported(id)&&grid.Columns[e.ColumnIndex].Name=="label")e.Cancel=true;};
        grid.CellContentClick+=delegate(object sender,DataGridViewCellEventArgs e){if(e.RowIndex<0||IsGroupRow(e.RowIndex))return;string name=grid.Columns[e.ColumnIndex].Name;if(name=="up"||name=="down")MoveMetric(grid.Rows[e.RowIndex].Tag as string,name=="up"?-1:1);};
        grid.CellClick+=delegate(object sender,DataGridViewCellEventArgs e){if(e.RowIndex>=0&&!IsGroupRow(e.RowIndex)&&grid.Columns[e.ColumnIndex].Name=="precision")OpenPrecision(e.RowIndex);};
        grid.SelectionChanged+=delegate{if(!updating)UpdateDetail();};
        grid.CurrentCellChanged+=delegate{if(!updating){EnsureMetricSelection();UpdateDetail();}};
        grid.SizeChanged+=delegate{if(initialized)UpdateGridColumnWidth();};
        grid.CellPainting+=PaintCell;
        grid.RowPostPaint+=PaintGroupRow;
        grid.CellMouseEnter+=delegate(object sender,DataGridViewCellEventArgs e){SetHoverRow(e.RowIndex);};
        grid.MouseLeave+=delegate{SetHoverRow(-1);};
        grid.EditingControlShowing+=delegate(object sender,DataGridViewEditingControlShowingEventArgs e){e.Control.BackColor=colors.Surface;e.Control.ForeColor=colors.Ink;e.Control.Font=bodyFont;};
        grid.KeyDown+=delegate(object sender,KeyEventArgs e){if(e.Alt&&(e.KeyCode==Keys.Up||e.KeyCode==Keys.Down)){MoveMetric(CurrentId,e.KeyCode==Keys.Up?-1:1);e.Handled=true;e.SuppressKeyPress=true;}};
    }

    private void PaintCell(object sender,DataGridViewCellPaintingEventArgs e)
    {
        if(e.ColumnIndex<0)return;string column=grid.Columns[e.ColumnIndex].Name;
        if(e.RowIndex<0)
        {
            if(column!="up")return;
            using(var brush=new SolidBrush(colors.Background))e.Graphics.FillRectangle(brush,e.CellBounds);
            TextRenderer.DrawText(e.Graphics,"排序",smallFont,e.CellBounds,colors.Muted,TextFormatFlags.NoPadding|TextFormatFlags.SingleLine|TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
            e.Handled=true;return;
        }
        if(IsGroupRow(e.RowIndex))
        {
            e.Handled=true;return;
        }
        var row=grid.Rows[e.RowIndex];string liteId=row.Tag as string;
        bool unsupported=MetricCatalog.LiteIsUnsupported(liteId);
        if(unsupported&&column=="value")
        {
            e.PaintBackground(e.ClipBounds,true);e.Paint(e.ClipBounds,DataGridViewPaintParts.Border);
            TextRenderer.DrawText(e.Graphics,"—",bodyFont,e.CellBounds,colors.Muted,
                TextFormatFlags.NoPadding|TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|TextFormatFlags.Right);
            e.Paint(e.ClipBounds,DataGridViewPaintParts.Focus);e.Handled=true;return;
        }
        if(column!="up"&&column!="down"&&column!="precision"&&column!="metric"&&column!="label"&&column!="enabled")return;
        e.PaintBackground(e.ClipBounds,true);e.Paint(e.ClipBounds,DataGridViewPaintParts.Border);
        var bounds=e.CellBounds;
        string activeId=MetricCatalog.IsLite(liteId)?ActiveIdForLite(liteId):liteId;
        if(column=="enabled")
        {
            bool on=!unsupported&&Convert.ToBoolean(e.Value??false);
            int size=P(16);
            var box=new Rectangle(bounds.X+(bounds.Width-size)/2,bounds.Y+(bounds.Height-size)/2,size,size);
            Ui.Check(e.Graphics,box,on,colors.Surface,unsupported?colors.Muted:colors.Action,unsupported?colors.Muted:colors.Line,colors.Muted,scale);
            e.Paint(e.ClipBounds,DataGridViewPaintParts.Focus);e.Handled=true;return;
        }
        if(column=="up"||column=="down")
        {
            int groupIndex,groupCount;bool grouped=GroupPosition(liteId,out groupIndex,out groupCount);
            int order=selectedIds.IndexOf(activeId);
            bool enabled=!unsupported&&(grouped?(column=="up"?groupIndex>0:groupIndex<groupCount-1):
                (column=="up"?order>0:order>=0&&order<selectedIds.Count-1));
            Ui.Icon(e.Graphics,column,enabled?colors.Ink:colors.Muted,bounds.X+(bounds.Width-P(18))/2,bounds.Y+(bounds.Height-P(18))/2,P(18));
        }
        else if(column=="precision")
        {
            int value=Convert.ToInt32(e.Value);bool duration=Find(activeId).Unit=="s";
            string text=unsupported?"—":duration?"时分秒":value<0?"自动":value==0?"整数":value+" 位";
            TextRenderer.DrawText(e.Graphics,text,bodyFont,new Rectangle(bounds.X+P(8),bounds.Y,bounds.Width-P(8)-P(24),bounds.Height),unsupported?colors.Muted:colors.Ink,TextFormatFlags.NoPadding|TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter);
            if(!duration&&!unsupported)Ui.Icon(e.Graphics,"down",colors.Muted,bounds.Right-P(24),bounds.Y+(bounds.Height-P(16))/2,P(16));
        }
        else if(column=="metric")
        {
            string[] lines=Convert.ToString(e.Value).Split('\n');
            int left=bounds.X+P(8),width=bounds.Width-P(16);
            Color titleColor=unsupported?colors.Muted:colors.Ink;
            if(lines.Length>1)
            {
                var title=new Rectangle(left,bounds.Y,width,P(24));
                TextRenderer.DrawText(e.Graphics,lines[0],bodyFont,title,titleColor,TextFormatFlags.NoPadding|TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
                TextRenderer.DrawText(e.Graphics,lines[1],smallFont,new Rectangle(left,bounds.Y+P(24),width,P(16)),colors.Muted,TextFormatFlags.NoPadding|TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
            }
            else TextRenderer.DrawText(e.Graphics,lines[0],bodyFont,new Rectangle(left,bounds.Y,width,bounds.Height),titleColor,TextFormatFlags.NoPadding|TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
        }
        else if(column=="label"&&unsupported)
        {
            TextRenderer.DrawText(e.Graphics,Convert.ToString(e.Value),bodyFont,new Rectangle(bounds.X+P(8),bounds.Y,bounds.Width-P(16),bounds.Height),colors.Muted,
                TextFormatFlags.NoPadding|TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
        }
        else
        {
            e.PaintContent(e.ClipBounds);
            // The edit affordance follows the current row instead of underlining every label cell.
            if(grid.CurrentRow!=null&&grid.CurrentRow.Index==e.RowIndex)
                using(var pen=new Pen(colors.Line))e.Graphics.DrawLine(pen,bounds.Left+P(8),bounds.Bottom-P(8),bounds.Right-P(8),bounds.Bottom-P(8));
        }
        e.Paint(e.ClipBounds,DataGridViewPaintParts.Focus);e.Handled=true;
    }

    private void PaintGroupRow(object sender,DataGridViewRowPostPaintEventArgs e)
    {
        if(colors==null||e.RowIndex<0||e.RowIndex>=grid.Rows.Count)return;
        var row=grid.Rows[e.RowIndex];
        var header=row.Tag as GroupHeaderInfo;
        if(header==null)return;
        var bounds=new Rectangle(0,e.RowBounds.Y,e.RowBounds.Width,e.RowBounds.Height);
        using(var brush=new SolidBrush(colors.Hover))e.Graphics.FillRectangle(brush,bounds);
        Color color=header.Group==OtherGroup?colors.Muted:colors.Ink;
        TextRenderer.DrawText(e.Graphics,GroupText(header.Group,header.Count),bodyFont,
            new Rectangle(bounds.X+P(8),bounds.Y,bounds.Width-P(16),bounds.Height),color,
            TextFormatFlags.NoPadding|TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
    }

    private void SetHoverRow(int index)
    {
        if(index==hoverRow)return;
        int old=hoverRow;hoverRow=index;
        ApplyHover(old);ApplyHover(index);
    }
    private void ApplyHover(int index)
    {
        if(colors==null||index<0||index>=grid.Rows.Count)return;
        var row=grid.Rows[index];
        if(IsGroupRow(row)){row.DefaultCellStyle.BackColor=colors.Hover;return;}
        row.DefaultCellStyle.BackColor=index==hoverRow&&!row.Selected?Ui.Blend(colors.Surface,colors.Hover,0.7f):Color.Empty;
    }
    private static void SelectChoice(ThemedComboBox box,string key)
    {for(int i=0;i<box.Items.Count;i++)if(((Choice)box.Items[i]).Key==key){box.SelectedIndex=i;return;}}
    private string CurrentId
    {
        get
        {
            var cell=grid.CurrentCell;
            var row=cell==null?null:cell.OwningRow;
            if(row==null||IsGroupRow(row))return null;
            string lite=row.Tag as string;
            return lite==null?null:ActiveIdForLite(lite);
        }
    }
    private string SelectedKey(ThemedComboBox box){return box.SelectedItem==null?"":((Choice)box.SelectedItem).Key;}
    private string ThemeChoice{get{return Themes[themeChoice.SelectedIndex];}}
    private string AccentChoice{get{return accentChoice.SelectedIndex==1?"Claude":"Apple";}}
    private MetricInfo Find(string id){MetricInfo item;return catalogue.TryGetValue(id,out item)?item:MetricCatalog.Unknown(id);}
    private IEnumerable<MetricInfo> Filtered()
    {
        IEnumerable<MetricInfo> items=scope.SelectedIndex==0?selectedIds.Select(Find):catalogue.Values.Where(m=>scope.SelectedIndex==2||commonIds.Contains(m.Id));
        string query=search.Text.Trim(),group=SelectedKey(groupFilter),device=SelectedKey(deviceFilter);
        return items.Where(m=>(group.Length==0||m.Group==group)&&(device.Length==0||m.DeviceId==device)&&
            (query.Length==0||(m.Name+" "+m.ShortName+" "+draft.StyleFor(m.Id).Label+" "+m.Device+" "+m.Unit).IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0));
    }
    private bool FinishEdit(){return grid.EndEdit();}
    private void RebuildGrid()
    {
        if(!initialized||updating||!FinishEdit())return;
        string selected=CurrentId;int oldIndex=grid.CurrentRow==null?0:grid.CurrentRow.Index;
        int top=grid.FirstDisplayedScrollingRowIndex;
        string topGroup=null,topId=null;
        if(top>=0&&top<grid.Rows.Count)
        {
            var topRow=grid.Rows[top];
            var topHeader=topRow.Tag as GroupHeaderInfo;
            if(topHeader!=null)topGroup=topHeader.Group;else topId=topRow.Tag as string;
        }
        bool grouped=IsGroupedView;
        var items=Filtered().ToArray();
        updating=true;grid.SuspendLayout();grid.Rows.Clear();hoverRow=-1;lastMetricRow=-1;
        if(grouped)
        {
            RefreshOtherRows();
            foreach(string group in GroupOrder)
            {
                List<string> rows;
                if(!groupRows.TryGetValue(group,out rows)||rows.Count==0)continue;
                AddGroupHeader(group,rows.Count);
                foreach(string id in rows)AddMetricRow(id);
            }
            if(otherRows.Count!=0)
            {
                AddGroupHeader(OtherGroup,otherRows.Count);
                foreach(string id in otherRows)AddMetricRow(id);
            }
        }
        else
        {
            foreach(var metric in items)AddMetricRow(metric.Id);
        }
        if(grid.Rows.Count!=0)
        {
            var chosen=RowForMetricId(selected);
            if(chosen==null)
            {
                int candidate=oldIndex;
                if(candidate<0||candidate>=grid.Rows.Count||IsGroupRow(candidate))
                {
                    int next=NextMetricRow(Math.Min(candidate,grid.Rows.Count-1),1);
                    candidate=next>=0?next:FirstMetricRow();
                }
                if(candidate>=0&&candidate<grid.Rows.Count&&!IsGroupRow(candidate))chosen=grid.Rows[candidate];
            }
            if(chosen==null)chosen=grid.Rows.Cast<DataGridViewRow>().FirstOrDefault(r=>!IsGroupRow(r));
            if(chosen!=null)
            {
                grid.CurrentCell=chosen.Cells["metric"];lastMetricRow=chosen.Index;
            }
            int restored=-1;
            if(topGroup!=null)
                foreach(DataGridViewRow row in grid.Rows)
                {
                    var header=row.Tag as GroupHeaderInfo;
                    if(header!=null&&header.Group==topGroup){restored=row.Index;break;}
                }
            else if(topId!=null)
            {
                var row=RowForMetricId(topId);
                if(row!=null)restored=row.Index;
            }
            if(restored<0&&top>=0)restored=Math.Min(top,grid.Rows.Count-1);
            if(restored>=0)grid.FirstDisplayedScrollingRowIndex=restored;
        }
        grid.ResumeLayout();updating=false;
        UpdateGridColumnWidth();
        emptyState.Visible=!grouped&&items.Length==0;
        emptyState.Text=items.Length==0&&selectedIds.Count==0
            ?"还没有显示指标\n勾选指标目录中的项目即可加入横条。"
            :"没有匹配的指标\n调整筛选条件后再试。";
        if(emptyState.Visible)emptyState.BringToFront();
        addResults.Enabled=items.Any(m=>!selectedIds.Contains(m.Id));removeResults.Enabled=items.Any(m=>selectedIds.Contains(m.Id));
        bool filtered=scope.SelectedIndex!=0||search.Text.Length!=0||SelectedKey(groupFilter).Length!=0||SelectedKey(deviceFilter).Length!=0;
        if(grouped)
        {
            int catalogueCount=0;foreach(string group in GroupOrder){List<string> rows;if(groupRows.TryGetValue(group,out rows))catalogueCount+=rows.Count;}
            resultCount.Text=catalogueCount+" 项目录 · 已勾选 "+selectedIds.Count+" 项"+
                (otherRows.Count==0?"":" · 另有 "+otherRows.Count+" 项旧配置")+" · 行内编辑简称和精度 · Alt+↑/↓ 排序";
        }
        else
            resultCount.Text=(filtered?"已显示 "+selectedIds.Count+" 项 · 当前列表 "+items.Length+" 项":"已显示 "+selectedIds.Count+" 项 · 行内编辑简称和精度")+" · Alt+↑/↓ 排序";
        ThemeGridScrollbars();
        UpdateDetail();
    }
    private void AddGroupHeader(string group,int count)
    {
        int index=grid.Rows.Add();var row=grid.Rows[index];
        row.Tag=new GroupHeaderInfo(group,count);row.Height=P(32);row.ReadOnly=true;
        row.DefaultCellStyle.BackColor=colors.Hover;row.DefaultCellStyle.SelectionBackColor=colors.Hover;
        row.DefaultCellStyle.ForeColor=colors.Ink;row.DefaultCellStyle.SelectionForeColor=colors.Ink;
        foreach(DataGridViewCell cell in row.Cells)cell.ReadOnly=true;
    }
    private void AddMetricRow(string id)
    {
        int index=grid.Rows.Add();var row=grid.Rows[index];row.Tag=id;row.Height=P(40);SyncRow(row,true);
    }
    private void SyncRow(DataGridViewRow row,bool styles)
    {
        string id=row.Tag as string;if(id==null)return;
        string active=MetricCatalog.IsLite(id)?ActiveIdForLite(id):id;
        bool unsupported=MetricCatalog.LiteIsUnsupported(id);
        bool isLite=MetricCatalog.IsLite(id);
        var item=Find(id);var live=Find(active);var style=draft.StyleFor(active);
        string name=id.StartsWith("lhm:",StringComparison.Ordinal)?item.ShortName+(item.Unit.Length==0?"":" · "+item.Unit):item.Name.Replace("（所选显卡）","").Replace("活动 Ethernet/Wi-Fi ","");
        string title=unsupported?name+"\n当前版本未接入":name+(item.Device.Length==0?"":"\n"+item.Device);
        if(Convert.ToString(row.Cells["metric"].Value)!=title)row.Cells["metric"].Value=title;
        string value=unsupported?"—":MetricCatalog.Format(live,style);
        if(Convert.ToString(row.Cells["value"].Value)!=value)row.Cells["value"].Value=value;
        row.Cells["metric"].ToolTipText=item.Name+"\n"+item.Device+"\n"+MetricCatalog.SourceOf(item)+"\n"+item.Status;
        row.Cells["value"].ToolTipText=unsupported?"当前版本未接入；保留行但不读取数值。":item.Status;
        if(styles)
        {
            bool on=isLite?IsLiteChecked(id):selectedIds.Contains(id);
            row.Cells["enabled"].Value=on;
            row.Cells["enabled"].ReadOnly=unsupported;
            row.Cells["label"].Value=style.Label.Length==0?item.ShortName:style.Label;
            row.Cells["label"].ToolTipText=unsupported?"当前版本未接入，名称不可编辑。":"直接修改；清空恢复默认："+item.ShortName;
            row.Cells["label"].ReadOnly=unsupported;
            row.Cells["precision"].Value=style.Decimals;
            row.Cells["precision"].ToolTipText=unsupported?"当前版本未接入。":item.Unit=="s"?"时长固定使用时分秒格式":"只影响显示精度，保留真实单位";
            row.DefaultCellStyle.ForeColor=Color.Empty;row.DefaultCellStyle.SelectionForeColor=Color.Empty;
        }
        int groupIndex,groupCount;bool grouped=GroupPosition(id,out groupIndex,out groupCount);
        int order=selectedIds.IndexOf(active);
        row.Cells["up"].ToolTipText=unsupported?"当前版本未接入。":grouped?(groupIndex>0?"在分组内上移一位":"已在分组首行"):order<0?"先勾选此指标，再调整顺序":"在完整横条顺序中上移一位";
        row.Cells["down"].ToolTipText=unsupported?"当前版本未接入。":grouped?(groupIndex<groupCount-1?"在分组内下移一位":"已在分组末行"):order<0?"先勾选此指标，再调整顺序":"在完整横条顺序中下移一位";
        bool canUp=!unsupported&&(grouped?groupIndex>0:order>0);
        bool canDown=!unsupported&&(grouped?groupIndex<groupCount-1:order>=0&&order<selectedIds.Count-1);
        row.Cells["up"].Style.ForeColor=canUp?colors.Ink:colors.Muted;
        row.Cells["down"].Style.ForeColor=canDown?colors.Ink:colors.Muted;
    }
    private void GridValueChanged(object sender,DataGridViewCellEventArgs e)
    {
        if(updating||e.RowIndex<0||e.ColumnIndex<0)return;
        var row=grid.Rows[e.RowIndex];if(IsGroupRow(row))return;
        string id=row.Tag as string;if(id==null)return;
        string column=grid.Columns[e.ColumnIndex].Name;
        if(column=="enabled")
        {
            if(MetricCatalog.LiteIsUnsupported(id))
            {
                updating=true;row.Cells[column].Value=false;updating=false;return;
            }
            bool enabled=Convert.ToBoolean(row.Cells[column].Value);
            if(MetricCatalog.IsLite(id))
            {
                string alias=MetricCatalog.LiteLegacyId(id);
                if(enabled){if(!selectedIds.Contains(id))selectedIds.Add(id);}
                else{selectedIds.Remove(id);if(alias.Length!=0)selectedIds.Remove(alias);}
            }
            else if(enabled){if(!selectedIds.Contains(id))selectedIds.Add(id);}
            else selectedIds.Remove(id);
            NormalizeSelectedOrder();
            BeginInvoke((Action)delegate{if(!IsDisposed){RebuildGrid();Changed();}});
        }
        else if(column=="label"||column=="precision")
        {
            if(MetricCatalog.LiteIsUnsupported(id))return;
            string active=MetricCatalog.IsLite(id)?ActiveIdForLite(id):id;
            var style=draft.StyleFor(active).Copy();
            if(column=="label"){style.Label=Convert.ToString(row.Cells[column].Value).Trim();if(style.Label==Find(id).ShortName)style.Label="";}
            else style.Decimals=Convert.ToInt32(row.Cells[column].Value);
            if(style.Label.Length==0&&style.Decimals==-1)draft.MetricStyles.Remove(active);else draft.MetricStyles[active]=style;
            updating=true;SyncRow(row,false);updating=false;Changed();UpdateDetail();
        }
    }
    private void MoveMetric(string id,int direction)
    {
        if(id==null||!FinishEdit())return;
        string lite=id;
        if(!MetricCatalog.IsLite(lite))
        {
            string mapped=MetricCatalog.LiteIdForLegacy(lite);
            if(mapped!=null)lite=mapped;
        }
        List<string> target=null;
        foreach(string group in GroupOrder)
        {
            List<string> rows;if(!groupRows.TryGetValue(group,out rows))continue;
            if(rows.Contains(lite)){target=rows;break;}
        }
        if(target==null&&otherRows.Contains(id))target=otherRows;
        if(target!=null)
        {
            int index=target.IndexOf(lite);if(index<0)index=target.IndexOf(id);
            int next=index+direction;
            if(index<0||next<0||next>=target.Count)return;
            string swap=target[index];target[index]=target[next];target[next]=swap;
            NormalizeSelectedOrder();RebuildGrid();
            var row=RowForMetricId(lite);if(row!=null)grid.CurrentCell=row.Cells["metric"];
            Changed();return;
        }
        int order=selectedIds.IndexOf(id),moved=order+direction;
        if(order<0||moved<0||moved>=selectedIds.Count)return;
        selectedIds.RemoveAt(order);selectedIds.Insert(moved,id);RebuildGrid();
        var selectedRow=RowForMetricId(id);if(selectedRow!=null)grid.CurrentCell=selectedRow.Cells["metric"];
        Changed();
    }
    private void OpenPrecision(int rowIndex)
    {
        if(rowIndex<0||rowIndex>=grid.Rows.Count||IsGroupRow(rowIndex))return;
        string id=grid.Rows[rowIndex].Tag as string;if(id==null||MetricCatalog.LiteIsUnsupported(id))return;
        string active=MetricCatalog.IsLite(id)?ActiveIdForLite(id):id;
        if(Find(active).Unit=="s")return;
        int current=Convert.ToInt32(grid.Rows[rowIndex].Cells["precision"].Value);
        var menu=new ChoicePopup(new[]{"自动","整数","1 位小数","2 位小数"},current<0?0:current+1);
        menu.Chosen+=delegate(int choice){grid.Rows[rowIndex].Cells["precision"].Value=choice-1;grid.Focus();};
        var rect=grid.GetCellDisplayRectangle(grid.Columns["precision"].Index,rowIndex,false);
        menu.ShowAt(grid.RectangleToScreen(rect),FindForm(),colors,scale,bodyFont);
    }
    private void ShowSelected(){scope.SelectedIndex=0;search.Text="";groupFilter.SelectedIndex=deviceFilter.SelectedIndex=0;RebuildGrid();}
    private void OpenAddMetrics()
    {
        if(!FinishEdit())return;
        using(var dialog=new AddMetricsDialog(this,colors,scale,bodyFont,smallFont,titleFont,catalogue.Values.ToArray(),draft,selectedIds,MetricCatalog.DefaultLiteIds()))
        {
            if(dialog.ShowDialog(this)!=DialogResult.OK)return;
            var ids=new List<string>(dialog.ChosenIds);
            if(dialog.PresetRequested)ids.AddRange(MetricCatalog.DefaultLiteIds());
            foreach(string id in ids)if(!selectedIds.Contains(id))selectedIds.Add(id);
            NormalizeSelectedOrder();
            if(pageChoice.SelectedIndex!=0)pageChoice.SelectedIndex=0;
            ShowSelected();Changed();
        }
    }
    private void ShowMoreMenu()
    {
        if(monitorMenu==null||monitorMenu.Items.Count==0)return;
        var items=new List<PopupMenu.Item>();
        foreach(ToolStripItem entry in monitorMenu.Items)
        {
            if(entry is ToolStripSeparator){items.Add(PopupMenu.Item.Line());continue;}
            var source=entry;
            items.Add(new PopupMenu.Item(source.Text,delegate{source.PerformClick();},false));
        }
        var popup=new PopupMenu(items);
        popup.ShowAt(more,this,colors,scale,bodyFont);
    }
    private void UpdateDetail()
    {
        resetStyle.Enabled=CurrentId!=null;
        if(!detailPanel.Visible)return;
        if(CurrentId==null){details.Text="选择一行查看指标详情。";return;}
        var item=Find(CurrentId);
        string text=item.Name+" · "+MetricCatalog.Format(item,draft.StyleFor(item.Id))+"\r\n设备："+(item.Device.Length==0?"系统":item.Device)+
            "\r\n来源："+MetricCatalog.SourceOf(item)+"\r\n状态："+item.Status+
            (MetricCatalog.LiteIsUnsupported(item.Id)?"\r\n接入：当前版本未接入；保留行，勾选框不可用。":"")+"\r\nID："+item.Id;
        if(details.Text==text)return;
        int scroll=(int)Native.SendMessage(details.Handle,0xCE,IntPtr.Zero,IntPtr.Zero);details.Text=text;
        Native.SendMessage(details.Handle,0xB6,IntPtr.Zero,new IntPtr(scroll));details.AccessibleDescription=text;
        ScrollToFit(details);
    }
    private void ScrollToFit(TextBox box)
    {
        if(colors==null)return;
        var size=TextRenderer.MeasureText(box.Text,box.Font,new Size(Math.Max(1,box.ClientSize.Width-2),int.MaxValue),
            TextFormatFlags.WordBreak|TextFormatFlags.TextBoxControl);
        var wanted=size.Height>box.ClientSize.Height-4?ScrollBars.Vertical:ScrollBars.None;
        if(box.ScrollBars!=wanted){box.ScrollBars=wanted;Native.SetWindowTheme(box.Handle,colors.Dark?"DarkMode_Explorer":null,null);}
    }
    private void SelectPage(int index)
    {
        if(index<0||index>=6)return;
        ShowPageAt(index);
    }
    private void ShowPage()
    {
        if(!initialized)return;
        // 隐藏的三项 pageChoice 仍供旧检查使用：0=监控项、1=横条、2=硬件。
        int legacy=pageChoice.SelectedIndex;
        ShowPageAt(legacy==1?1:legacy==2?4:2);
    }
    private void ShowPageAt(int index)
    {
        if(!initialized)return;
        if(!FinishEdit())return;
        var pages=new[]{mainPage,appearancePage,metricPage,thresholdPage,collectionPage,aboutPage};
        index=Math.Max(0,Math.Min(5,index));
        for(int i=0;i<pages.Length;i++){pages[i].Visible=i==index;if(i==index)pages[i].BringToFront();}
        for(int i=0;i<navItems.Length;i++)navItems[i].Selected=i==index;
        Arrange();
        if(index==1)RefreshPreview();
        if(index==3)RefreshThresholds();
    }
    public void UpdateMetrics(MetricInfo[] metrics,string message,bool isDiscovering)
    {
        lastMessage=message;discovering=isDiscovering;
        if(metrics!=null)
        {
            string definition=string.Join("|",metrics.Select(m=>m.Id+":"+m.Group+":"+m.DeviceId+":"+m.Unit));
            catalogue.Clear();
            foreach(var lite in MetricCatalog.LiteItems())catalogue[lite.Id]=lite;
            foreach(var legacy in MetricCatalog.Common())catalogue[legacy.Id]=legacy;
            foreach(var item in metrics)catalogue[item.Id]=item;
            if(definition!=lastDefinition)
            {
                lastDefinition=definition;RebuildChoices();RebuildGrid();UpdatePreview();
            }
            else
            {
                updating=true;foreach(DataGridViewRow row in grid.Rows){if(IsGroupRow(row))continue;SyncRow(row,false);}updating=false;
                UpdateDetail();
            }
        }
        if(initialized)RefreshPreview();
        UpdateStatus();
    }
    private void RebuildChoices()
    {
        string group=SelectedKey(groupFilter),device=SelectedKey(deviceFilter),gpuId=SelectedKey(gpu);
        groupFilter.Items.Clear();groupFilter.SelectedIndex=-1;groupFilter.Items.Add(new Choice("","全部分类"));
        foreach(string name in catalogue.Values.Select(m=>m.Group).Distinct())groupFilter.Items.Add(new Choice(name,name));
        SelectChoice(groupFilter,group);if(groupFilter.SelectedIndex<0)groupFilter.SelectedIndex=0;
        deviceFilter.Items.Clear();deviceFilter.SelectedIndex=-1;deviceFilter.Items.Add(new Choice("","全部设备"));
        foreach(var item in catalogue.Values.Where(m=>m.DeviceId.Length!=0).GroupBy(m=>m.DeviceId))deviceFilter.Items.Add(new Choice(item.Key,item.First().Device));
        SelectChoice(deviceFilter,device);if(deviceFilter.SelectedIndex<0)deviceFilter.SelectedIndex=0;
        gpu.Items.Clear();gpu.SelectedIndex=-1;gpu.Items.Add(new Choice("","自动选择"));
        foreach(var item in catalogue.Values.Where(m=>m.Group=="GPU"&&m.Id.StartsWith("lhm:",StringComparison.Ordinal)).GroupBy(m=>m.DeviceId))gpu.Items.Add(new Choice(item.Key,item.First().Device));
        SelectChoice(gpu,gpuId);if(gpu.SelectedIndex<0){gpu.Items.Add(new Choice(gpuId,"已保存显卡 · 暂不可用"));gpu.SelectedIndex=gpu.Items.Count-1;}
    }
    public void UpdatePermission(string message){permission.Text=message;permission.AccessibleDescription=message;ScrollToFit(permission);}
    private AppSettings CurrentDraft()
    {
        var next=draft.Copy();next.MetricIds=selectedIds.ToArray();next.Theme=ThemeChoice;next.Accent=AccentChoice;next.IntervalMs=Intervals[intervalChoice.SelectedIndex];
        var fontChoice=barFont.SelectedItem as Choice;next.BarFont=fontChoice==null||string.IsNullOrEmpty(fontChoice.Key)?"Segoe UI":fontChoice.Key;
        next.BarFontSize=BarSizes[Math.Max(0,Math.Min(BarSizes.Length-1,barSize.SelectedIndex))];next.BarFontBold=barWeight.SelectedIndex==1;
        next.AutoStart=autoStartChoice.SelectedIndex==1;next.ShowTrayIcon=trayIconChoice.SelectedIndex==1;
        next.TrayDoubleClick=trayDoubleChoice.SelectedIndex;next.ClickThrough=clickThroughChoice.SelectedIndex==1;
        next.Thresholds=draft.Thresholds.Where(p=>selectedIds.Contains(p.Key)).ToDictionary(p=>p.Key,p=>p.Value.Copy(),StringComparer.Ordinal);
        next.MonitorId=SelectedKey(monitor);next.GpuId=SelectedKey(gpu);return next;
    }
    private bool IsChanged()
    {
        var next=CurrentDraft();return next.Theme!=original.Theme||next.Accent!=original.Accent||next.BarFont!=original.BarFont||next.BarFontSize!=original.BarFontSize||next.BarFontBold!=original.BarFontBold||next.AutoStart!=original.AutoStart||next.ShowTrayIcon!=original.ShowTrayIcon||next.TrayDoubleClick!=original.TrayDoubleClick||next.ClickThrough!=original.ClickThrough||!SameThresholds(next.Thresholds,original.Thresholds)||next.MonitorId!=original.MonitorId||next.GpuId!=original.GpuId||next.IntervalMs!=original.IntervalMs||
            !next.MetricIds.SequenceEqual(original.MetricIds)||next.MetricStyles.Count!=original.MetricStyles.Count||next.MetricStyles.Any(p=>!original.MetricStyles.ContainsKey(p.Key)||p.Value.Label!=original.MetricStyles[p.Key].Label||p.Value.Decimals!=original.MetricStyles[p.Key].Decimals);
    }
    private static bool SameThresholds(Dictionary<string,MetricThreshold> a,Dictionary<string,MetricThreshold> b)
    {
        if(a==null||b==null)return a==b;
        if(a.Count!=b.Count)return false;
        foreach(var pair in a)
        {
            MetricThreshold other;
            if(!b.TryGetValue(pair.Key,out other)||pair.Value.Warn!=other.Warn||pair.Value.Crit!=other.Crit)return false;
        }
        return true;
    }
    private void ConfigureThresholdGrid()
    {
        thresholdGrid.AllowUserToAddRows=false;thresholdGrid.AllowUserToDeleteRows=false;thresholdGrid.AllowUserToResizeRows=false;
        thresholdGrid.RowHeadersVisible=false;thresholdGrid.MultiSelect=false;
        thresholdGrid.SelectionMode=DataGridViewSelectionMode.CellSelect;
        thresholdGrid.EditMode=DataGridViewEditMode.EditOnKeystrokeOrF2;
        thresholdGrid.BorderStyle=BorderStyle.None;thresholdGrid.CellBorderStyle=DataGridViewCellBorderStyle.SingleHorizontal;
        thresholdGrid.ColumnHeadersHeightSizeMode=DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
        thresholdGrid.ColumnHeadersHeight=P(32);thresholdGrid.RowTemplate.Height=P(40);
        thresholdGrid.AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.None;
        thresholdGrid.DefaultCellStyle.Padding=new Padding(P(8),0,P(8),0);
        thresholdGrid.ColumnHeadersDefaultCellStyle.Padding=new Padding(P(8),0,P(8),0);
        thresholdGrid.Columns.AddRange(new DataGridViewColumn[]{
            new DataGridViewTextBoxColumn{Name="thresholdMetric",HeaderText="指标",ReadOnly=true,AutoSizeMode=DataGridViewAutoSizeColumnMode.Fill,MinimumWidth=P(160),SortMode=DataGridViewColumnSortMode.NotSortable},
            new DataGridViewTextBoxColumn{Name="thresholdWarn",HeaderText="警告",Width=P(96),SortMode=DataGridViewColumnSortMode.NotSortable},
            new DataGridViewTextBoxColumn{Name="thresholdCrit",HeaderText="严重",Width=P(96),SortMode=DataGridViewColumnSortMode.NotSortable}
        });
    }
    private void RefreshThresholds()
    {
        if(colors==null)return;
        updating=true;
        try
        {
            thresholdGrid.Rows.Clear();
            foreach(string id in selectedIds)
            {
                var item=Find(id);
                if(item.Unit.Length==0)continue;
                MetricThreshold threshold;draft.Thresholds.TryGetValue(id,out threshold);
                int row=thresholdGrid.Rows.Add(item.Name+(item.Unit.Length==0?"":" ("+item.Unit+")"),
                    threshold==null?"—":ThresholdText(threshold.Warn),threshold==null?"—":ThresholdText(threshold.Crit));
                thresholdGrid.Rows[row].Tag=id;
            }
            thresholdGrid.ClearSelection();thresholdGrid.CurrentCell=null;
        }
        finally{updating=false;}
    }
    private static string ThresholdText(double value){return value>0?value.ToString("0.##"):"—";}
    private void ThresholdEdited(object sender,DataGridViewCellEventArgs e)
    {
        if(updating||e.RowIndex<0||e.ColumnIndex<1)return;
        string id=thresholdGrid.Rows[e.RowIndex].Tag as string;if(id==null)return;
        string column=thresholdGrid.Columns[e.ColumnIndex].Name;
        string text=Convert.ToString(thresholdGrid.Rows[e.RowIndex].Cells[e.ColumnIndex].Value).Trim();
        if(text=="—")text="";
        double value=0;
        if(text.Length!=0&&(!double.TryParse(text,out value)||value<0||value>1000000))
        {ShowError("阈值必须是 0 到 1000000 的数字；留空表示不启用。");RefreshThresholds();return;}
        MetricThreshold threshold;
        if(!draft.Thresholds.TryGetValue(id,out threshold)){threshold=new MetricThreshold();draft.Thresholds[id]=threshold;}
        if(column=="thresholdWarn")threshold.Warn=value;else threshold.Crit=value;
        if(threshold.Warn>0&&threshold.Crit>0&&threshold.Crit<=threshold.Warn)
        {ShowError("严重阈值必须大于警告阈值。");RefreshThresholds();return;}
        if(threshold.Warn<=0&&threshold.Crit<=0)draft.Thresholds.Remove(id);
        formError=null;Changed();
    }
    private void Changed(){formError=null;UpdatePreview();UpdateStatus();}
    private void UpdatePreview()
    {
        if(!initialized)return;
        layoutPreview.Text=selectedIds.Count==0?"请至少选择一项指标":previewLayout==null?"已显示 "+selectedIds.Count+" 项 · 按顺序自动换行":previewLayout(CurrentDraft());
        tips.SetToolTip(layoutPreview,layoutPreview.Text+"\n实际读数变长时，行数可能增加。");
        context.Text=SelectedKey(monitor).Replace(@"\\.\DISPLAY","显示器 ")+" · 顶部停靠 · "+selectedIds.Count+" 项";
        RefreshPreview();
    }
    private void RefreshPreview()
    {
        if(!initialized)return;
        var target=SelectedScreen();
        preview.SetData(CurrentDraft(),target,ScaleFor(target));
        previewCaption.Text=preview.RenderScale>0
            ?"按实际宽度缩放 "+(int)Math.Round(preview.RenderScale*100)+"%；显示当前读数。"
            :"选择指标后显示横条预览。";
        previewCaption.Top=PreviewCaptionTop();
    }
    private int PreviewCaptionTop()
    {
        int step=P(8);
        int rounded=((preview.Height+step-1)/step)*step;
        return preview.Top+rounded+P(8);
    }
    private Screen SelectedScreen()
    {
        string key=SelectedKey(monitor);
        foreach(var item in Screen.AllScreens)if(item.DeviceName==key)return item;
        return Screen.AllScreens.FirstOrDefault(s=>s.Primary)??Screen.AllScreens.FirstOrDefault();
    }
    private float ScaleFor(Screen target)
    {
        if(target==null)return scale;
        float known;
        if(screenScales.TryGetValue(target.DeviceName,out known))return known;
        using(var probe=new Form{StartPosition=FormStartPosition.Manual,Location=target.Bounds.Location,Size=new Size(1,1),AutoScaleMode=AutoScaleMode.None,ShowInTaskbar=false,FormBorderStyle=FormBorderStyle.None})
            known=Native.GetDpiForWindow(probe.Handle)/96f;
        screenScales[target.DeviceName]=known;
        return known;
    }
    private void UpdateStatus()
    {
        if(!initialized)return;
        discover.Enabled=!discovering;discover.Text=discovering?"正在发现…":"刷新设备与指标";
        discoveryStatus.Text=discovering?"正在发现设备与传感器…":"指标库 "+catalogue.Count+" 项。连接设备后可在此刷新。";
        bool changed=IsChanged()||grid.IsCurrentCellDirty;applyButton.Enabled=changed&&selectedIds.Count!=0;done.Enabled=selectedIds.Count!=0;
        string label=formError??(changed?"有未应用的更改":"已应用");
        status.Text="● "+label;
        status.ForeColor=formError!=null?colors.Warning:changed?colors.Accent:colors.Muted;
        status.AccessibleDescription=formError??lastMessage;tips.SetToolTip(status,formError??lastMessage);
    }
    private void ShowError(string message){formError=message;UpdateStatus();}
    private void Save(bool close)
    {
        if(!FinishEdit())return;var next=CurrentDraft();
        try
        {
            next.Validate();if(monitor.SelectedItem==null)throw new ArgumentException("请选择已连接的显示器。");
            if(IsChanged()){apply(next);original=next.Copy();draft=next.Copy();}
        }
        catch(ArgumentException error){ShowError(error.Message);return;}
        catch(IOException error){ShowError("无法保存："+error.Message);return;}
        catch(UnauthorizedAccessException error){ShowError("无法写入设置："+error.Message);return;}
        catch(System.ComponentModel.Win32Exception error){ShowError("无法应用："+error.Message);return;}
        catch(InvalidOperationException error){ShowError("无法应用："+error.Message);return;}
        formError=null;UpdateStatus();if(close)Close();
    }
    private void ApplyPalette()
    {
        colors=Palette.For(ThemeChoice,AccentChoice);BackColor=colors.Background;ForeColor=colors.Ink;ApplyColors(this);
        preview.Colors=colors;preview.Invalidate();
        foreach(var control in new Control[]{sidebar,content,pageHost,mainPage,metricPage,appearancePage,thresholdPage,collectionPage,aboutPage,summary,detailPanel,gridHost})control.BackColor=colors.Background;
        actionBar.BackColor=colors.Surface;
        foreach(Control control in actionBar.Controls){control.BackColor=colors.Surface;if(control is Label)control.ForeColor=colors.Muted;else control.ForeColor=colors.Ink;}
        searchFrame.BackColor=colors.Surface;search.BackColor=colors.Surface;search.ForeColor=colors.Ink;
        searchHint.BackColor=colors.Surface;searchHint.ForeColor=colors.Muted;
        grid.BackgroundColor=colors.Surface;grid.GridColor=Ui.Blend(colors.Line,colors.Surface,0.35f);
        grid.DefaultCellStyle.BackColor=colors.Surface;grid.DefaultCellStyle.ForeColor=colors.Ink;
        grid.DefaultCellStyle.SelectionBackColor=colors.Hover;grid.DefaultCellStyle.SelectionForeColor=colors.Ink;
        grid.ColumnHeadersDefaultCellStyle.BackColor=colors.Background;grid.ColumnHeadersDefaultCellStyle.ForeColor=colors.Muted;
        grid.ColumnHeadersDefaultCellStyle.Font=smallFont;grid.ColumnHeadersDefaultCellStyle.SelectionBackColor=colors.Background;
        thresholdGrid.BackgroundColor=colors.Surface;thresholdGrid.GridColor=Ui.Blend(colors.Line,colors.Surface,0.55f);
        thresholdGrid.DefaultCellStyle.BackColor=colors.Surface;thresholdGrid.DefaultCellStyle.ForeColor=colors.Ink;
        thresholdGrid.DefaultCellStyle.SelectionBackColor=colors.Hover;thresholdGrid.DefaultCellStyle.SelectionForeColor=colors.Ink;
        thresholdGrid.ColumnHeadersDefaultCellStyle.BackColor=colors.Background;thresholdGrid.ColumnHeadersDefaultCellStyle.ForeColor=colors.Muted;
        thresholdGrid.ColumnHeadersDefaultCellStyle.Font=smallFont;thresholdGrid.ColumnHeadersDefaultCellStyle.SelectionBackColor=colors.Background;
        thresholdGrid.EnableHeadersVisualStyles=false;Ui.ThemeScrollbars(thresholdGrid,colors.Dark);
        emptyState.BackColor=colors.Surface;emptyState.ForeColor=colors.Muted;
        details.BackColor=colors.Background;details.ForeColor=colors.Ink;
        permission.BackColor=colors.Background;permission.ForeColor=colors.Ink;
        hoverRow=-1;
        foreach(DataGridViewRow row in grid.Rows)
        {
            row.DefaultCellStyle.BackColor=Color.Empty;
            if(IsGroupRow(row))
            {
                row.DefaultCellStyle.BackColor=colors.Hover;row.DefaultCellStyle.SelectionBackColor=colors.Hover;
                row.DefaultCellStyle.ForeColor=colors.Ink;row.DefaultCellStyle.SelectionForeColor=colors.Ink;
            }
        }
        // Read-only text uses the native scrollbar; ask uxtheme for the dark variant instead of leaving a white bar in dark mode.
        foreach(var box in new[]{details,permission})Native.SetWindowTheme(box.Handle,colors.Dark?"DarkMode_Explorer":null,null);
        Ui.ThemeScrollbars(grid,colors.Dark);
        status.ForeColor=colors.Muted;
        UpdateStatus();Invalidate(true);
    }
    private void ApplyColors(Control parent)
    {
        foreach(Control control in parent.Controls)
        {
            control.BackColor=colors.Background;control.ForeColor=control is Label&&control.Font==smallFont?colors.Muted:colors.Ink;
            var button=control as ActionButton;if(button!=null)button.Colors=colors;
            var segment=control as SegmentedChoice;if(segment!=null)segment.Colors=colors;
            var nav=control as NavItem;if(nav!=null)nav.Colors=colors;
            ApplyColors(control);
        }
    }
    private void DragWindow(object sender,MouseEventArgs e)
    {if(e.Button!=MouseButtons.Left)return;Native.ReleaseCapture();Native.SendMessage(Handle,0xA1,new IntPtr(2),IntPtr.Zero);}
    protected override void OnShown(EventArgs e){base.OnShown(e);UpdateGridColumnWidth();}
    protected override void WndProc(ref Message message)
    {if(message.Msg==0x1A&&colors!=null&&themeChoice.SelectedIndex==2)ApplyPalette();base.WndProc(ref message);}
    protected override void Dispose(bool disposing)
    {base.Dispose(disposing);if(disposing){tips.Dispose();bodyFont.Dispose();smallFont.Dispose();navFont.Dispose();titleFont.Dispose();}}
    private sealed class Choice
    {public readonly string Key,Caption;public Choice(string key,string caption){Key=key;Caption=caption;}public override string ToString(){return Caption;}}
}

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
        if(selected)Ui.Fill(g,Colors.Hover,bounds,8*ScaleFactor);
        else if(hover.Value>0)Ui.Fill(g,Ui.Blend(BackColor,Colors.Hover,hover.Value*0.6f),bounds,8*ScaleFactor);
        Ui.Icon(g,Glyph??"chart",selected?Colors.Accent:Colors.Muted,16*ScaleFactor,(Height-18*ScaleFactor)/2f,18*ScaleFactor);
        var textRect=new Rectangle((int)Math.Round(48*ScaleFactor),0,Width-(int)Math.Round(56*ScaleFactor),Height);
        TextRenderer.DrawText(g,Text,Font,textRect,selected?Colors.Ink:Colors.Muted,
            TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPadding);
        if(Focused&&ShowFocusCues)Ui.Focus(g,ClientRectangle,Colors.Accent,ScaleFactor);
    }
    protected override void Dispose(bool disposing){if(disposing)hover.Dispose();base.Dispose(disposing);}
}

// Modal picker for the visible "添加指标" entry. It only appends to the draft order; saving stays in SettingsForm.
internal sealed class AddMetricsDialog : Form
{
    private readonly Palette colors;
    private readonly float scale;
    private readonly Font bodyFont,smallFont;
    private readonly MetricInfo[] metrics;
    private readonly MetricInfo[] liteMetrics;
    private readonly string[] presetIds;
    private readonly AppSettings draft;
    private readonly HashSet<string> selected;
    private readonly List<string> chosen=new List<string>();
    private readonly List<MetricInfo> visible=new List<MetricInfo>();
    private readonly DataGridView grid=new DataGridView();
    private readonly TextBox search=new TextBox();
    private readonly SegmentedChoice rangeChoice=new SegmentedChoice(new[]{"常用目录","高级原始"});
    private readonly Label searchHint,empty,countLabel;
    private readonly Panel searchFrame=new Panel(),listHost=new Panel(),footer=new Panel();
    private readonly ActionButton cancel=new ActionButton(),add=new ActionButton(),preset=new ActionButton();
    private bool updating;
    private int hoverRow=-1;
    public bool PresetRequested {get;set;}
    public string[] ChosenIds {get{return chosen.ToArray();}}

    public AddMetricsDialog(Form owner,Palette colors,float scale,Font body,Font small,Font title,
        MetricInfo[] metrics,AppSettings draft,IEnumerable<string> selectedIds,string[] presetIds)
    {
        this.colors=colors;this.scale=scale;bodyFont=body;smallFont=small;this.draft=draft;this.presetIds=presetIds??new string[0];
        selected=new HashSet<string>(selectedIds??new string[0],StringComparer.Ordinal);
        var allMetrics=metrics??new MetricInfo[0];
        var liteById=new Dictionary<string,MetricInfo>(StringComparer.Ordinal);
        foreach(var metric in allMetrics)if(MetricCatalog.IsLite(metric.Id))liteById[metric.Id]=metric;
        liteMetrics=MetricCatalog.LiteItems().Where(m=>!selected.Contains(m.Id)).Select(m=>{
            MetricInfo live;return liteById.TryGetValue(m.Id,out live)?live:m;
        }).ToArray();
        this.metrics=allMetrics.Where(m=>!selected.Contains(m.Id)&&!MetricCatalog.IsLite(m.Id)).
            OrderBy(m=>m.Group,StringComparer.CurrentCulture).ThenBy(m=>m.Name,StringComparer.CurrentCulture).ToArray();
        FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.Manual;ShowInTaskbar=false;TopMost=true;DoubleBuffered=true;KeyPreview=true;
        AutoScaleMode=AutoScaleMode.None;Font=body;BackColor=colors.Background;ForeColor=colors.Ink;
        Size=new Size(P(640),P(600));
        var area=owner==null?Screen.PrimaryScreen.WorkingArea:Screen.FromControl(owner).WorkingArea;
        int left=owner==null?area.Left+(area.Width-Width)/2:owner.Left+(owner.Width-Width)/2;
        int top=owner==null?area.Top+(area.Height-Height)/2:owner.Top+(owner.Height-Height)/2;
        left=Math.Min(Math.Max(left,area.Left),Math.Max(area.Left,area.Right-Width));
        top=Math.Min(Math.Max(top,area.Top),Math.Max(area.Top,area.Bottom-Height));
        Location=new Point(left,top);
        int round=2;Native.DwmSetWindowAttribute(Handle,33,ref round,sizeof(int));

        var heading=LabelAt(this,"添加指标",24,24,592,32,title);
        heading.Name="addMetricTitle";heading.BackColor=colors.Background;heading.ForeColor=colors.Ink;
        heading.MouseDown+=DragDialog;
        var description=LabelAt(this,"默认显示 LiteMonitor 监控目录；高级可查看原始传感器。",24,56,592,16,smallFont);
        description.Name="addMetricDescription";description.BackColor=colors.Background;description.ForeColor=colors.Muted;

        searchFrame.SetBounds(P(24),P(88),P(400),P(40));searchFrame.BackColor=colors.Surface;Controls.Add(searchFrame);
        searchFrame.Paint+=delegate(object sender,PaintEventArgs e){
            var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
            var r=new RectangleF(0,0,searchFrame.Width-1,searchFrame.Height-1);
            Ui.Lift(g,r,P(8),12);Ui.Fill(g,colors.Surface,r,P(8));
            if(search.Focused)
            {
                using(var glow=new Pen(Color.FromArgb(36,colors.Accent),P(4)))using(var path=Ui.Round(r,P(8)))g.DrawPath(glow,path);
                using(var path=Ui.Round(new RectangleF(1,1,r.Width-2,r.Height-2),P(8)))using(var pen=new Pen(colors.Accent,1.5f))g.DrawPath(pen,path);
            }
            else using(var path=Ui.Round(r,P(8)))using(var pen=new Pen(colors.Line,1f))g.DrawPath(pen,path);
            using(var pen=new Pen(colors.Muted,1.4f))
            {
                pen.StartCap=pen.EndCap=LineCap.Round;
                g.DrawEllipse(pen,P(16),P(12),P(16),P(16));g.DrawLine(pen,P(28),P(24),P(32),P(28));
            }
            searchFrame.BackColor=colors.Surface;
        };
        search.Name="addMetricSearch";search.AccessibleName="搜索要添加的指标";search.BorderStyle=BorderStyle.None;
        search.Font=bodyFont;search.BackColor=colors.Surface;search.ForeColor=colors.Ink;search.SetBounds(P(40),P(8),P(344),P(24));searchFrame.Controls.Add(search);
        searchHint=LabelAt(searchFrame,"搜索指标、设备或分类",40,8,344,24,bodyFont);
        searchHint.Cursor=Cursors.IBeam;searchHint.BackColor=colors.Surface;searchHint.ForeColor=colors.Muted;
        searchHint.Click+=delegate{search.Focus();};searchFrame.Click+=delegate{search.Focus();};
        search.GotFocus+=delegate{searchFrame.Invalidate();searchHint.Visible=search.Text.Length==0;};
        search.LostFocus+=delegate{searchFrame.Invalidate();searchHint.Visible=search.Text.Length==0;};
        search.TextChanged+=delegate{searchHint.Visible=search.Text.Length==0;if(!updating)Rebuild();};
        rangeChoice.Name="addMetricRange";rangeChoice.AccessibleName="指标目录范围";rangeChoice.Font=bodyFont;
        rangeChoice.ScaleFactor=scale;rangeChoice.Colors=colors;rangeChoice.SetBounds(P(440),P(88),P(176),P(40));
        rangeChoice.SelectedIndex=0;Controls.Add(rangeChoice);
        rangeChoice.SelectedIndexChanged+=delegate{if(!updating)Rebuild();};

        listHost.SetBounds(P(24),P(144),P(592),P(392));listHost.BackColor=colors.Surface;Controls.Add(listHost);
        listHost.Paint+=delegate(object sender,PaintEventArgs e){using(var pen=new Pen(Ui.Blend(colors.Line,colors.Surface,0.25f),1f))e.Graphics.DrawLine(pen,0,0,listHost.Width,0);};
        ConfigureGrid();listHost.Controls.Add(grid);
        empty=new Label();empty.Name="addMetricEmpty";empty.Font=bodyFont;empty.TextAlign=ContentAlignment.MiddleCenter;empty.Dock=DockStyle.Fill;
        empty.BackColor=colors.Surface;empty.ForeColor=colors.Muted;empty.Visible=false;listHost.Controls.Add(empty);

        footer.SetBounds(0,P(536),P(640),P(64));footer.BackColor=colors.Surface;Controls.Add(footer);
        footer.Paint+=delegate(object sender,PaintEventArgs e){using(var pen=new Pen(Ui.Blend(colors.Line,colors.Background,0.35f),1f))e.Graphics.DrawLine(pen,0,0,footer.Width,0);};
        ButtonAt(footer,preset,"addEverydayQuick","添加默认指标",24,16,160);preset.AccessibleDescription="追加 LiteMonitor 默认可见指标；保留现有指标。";
        preset.Click+=delegate{if(!AnyPresetMissing())return;PresetRequested=true;DialogResult=DialogResult.OK;Close();};
        countLabel=LabelAt(footer,"已选 0 项",200,24,216,16,smallFont);countLabel.Name="addMetricCount";countLabel.ForeColor=colors.Muted;
        ButtonAt(footer,cancel,"addCancel","取消",432,16,80);cancel.Quiet=true;cancel.Click+=delegate{DialogResult=DialogResult.Cancel;Close();};
        ButtonAt(footer,add,"addSelected","添加所选",520,16,96);add.Primary=true;add.Click+=delegate{if(chosen.Count==0)return;DialogResult=DialogResult.OK;Close();};
        add.Enabled=false;preset.Enabled=AnyPresetMissing();
        CancelButton=cancel;
        ApplyTheme();
        Rebuild();
    }

    private int P(float value){return (int)Math.Round(value*scale);}
    private Label LabelAt(Control parent,string text,int x,int y,int w,int h,Font font)
    {var label=new Label();label.Text=text;label.Font=font;label.AutoEllipsis=true;label.TextAlign=ContentAlignment.MiddleLeft;label.SetBounds(P(x),P(y),P(w),P(h));parent.Controls.Add(label);return label;}
    private void ButtonAt(Control parent,ActionButton button,string name,string text,int x,int y,int width)
    {button.Name=name;button.Text=text;button.AccessibleName=text;button.Font=bodyFont;button.ScaleFactor=scale;button.SetBounds(P(x),P(y),P(width),P(32));parent.Controls.Add(button);}
    private void DragDialog(object sender,MouseEventArgs e)
    {if(e.Button!=MouseButtons.Left)return;Native.ReleaseCapture();Native.SendMessage(Handle,0xA1,new IntPtr(2),IntPtr.Zero);}

    private void ConfigureGrid()
    {
        grid.Name="addMetricGrid";grid.AccessibleName="尚未选中的指标，勾选后添加";grid.Dock=DockStyle.Fill;
        grid.Font=bodyFont;grid.AutoGenerateColumns=false;grid.AllowUserToAddRows=false;grid.AllowUserToDeleteRows=false;grid.AllowUserToResizeRows=false;
        grid.AllowUserToResizeColumns=false;grid.RowHeadersVisible=false;grid.MultiSelect=false;grid.SelectionMode=DataGridViewSelectionMode.FullRowSelect;
        grid.EditMode=DataGridViewEditMode.EditProgrammatically;grid.BorderStyle=BorderStyle.None;grid.CellBorderStyle=DataGridViewCellBorderStyle.SingleHorizontal;
        grid.ColumnHeadersBorderStyle=DataGridViewHeaderBorderStyle.None;grid.EnableHeadersVisualStyles=false;grid.ScrollBars=ScrollBars.Vertical;
        grid.ColumnHeadersHeightSizeMode=DataGridViewColumnHeadersHeightSizeMode.DisableResizing;grid.ColumnHeadersHeight=P(32);grid.RowTemplate.Height=P(40);
        grid.DefaultCellStyle.Padding=new Padding(P(8),0,P(8),0);
        grid.ColumnHeadersDefaultCellStyle.Padding=new Padding(P(8),0,P(8),0);
        grid.Columns.Add(new DataGridViewTextBoxColumn{Name="pick",HeaderText="",Width=P(40),ReadOnly=true,SortMode=DataGridViewColumnSortMode.NotSortable});
        grid.Columns.Add(new DataGridViewTextBoxColumn{Name="name",HeaderText="指标",ReadOnly=true,AutoSizeMode=DataGridViewAutoSizeColumnMode.Fill,MinimumWidth=P(144),SortMode=DataGridViewColumnSortMode.NotSortable});
        grid.Columns.Add(new DataGridViewTextBoxColumn{Name="device",HeaderText="设备",ReadOnly=true,Width=P(144),SortMode=DataGridViewColumnSortMode.NotSortable});
        grid.Columns.Add(new DataGridViewTextBoxColumn{Name="group",HeaderText="分类",ReadOnly=true,Width=P(80),SortMode=DataGridViewColumnSortMode.NotSortable});
        grid.Columns.Add(new DataGridViewTextBoxColumn{Name="unit",HeaderText="单位",ReadOnly=true,Width=P(64),SortMode=DataGridViewColumnSortMode.NotSortable});
        grid.CellPainting+=PaintCell;
        grid.CellClick+=delegate(object sender,DataGridViewCellEventArgs e){if(e.RowIndex<0||grid.Columns[e.ColumnIndex].Name!="pick")return;var cell=grid.Rows[e.RowIndex].Cells["pick"];cell.Value=!(Convert.ToBoolean(cell.Value??false));};
        grid.CellValueChanged+=delegate(object sender,DataGridViewCellEventArgs e){
            if(updating||e.RowIndex<0||e.ColumnIndex<0||grid.Columns[e.ColumnIndex].Name!="pick")return;
            string id=(string)grid.Rows[e.RowIndex].Tag;if(id==null)return;
            if(Convert.ToBoolean(grid.Rows[e.RowIndex].Cells["pick"].Value)){if(!chosen.Contains(id))chosen.Add(id);}else chosen.Remove(id);
            AddState();
        };
        grid.CellMouseEnter+=delegate(object sender,DataGridViewCellEventArgs e){SetHoverRow(e.RowIndex);};
        grid.MouseLeave+=delegate{SetHoverRow(-1);};
        grid.KeyDown+=delegate(object sender,KeyEventArgs e){if(e.KeyCode==Keys.Space&&grid.CurrentRow!=null){var cell=grid.CurrentRow.Cells["pick"];cell.Value=!(Convert.ToBoolean(cell.Value??false));e.Handled=true;e.SuppressKeyPress=true;}};
    }
    private void PaintCell(object sender,DataGridViewCellPaintingEventArgs e)
    {
        if(e.ColumnIndex<0||e.RowIndex<0)return;
        string column=grid.Columns[e.ColumnIndex].Name;
        e.PaintBackground(e.ClipBounds,true);e.Paint(e.ClipBounds,DataGridViewPaintParts.Border);
        var bounds=e.CellBounds;var row=grid.Rows[e.RowIndex];MetricInfo item;
        catalogueLookup.TryGetValue((string)row.Tag,out item);
        if(column=="pick")
        {
            bool on=Convert.ToBoolean(e.Value??false);int size=P(16);
            var box=new Rectangle(bounds.X+(bounds.Width-size)/2,bounds.Y+(bounds.Height-size)/2,size,size);
            Ui.Check(e.Graphics,box,on,colors.Surface,colors.Action,colors.Line,colors.Muted,scale);
        }
        else if(item!=null)
        {
            string text=column=="name"?DisplayName(item):column=="device"?(item.Device.Length==0?"系统":item.Device):column=="group"?item.Group:item.Unit.Length==0?"—":item.Unit;
            var font=column=="name"?bodyFont:smallFont;var color=column=="name"?colors.Ink:colors.Muted;
            TextRenderer.DrawText(e.Graphics,text,font,new Rectangle(bounds.X+P(8),bounds.Y,bounds.Width-P(16),bounds.Height),color,
                TextFormatFlags.NoPadding|TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
        }
        e.Paint(e.ClipBounds,DataGridViewPaintParts.Focus);e.Handled=true;
    }
    private readonly Dictionary<string,MetricInfo> catalogueLookup=new Dictionary<string,MetricInfo>(StringComparer.Ordinal);
    private string DisplayName(MetricInfo item)
    {
        string label=MetricCatalog.DisplayName(item,draft.StyleFor(item.Id));
        string text=item.Name.Length==0?label:item.Name;
        return text.Length==0?item.Id:text;
    }
    private void SetHoverRow(int index)
    {
        if(index==hoverRow)return;
        int old=hoverRow;hoverRow=index;ApplyHover(old);ApplyHover(index);
    }
    private void ApplyHover(int index)
    {
        if(index<0||index>=grid.Rows.Count)return;
        var row=grid.Rows[index];
        row.DefaultCellStyle.BackColor=index==hoverRow&&!row.Selected?Ui.Blend(colors.Surface,colors.Hover,0.7f):Color.Empty;
    }
    private bool AnyPresetMissing(){return presetIds.Any(id=>!selected.Contains(id));}
    private void Rebuild()
    {
        if(updating)return;
        string query=search.Text.Trim();
        visible.Clear();
        var source=rangeChoice.SelectedIndex==0?liteMetrics:metrics;
        foreach(var item in source)
        {
            if(query.Length!=0&&(item.Name+" "+item.ShortName+" "+item.Device+" "+item.Group+" "+item.Unit+" "+item.Id).IndexOf(query,StringComparison.OrdinalIgnoreCase)<0)continue;
            visible.Add(item);
        }
        updating=true;grid.SuspendLayout();grid.Rows.Clear();hoverRow=-1;catalogueLookup.Clear();
        foreach(var item in visible)
        {
            catalogueLookup[item.Id]=item;
            int index=grid.Rows.Add();var row=grid.Rows[index];row.Tag=item.Id;
            row.Cells["pick"].Value=chosen.Contains(item.Id);
            row.Cells["name"].Value=DisplayName(item);
            row.Cells["device"].Value=item.Device.Length==0?"系统":item.Device;
            row.Cells["group"].Value=item.Group;
            row.Cells["unit"].Value=item.Unit.Length==0?"—":item.Unit;
        }
        grid.ResumeLayout();updating=false;
        empty.Visible=visible.Count==0;
        empty.Text=query.Length!=0?"没有匹配的指标":rangeChoice.SelectedIndex==0?
            (liteMetrics.Length==0?"默认目录已全部添加。":"没有可添加的指标"):
            (metrics.Length==0?"没有可添加的原始传感器。":"没有可添加的指标");
        if(empty.Visible)empty.BringToFront();
        AddState();
    }
    private void AddState()
    {
        countLabel.Text="已选 "+chosen.Count+" 项";
        add.Enabled=chosen.Count>0;
        preset.Enabled=AnyPresetMissing();
    }
    private void ApplyTheme()
    {
        foreach(Control control in new Control[]{searchFrame,listHost,footer})control.BackColor=colors.Surface;
        foreach(Control control in footer.Controls){control.BackColor=colors.Surface;control.ForeColor=control is Label?colors.Muted:colors.Ink;}
        foreach(var button in new[]{cancel,add,preset}){button.Colors=colors;button.ScaleFactor=scale;button.Font=bodyFont;}
        rangeChoice.Colors=colors;rangeChoice.ScaleFactor=scale;rangeChoice.Font=bodyFont;rangeChoice.BackColor=colors.Background;
        search.BackColor=colors.Surface;search.ForeColor=colors.Ink;search.Font=bodyFont;
        searchHint.BackColor=colors.Surface;searchHint.ForeColor=colors.Muted;searchHint.Font=bodyFont;
        grid.BackgroundColor=colors.Surface;grid.GridColor=Ui.Blend(colors.Line,colors.Surface,0.35f);
        grid.DefaultCellStyle.BackColor=colors.Surface;grid.DefaultCellStyle.ForeColor=colors.Ink;
        grid.DefaultCellStyle.SelectionBackColor=colors.Hover;grid.DefaultCellStyle.SelectionForeColor=colors.Ink;
        grid.ColumnHeadersDefaultCellStyle.BackColor=colors.Background;grid.ColumnHeadersDefaultCellStyle.ForeColor=colors.Muted;
        grid.ColumnHeadersDefaultCellStyle.Font=smallFont;grid.ColumnHeadersDefaultCellStyle.SelectionBackColor=colors.Background;
        empty.BackColor=colors.Surface;empty.ForeColor=colors.Muted;
        countLabel.ForeColor=colors.Muted;
        Ui.ThemeScrollbars(grid,colors.Dark);
        Invalidate(true);
    }
    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        // The native list scrollbar only exists after the first layout, so ask uxtheme again here.
        Ui.ThemeScrollbars(grid,colors.Dark);
        search.Focus();
    }
}
