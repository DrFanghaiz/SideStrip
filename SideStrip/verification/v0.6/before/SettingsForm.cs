using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

internal sealed class SettingsForm : Form
{
    private static readonly string[] Themes = { "Light", "Dark", "System" };
    private static readonly int[] Intervals = { 500, 1000, 2000, 5000 };
    private readonly AppSettings original, draft;
    private readonly Action<AppSettings> apply;
    private readonly Action requestDiscovery;
    private readonly Func<AppSettings, string> previewLayout;
    private readonly Action requestElevation;
    private readonly float scale;
    private readonly Font bodyFont, smallFont, titleFont;
    private readonly Panel header = new Panel(), pages = new Panel(), footer = new Panel();
    private readonly Panel metricPage = new Panel(), appearancePage = new Panel(), searchFrame = new Panel(), labelFrame = new Panel();
    private readonly ThemedComboBox monitor = new ThemedComboBox(), gpu = new ThemedComboBox(), groupFilter = new ThemedComboBox(), precision = new ThemedComboBox();
    private readonly SegmentedChoice pageChoice = new SegmentedChoice(new[] { "显示指标", "外观与采集" });
    private readonly SegmentedChoice themeChoice = new SegmentedChoice(new[] { "浅色", "深色", "跟随系统" });
    private readonly SegmentedChoice intervalChoice = new SegmentedChoice(new[] { "0.5 秒", "1 秒", "2 秒", "5 秒" });
    private readonly SegmentedChoice libraryScope = new SegmentedChoice(new[] { "常用指标", "全部指标" });
    private readonly GlyphButton dismiss = new GlyphButton();
    private readonly TextBox metricSearch = new TextBox(), shortLabel = new TextBox(), metricDetail = new TextBox(), permissionStatus = new TextBox();
    private readonly ToolTip tips = new ToolTip();
    private readonly ListView metricList = new ListView();
    private readonly ListBox selectedList = new ListBox();
    private readonly ImageList rowHeight = new ImageList();
    private readonly Label status = new Label(), context = new Label(), metricCount = new Label(), draftStatus = new Label();
    private readonly Label resultCount = new Label(), emptyLibrary = new Label(), discoveryStatus = new Label(), layoutPreview = new Label();
    private readonly ActionButton save = new ActionButton(), cancel = new ActionButton(), barMenu = new ActionButton();
    private readonly ActionButton moveUp = new ActionButton(), moveDown = new ActionButton(), removeMetric = new ActionButton();
    private readonly ActionButton discover = new ActionButton(), addFiltered = new ActionButton(), removeFiltered = new ActionButton();
    private readonly ActionButton resetStyle = new ActionButton(), elevate = new ActionButton();
    private readonly HashSet<string> commonIds = new HashSet<string>(MetricCatalog.Common().Select(m => m.Id), StringComparer.Ordinal);
    private readonly List<string> selectedIds;
    private readonly Dictionary<string, MetricInfo> catalogue = new Dictionary<string, MetricInfo>(StringComparer.Ordinal);
    private MetricInfo[] metricSnapshot = new MetricInfo[0];
    private Palette colors;
    private string formError, lastMessage;
    private bool updatingLists, updatingStyle, discovering;
    private string detailId;

    public SettingsForm(Screen screen, AppSettings current, MetricInfo[] metrics, string message,
        Action<AppSettings> applySettings, Action requestDiscovery, ContextMenuStrip monitorMenu,
        Func<AppSettings, string> previewLayout = null, Action requestElevation = null)
    {
        original = current.Copy();
        draft = current.Copy();
        selectedIds = new List<string>(current.MetricIds);
        apply = applySettings;
        this.requestDiscovery = requestDiscovery;
        this.previewLayout = previewLayout;
        this.requestElevation = requestElevation;
        Text = "SideStrip 设置";
        AccessibleName = "SideStrip 监控设置";
        FormBorderStyle = FormBorderStyle.None;
        AutoScaleMode = AutoScaleMode.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = true;
        TopMost = true;
        Bounds = new Rectangle(screen.Bounds.Right - 694, screen.Bounds.Top + 14, 680, 760);
        scale = Native.GetDpiForWindow(Handle) / 96f;
        Rectangle area = screen.WorkingArea;
        if (area.Width < P(680) + P(28) || area.Height < P(760) + P(28)) area = screen.Bounds;
        Size = new Size(Math.Min(P(680), area.Width - P(28)), Math.Min(P(760), area.Height - P(28)));
        Location = new Point(area.Right - Width - P(14), area.Top + P(14));
        bodyFont = new Font("Microsoft YaHei UI", 13 * scale, FontStyle.Regular, GraphicsUnit.Pixel);
        smallFont = new Font("Microsoft YaHei UI", 11 * scale, FontStyle.Regular, GraphicsUnit.Pixel);
        titleFont = new Font("Microsoft YaHei UI", 20 * scale, FontStyle.Bold, GraphicsUnit.Pixel);
        Font = bodyFont;
        colors = Palette.For(current.Theme);
        DoubleBuffered = true;
        int round = 2;
        Native.DwmSetWindowAttribute(Handle, 33, ref round, sizeof(int));

        header.Name = "settingsHeader";
        header.Dock = DockStyle.Top;
        header.Height = P(128);
        header.Paint += PaintHeader;
        header.MouseDown += DragWindow;
        pages.Name = "settingsContent";
        pages.Dock = DockStyle.Fill;
        footer.Name = "settingsFooter";
        footer.Dock = DockStyle.Bottom;
        footer.Height = P(104);
        footer.Paint += delegate(object sender, PaintEventArgs e) {
            using (var pen = new Pen(colors.Line)) e.Graphics.DrawLine(pen, 0, 0, footer.Width, 0);
        };
        Controls.Add(pages);
        Controls.Add(footer);
        Controls.Add(header);

        var heading = AddLabel(header, "监控设置", 70, 22, 470, 29, titleFont);
        heading.MouseDown += DragWindow;
        ConfigureLabel(header, context, "", 70, 55, 514, 20, smallFont);
        context.Name = "monitorContext";
        context.MouseDown += DragWindow;
        dismiss.Name = "dismiss";
        dismiss.Glyph = "close";
        dismiss.RoundBackground = true;
        dismiss.SetBounds(P(630), P(24), P(26), P(26));
        dismiss.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        dismiss.AccessibleName = "关闭设置，不保存更改";
        dismiss.Click += delegate { Close(); };
        header.Controls.Add(dismiss);
        ConfigureSegment(header, pageChoice, "settingsPage", "设置分类", 24, 87, 632, 36);
        pageChoice.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

        foreach (var page in new[] { metricPage, appearancePage })
        {
            page.Dock = DockStyle.Fill;
            page.AutoScroll = true;
            page.AutoScrollMinSize = new Size(P(656), P(528));
            pages.Controls.Add(page);
        }
        metricPage.Name = "metricsPage";
        appearancePage.Name = "appearancePage";
        appearancePage.Visible = false;
        metricPage.BringToFront();
        pageChoice.SelectedIndexChanged += delegate {
            metricPage.Visible = pageChoice.SelectedIndex == 0;
            appearancePage.Visible = pageChoice.SelectedIndex == 1;
            (pageChoice.SelectedIndex == 0 ? metricPage : appearancePage).BringToFront();
        };

        ConfigureSegment(metricPage, libraryScope, "libraryScope", "指标库范围", 24, 8, 232, 32);
        ConfigureLabel(metricPage, metricCount, "", 398, 10, 258, 23, bodyFont);
        metricCount.Name = "metricCount";
        searchFrame.SetBounds(P(24), P(50), P(218), P(34));
        searchFrame.Paint += delegate(object sender, PaintEventArgs e) {
            using (var path = Ui.Round(new RectangleF(0, 0, searchFrame.Width - 1, searchFrame.Height - 1), P(7)))
            using (var pen = new Pen(metricSearch.Focused ? colors.Accent : colors.Line)) e.Graphics.DrawPath(pen, path);
        };
        metricPage.Controls.Add(searchFrame);
        metricSearch.Name = "metricSearch";
        metricSearch.AccessibleName = "搜索指标或设备";
        metricSearch.AccessibleDescription = "按指标名称、设备名称或单位筛选指标库；不改变已选择的指标。";
        metricSearch.BorderStyle = BorderStyle.None;
        metricSearch.Font = bodyFont;
        metricSearch.SetBounds(P(10), P(8), P(198), P(22));
        metricSearch.GotFocus += delegate { searchFrame.Invalidate(); };
        metricSearch.LostFocus += delegate { searchFrame.Invalidate(); };
        searchFrame.Controls.Add(metricSearch);
        ConfigureCombo(metricPage, groupFilter, "groupFilter", "指标分类", 250, 50, 128);
        groupFilter.Items.Add(new Choice("", "全部分类"));
        groupFilter.SelectedIndex = 0;

        metricList.Name = "metricList";
        metricList.AccessibleName = "可选指标库";
        metricList.AccessibleDescription = "勾选以添加到横条；取消勾选以移除。支持空格键切换，指标按右侧已选列表顺序显示。";
        metricList.SetBounds(P(24), P(96), P(354), P(230));
        metricList.Font = bodyFont;
        metricList.View = View.Details;
        metricList.CheckBoxes = true;
        metricList.FullRowSelect = true;
        metricList.MultiSelect = false;
        metricList.HideSelection = false;
        metricList.BorderStyle = BorderStyle.None;
        metricList.HeaderStyle = ColumnHeaderStyle.Nonclickable;
        metricList.ShowItemToolTips = true;
        metricList.OwnerDraw = true;
        metricList.DrawColumnHeader += delegate(object sender, DrawListViewColumnHeaderEventArgs e) {
            using (var brush = new SolidBrush(colors.Surface)) e.Graphics.FillRectangle(brush, e.Bounds);
            TextRenderer.DrawText(e.Graphics, e.Header.Text, smallFont, new Rectangle(e.Bounds.Left + P(5), e.Bounds.Top, e.Bounds.Width - P(10), e.Bounds.Height), colors.Muted,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        };
        metricList.DrawItem += delegate(object sender, DrawListViewItemEventArgs e) { e.DrawDefault = true; };
        metricList.DrawSubItem += delegate(object sender, DrawListViewSubItemEventArgs e) { e.DrawDefault = true; };
        metricList.Columns.Add("指标", P(205));
        metricList.Columns.Add("设备", P(128));
        rowHeight.ImageSize = new Size(1, P(29));
        metricList.SmallImageList = rowHeight;
        metricList.ItemCheck += MetricChecked;
        metricList.SelectedIndexChanged += delegate {
            if (metricList.SelectedItems.Count != 0) detailId = (string)metricList.SelectedItems[0].Tag;
            UpdateDetail();
        };
        metricList.GotFocus += delegate {
            if (metricList.SelectedItems.Count != 0) detailId = (string)metricList.SelectedItems[0].Tag;
            UpdateDetail();
        };
        metricPage.Controls.Add(metricList);
        ConfigureLabel(metricPage, emptyLibrary, "正在载入指标库…", 38, 145, 324, 66, smallFont);
        emptyLibrary.Name = "emptyLibrary";
        emptyLibrary.TextAlign = ContentAlignment.MiddleCenter;
        emptyLibrary.BackColor = colors.Surface;
        emptyLibrary.BringToFront();

        selectedList.Name = "selectedList";
        selectedList.AccessibleName = "已选指标，按横条显示顺序排列";
        selectedList.AccessibleDescription = "选择条目后可上移、下移或移除。Alt 加上、下箭头调整顺序，Delete 移除。";
        selectedList.SetBounds(P(398), P(42), P(258), P(284));
        selectedList.Font = bodyFont;
        selectedList.BorderStyle = BorderStyle.None;
        selectedList.DrawMode = DrawMode.OwnerDrawFixed;
        selectedList.ItemHeight = P(43);
        selectedList.IntegralHeight = false;
        selectedList.DrawItem += DrawSelectedMetric;
        selectedList.SelectedIndexChanged += delegate {
            detailId = SelectedMetricId;
            UpdateOrderButtons(); LoadStyleEditor(); UpdateDetail();
        };
        selectedList.GotFocus += delegate { detailId = SelectedMetricId; UpdateDetail(); };
        selectedList.KeyDown += delegate(object sender, KeyEventArgs e) {
            if (e.KeyCode == Keys.Delete) { RemoveSelected(); e.Handled = true; }
            else if (e.Alt && (e.KeyCode == Keys.Up || e.KeyCode == Keys.Down))
            { MoveSelected(e.KeyCode == Keys.Up ? -1 : 1); e.Handled = true; }
            if (e.Handled) e.SuppressKeyPress = true;
        };
        metricPage.Controls.Add(selectedList);
        ConfigureLabel(metricPage, resultCount, "", 264, 14, 114, 21, smallFont);
        resultCount.Name = "resultCount";
        resultCount.TextAlign = ContentAlignment.MiddleRight;
        ConfigureButton(metricPage, addFiltered, "addFiltered", "添加筛选结果", 24, 334, 172);
        addFiltered.AccessibleName = "将当前筛选结果全部添加到横条";
        addFiltered.Click += delegate {
            foreach (ListViewItem item in metricList.Items)
            {
                string id = (string)item.Tag;
                if (!selectedIds.Contains(id)) selectedIds.Add(id);
            }
            RefreshSelectedList(null);
            SyncChecks();
            SettingsChanged(addFiltered, EventArgs.Empty);
        };
        ConfigureButton(metricPage, removeFiltered, "removeFiltered", "移除筛选结果", 206, 334, 172);
        removeFiltered.AccessibleName = "仅移除当前筛选结果中匹配的已选指标";
        removeFiltered.AccessibleDescription = "其他已选指标及其显示顺序保持不变。";
        removeFiltered.Click += delegate {
            string selectedId = SelectedMetricId;
            var matches = new HashSet<string>(metricList.Items.Cast<ListViewItem>().Select(item => (string)item.Tag), StringComparer.Ordinal);
            selectedIds.RemoveAll(id => matches.Contains(id));
            RefreshSelectedList(selectedId);
            SyncChecks();
            SettingsChanged(removeFiltered, EventArgs.Empty);
        };
        ConfigureButton(metricPage, moveUp, "moveUp", "上移", 398, 334, 80);
        ConfigureButton(metricPage, moveDown, "moveDown", "下移", 487, 334, 80);
        ConfigureButton(metricPage, removeMetric, "removeMetric", "移除", 576, 334, 80);
        moveUp.Click += delegate { MoveSelected(-1); };
        moveDown.Click += delegate { MoveSelected(1); };
        removeMetric.Click += delegate { RemoveSelected(); };
        AddLabel(metricPage, "指标详情", 24, 378, 354, 22, smallFont);
        ConfigureReadOnly(metricPage, metricDetail, "metricDetail", "当前指标的设备、采集来源和读取状态", 24, 408, 354, 110);
        AddLabel(metricPage, "简称 · 留空使用默认", 398, 378, 172, 22, smallFont);
        ConfigureButton(metricPage, resetStyle, "resetStyle", "恢复默认", 574, 372, 82);
        resetStyle.Quiet = true;
        resetStyle.AccessibleName = "恢复当前指标的默认简称和精度";
        labelFrame.SetBounds(P(398), P(408), P(258), P(34));
        labelFrame.Paint += delegate(object sender, PaintEventArgs e) {
            using (var path = Ui.Round(new RectangleF(0, 0, labelFrame.Width - 1, labelFrame.Height - 1), P(7)))
            using (var pen = new Pen(shortLabel.Focused ? colors.Accent : colors.Line)) e.Graphics.DrawPath(pen, path);
        };
        metricPage.Controls.Add(labelFrame);
        shortLabel.Name = "shortLabel";
        shortLabel.AccessibleName = "所选指标的横条简称，留空使用默认";
        shortLabel.BorderStyle = BorderStyle.None;
        shortLabel.Font = bodyFont;
        shortLabel.MaxLength = 24;
        shortLabel.SetBounds(P(10), P(8), P(238), P(22));
        shortLabel.GotFocus += delegate { labelFrame.Invalidate(); };
        shortLabel.LostFocus += delegate { labelFrame.Invalidate(); };
        labelFrame.Controls.Add(shortLabel);
        AddLabel(metricPage, "精度", 398, 453, 56, 24, smallFont);
        ConfigureCombo(metricPage, precision, "precision", "所选指标的显示精度", 454, 448, 202);
        precision.Items.AddRange(new object[] { "自动", "整数", "1 位小数", "2 位小数" });
        precision.SelectedIndex = 0;
        shortLabel.TextChanged += MetricStyleChanged;
        precision.SelectionChangeCommitted += MetricStyleChanged;
        resetStyle.Click += delegate {
            string id = SelectedMetricId;
            if (id == null) return;
            draft.MetricStyles.Remove(id);
            MetricInfo metric;
            if (catalogue.TryGetValue(id, out metric))
                ((Choice)selectedList.SelectedItem).Caption = MetricCatalog.DisplayName(metric, draft.StyleFor(id)) + " · " + metric.Device;
            LoadStyleEditor(); selectedList.Invalidate(); UpdateDetail(); SettingsChanged(resetStyle, EventArgs.Empty);
        };
        ConfigureLabel(metricPage, layoutPreview, "自动换行，全部同时显示", 398, 487, 258, 20, smallFont);
        layoutPreview.Name = "layoutPreview";
        var layoutNote = AddLabel(metricPage, "数值变长时，实际行数可能增加。", 398, 508, 258, 17, smallFont);
        layoutNote.Name = "layoutNote";

        AddLabel(appearancePage, "外观", 24, 14, 632, 22, smallFont);
        ConfigureSegment(appearancePage, themeChoice, "themeChoice", "外观主题", 24, 47, 632, 36);
        themeChoice.SelectedIndex = Array.IndexOf(Themes, current.Theme);
        AddLabel(appearancePage, "停靠显示器", 24, 122, 170, 30, bodyFont);
        ConfigureCombo(appearancePage, monitor, "monitor", "停靠显示器", 200, 118, 456);
        foreach (var item in Screen.AllScreens)
        {
            string caption = item.DeviceName.Replace(@"\\.\DISPLAY", "显示器 ") + (item.Primary ? " · 主屏" : " · 副屏");
            monitor.Items.Add(new Choice(item.DeviceName, caption));
        }
        SelectChoice(monitor, current.MonitorId);
        AddLabel(appearancePage, "刷新间隔", 24, 180, 170, 30, bodyFont);
        ConfigureSegment(appearancePage, intervalChoice, "intervalChoice", "刷新间隔", 200, 176, 456, 36);
        intervalChoice.SelectedIndex = Array.IndexOf(Intervals, current.IntervalMs);
        AddLabel(appearancePage, "默认显卡", 24, 238, 170, 30, bodyFont);
        ConfigureCombo(appearancePage, gpu, "gpu", "常用 GPU 指标的默认显卡", 200, 234, 456);
        gpu.Items.Add(new Choice("", "自动选择"));
        if (current.GpuId.Length != 0) gpu.Items.Add(new Choice(current.GpuId, "已保存显卡 · 暂不可用"));
        SelectChoice(gpu, current.GpuId);
        AddLabel(appearancePage, "默认显卡用于常用 GPU 指标。指标库中的设备专属指标始终绑定对应设备，可同时显示多块显卡。", 24, 286, 632, 44, smallFont);
        AddLabel(appearancePage, "指标发现", 24, 360, 436, 25, bodyFont);
        ConfigureButton(appearancePage, discover, "discover", "刷新指标库", 506, 354, 150);
        discover.AccessibleName = "重新发现当前硬件可提供的监控指标";
        discover.Click += delegate {
            discovering = true;
            ClearError();
            UpdateStatus();
            requestDiscovery();
        };
        ConfigureLabel(appearancePage, discoveryStatus, "", 24, 400, 632, 48, smallFont);
        discoveryStatus.Name = "discoveryStatus";
        AddLabel(appearancePage, "硬件读取权限", 24, 460, 390, 25, bodyFont);
        ConfigureButton(appearancePage, elevate, "elevate", "以管理员重启", 484, 454, 172);
        elevate.Enabled = false;
        elevate.AccessibleDescription = "仅点击并确认后请求管理员权限；当前未保存的设置草稿会丢弃。";
        elevate.Click += delegate {
            if (MessageBox.Show(this, "将使用管理员权限重新启动 SideStrip。未保存的设置更改将丢弃；Windows 会询问是否允许。\n\n是否继续？",
                "以管理员重启", MessageBoxButtons.OKCancel, MessageBoxIcon.Information) == DialogResult.OK)
                this.requestElevation();
        };
        ConfigureReadOnly(appearancePage, permissionStatus, "permissionStatus", "当前硬件读取权限状态", 24, 500, 632, 70);
        permissionStatus.Text = "正在检查硬件读取权限…";
        AddLabel(appearancePage, "暂不可用项会保留，读取失败显示「—」。管理员权限只解决访问限制，传感器是否提供数据仍取决于硬件与驱动。", 24, 586, 632, 44, smallFont);
        appearancePage.AutoScrollMinSize = new Size(P(656), P(644));

        ConfigureLabel(footer, status, "", 24, 10, 632, 38, smallFont);
        status.Name = "sensorStatus";
        status.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        status.AccessibleName = "指标读取状态";
        ConfigureLabel(footer, draftStatus, "保存后应用", 134, 65, 300, 21, smallFont);
        draftStatus.Name = "draftStatus";
        ConfigureButton(footer, barMenu, "barMenu", "更多", 24, 58, 82);
        barMenu.Quiet = true;
        barMenu.AccessibleName = "SideStrip 菜单，隐藏横条或退出";
        ConfigureButton(footer, cancel, "cancel", "取消", 478, 58, 78);
        ConfigureButton(footer, save, "save", "保存", 568, 58, 88);
        save.Primary = true;
        cancel.Anchor = save.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        barMenu.Click += delegate { monitorMenu.Show(barMenu, new Point(0, barMenu.Height)); };
        cancel.Click += delegate { Close(); };
        save.Click += Save;
        CancelButton = cancel;
        AcceptButton = save;

        metricSearch.TextChanged += delegate { RebuildMetricList(); };
        groupFilter.SelectionChangeCommitted += delegate { RebuildMetricList(); };
        libraryScope.SelectedIndexChanged += delegate { RebuildGroups(); RebuildMetricList(); };
        themeChoice.SelectedIndexChanged += SettingsChanged;
        intervalChoice.SelectedIndexChanged += SettingsChanged;
        monitor.SelectionChangeCommitted += SettingsChanged;
        gpu.SelectionChangeCommitted += SettingsChanged;
        ApplyPalette();
        RefreshSelectedList(null);
        UpdateMetrics(metrics, message, false);
        RebuildMetricList();
        UpdateDraftStatus();
    }

    private int P(float value) { return (int)Math.Round(value * scale); }
    private Label AddLabel(Control parent, string text, int x, int y, int w, int h, Font font)
    {
        var control = new Label();
        ConfigureLabel(parent, control, text, x, y, w, h, font);
        return control;
    }
    private void ConfigureLabel(Control parent, Label control, string text, int x, int y, int w, int h, Font font)
    {
        control.Text = text;
        control.Font = font;
        control.AutoEllipsis = true;
        control.SetBounds(P(x), P(y), P(w), P(h));
        parent.Controls.Add(control);
    }
    private void ConfigureReadOnly(Control parent, TextBox control, string name, string accessibleName, int x, int y, int w, int h)
    {
        control.Name = name;
        control.AccessibleName = accessibleName;
        control.Font = smallFont;
        control.Multiline = true;
        control.ReadOnly = true;
        control.BorderStyle = BorderStyle.None;
        control.ScrollBars = ScrollBars.Vertical;
        control.SetBounds(P(x), P(y), P(w), P(h));
        parent.Controls.Add(control);
    }
    private void ConfigureCombo(Control parent, ThemedComboBox control, string name, string accessibleName, int x, int y, int w)
    {
        control.Name = name;
        control.AccessibleName = accessibleName;
        control.Font = bodyFont;
        control.ScaleFactor = scale;
        control.SetBounds(P(x), P(y), P(w), P(34));
        parent.Controls.Add(control);
    }
    private void ConfigureSegment(Control parent, SegmentedChoice control, string name, string accessibleName, int x, int y, int w, int h)
    {
        control.Name = name;
        control.AccessibleName = accessibleName;
        control.Font = bodyFont;
        control.ScaleFactor = scale;
        control.SetBounds(P(x), P(y), P(w), P(h));
        parent.Controls.Add(control);
    }
    private void ConfigureButton(Control parent, ActionButton control, string name, string text, int x, int y, int w)
    {
        control.Name = name;
        control.Text = text;
        control.AccessibleName = text;
        control.Font = bodyFont;
        control.ScaleFactor = scale;
        control.SetBounds(P(x), P(y), P(w), P(32));
        parent.Controls.Add(control);
    }
    private static void SelectChoice(ThemedComboBox box, string key)
    {
        for (int i = 0; i < box.Items.Count; i++)
            if (((Choice)box.Items[i]).Key == key) { box.SelectedIndex = i; return; }
    }
    private string ThemeChoice { get { return Themes[themeChoice.SelectedIndex]; } }
    private string SelectedMetricId { get { return selectedList.SelectedItem == null ? null : ((Choice)selectedList.SelectedItem).Key; } }

    private void ApplyPalette()
    {
        colors = Palette.For(ThemeChoice);
        BackColor = colors.Background;
        ForeColor = colors.Ink;
        ApplyColors(this);
        foreach (var area in new Control[] { footer, metricList, selectedList, emptyLibrary, searchFrame, metricSearch, labelFrame, shortLabel, metricDetail, permissionStatus }) area.BackColor = colors.Surface;
        foreach (Control control in footer.Controls) control.BackColor = colors.Surface;
        if (formError != null) status.ForeColor = colors.Warning;
        Invalidate(true);
    }
    private void ApplyColors(Control parent)
    {
        foreach (Control control in parent.Controls)
        {
            control.BackColor = colors.Background;
            control.ForeColor = control is Label && control.Font == smallFont ? colors.Muted : colors.Ink;
            var button = control as ActionButton;
            if (button != null) button.Colors = colors;
            var glyph = control as GlyphButton;
            if (glyph != null) glyph.Colors = colors;
            var segment = control as SegmentedChoice;
            if (segment != null) segment.Colors = colors;
            ApplyColors(control);
        }
    }

    public void UpdateMetrics(MetricInfo[] metrics, string message, bool isDiscovering)
    {
        lastMessage = message;
        discovering = isDiscovering;
        if (metrics != null)
        {
            bool changed = metrics.Length != metricSnapshot.Length;
            if (!changed)
                for (int i = 0; i < metrics.Length; i++)
                {
                    var before = metricSnapshot[i];
                    var after = metrics[i];
                    if (before.Id != after.Id || before.Name != after.Name || before.ShortName != after.ShortName ||
                        before.Group != after.Group || before.Device != after.Device || before.DeviceId != after.DeviceId || before.Unit != after.Unit)
                    { changed = true; break; }
                }
            metricSnapshot = metrics;
            catalogue.Clear();
            foreach (var metric in metrics) catalogue.Add(metric.Id, metric);
            if (changed)
            {
                string selectedId = SelectedMetricId;
                RebuildGroups();
                RebuildMetricList();
                RefreshSelectedList(selectedId);
                UpdateGpuChoices();
                UpdateLayoutPreview();
            }
            UpdateDetail();
        }
        UpdateStatus();
    }
    private void RebuildGroups()
    {
        string selected = ((Choice)groupFilter.SelectedItem).Key;
        groupFilter.Items.Clear();
        groupFilter.SelectedIndex = -1;
        groupFilter.Items.Add(new Choice("", "全部分类"));
        foreach (string group in metricSnapshot.Where(InScope).Select(m => m.Group).Distinct(StringComparer.Ordinal))
            groupFilter.Items.Add(new Choice(group, group));
        SelectChoice(groupFilter, selected);
        if (groupFilter.SelectedIndex < 0) groupFilter.SelectedIndex = 0;
    }
    private bool InScope(MetricInfo metric) { return libraryScope.SelectedIndex == 1 || commonIds.Contains(metric.Id); }
    private void RebuildMetricList()
    {
        string selectedId = metricList.SelectedItems.Count == 0 ? null : (string)metricList.SelectedItems[0].Tag;
        string topId = metricList.TopItem == null ? null : (string)metricList.TopItem.Tag;
        string query = metricSearch.Text.Trim();
        string group = ((Choice)groupFilter.SelectedItem).Key;
        updatingLists = true;
        metricList.BeginUpdate();
        metricList.Items.Clear();
        foreach (var metric in metricSnapshot)
        {
            if (!InScope(metric)) continue;
            if (group.Length != 0 && metric.Group != group) continue;
            string searchable = metric.Name + " " + MetricCatalog.DisplayName(metric, draft.StyleFor(metric.Id)) + " " + metric.Device + " " + metric.Group + " " + metric.Unit;
            if (query.Length != 0 && searchable.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0) continue;
            var item = new ListViewItem(metric.Name) { Name = metric.Id, Tag = metric.Id, Checked = selectedIds.Contains(metric.Id) };
            item.SubItems.Add(metric.Device);
            item.ToolTipText = metric.Name + " · " + metric.Device + (string.IsNullOrEmpty(metric.Unit) ? "" : " · " + metric.Unit) + "\n" + MetricCatalog.SourceOf(metric);
            metricList.Items.Add(item);
            if (metric.Id == selectedId) item.Selected = true;
        }
        metricList.EndUpdate();
        updatingLists = false;
        if (topId != null && metricList.Items.ContainsKey(topId)) metricList.TopItem = metricList.Items[topId];
        emptyLibrary.Visible = metricList.Items.Count == 0;
        emptyLibrary.Text = metricSnapshot.Length == 0 ? (discovering ? "正在发现硬件指标…" : "暂无指标。请在「外观与采集」中刷新指标库。") : "没有匹配结果。\n尝试其他关键词或分类。";
        resultCount.Text = metricList.Items.Count + " / " + metricSnapshot.Count(InScope) + " 项";
        resultCount.AccessibleName = "当前筛选 " + metricList.Items.Count + " 项，共 " + metricSnapshot.Length + " 项指标";
        addFiltered.Enabled = metricList.Items.Count != 0;
        UpdateOrderButtons();
        UpdateDetail();
    }
    private void MetricChecked(object sender, ItemCheckEventArgs e)
    {
        if (updatingLists) return;
        string id = (string)metricList.Items[e.Index].Tag;
        if (e.NewValue == CheckState.Checked) { if (!selectedIds.Contains(id)) selectedIds.Add(id); }
        else selectedIds.Remove(id);
        RefreshSelectedList(id);
        SettingsChanged(metricList, EventArgs.Empty);
    }
    private void SyncChecks()
    {
        updatingLists = true;
        foreach (ListViewItem item in metricList.Items) item.Checked = selectedIds.Contains((string)item.Tag);
        updatingLists = false;
    }
    private void RefreshSelectedList(string preferredId)
    {
        int top = selectedList.TopIndex;
        int oldIndex = selectedList.SelectedIndex;
        selectedList.BeginUpdate();
        selectedList.Items.Clear();
        foreach (string id in selectedIds)
        {
            MetricInfo metric;
            string caption = catalogue.TryGetValue(id, out metric) && metric.Group != "暂不可用" ? MetricCatalog.DisplayName(metric, draft.StyleFor(id)) + " · " + metric.Device : "暂不可用 · " + id;
            selectedList.Items.Add(new Choice(id, caption));
        }
        if (preferredId != null && selectedIds.Contains(preferredId)) selectedList.SelectedIndex = selectedIds.IndexOf(preferredId);
        else if (selectedIds.Count != 0) selectedList.SelectedIndex = Math.Min(Math.Max(0, oldIndex), selectedIds.Count - 1);
        if (selectedIds.Count != 0) selectedList.TopIndex = Math.Min(top, selectedIds.Count - 1);
        selectedList.EndUpdate();
        metricCount.Text = "已选 " + selectedIds.Count + " 项 · 显示顺序";
        UpdateOrderButtons();
    }
    private void DrawSelectedMetric(object sender, DrawItemEventArgs e)
    {
        if (e.Index < 0) return;
        string id = ((Choice)selectedList.Items[e.Index]).Key;
        MetricInfo metric;
        bool known = catalogue.TryGetValue(id, out metric) && metric.Group != "暂不可用";
        bool selected = (e.State & DrawItemState.Selected) != 0;
        using (var brush = new SolidBrush(selected ? colors.Hover : colors.Surface)) e.Graphics.FillRectangle(brush, e.Bounds);
        var number = new Rectangle(e.Bounds.Left + P(8), e.Bounds.Top, P(28), e.Bounds.Height);
        TextRenderer.DrawText(e.Graphics, (e.Index + 1).ToString("00"), smallFont, number, colors.Muted,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        var name = new Rectangle(e.Bounds.Left + P(38), e.Bounds.Top + P(5), e.Bounds.Width - P(48), P(20));
        var device = new Rectangle(name.Left, e.Bounds.Top + P(25), name.Width, P(16));
        TextRenderer.DrawText(e.Graphics, known ? MetricCatalog.DisplayName(metric, draft.StyleFor(id)) : "暂不可用", bodyFont, name, colors.Ink,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        TextRenderer.DrawText(e.Graphics, known ? metric.Device : id, smallFont, device, colors.Muted,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        if ((e.State & DrawItemState.Focus) != 0) e.DrawFocusRectangle();
    }
    private void UpdateOrderButtons()
    {
        int index = selectedList.SelectedIndex;
        moveUp.Enabled = index > 0;
        moveDown.Enabled = index >= 0 && index < selectedIds.Count - 1;
        removeMetric.Enabled = index >= 0;
        removeFiltered.Enabled = metricList.Items.Cast<ListViewItem>().Any(item => selectedIds.Contains((string)item.Tag));
    }
    private void MoveSelected(int direction)
    {
        int index = selectedList.SelectedIndex;
        int next = index + direction;
        if (index < 0 || next < 0 || next >= selectedIds.Count) return;
        string id = selectedIds[index];
        selectedIds.RemoveAt(index);
        selectedIds.Insert(next, id);
        RefreshSelectedList(id);
        selectedList.SelectedIndex = next;
        int visibleRows = Math.Max(1, selectedList.ClientSize.Height / selectedList.ItemHeight);
        if (next < selectedList.TopIndex) selectedList.TopIndex = next;
        else if (next >= selectedList.TopIndex + visibleRows) selectedList.TopIndex = next - visibleRows + 1;
        SettingsChanged(selectedList, EventArgs.Empty);
    }
    private void RemoveSelected()
    {
        int index = selectedList.SelectedIndex;
        if (index < 0) return;
        selectedIds.RemoveAt(index);
        RefreshSelectedList(null);
        SyncChecks();
        SettingsChanged(selectedList, EventArgs.Empty);
    }
    private void UpdateDetail()
    {
        string id = detailId ?? SelectedMetricId;
        MetricInfo metric;
        string text;
        if (id == null) text = "选择一项指标查看设备、来源和读取状态。";
        else if (!catalogue.TryGetValue(id, out metric) || metric.Group == "暂不可用") text = "暂不可用 · 已保留选择，可手动移除。\r\n指标 ID：" + id;
        else
        {
            text = metric.Name + " · " + MetricCatalog.Format(metric, draft.StyleFor(id)) +
                "\r\n设备：" + (string.IsNullOrEmpty(metric.Device) ? "系统" : metric.Device) +
                "\r\n采集来源：" + MetricCatalog.SourceOf(metric) +
                "\r\n读取状态：" + (string.IsNullOrEmpty(metric.Status) ? (metric.Value.HasValue ? "读取正常" : "等待有效读数") : metric.Status) +
                "\r\n指标 ID：" + metric.Id;
        }
        if (metricDetail.Text != text)
        {
            int firstLine = (int)Native.SendMessage(metricDetail.Handle, 0xCE, IntPtr.Zero, IntPtr.Zero);
            int selectionStart = metricDetail.SelectionStart, selectionLength = metricDetail.SelectionLength;
            metricDetail.Text = text;
            metricDetail.Select(Math.Min(selectionStart, text.Length), Math.Min(selectionLength, text.Length - Math.Min(selectionStart, text.Length)));
            int currentLine = (int)Native.SendMessage(metricDetail.Handle, 0xCE, IntPtr.Zero, IntPtr.Zero);
            Native.SendMessage(metricDetail.Handle, 0xB6, IntPtr.Zero, new IntPtr(firstLine - currentLine));
            metricDetail.AccessibleDescription = text;
        }
    }
    private void LoadStyleEditor()
    {
        string id = SelectedMetricId;
        updatingStyle = true;
        var style = id == null ? new MetricStyle() : draft.StyleFor(id);
        shortLabel.Text = style.Label;
        precision.SelectedIndex = style.Decimals + 1;
        shortLabel.Enabled = precision.Enabled = resetStyle.Enabled = id != null;
        MetricInfo metric;
        if (id != null && catalogue.TryGetValue(id, out metric))
        {
            tips.SetToolTip(shortLabel, "默认简称：" + metric.ShortName + "\n" + metric.Name);
            if (metric.Unit == "s")
            {
                precision.Enabled = false;
                precision.Text = "时分秒 · 固定格式";
            }
        }
        else tips.SetToolTip(shortLabel, id == null ? "先在已选列表中选择一项指标。" : "设备暂不可用，显示设置仍会保留。");
        updatingStyle = false;
    }
    private void MetricStyleChanged(object sender, EventArgs e)
    {
        string id = SelectedMetricId;
        if (updatingStyle || id == null) return;
        var style = draft.StyleFor(id).Copy();
        style.Label = shortLabel.Text;
        style.Decimals = precision.SelectedIndex - 1;
        if (string.IsNullOrWhiteSpace(style.Label) && style.Decimals == -1) draft.MetricStyles.Remove(id);
        else draft.MetricStyles[id] = style;
        detailId = id;
        MetricInfo metric;
        if (catalogue.TryGetValue(id, out metric))
            ((Choice)selectedList.SelectedItem).Caption = MetricCatalog.DisplayName(metric, style) + " · " + metric.Device;
        selectedList.Invalidate();
        UpdateDetail();
        SettingsChanged(sender, e);
    }
    private void UpdateGpuChoices()
    {
        string desired = ((Choice)gpu.SelectedItem).Key;
        gpu.Items.Clear();
        gpu.SelectedIndex = -1;
        gpu.Items.Add(new Choice("", "自动选择"));
        foreach (var device in metricSnapshot.Where(m => m.Group == "GPU" && m.Id.StartsWith("lhm:", StringComparison.Ordinal)).GroupBy(m => m.DeviceId))
            gpu.Items.Add(new Choice(device.Key, device.First().Device));
        SelectChoice(gpu, desired);
        if (gpu.SelectedIndex < 0)
        {
            gpu.Items.Add(new Choice(desired, "已保存显卡 · 暂不可用"));
            gpu.SelectedIndex = gpu.Items.Count - 1;
        }
    }

    private void SettingsChanged(object sender, EventArgs e)
    {
        if (sender == themeChoice) ApplyPalette();
        UpdateDraftStatus();
        UpdateLayoutPreview();
        ClearError();
    }
    private void UpdateDraftStatus()
    {
        var selectedMonitor = monitor.SelectedItem as Choice;
        context.Text = selectedMonitor == null ? "请选择停靠显示器" : selectedMonitor.Caption + " · 顶部停靠";
        var selectedGpu = (Choice)gpu.SelectedItem;
        bool changed = ThemeChoice != original.Theme || Intervals[intervalChoice.SelectedIndex] != original.IntervalMs ||
            (selectedMonitor != null && selectedMonitor.Key != original.MonitorId) || selectedGpu.Key != original.GpuId ||
            !selectedIds.SequenceEqual(original.MetricIds) || draft.MetricStyles.Count != original.MetricStyles.Count ||
            draft.MetricStyles.Any(p => !original.MetricStyles.ContainsKey(p.Key) ||
                p.Value.Label != original.MetricStyles[p.Key].Label || p.Value.Decimals != original.MetricStyles[p.Key].Decimals);
        draftStatus.Text = changed ? "有未保存的更改" : "保存后应用";
    }
    private AppSettings CurrentDraft()
    {
        var next = draft.Copy();
        next.Theme = ThemeChoice;
        next.IntervalMs = Intervals[intervalChoice.SelectedIndex];
        if (monitor.SelectedItem != null) next.MonitorId = ((Choice)monitor.SelectedItem).Key;
        next.GpuId = ((Choice)gpu.SelectedItem).Key;
        next.MetricIds = selectedIds.ToArray();
        return next;
    }
    private void UpdateLayoutPreview()
    {
        layoutPreview.Text = monitor.SelectedItem == null ? "请选择停靠显示器" :
            previewLayout == null ? "自动换行，全部同时显示" : previewLayout(CurrentDraft());
        layoutPreview.AccessibleDescription = layoutPreview.Text;
        tips.SetToolTip(layoutPreview, layoutPreview.Text);
    }
    public void UpdatePermission(string message, bool canElevate)
    {
        if (permissionStatus.Text != message) permissionStatus.Text = message;
        permissionStatus.AccessibleDescription = message;
        elevate.Enabled = canElevate && requestElevation != null;
    }
    private void UpdateStatus()
    {
        discover.Enabled = !discovering;
        discover.Text = discovering ? "正在发现…" : "刷新指标库";
        discoveryStatus.Text = discovering ? "正在发现设备与传感器。你可以继续编辑已选指标，发现完成后会更新指标库。" :
            "当前指标库共 " + metricSnapshot.Length + " 项。连接或移除设备后，可手动重新发现。";
        if (formError != null) { ShowError(formError); return; }
        status.ForeColor = colors.Muted;
        status.Text = discovering ? "正在刷新指标库…" : !string.IsNullOrEmpty(lastMessage) ? lastMessage :
            "已选 " + selectedIds.Count + " 项。保存后根据屏幕宽度自动换行，所有已选指标同时显示。";
        status.AccessibleName = "读取状态：" + status.Text;
        status.AccessibleDescription = status.Text;
        if (metricSnapshot.Length == 0 && metricList.Items.Count == 0)
            emptyLibrary.Text = discovering ? "正在发现硬件指标…" : "暂无指标。请在「外观与采集」中刷新指标库。";
    }
    private void ShowError(string message)
    {
        formError = message;
        status.Text = message;
        status.ForeColor = colors.Warning;
        status.AccessibleName = "设置错误：" + message;
        status.AccessibleDescription = message;
    }
    private void ClearError() { formError = null; UpdateStatus(); }

    private void Save(object sender, EventArgs e)
    {
        ClearError();
        if (monitor.SelectedItem == null)
        {
            ShowError("请选择一块已连接的显示器。");
            pageChoice.SelectedIndex = 1;
            monitor.Focus();
            return;
        }
        var next = CurrentDraft();
        try { next.Validate(); apply(next); }
        catch (ArgumentException error)
        {
            ShowError(error.Message);
            pageChoice.SelectedIndex = 0;
            metricList.Focus();
            return;
        }
        catch (IOException error) { ShowError("设置未保存：" + error.Message); return; }
        catch (UnauthorizedAccessException error) { ShowError("无法写入设置：" + error.Message); return; }
        catch (System.ComponentModel.Win32Exception error) { ShowError("无法应用设置：" + error.Message); return; }
        catch (InvalidOperationException error) { ShowError("无法应用设置：" + error.Message); return; }
        Close();
    }

    private void DragWindow(object sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        Native.ReleaseCapture();
        Native.SendMessage(Handle, 0xA1, new IntPtr(2), IntPtr.Zero);
    }
    private void PaintHeader(object sender, PaintEventArgs e)
    {
        using (var shape = Ui.Round(new RectangleF(P(24), P(25), P(34), P(34)), P(10)))
        using (var brush = new SolidBrush(colors.Surface))
        using (var pen = new Pen(colors.Line))
        {
            e.Graphics.FillPath(brush, shape);
            e.Graphics.DrawPath(pen, shape);
        }
        Ui.Icon(e.Graphics, "pulse", colors.Ink, P(31), P(32), P(20));
    }
    protected override void WndProc(ref Message message)
    {
        if (message.Msg == 0x1A && colors != null && themeChoice.SelectedIndex == 2) ApplyPalette();
        base.WndProc(ref message);
    }
    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            rowHeight.Dispose();
            tips.Dispose();
            bodyFont.Dispose();
            smallFont.Dispose();
            titleFont.Dispose();
        }
    }
    private sealed class Choice
    {
        public readonly string Key;
        public string Caption;
        public Choice(string key, string caption) { Key = key; Caption = caption; }
        public override string ToString() { return Caption; }
    }
}
