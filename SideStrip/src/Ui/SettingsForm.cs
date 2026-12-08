using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

internal sealed partial class SettingsForm : Form
{
    private static readonly string[] Themes = { "Light", "Dark", "System" };
    private static readonly int[] Intervals = { 500, 1000, 2000, 5000 };
    private static readonly string[] Everyday = { "cpu.usage", "cpu.temperature", "gpu.usage", "gpu.temperature", "memory.used", "network.download", "network.upload" };
    private static readonly string[] GroupOrder = { "DASH", "CPU", "GPU", "HOST", "BAT", "DISK", "NET", "DATA" };
    private const string OtherGroup = "OTHER";
    private static readonly Dictionary<string, string> GroupTitles = new Dictionary<string, string>(StringComparer.Ordinal) {
        { "DASH", "系统信息" }, { "CPU", "处理器" }, { "GPU", "显卡" }, { "HOST", "主机" },
        { "BAT", "电池" }, { "DISK", "磁盘" }, { "NET", "网络" }, { "DATA", "数据" },
        { OtherGroup, "其他已选" }
    };
    private readonly Action<AppSettings> apply;
    private readonly Action requestDiscovery;
    private readonly Func<AppSettings, string> previewLayout;
    private readonly ContextMenuStrip monitorMenu;
    private AppSettings original, draft;
    private readonly List<string> selectedIds;
    private readonly Dictionary<string, MetricInfo> catalogue = new Dictionary<string, MetricInfo>(StringComparer.Ordinal);
    private readonly HashSet<string> commonIds = new HashSet<string>(MetricCatalog.LiteItems().Select(m => m.Id), StringComparer.Ordinal);
    private readonly Dictionary<string, List<string>> groupRows = new Dictionary<string, List<string>>(StringComparer.Ordinal);
    private readonly List<string> otherRows = new List<string>();
    private readonly float scale;
    private readonly Font bodyFont, smallFont, navFont, navBoldFont, titleFont, sidebarTitleFont, groupFont, cardTitleFont, aboutValueFont;
    private Palette colors;
    private readonly Panel sidebar = new Panel(), content = new Panel(), actionBar = new Panel(), pageHost = new Panel();
    private readonly PagePanel mainPage = new PagePanel(), metricPage = new PagePanel(), appearancePage = new PagePanel(), thresholdPage = new PagePanel(), collectionPage = new PagePanel(), aboutPage = new PagePanel();
    private int lastValueSweep;
    private readonly SettingCard mainCard = new SettingCard(), displayCard = new SettingCard(), styleCard = new SettingCard(), previewCard = new SettingCard(), thresholdCard = new SettingCard(), collectionCard = new SettingCard(), hardwareCard = new SettingCard(), aboutCard = new SettingCard();
    private readonly ThemedComboBox groupPicker = new ThemedComboBox();
    private readonly GlyphButton groupUp = new GlyphButton(), groupDown = new GlyphButton();
    private readonly GroupOrderStrip groupStrip = new GroupOrderStrip();
    private readonly SegmentedChoice thresholdScope = new SegmentedChoice(new[] { "已选指标", "全部指标" });
    private readonly ActionButton thresholdClear = new ActionButton(), thresholdPreset = new ActionButton();
    private readonly Panel statusFrame = new Panel(), mainOptions = new Panel { AutoScroll = true },
        styleOptions = new Panel { AutoScroll = true }, hardwareOptions = new Panel { AutoScroll = true };
    private static readonly string[] DockEdges = { "Top", "Bottom" }, Alignments = { "Left", "Center", "Spread" },
        Densities = { "Compact", "Standard", "Comfortable" }, PillActions = { "TaskManager", "Settings", "None" },
        NetworkModes = { "Physical", "All", "Adapter" };
    private static readonly int[] Opacities = { 75, 85, 95, 100 }, ThresholdHolds = { 0, 3, 5, 10 };
    private readonly SegmentedChoice mainDockEdgeChoice = new SegmentedChoice(new[] { "屏幕顶部", "屏幕底部" }),
        dockEdgeChoice = new SegmentedChoice(new[] { "顶部", "底部" }),
        barAlignChoice = new SegmentedChoice(new[] { "左对齐", "居中", "两端分散" }),
        barDensityChoice = new SegmentedChoice(new[] { "紧凑", "标准", "舒适" }),
        barOpacityChoice = new SegmentedChoice(new[] { "75%", "85%", "95%", "100%" }),
        microBarsChoice = new SegmentedChoice(new[] { "关", "开" }) { SwitchMode = true },
        pillClickChoice = new SegmentedChoice(new[] { "任务管理器", "打开设置", "无" }),
        fullscreenHideChoice = new SegmentedChoice(new[] { "关", "开" }) { SwitchMode = true },
        metricFilterChoice = new SegmentedChoice(new[] { "全部", "仅已选" }),
        thresholdHoldChoice = new SegmentedChoice(new[] { "立即", "3 秒", "5 秒", "10 秒" }),
        networkModeChoice = new SegmentedChoice(new[] { "仅物理网卡", "全部网卡", "指定网卡" });
    private readonly ThemedComboBox networkAdapterPicker = new ThemedComboBox();
    private readonly ActionButton metricPresets = new ActionButton(), exportConfig = new ActionButton(), importConfig = new ActionButton();
    private readonly GlyphButton clearSearch = new GlyphButton { Glyph = "close" };
    private Label pillClickLabel, fullscreenHideLabel, fullscreenHint, mainDockEdgeLabel, dockEdgeLabel, barAlignLabel,
        barDensityLabel, barOpacityLabel, microBarsLabel, thresholdHoldLabel, networkModeLabel, networkAdapterLabel, networkNote;
    private int hoverColumn = -1;
    private string statusNote;
    private int customBarOpacity;
    private float customBarSize;
    private readonly Panel summary = new Panel(), detailPanel = new Panel(), gridHost = new Panel(), legacy = new Panel(), searchFrame = new Panel();
    private readonly Label[] pageTitles = new Label[6], pageDescs = new Label[6];
    private readonly Label layoutPreview = new Label(), resultCount = new Label(), emptyState = new Label(), status = new Label(), discoveryStatus = new Label(), context = new Label();
    private readonly Label themeLabel, accentLabel, monitorLabel, mainMonitorLabel, mainDisplayHint, navTitle, navSubtitle;
    private readonly Label mainNote;
    private readonly Label thresholdHint;
    private readonly Label intervalLabel, gpuLabel, gpuHint, hardwareLabel, permissionHint, collectionNote, detailHint, version;
    private Label previewCaption, searchHint;
    private readonly SegmentedChoice pageChoice = new SegmentedChoice(new[] { "横条指标", "外观", "采集" });
    private readonly SegmentedChoice scope = new SegmentedChoice(new[] { "已显示", "常用", "全部" });
    private readonly SegmentedChoice themeChoice = new SegmentedChoice(new[] { "浅色", "深色", "跟随系统" });
    private static readonly float[] BarSizes = { 11, 12, 13, 13.5f, 14, 15, 16 };
    private readonly SegmentedChoice accentChoice = new SegmentedChoice(new[] { "Apple 蓝", "Claude 陶土" });
    private readonly SegmentedChoice barSize = new SegmentedChoice(new[] { "11", "12", "13", "13.5", "14", "15", "16" });
    private readonly SegmentedChoice barWeight = new SegmentedChoice(new[] { "常规", "加粗" });
    private readonly ThemedComboBox barFont = new ThemedComboBox();
    private readonly Label fontLabel, sizeLabel, weightLabel, groupLabel;
    private readonly SegmentedChoice autoStartChoice = new SegmentedChoice(new[] { "关", "开" }) { SwitchMode = true };
    private readonly SegmentedChoice trayIconChoice = new SegmentedChoice(new[] { "关", "开" }) { SwitchMode = true };
    private readonly SegmentedChoice trayDoubleChoice = new SegmentedChoice(new[] { "打开设置", "显示或隐藏横条" });
    private readonly SegmentedChoice clickThroughChoice = new SegmentedChoice(new[] { "关", "开" }) { SwitchMode = true };
    private readonly Label autoStartLabel, trayIconLabel, trayDoubleLabel, clickThroughLabel;
    private readonly SegmentedChoice intervalChoice = new SegmentedChoice(new[] { "0.5 秒", "1 秒", "2 秒", "5 秒" });
    private readonly ThemedComboBox groupFilter = new ThemedComboBox(), deviceFilter = new ThemedComboBox(), mainMonitor = new ThemedComboBox(), monitor = new ThemedComboBox(), gpu = new ThemedComboBox();
    private readonly TextBox search = new TextBox(), details = new TextBox(), permission = new TextBox();
    private readonly DataGridView grid = new DataGridView(), thresholdGrid = new DataGridView();
    private readonly ActionButton addEveryday = new ActionButton(), addResults = new ActionButton(), removeResults = new ActionButton(), clearFilters = new ActionButton();
    private readonly ActionButton detailToggle = new ActionButton(), resetStyle = new ActionButton(), discover = new ActionButton();
    private readonly ActionButton more = new ActionButton(), quitButton = new ActionButton(), cancel = new ActionButton(), applyButton = new ActionButton(), done = new ActionButton();
    private readonly GlyphButton dismiss = new GlyphButton { DangerHover = true };
    private readonly NavItem[] navItems;
    private readonly ToolTip tips = new ToolTip { AutoPopDelay = 20000 };
    private readonly StripPreview preview = new StripPreview();
    private string formError, lastMessage = "", lastDefinition = "";
    private bool updating, discovering, initialized, closeConfirmed;
    private Icon windowIcon;
    private int hoverRow = -1;
    private int lastMetricRow = -1;
    private bool redirectingSelection;

    public SettingsForm(Screen screen, AppSettings current, MetricInfo[] metrics, string message,
        Action<AppSettings> applySettings, Action requestDiscovery, ContextMenuStrip monitorMenu, Func<AppSettings, string> previewLayout = null, int initialPage = -1)
    {
        original = current.Copy(); draft = current.Copy(); selectedIds = new List<string>(current.MetricIds);
        apply = applySettings; this.requestDiscovery = requestDiscovery; this.monitorMenu = monitorMenu; this.previewLayout = previewLayout;
        Text = "SideStrip 设置"; AccessibleName = "SideStrip 监控设置"; FormBorderStyle = FormBorderStyle.None;
        AutoScaleMode = AutoScaleMode.None; StartPosition = FormStartPosition.Manual; ShowInTaskbar = true; TopMost = true; DoubleBuffered = true; KeyPreview = true;
        try { windowIcon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath); this.Icon = windowIcon; } catch { }
        Bounds = new Rectangle(screen.Bounds.Right - 794, screen.Bounds.Top + 14, 780, 600);
        scale = Native.GetDpiForWindow(Handle) / 96f;
        var area = screen.WorkingArea;
        if (area.Width < P(780) + P(28) || area.Height < P(600) + P(28)) area = screen.Bounds;
        Size = new Size(Math.Min(P(780), area.Width - P(28)), Math.Min(P(600), area.Height - P(28)));
        Location = new Point(area.Right - Width - P(14), area.Top + P(14));

        if (current.WindowX.HasValue && current.WindowY.HasValue)
        {
            var saved = new Rectangle(current.WindowX.Value, current.WindowY.Value, Width, Height);
            if (Screen.AllScreens.Any(sc => sc.WorkingArea.IntersectsWith(saved)))
                Location = new Point(current.WindowX.Value, current.WindowY.Value);
        }

        bodyFont = new Font("Microsoft YaHei UI", 13 * scale, FontStyle.Regular, GraphicsUnit.Pixel);
        smallFont = new Font("Microsoft YaHei UI", 11 * scale, FontStyle.Regular, GraphicsUnit.Pixel);
        navFont = new Font("Microsoft YaHei UI", 13 * scale, FontStyle.Regular, GraphicsUnit.Pixel);
        navBoldFont = new Font("Microsoft YaHei UI", 13 * scale, FontStyle.Bold, GraphicsUnit.Pixel);
        titleFont = new Font("Microsoft YaHei UI", 20 * scale, FontStyle.Bold, GraphicsUnit.Pixel);
        sidebarTitleFont = new Font("Microsoft YaHei UI", 15 * scale, FontStyle.Bold, GraphicsUnit.Pixel);
        groupFont = new Font("Microsoft YaHei UI", 12 * scale, FontStyle.Bold, GraphicsUnit.Pixel);
        cardTitleFont = new Font("Microsoft YaHei UI", 13 * scale, FontStyle.Bold, GraphicsUnit.Pixel);
        aboutValueFont = new Font("Microsoft YaHei UI", 17 * scale, FontStyle.Bold, GraphicsUnit.Pixel);
        Font = bodyFont;
        colors = Palette.For(current.Theme, current.Accent);
        int round = 2; Native.DwmSetWindowAttribute(Handle, 33, ref round, sizeof(int));

        // Left navigation rail: brand mark, title, six pages, and quiet version stamp.
        sidebar.Name = "settingsSidebar"; sidebar.TabIndex = 0; sidebar.BackColor = colors.Sidebar; Controls.Add(sidebar);
        sidebar.Paint += delegate(object sender, PaintEventArgs e) {
            if (colors == null) return;
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            Ui.BrandMark(g, new RectangleF(P(16), P(20), P(28), P(28)), colors, scale);
            g.DrawLine(Ui.PenOf(colors.Line, 1f), sidebar.Width - 1, 0, sidebar.Width - 1, sidebar.Height);
            int sepY = sidebar.Height - P(48);
            g.DrawLine(Ui.PenOf(Ui.Blend(colors.Line, colors.Sidebar, 0.25f), 1f), P(16), sepY, sidebar.Width - P(16), sepY);
        };
        navTitle = LabelAt(sidebar, "SideStrip", 52, 17, 108, 22, sidebarTitleFont); navTitle.Name = "sidebarTitle"; navTitle.MouseDown += DragWindow;
        navSubtitle = LabelAt(sidebar, "副屏性能监控", 52, 37, 108, 16, smallFont); navSubtitle.Name = "sidebarSubtitle"; navSubtitle.MouseDown += DragWindow;
        navItems = new NavItem[6];
        string[] navLabels = { "主界面", "横条", "监控项", "阈值", "硬件", "关于" }, navGlyphs = { "settings", "sun", "chart", "temperature", "cpu", "info" };
        for (int i = 0; i < 6; i++)
        {
            int pageIndex = i;
            var item = new NavItem { Text = navLabels[i], Glyph = navGlyphs[i], Colors = colors, ScaleFactor = scale, Font = navFont, SelectedFont = navBoldFont };
            item.Name = "settingsNav" + i; item.AccessibleName = "设置页：" + navLabels[i]; item.TabIndex = i;
            item.Click += delegate { SelectPage(pageIndex); };
            sidebar.Controls.Add(item); navItems[i] = item;
        }
        version = LabelAt(sidebar, AppInfo.Version, 16, 0, 128, 16, smallFont); version.Name = "sidebarVersion"; version.MouseDown += DragWindow;
        sidebar.MouseDown += DragWindow;

        content.Name = "settingsContent"; content.TabIndex = 1; Controls.Add(content);
        dismiss.Name = "dismiss"; dismiss.Glyph = "close"; dismiss.AccessibleName = "关闭设置，丢弃未应用的更改"; dismiss.ScaleFactor = scale;
        dismiss.Click += delegate { Close(); };
        pageHost.Name = "settingsPages"; pageHost.TabIndex = 0; content.Controls.Add(pageHost);
        actionBar.Name = "settingsActions"; actionBar.TabIndex = 1; content.Controls.Add(actionBar);
        actionBar.Paint += delegate(object sender, PaintEventArgs e) {
            if (colors == null) return;
            e.Graphics.DrawLine(Ui.PenOf(colors.Line, 1f), 0, 0, actionBar.Width, 0);
        };
        foreach (var page in new[] { mainPage, metricPage, appearancePage, thresholdPage, collectionPage, aboutPage })
        {
            page.BackColor = colors.Background;
            page.MouseDown += DragWindow;
            pageHost.Controls.Add(page);
        }
        mainPage.Name = "mainPage"; metricPage.Name = "metricsPage"; appearancePage.Name = "appearancePage"; thresholdPage.Name = "thresholdPage"; collectionPage.Name = "collectionPage"; aboutPage.Name = "aboutPage";
        mainPage.Visible = true; metricPage.Visible = appearancePage.Visible = thresholdPage.Visible = collectionPage.Visible = aboutPage.Visible = false;

        BuildMetricsPage(out detailHint);
        BuildAppearancePage(current, out themeLabel, out accentLabel, out monitorLabel, out fontLabel,
            out sizeLabel, out weightLabel, out groupLabel);
        BuildCollectionPage(current, requestDiscovery, out intervalLabel, out gpuLabel, out gpuHint,
            out hardwareLabel, out permissionHint, out collectionNote);
        BuildMainPage(current, out autoStartLabel, out trayIconLabel, out trayDoubleLabel,
            out clickThroughLabel, out mainNote, out mainMonitorLabel, out mainDisplayHint);
        BuildThresholdPage(out thresholdHint);
        BuildAboutPage();

        // Fixed footer action bar with 3-tier hierarchy.
        ButtonAt(actionBar, more, "barMenu", "更多", 20, 13, 60); more.Quiet = true; more.AccessibleName = "SideStrip 菜单：隐藏或退出";
        more.Click += delegate { ShowMoreMenu(); };
        ButtonAt(actionBar, quitButton, "quitApp", "退出程序", 88, 13, 80); quitButton.Quiet = true; quitButton.DangerHover = true;
        quitButton.AccessibleName = "退出 SideStrip 主程序";
        quitButton.Click += delegate {
            ToolStripItem exitItem = null;
            if (monitorMenu != null) foreach (ToolStripItem entry in monitorMenu.Items)
                if (!(entry is ToolStripSeparator) && entry.Text != null && entry.Text.IndexOf("退出", StringComparison.Ordinal) >= 0) { exitItem = entry; break; }
            if (exitItem != null) exitItem.PerformClick(); else Close();
        };
        PlaceLabel(actionBar, status, "", 176, 20, 200, 18, smallFont); status.Name = "draftStatus"; status.TextAlign = ContentAlignment.MiddleLeft;
        ButtonAt(actionBar, cancel, "cancel", "取消", 0, 13, 76); cancel.Click += delegate { Close(); };
        ButtonAt(actionBar, applyButton, "apply", "应用", 0, 13, 76); applyButton.Tinted = true; applyButton.Click += delegate { Save(false); };
        ButtonAt(actionBar, done, "save", "完成", 0, 13, 84); done.Primary = true; done.Click += delegate { Save(true); };
        tips.SetToolTip(more, "导入、导出配置和管理横条");
        CancelButton = cancel;
        FormClosing += (sender, e) => {
            if (e.CloseReason != CloseReason.UserClosing || closeConfirmed || !initialized || !IsChanged()) return;
            e.Cancel = true;
            var choice = MessageBox.Show(this, "有未应用的更改。要应用后再关闭吗？\r\n选择“否”将丢弃这些更改。", "SideStrip 设置", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button1);
            if (choice == DialogResult.Cancel) return;
            if (choice == DialogResult.Yes) { Save(true); return; }
            closeConfirmed = true; Close();
        };

        // Reflection-compatible legacy controls stay alive but are never laid out on a visible page.
        legacy.Name = "legacyControls"; legacy.Visible = false; legacy.SetBounds(0, 0, P(8), P(8)); Controls.Add(legacy);
        SegmentAt(legacy, pageChoice, "settingsPage", "设置分类", 0, 0, 320, 32);
        SegmentAt(legacy, scope, "metricScope", "指标范围", 0, 40, 320, 32);
        ButtonAt(legacy, addEveryday, "addEveryday", "添加常用 7 项", 0, 80, 160);
        addEveryday.AccessibleDescription = "追加 CPU、CPU 温度、GPU、GPU 温度、内存、下载和上传；保留现有指标。";
        addEveryday.Click += delegate { if (!FinishEdit()) return; foreach (string id in Everyday) if (!selectedIds.Contains(id)) selectedIds.Add(id); NormalizeSelectedOrder(); ShowSelected(); Changed(); };
        ButtonAt(legacy, addResults, "addResults", "勾选结果", 0, 120, 160);
        ButtonAt(legacy, removeResults, "removeResults", "取消勾选", 0, 160, 160);
        addResults.Click += delegate { if (!FinishEdit()) return; foreach (var metric in Filtered()) if (!selectedIds.Contains(metric.Id)) selectedIds.Add(metric.Id); NormalizeSelectedOrder(); RebuildGrid(); Changed(); };
        removeResults.Click += delegate { if (!FinishEdit()) return; var ids = new HashSet<string>(Filtered().Select(m => m.Id), StringComparer.Ordinal); selectedIds.RemoveAll(ids.Contains); NormalizeSelectedOrder(); RebuildGrid(); Changed(); };
        ComboAt(legacy, groupFilter, "groupFilter", "指标分类", 0, 240, 320);
        ComboAt(legacy, deviceFilter, "deviceFilter", "设备筛选", 0, 280, 320);
        ButtonAt(legacy, clearFilters, "clearFilters", "清除", 0, 320, 80); clearFilters.Quiet = true;
        clearFilters.Click += delegate { search.Text = ""; groupFilter.SelectedIndex = deviceFilter.SelectedIndex = 0; RebuildGrid(); };
        groupFilter.Items.Add(new Choice("", "全部分类")); groupFilter.SelectedIndex = 0;
        deviceFilter.Items.Add(new Choice("", "全部设备")); deviceFilter.SelectedIndex = 0;
        PlaceLabel(legacy, context, "", 0, 352, 160, 16, smallFont); context.Name = "monitorContext";

        pageChoice.SelectedIndexChanged += delegate { ShowPage(); };
        scope.SelectedIndexChanged += delegate { if (!initialized) return; if (scope.SelectedIndex == 0) { search.Text = ""; groupFilter.SelectedIndex = deviceFilter.SelectedIndex = 0; } RebuildGrid(); };
        search.TextChanged += delegate { if (initialized) RebuildGrid(); };
        groupFilter.SelectionChangeCommitted += delegate { if (initialized) RebuildGrid(); }; deviceFilter.SelectionChangeCommitted += delegate { if (initialized) RebuildGrid(); };
        themeChoice.SelectedIndexChanged += delegate { if (!updating) { ApplyPalette(); Changed(); } };
        accentChoice.SelectedIndexChanged += delegate { if (!updating) { ApplyPalette(); Changed(); } };
        foreach (var choice in new[] { intervalChoice, barSize, barWeight, barAlignChoice, barDensityChoice, barOpacityChoice,
            microBarsChoice, pillClickChoice, fullscreenHideChoice, autoStartChoice, trayDoubleChoice })
            choice.SelectedIndexChanged += delegate { if (initialized && !updating) Changed(); };
        mainDockEdgeChoice.SelectedIndexChanged += delegate { SyncDockEdge(mainDockEdgeChoice, dockEdgeChoice); };
        dockEdgeChoice.SelectedIndexChanged += delegate { SyncDockEdge(dockEdgeChoice, mainDockEdgeChoice); };
        thresholdHoldChoice.SelectedIndexChanged += delegate {
            if (!initialized || updating) return;
            draft.ThresholdHoldSec = ThresholdHolds[thresholdHoldChoice.SelectedIndex]; Changed();
        };
        networkModeChoice.SelectedIndexChanged += delegate {
            if (!initialized || updating) return;
            draft.NetworkMode = NetworkModes[networkModeChoice.SelectedIndex];
            networkAdapterPicker.Enabled = draft.NetworkMode == "Adapter"; Changed();
        };
        networkAdapterPicker.SelectionChangeCommitted += delegate { draft.NetworkAdapterId = SelectedKey(networkAdapterPicker); Changed(); };
        mainMonitor.SelectionChangeCommitted += delegate { if (initialized) OnMonitorComboChanged(mainMonitor, monitor); };
        monitor.SelectionChangeCommitted += delegate { if (initialized) OnMonitorComboChanged(monitor, mainMonitor); };
        gpu.SelectionChangeCommitted += delegate { if (initialized) Changed(); };
        Resize += delegate { if (initialized) Arrange(); };

        LoadUpgradeControls(current);
        initialized = true; RefreshGroupPicker(); Arrange(); if (initialPage < 0) ShowPage(); else SelectPage(initialPage); ApplyPalette(); UpdateMetrics(metrics, message, false); UpdatePreview(); UpdateStatus();
    }

    private int P(float value) { return (int)Math.Round(value * scale); }
    private Label LabelAt(Control parent, string text, int x, int y, int w, int h, Font font)
    { var label = new Label(); PlaceLabel(parent, label, text, x, y, w, h, font); return label; }
    private void PlaceLabel(Control parent, Label label, string text, int x, int y, int w, int h, Font font)
    { label.Text = text; label.Font = font; label.AutoEllipsis = true; label.TextAlign = ContentAlignment.MiddleLeft; label.SetBounds(P(x), P(y), P(w), P(h)); parent.Controls.Add(label); }
    private void ButtonAt(Control parent, ActionButton button, string name, string text, int x, int y, int width)
    { button.Name = name; button.Text = text; button.AccessibleName = text; button.Font = bodyFont; button.ScaleFactor = scale; button.SetBounds(P(x), P(y), P(width), P(32)); parent.Controls.Add(button); }
    private void ComboAt(Control parent, ThemedComboBox box, string name, string accessible, int x, int y, int width)
    { box.Name = name; box.AccessibleName = accessible; box.Font = bodyFont; box.ScaleFactor = scale; box.SetBounds(P(x), P(y), P(width), P(32)); parent.Controls.Add(box); }
    private void SegmentAt(Control parent, SegmentedChoice choice, string name, string accessible, int x, int y, int width, int height)
    { choice.Name = name; choice.AccessibleName = accessible; choice.Font = bodyFont; choice.ScaleFactor = scale; choice.SetBounds(P(x), P(y), P(width), P(height)); parent.Controls.Add(choice); }
    private void ReadOnlyAt(Control parent, TextBox box, string name, string accessible, int x, int y, int width, int height)
    { box.Name = name; box.AccessibleName = accessible; box.Font = smallFont; box.Multiline = true; box.ReadOnly = true; box.BorderStyle = BorderStyle.None; box.ScrollBars = ScrollBars.None; box.SetBounds(P(x), P(y), P(width), P(height)); parent.Controls.Add(box); }
    private SettingCard Card(SettingCard card, string title)
    { card.CardTitle = title; card.Colors = colors; card.ScaleFactor = scale; card.TitleFont = cardTitleFont; return card; }
    private Label CardLabel(SettingCard card, string text)
    { var label = new Label(); label.Text = text; label.Font = bodyFont; label.AutoEllipsis = true; label.TextAlign = ContentAlignment.MiddleLeft; label.SetBounds(P(20), P(74), P(132), P(36)); card.Controls.Add(label); return label; }

    private void ApplyPalette()
    {
        colors = Palette.For(ThemeChoice, AccentChoice); BackColor = colors.Background; ForeColor = colors.Ink; ApplyColors(this);
        if (IsHandleCreated)
        {
            int borderColor = ColorTranslator.ToWin32(colors.Dark ? colors.BorderStrong : colors.Line);
            Native.DwmSetWindowAttribute(Handle, 34, ref borderColor, sizeof(int));
        }
        preview.Colors = colors; preview.Invalidate();
        foreach (var control in new Control[] { content, pageHost, mainPage, metricPage, appearancePage, thresholdPage, collectionPage, aboutPage, summary, detailPanel, gridHost }) control.BackColor = colors.Background;
        sidebar.BackColor = colors.Sidebar;
        foreach (Control c in sidebar.Controls)
        {
            c.BackColor = colors.Sidebar;
            var nav = c as NavItem; if (nav != null) { nav.Colors = colors; nav.Invalidate(); }
        }
        navTitle.ForeColor = colors.Ink; navSubtitle.ForeColor = colors.Muted; version.ForeColor = colors.Muted;
        actionBar.BackColor = colors.Surface;
        dismiss.Colors = colors; dismiss.BackColor = colors.Background; dismiss.ForeColor = colors.Muted; dismiss.Invalidate();
        foreach (Control control in actionBar.Controls) { control.BackColor = colors.Surface; if (control is Label) control.ForeColor = colors.Muted; else control.ForeColor = colors.Ink; }
        searchFrame.BackColor = colors.Background; search.BackColor = colors.Surface; search.ForeColor = colors.Ink;
        clearSearch.BackColor = colors.Surface;
        foreach (var panel in new[] { mainOptions, styleOptions, hardwareOptions }) Ui.ThemeScrollbars(panel, colors.Dark);
        searchHint.BackColor = colors.Surface; searchHint.ForeColor = colors.Muted;

        grid.BackgroundColor = colors.Surface; grid.GridColor = Ui.Blend(colors.Line, colors.Surface, 0.35f);
        grid.DefaultCellStyle.BackColor = colors.Surface; grid.DefaultCellStyle.ForeColor = colors.Ink;
        grid.DefaultCellStyle.SelectionBackColor = colors.Hover; grid.DefaultCellStyle.SelectionForeColor = colors.Ink;
        grid.ColumnHeadersDefaultCellStyle.BackColor = colors.SurfaceSubtle; grid.ColumnHeadersDefaultCellStyle.ForeColor = colors.Muted;
        grid.ColumnHeadersDefaultCellStyle.Font = smallFont; grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = colors.SurfaceSubtle;

        thresholdGrid.BackgroundColor = colors.Surface; thresholdGrid.GridColor = Ui.Blend(colors.Line, colors.Surface, 0.45f);
        thresholdGrid.DefaultCellStyle.BackColor = colors.Surface; thresholdGrid.DefaultCellStyle.ForeColor = colors.Ink;
        thresholdGrid.DefaultCellStyle.SelectionBackColor = colors.Hover; thresholdGrid.DefaultCellStyle.SelectionForeColor = colors.Ink;
        thresholdGrid.ColumnHeadersDefaultCellStyle.BackColor = colors.SurfaceSubtle; thresholdGrid.ColumnHeadersDefaultCellStyle.ForeColor = colors.Muted;
        thresholdGrid.ColumnHeadersDefaultCellStyle.Font = smallFont; thresholdGrid.ColumnHeadersDefaultCellStyle.SelectionBackColor = colors.SurfaceSubtle;
        thresholdGrid.EnableHeadersVisualStyles = false; thresholdGrid.ScrollBars = ScrollBars.Vertical; Ui.ThemeScrollbars(thresholdGrid, colors.Dark);
        Native.SetWindowTheme(thresholdGrid.Handle, colors.Dark ? "DarkMode_Explorer" : null, null);

        emptyState.BackColor = colors.Surface; emptyState.ForeColor = colors.Muted;
        details.BackColor = colors.Surface; details.ForeColor = colors.Ink;
        resetStyle.BackColor = colors.Surface; detailHint.BackColor = colors.Surface; detailHint.ForeColor = colors.Muted;
        foreach (var card in new[] { mainCard, displayCard, styleCard, previewCard, thresholdCard, collectionCard, hardwareCard, aboutCard }) CardColors(card);
        if (initialized) { var d = CurrentDraft(); DisplayTarget t; bool fb; DisplayMonitors.Resolve(d, out t, out fb); UpdateDisplayHint(d, t, fb); }
        hoverRow = -1;
        foreach (DataGridViewRow row in grid.Rows)
        {
            row.DefaultCellStyle.BackColor = Color.Empty;
            if (IsGroupRow(row))
            {
                row.DefaultCellStyle.BackColor = colors.SurfaceSubtle; row.DefaultCellStyle.SelectionBackColor = colors.SurfaceSubtle;
                row.DefaultCellStyle.ForeColor = colors.Muted; row.DefaultCellStyle.SelectionForeColor = colors.Muted;
            }
        }
        foreach (var box in new[] { details, permission }) Native.SetWindowTheme(box.Handle, colors.Dark ? "DarkMode_Explorer" : null, null);
        Ui.ThemeScrollbars(grid, colors.Dark);
        status.ForeColor = colors.Muted;
        UpdateStatus(); Invalidate(true);
    }
    private void ApplyColors(Control parent)
    {
        foreach (Control control in parent.Controls)
        {
            control.BackColor = colors.Background; control.ForeColor = control is Label && control.Font == smallFont ? colors.Muted : colors.Ink;
            var button = control as ActionButton; if (button != null) button.Colors = colors;
            var segment = control as SegmentedChoice; if (segment != null) segment.Colors = colors;
            var nav = control as NavItem; if (nav != null) nav.Colors = colors;
            var card = control as SettingCard; if (card != null) card.Colors = colors;
            var strip = control as GroupOrderStrip; if (strip != null) strip.Colors = colors;
            ApplyColors(control);
        }
    }
    private void CardColors(SettingCard card)
    {
        card.Colors = colors; card.Invalidate();
        foreach (Control child in card.Controls)
        {
            child.BackColor = colors.Surface;
            if (child is Label) child.ForeColor = child.Font == smallFont ? colors.Muted : colors.Ink;
            var button = child as ActionButton; if (button != null) button.Colors = colors;
            var segment = child as SegmentedChoice; if (segment != null) segment.Colors = colors;
            var strip = child as GroupOrderStrip; if (strip != null) { strip.Colors = colors; strip.Invalidate(); }
            if (child == statusFrame) { statusFrame.BackColor = colors.SurfaceSubtle; permission.BackColor = colors.SurfaceSubtle; permission.ForeColor = colors.Ink; statusFrame.Invalidate(); }
        }
        if (card == aboutCard) foreach (Control child in aboutCard.Controls) if (child is Label && child.Font == bodyFont && child.Left < P(100)) child.ForeColor = colors.Muted;
    }
    private void DragWindow(object sender, MouseEventArgs e)
    { if (e.Button != MouseButtons.Left) return; Native.ReleaseCapture(); Native.SendMessage(Handle, 0xA1, new IntPtr(2), IntPtr.Zero); }
    protected override void OnShown(EventArgs e) { base.OnShown(e); UpdateGridColumnWidth(); }
    protected override void WndProc(ref Message message)
    {
        if (message.Msg == 0x1A && colors != null && themeChoice.SelectedIndex == 2) ApplyPalette();
        else if (message.Msg == 0x7E && initialized)
        {
            BeginInvoke((Action)delegate
            {
                if (IsDisposed || !initialized) return;
                var cur = CurrentDraft();
                PopulateMonitorCombos(cur.MonitorId, cur.MonitorPath, cur.MonitorName);
                UpdatePreview();
                UpdateStatus();
            });
        }
        base.WndProc(ref message);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            if (windowIcon != null) windowIcon.Dispose();
            tips.Dispose(); bodyFont.Dispose(); smallFont.Dispose(); navFont.Dispose(); navBoldFont.Dispose();
            titleFont.Dispose(); sidebarTitleFont.Dispose(); groupFont.Dispose(); cardTitleFont.Dispose(); aboutValueFont.Dispose();
        }
    }
    private sealed class Choice
    { public readonly string Key, Caption; public Choice(string key, string caption) { Key = key; Caption = caption; } public override string ToString() { return Caption; } }
}
