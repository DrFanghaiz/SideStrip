// SideStrip v5 minimal high-whitespace settings window: 3 top tabs (显示内容 / 样式与位置 / 偏好),
// interactive live strip hero, 6 module cards with on-demand popovers, visual monitor & theme pickers,
// drill-in preference subviews, and a floating save pill that appears only when changes are pending.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

internal sealed partial class SettingsForm : Form
{
    private sealed class ModuleDef
    {
        public string Key, Name, HeroId, ExtraId;
        public string[] CoreIds, MoreIds;
        public Color LightDot, DarkDot;
        public Color DotFor(bool dark) { return dark ? DarkDot : LightDot; }
    }

    private static readonly ModuleDef[] Modules = {
        new ModuleDef {
            Key = "CPU", Name = "CPU", HeroId = "CPU.Load", ExtraId = "CPU.Temp",
            CoreIds = new[] { "CPU.Load", "CPU.Temp", "CPU.Clock" },
            MoreIds = new[] { "CPU.CoreMax", "CPU.Power", "CPU.Voltage", "CPU.Fan", "CPU.Pump" },
            LightDot = Color.FromArgb(37, 99, 235), DarkDot = Color.FromArgb(96, 165, 250)
        },
        new ModuleDef {
            Key = "GPU", Name = "GPU", HeroId = "GPU.Load", ExtraId = "GPU.Temp",
            CoreIds = new[] { "GPU.Load", "GPU.Temp", "GPU.VRAM" },
            MoreIds = new[] { "GPU.Clock", "GPU.Power", "GPU.Voltage", "GPU.Fan" },
            LightDot = Color.FromArgb(13, 148, 136), DarkDot = Color.FromArgb(52, 211, 153)
        },
        new ModuleDef {
            Key = "MEM", Name = "内存", HeroId = "MEM.Load", ExtraId = "FPS",
            CoreIds = new[] { "MEM.Load", "FPS" },
            MoreIds = new[] { "MOBO.Temp", "CASE.Fan" },
            LightDot = Color.FromArgb(124, 58, 237), DarkDot = Color.FromArgb(167, 139, 250)
        },
        new ModuleDef {
            Key = "DISK", Name = "磁盘", HeroId = "DISK.Read", ExtraId = "DISK.Temp",
            CoreIds = new[] { "DISK.Read", "DISK.Write" },
            MoreIds = new[] { "DISK.Temp" },
            LightDot = Color.FromArgb(217, 119, 6), DarkDot = Color.FromArgb(251, 191, 36)
        },
        new ModuleDef {
            Key = "NET", Name = "网络", HeroId = "NET.Down", ExtraId = "NET.Up",
            CoreIds = new[] { "NET.Down", "NET.Up" },
            MoreIds = new[] { "DATA.DayDown", "DATA.DayUp" },
            LightDot = Color.FromArgb(2, 132, 199), DarkDot = Color.FromArgb(56, 189, 248)
        },
        new ModuleDef {
            Key = "SYS", Name = "系统", HeroId = "DASH.Uptime", ExtraId = "BAT.Percent",
            CoreIds = new[] { "DASH.Uptime", "DASH.Time" },
            MoreIds = new[] { "DASH.IP", "DASH.HOST", "BAT.Percent", "BAT.Power", "BAT.Voltage", "BAT.Current" },
            LightDot = Color.FromArgb(100, 116, 139), DarkDot = Color.FromArgb(148, 163, 184)
        }
    };

    private static readonly Dictionary<string, string> ShortChipLabels = new Dictionary<string, string>(StringComparer.Ordinal) {
        { "CPU.Load", "使用率" }, { "CPU.Temp", "温度" }, { "CPU.Clock", "频率" },
        { "CPU.CoreMax", "最高核" }, { "CPU.Power", "功耗" }, { "CPU.Voltage", "电压" }, { "CPU.Fan", "风扇" }, { "CPU.Pump", "水泵" },
        { "GPU.Load", "使用率" }, { "GPU.Temp", "温度" }, { "GPU.VRAM", "显存" },
        { "GPU.Clock", "频率" }, { "GPU.Power", "功耗" }, { "GPU.Voltage", "电压" }, { "GPU.Fan", "风扇" },
        { "MEM.Load", "内存占用" }, { "FPS", "帧率" }, { "MOBO.Temp", "主板温度" }, { "CASE.Fan", "机箱风扇" },
        { "DISK.Read", "读取" }, { "DISK.Write", "写入" }, { "DISK.Temp", "温度" },
        { "NET.Down", "下载" }, { "NET.Up", "上传" }, { "DATA.DayDown", "今日下载" }, { "DATA.DayUp", "今日上传" },
        { "DASH.Uptime", "运行时间" }, { "DASH.Time", "时间" }, { "DASH.IP", "内网 IP" }, { "DASH.HOST", "主机名" },
        { "BAT.Percent", "电池电量" }, { "BAT.Power", "电池功耗" }, { "BAT.Voltage", "电池电压" }, { "BAT.Current", "电池电流" }
    };

    private static readonly string[] Themes = { "Light", "Dark", "System" };
    private static readonly int[] Intervals = { 500, 1000, 2000, 5000 };
    private static readonly string[] Alignments = { "Left", "Center", "Spread" };
    private static readonly string[] Densities = { "Compact", "Standard", "Comfortable" };
    private static readonly string[] PillActions = { "TaskManager", "Settings", "None" };
    private static readonly string[] NetworkModes = { "Physical", "All", "Adapter" };
    private static readonly int[] ThresholdHolds = { 0, 3, 5, 10 };

    private static readonly string[][] PresetMetricIds = {
        new[] { "CPU.Load", "GPU.Load", "MEM.Load", "NET.Down", "NET.Up" },
        MetricCatalog.DefaultLiteIds(),
        new[] { "CPU.Load", "CPU.Temp", "CPU.Clock", "CPU.Power", "GPU.Load", "GPU.Temp", "GPU.VRAM", "GPU.Power",
            "MEM.Load", "DISK.Read", "DISK.Write", "DISK.Temp", "NET.Down", "NET.Up", "DASH.Uptime" }
    };

    private readonly Action<AppSettings> apply;
    private readonly Action requestDiscovery;
    private readonly Func<AppSettings, string> previewLayout;
    private readonly ContextMenuStrip monitorMenu;
    private AppSettings original, draft;
    private readonly List<string> selectedIds;
    private readonly Dictionary<string, MetricInfo> catalogue = new Dictionary<string, MetricInfo>(StringComparer.Ordinal);
    private Dictionary<string, MetricThreshold> stashedThresholds = new Dictionary<string, MetricThreshold>(StringComparer.Ordinal);
    private readonly float scale;
    private readonly Font bodyFont, bodyBoldFont, smallFont, smallBoldFont, brandFont, subTitleFont, monoFont;
    private Palette colors;
    private Icon windowIcon;

    // Header
    private readonly Panel header = new Panel();
    private readonly Label brandLabel = new Label();
    private readonly SegmentedChoice topTabs = new SegmentedChoice(new[] { "显示内容", "样式与位置", "偏好" });
    private readonly GlyphButton themeQuickBtn = new GlyphButton { Glyph = "sun" };
    private readonly GlyphButton dismissBtn = new GlyphButton { Glyph = "close", DangerHover = true };

    // Main Page Host
    private readonly Panel pageHost = new Panel();
    private readonly PagePanel contentPage = new PagePanel();
    private readonly PagePanel stylePage = new PagePanel { AutoScroll = true };
    private readonly PagePanel prefsPage = new PagePanel { AutoScroll = true };

    // Tab 0: 显示内容
    private readonly CleanCard heroCard = new CleanCard();
    private readonly Label heroTitle = new Label(), heroCount = new Label();
    private readonly SegmentedChoice presetChoice = new SegmentedChoice(new[] { "极简", "均衡", "详细" });
    private readonly InteractiveStripCanvas contentStrip = new InteractiveStripCanvas();
    private readonly ModuleCard[] moduleCards = new ModuleCard[6];

    // Tab 1: 样式与位置
    private readonly CleanCard styleHeroCard = new CleanCard();
    private readonly Label styleHeroTitle = new Label(), styleHeroHint = new Label();
    private readonly InteractiveStripCanvas styleStrip = new InteractiveStripCanvas();
    private readonly CleanCard dockCard = new CleanCard();
    private readonly Label dockTitle = new Label(), dockReadout = new Label();
    private readonly ActionButton autoDockBtn = new ActionButton();
    private readonly MonitorDockVisual monitorVisual = new MonitorDockVisual();
    private readonly CleanCard themeCard = new CleanCard();
    private readonly Label themeTitle = new Label();
    private readonly ThemeSwatchPicker themePicker = new ThemeSwatchPicker();
    private readonly CleanCard styleOptionsCard = new CleanCard();
    private readonly Label densityLabel = new Label(), opacityLabel = new Label(), opacityValueLabel = new Label(), microLabel = new Label();
    private readonly SegmentedChoice densityChoice = new SegmentedChoice(new[] { "紧凑", "标准", "舒适" });
    private readonly SmoothSlider opacitySlider = new SmoothSlider { Minimum = 60, Maximum = 100, Step = 5 };
    private readonly SegmentedChoice microSwitch = new SegmentedChoice(new[] { "关", "开" }) { SwitchMode = true };
    private readonly DrillRow typoDisclosure = new DrillRow();
    private readonly Panel typoDrawer = new Panel();
    private readonly Label alignLabel = new Label(), fontLabel = new Label(), fontSizeLabel = new Label(), fontSizeValLabel = new Label();
    private readonly SegmentedChoice alignChoice = new SegmentedChoice(new[] { "左对齐", "居中", "分散" });
    private readonly ThemedComboBox barFont = new ThemedComboBox();
    private readonly SegmentedChoice barWeight = new SegmentedChoice(new[] { "常规", "加粗" });
    private readonly SmoothSlider fontSizeSlider = new SmoothSlider { Minimum = 22, Maximum = 32, Step = 1 }; // 11.0 to 16.0 in 0.5 steps
    private bool typoExpanded;

    // Tab 2: 偏好 (Root + 4 Drill-In Subviews)
    private readonly Panel prefsRoot = new Panel();
    private readonly CleanCard prefsCoreCard = new CleanCard();
    private readonly Label autoStartLabel = new Label(), fullscreenLabel = new Label(), clickThroughLabel = new Label(), smartAlertLabel = new Label();
    private readonly SegmentedChoice autoStartSwitch = new SegmentedChoice(new[] { "关", "开" }) { SwitchMode = true };
    private readonly SegmentedChoice fullscreenSwitch = new SegmentedChoice(new[] { "关", "开" }) { SwitchMode = true };
    private readonly SegmentedChoice clickThroughSwitch = new SegmentedChoice(new[] { "关", "开" }) { SwitchMode = true };
    private readonly SegmentedChoice smartAlertSwitch = new SegmentedChoice(new[] { "关", "开" }) { SwitchMode = true };
    private readonly ActionButton customThreshBtn = new ActionButton();
    private readonly CleanCard prefsNavCard = new CleanCard();
    private readonly DrillRow navTrayRow = new DrillRow(), navHwRow = new DrillRow(), navBackupRow = new DrillRow();

    // Subviews
    private readonly Panel subThresh = new Panel();
    private readonly ActionButton threshBackBtn = new ActionButton(), threshRecBtn = new ActionButton(), threshClearBtn = new ActionButton();
    private readonly Label subThreshTitle = new Label(), holdLabel = new Label();
    private readonly CleanCard holdCard = new CleanCard();
    private readonly SegmentedChoice holdChoice = new SegmentedChoice(new[] { "立即", "3 秒", "5 秒", "10 秒" });
    private readonly SegmentedChoice threshScopeChoice = new SegmentedChoice(new[] { "已启用", "全部核心" });
    private readonly CleanCard threshListCard = new CleanCard();
    private readonly Panel threshScroll = new Panel { AutoScroll = true };
    private readonly Label threshErrBanner = new Label();

    private readonly Panel subTray = new Panel();
    private readonly ActionButton trayBackBtn = new ActionButton();
    private readonly Label subTrayTitle = new Label(), trayIconLabel = new Label(), trayDoubleLabel = new Label(), pillClickLabel = new Label();
    private readonly CleanCard trayCard = new CleanCard();
    private readonly SegmentedChoice trayIconSwitch = new SegmentedChoice(new[] { "关", "开" }) { SwitchMode = true };
    private readonly SegmentedChoice trayDoubleChoice = new SegmentedChoice(new[] { "打开设置", "显示或隐藏" });
    private readonly SegmentedChoice pillClickChoice = new SegmentedChoice(new[] { "任务管理器", "打开设置", "无" });

    private readonly Panel subHw = new Panel();
    private readonly ActionButton hwBackBtn = new ActionButton(), discoverBtn = new ActionButton();
    private readonly Label subHwTitle = new Label(), intervalLabel = new Label(), gpuLabel = new Label(), netModeLabel = new Label(), nicLabel = new Label();
    private readonly CleanCard hwCard = new CleanCard(), hwStatusCard = new CleanCard();
    private readonly SegmentedChoice intervalChoice = new SegmentedChoice(new[] { "0.5 秒", "1 秒", "2 秒", "5 秒" });
    private readonly ThemedComboBox gpuCombo = new ThemedComboBox(), nicCombo = new ThemedComboBox();
    private readonly SegmentedChoice netModeChoice = new SegmentedChoice(new[] { "仅物理", "全部", "指定网卡" });
    private readonly Label hwStatusTitle = new Label(), hwStatusDetail = new Label();

    private readonly Panel subBackup = new Panel();
    private readonly ActionButton backupBackBtn = new ActionButton(), exportBtn = new ActionButton(), importBtn = new ActionButton();
    private readonly Label subBackupTitle = new Label(), backupLabel = new Label(), verKeyLabel = new Label(), verValLabel = new Label(), srcKeyLabel = new Label(), srcValLabel = new Label();
    private readonly CleanCard backupCard = new CleanCard();
    private readonly DrillRow quitRow = new DrillRow();

    // Floating Save Pill + Overlay Popover
    private readonly FloatingSavePill savePill = new FloatingSavePill();
    private readonly OverlayHost overlay = new OverlayHost();
    private readonly CleanCard popCard = new CleanCard();
    private readonly Label popTitle = new Label();
    private readonly GlyphButton popCloseBtn = new GlyphButton { Glyph = "close" };
    private readonly Panel popBody = new Panel();
    private Color popDotColor = Color.Transparent;

    private readonly ToolTip tips = new ToolTip { AutoPopDelay = 16000 };
    private string activePrefSub = "root";
    private string activePopModule, activePopMetric;
    private string formError, statusNote, lastPermission = "等待检查硬件读取权限…", lastMessage = "";
    private bool updating, discovering, initialized, closeConfirmed;
    private int lastSweep;

    public SettingsForm(Screen screen, AppSettings current, MetricInfo[] metrics, string message,
        Action<AppSettings> applySettings, Action requestDiscovery, ContextMenuStrip monitorMenu,
        Func<AppSettings, string> previewLayout = null, int initialPage = -1)
    {
        original = current.Copy();
        draft = current.Copy();
        selectedIds = new List<string>(current.MetricIds ?? new string[0]);
        apply = applySettings;
        this.requestDiscovery = requestDiscovery;
        this.monitorMenu = monitorMenu;
        this.previewLayout = previewLayout;

        Text = "SideStrip 设置";
        AccessibleName = "SideStrip 监控设置";
        FormBorderStyle = FormBorderStyle.None;
        AutoScaleMode = AutoScaleMode.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = true;
        TopMost = true;
        DoubleBuffered = true;
        KeyPreview = true;
        try { windowIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); Icon = windowIcon; } catch { }

        Bounds = new Rectangle(screen.Bounds.Right - 740, screen.Bounds.Top + 14, 724, 524);
        scale = Native.GetDpiForWindow(Handle) / 96f;
        var area = screen.WorkingArea;
        if (area.Width < P(724) + P(28) || area.Height < P(524) + P(28)) area = screen.Bounds;
        Size = new Size(Math.Min(P(724), area.Width - P(28)), Math.Min(P(524), area.Height - P(28)));
        Location = new Point(area.Right - Width - P(14), area.Top + P(14));

        if (current.WindowX.HasValue && current.WindowY.HasValue)
        {
            var saved = new Rectangle(current.WindowX.Value, current.WindowY.Value, Width, Height);
            if (Screen.AllScreens.Any(sc => sc.WorkingArea.IntersectsWith(saved)))
                Location = new Point(current.WindowX.Value, current.WindowY.Value);
        }

        bodyFont = new Font("Microsoft YaHei UI", 13f * scale, FontStyle.Regular, GraphicsUnit.Pixel);
        bodyBoldFont = new Font("Microsoft YaHei UI", 13f * scale, FontStyle.Bold, GraphicsUnit.Pixel);
        smallFont = new Font("Microsoft YaHei UI", 11.5f * scale, FontStyle.Regular, GraphicsUnit.Pixel);
        smallBoldFont = new Font("Microsoft YaHei UI", 11.5f * scale, FontStyle.Bold, GraphicsUnit.Pixel);
        brandFont = new Font("Microsoft YaHei UI", 13.5f * scale, FontStyle.Bold, GraphicsUnit.Pixel);
        subTitleFont = new Font("Microsoft YaHei UI", 14f * scale, FontStyle.Bold, GraphicsUnit.Pixel);
        monoFont = new Font("Consolas", 11f * scale, FontStyle.Regular, GraphicsUnit.Pixel);
        Font = bodyFont;
        colors = Palette.For(current.Theme, current.Accent);
        int round = 2; Native.DwmSetWindowAttribute(Handle, 33, ref round, sizeof(int));

        BuildHeader();
        BuildPages(current);
        BuildOverlayAndSavePill();
        WireEvents();

        LoadDraftIntoControls(current);
        initialized = true;
        Arrange();
        SelectPage(initialPage < 0 ? 0 : initialPage);
        ApplyPalette();
        UpdateMetrics(metrics, message, false);
        SyncAllViews();
        UpdateSavePill();

        FormClosing += (sender, e) => {
            if (e.CloseReason != CloseReason.UserClosing || closeConfirmed || !initialized || !IsChanged()) return;
            e.Cancel = true;
            var choice = MessageBox.Show(this, "有未应用的更改。要应用后再关闭吗？\r\n选择“否”将丢弃这些更改。",
                "SideStrip 设置", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button1);
            if (choice == DialogResult.Cancel) return;
            if (choice == DialogResult.Yes) { Save(true); return; }
            closeConfirmed = true; Close();
        };
    }

    private int P(float dip) { return (int)Math.Round(dip * scale); }

    private void DragWindow(object sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        Native.ReleaseCapture();
        Native.SendMessage(Handle, 0xA1, new IntPtr(2), IntPtr.Zero);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape)
        {
            if (overlay.Visible) { CloseOverlay(); return true; }
            if (topTabs.SelectedIndex == 2 && activePrefSub != "root") { ShowPrefSub("root"); return true; }
            Close();
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void WndProc(ref Message message)
    {
        if (message.Msg == 0x1A && colors != null && draft != null && draft.Theme == "System")
            ApplyPalette();
        else if (message.Msg == 0x7E && initialized)
        {
            BeginInvoke((Action)delegate {
                if (IsDisposed || !initialized) return;
                RefreshMonitorVisual();
                SyncHeroStrips();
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
            tips.Dispose();
            foreach (var f in new[] { bodyFont, bodyBoldFont, smallFont, smallBoldFont, brandFont, subTitleFont, monoFont })
                if (f != null) f.Dispose();
        }
    }

    private sealed class Choice
    {
        public readonly string Key, Caption;
        public Choice(string key, string caption) { Key = key; Caption = caption; }
        public override string ToString() { return Caption; }
    }
}
