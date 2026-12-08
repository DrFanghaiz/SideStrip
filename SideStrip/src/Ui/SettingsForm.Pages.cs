using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

internal sealed partial class SettingsForm
{
    private void BuildMetricsPage(out Label detailHint)
    {
        // 指标页: catalogue table, grouped headers, summary and optional details.
        BuildGroupRows();
        pageTitles[2] = LabelAt(metricPage, "监控项", 20, 16, 320, 28, titleFont); pageTitles[2].Name = "metricsTitle"; pageTitles[2].MouseDown += DragWindow;
        pageDescs[2] = LabelAt(metricPage, "按 LiteMonitor 分类列出全部可选指标；勾选即加入横条，简称、精度和顺序在行内完成。", 20, 44, 512, 18, smallFont); pageDescs[2].MouseDown += DragWindow;
        metricPage.Controls.Add(gridHost); gridHost.Name = "metricGridHost";
        gridHost.Paint += delegate(object sender, PaintEventArgs e) {
            if (colors == null) return;
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(colors.Background);
            var rf = new RectangleF(0.5f, 0.5f, Math.Max(1f, gridHost.Width - 1f), Math.Max(1f, gridHost.Height - 1f));
            using (var path = Ui.Round(rf, P(6)))
            {
                var state = g.Save();
                g.SetClip(path);
                g.FillRectangle(Ui.BrushOf(colors.Surface), gridHost.ClientRectangle);
                g.FillRectangle(Ui.BrushOf(colors.SurfaceSubtle), 0, 0, gridHost.Width, P(34));
                g.Restore(state);
                g.DrawPath(Ui.PenOf(colors.Line, 1f), path);
            }
        };
        ConfigureGrid(); gridHost.Controls.Add(grid);
        emptyState.Name = "emptyState"; emptyState.Font = bodyFont; emptyState.TextAlign = ContentAlignment.MiddleCenter; emptyState.Dock = DockStyle.Fill;
        gridHost.Controls.Add(emptyState); emptyState.Visible = false;
        summary.Name = "metricSummary"; metricPage.Controls.Add(summary);
        PlaceLabel(summary, layoutPreview, "", 0, 4, 384, 20, bodyFont); layoutPreview.Name = "layoutPreview";
        PlaceLabel(summary, resultCount, "", 0, 24, 384, 16, smallFont); resultCount.Name = "resultCount";
        ButtonAt(summary, detailToggle, "detailToggle", "来源与读取状态", 0, 8, 128); detailToggle.Quiet = true;
        detailToggle.Click += delegate { detailPanel.Visible = !detailPanel.Visible; detailToggle.Text = detailPanel.Visible ? "收起详情" : "来源与读取状态"; Arrange(); UpdateDetail(); };
        detailPanel.Name = "detailPanel"; detailPanel.Visible = false; metricPage.Controls.Add(detailPanel);
        detailPanel.Paint += delegate(object sender, PaintEventArgs e) {
            if (colors == null) return;
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(colors.Background);
            var rf = new RectangleF(0.5f, 0.5f, Math.Max(1f, detailPanel.Width - 1f), Math.Max(1f, detailPanel.Height - 1f));
            Ui.Fill(g, colors.Surface, rf, P(8));
            Ui.Stroke(g, colors.Line, rf, P(8), 1f);
        };
        ReadOnlyAt(detailPanel, details, "metricDetail", "当前指标的设备、来源、状态及完整 ID", 8, 8, 400, 64);
        ButtonAt(detailPanel, resetStyle, "resetStyle", "恢复此项默认显示", 8, 74, 152); resetStyle.Quiet = true;
        resetStyle.Click += delegate { if (CurrentId == null || !FinishEdit()) return; draft.MetricStyles.Remove(CurrentId); updating = true; SyncRow(grid.CurrentRow, true); updating = false; Changed(); UpdateDetail(); };
        detailHint = LabelAt(detailPanel, "只恢复当前指标的简称与精度。", 168, 82, 304, 16, smallFont);
    }

    private void BuildAppearancePage(AppSettings current, out Label themeLabel, out Label accentLabel, out Label monitorLabel,
        out Label fontLabel, out Label sizeLabel, out Label weightLabel, out Label groupLabel)
    {
        // 横条页: theme, monitor, typography, group order chips and live strip preview.
        pageTitles[1] = LabelAt(appearancePage, "横条", 20, 16, 320, 28, titleFont); pageTitles[1].Name = "appearanceTitle"; pageTitles[1].MouseDown += DragWindow;
        pageDescs[1] = LabelAt(appearancePage, "主题、字体与停靠屏幕，改动即时预览。", 20, 44, 512, 18, smallFont); pageDescs[1].MouseDown += DragWindow;
        appearancePage.Controls.Add(Card(styleCard, "外观与排版"));
        themeLabel = CardLabel(styleCard, "主题");
        SegmentAt(styleCard, themeChoice, "themeChoice", "外观主题", 0, 0, 400, 30); themeChoice.SelectedIndex = Array.IndexOf(Themes, current.Theme);
        accentLabel = CardLabel(styleCard, "配色");
        SegmentAt(styleCard, accentChoice, "accentChoice", "配色主题", 0, 0, 400, 30); accentChoice.SelectedIndex = current.Accent == "Claude" ? 1 : 0;
        monitorLabel = CardLabel(styleCard, "停靠显示器");
        ComboAt(styleCard, monitor, "monitor", "停靠显示器", 0, 0, 400);
        fontLabel = CardLabel(styleCard, "数值字体");
        ComboAt(styleCard, barFont, "barFont", "横条数值字体", 0, 0, 400);
        string[] preferred = { "Segoe UI", "Segoe UI Variable Text", "Microsoft YaHei UI", "Microsoft YaHei", "等线", "宋体",
            "Cascadia Mono", "Consolas", "Tahoma", "Verdana", "Arial", "Calibri", "Cambria", "Georgia" };
        var installed = new HashSet<string>(FontFamily.Families.Select(f => f.Name), StringComparer.OrdinalIgnoreCase);
        var families = new List<string>();
        foreach (string name in preferred) if (installed.Contains(name)) families.Add(name);
        if (!families.Contains(current.BarFont, StringComparer.Ordinal)) families.Insert(0, current.BarFont);
        foreach (var family in families) barFont.Items.Add(new Choice(family, family));
        SelectChoice(barFont, current.BarFont);
        sizeLabel = CardLabel(styleCard, "数值字号");
        SegmentAt(styleCard, barSize, "barSize", "横条数值字号", 0, 0, 400, 30);
        barSize.SelectedIndex = Math.Max(0, Array.IndexOf(BarSizes, current.BarFontSize));
        weightLabel = CardLabel(styleCard, "数值粗细");
        SegmentAt(styleCard, barWeight, "barWeight", "横条数值粗细", 0, 0, 400, 30);
        groupLabel = CardLabel(styleCard, "分组顺序");
        ComboAt(styleCard, groupPicker, "groupPicker", "横条分组顺序", 0, 0, 400);
        groupUp.Glyph = "up"; groupUp.Bordered = true; groupUp.AccessibleName = "把选中分组前移"; groupUp.ScaleFactor = scale; groupUp.Font = bodyFont;
        groupUp.Name = "groupUp"; styleCard.Controls.Add(groupUp);
        groupDown.Glyph = "down"; groupDown.Bordered = true; groupDown.AccessibleName = "把选中分组后移"; groupDown.ScaleFactor = scale; groupDown.Font = bodyFont;
        groupDown.Name = "groupDown"; styleCard.Controls.Add(groupDown);
        groupStrip.Name = "groupStrip"; groupStrip.Font = smallFont; groupStrip.ScaleFactor = scale;
        styleCard.Controls.Add(groupStrip);
        groupStrip.GroupSelected += delegate(string key) {
            if (!initialized) return;
            SelectGroupByKey(key);
        };
        groupPicker.SelectionChangeCommitted += delegate {
            if (!initialized) return;
            SyncGroupStrip();
        };
        groupUp.Click += delegate { if (!initialized) return; MoveGroup(-1); };
        groupDown.Click += delegate { if (!initialized) return; MoveGroup(1); };
        barWeight.SelectedIndex = current.BarFontBold ? 1 : 0;
        barFont.SelectionChangeCommitted += delegate { if (initialized) Changed(); };
        barSize.SelectedIndexChanged += delegate { if (initialized) Changed(); };
        barWeight.SelectedIndexChanged += delegate { if (initialized) Changed(); };
        appearancePage.Controls.Add(Card(previewCard, "横条预览"));
        preview.Name = "stripPreview"; preview.AccessibleName = "横条外观预览"; preview.Lookup = Find; preview.ScaleFactor = scale; preview.Colors = colors;
        preview.BackColor = colors.Surface; preview.SetBounds(P(20), P(44), P(400), P(44)); previewCard.Controls.Add(preview);
        previewCaption = LabelAt(previewCard, "按实际宽度缩放；显示当前读数。", 0, 0, 280, 18, smallFont);
        previewCaption.TextAlign = ContentAlignment.MiddleRight;
        preview.SizeChanged += delegate { if (initialized) Arrange(); };
    }

    private void BuildCollectionPage(AppSettings current, Action requestDiscovery, out Label intervalLabel, out Label gpuLabel,
        out Label gpuHint, out Label hardwareLabel, out Label permissionHint, out Label collectionNote)
    {
        // 硬件页: interval/default GPU card and hardware status card.
        pageTitles[4] = LabelAt(collectionPage, "硬件", 20, 16, 320, 28, titleFont); pageTitles[4].Name = "collectionTitle"; pageTitles[4].MouseDown += DragWindow;
        pageDescs[4] = LabelAt(collectionPage, "采样间隔与硬件读取状态。", 20, 44, 512, 18, smallFont); pageDescs[4].MouseDown += DragWindow;
        collectionPage.Controls.Add(Card(collectionCard, "采集"));
        intervalLabel = CardLabel(collectionCard, "刷新间隔");
        SegmentAt(collectionCard, intervalChoice, "intervalChoice", "刷新间隔", 0, 0, 400, 30); intervalChoice.SelectedIndex = Array.IndexOf(Intervals, current.IntervalMs);
        gpuLabel = CardLabel(collectionCard, "默认显卡");
        ComboAt(collectionCard, gpu, "gpu", "常用 GPU 指标的默认显卡", 0, 0, 400);
        gpu.Items.Add(new Choice("", "自动选择")); if (current.GpuId.Length != 0) gpu.Items.Add(new Choice(current.GpuId, "已保存显卡 · 暂不可用")); SelectChoice(gpu, current.GpuId);
        gpuHint = LabelAt(collectionCard, "默认显卡用于常用 GPU 指标。选择设备专属传感器时，始终读取对应设备。", 0, 0, 400, 16, smallFont);
        collectionPage.Controls.Add(Card(hardwareCard, "硬件状态"));
        hardwareLabel = CardLabel(hardwareCard, "硬件读取");
        statusFrame.Name = "hardwareStatusFrame"; statusFrame.BackColor = colors.SurfaceSubtle; hardwareCard.Controls.Add(statusFrame);
        statusFrame.Paint += delegate(object sender, PaintEventArgs e) {
            if (colors == null) return;
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            var rf = new RectangleF(0.5f, 0.5f, Math.Max(1f, statusFrame.Width - 1f), Math.Max(1f, statusFrame.Height - 1f));
            Ui.Fill(g, colors.SurfaceSubtle, rf, P(6));
            Ui.Stroke(g, colors.Line, rf, P(6), 1f);
            bool ok = permission.Text != null && permission.Text.IndexOf("可访问", StringComparison.Ordinal) >= 0;
            Color dotColor = ok ? colors.Success : colors.Warn;
            float dotD = Math.Max(5f, P(6));
            g.FillEllipse(Ui.BrushOf(dotColor), P(10), (statusFrame.Height - dotD) / 2f, dotD, dotD);
        };
        ReadOnlyAt(statusFrame, permission, "permissionStatus", "硬件读取权限", 24, 7, 100, 16);
        permission.Text = "等待检查硬件读取权限…";
        permissionHint = LabelAt(hardwareCard, "启动时由 Windows 请求管理员权限，用于读取温度、频率与功耗。", 0, 0, 400, 16, smallFont);
        ButtonAt(hardwareCard, discover, "discover", "刷新设备与指标", 0, 0, 160);
        discover.Click += delegate { discovering = true; formError = null; UpdateStatus(); requestDiscovery(); };
        PlaceLabel(hardwareCard, discoveryStatus, "", 0, 0, 200, 30, smallFont); discoveryStatus.Name = "discoveryStatus";
        collectionNote = LabelAt(hardwareCard, "未选用的硬件组不持续采样；隐藏横条会暂停周期采样。", 0, 0, 400, 16, smallFont);
    }

    private void BuildMainPage(AppSettings current, out Label autoStartLabel, out Label trayIconLabel, out Label trayDoubleLabel,
        out Label clickThroughLabel, out Label mainNote, out Label mainMonitorLabel, out Label mainDisplayHint)
    {
        // 主界面: toggle switches and tray click behavior.
        pageTitles[0] = LabelAt(mainPage, "主界面", 20, 16, 320, 28, titleFont); pageTitles[0].Name = "mainTitle"; pageTitles[0].MouseDown += DragWindow;
        pageDescs[0] = LabelAt(mainPage, "程序启动与托盘行为。", 20, 44, 512, 18, smallFont); pageDescs[0].MouseDown += DragWindow;
        mainPage.Controls.Add(Card(mainCard, "常规"));
        autoStartLabel = CardLabel(mainCard, "开机启动");
        SegmentAt(mainCard, autoStartChoice, "autoStart", "开机启动", 0, 0, 44, 24);
        autoStartChoice.SelectedIndex = current.AutoStart ? 1 : 0;
        trayIconLabel = CardLabel(mainCard, "显示托盘图标");
        SegmentAt(mainCard, trayIconChoice, "trayIcon", "显示托盘图标", 0, 0, 44, 24);
        trayIconChoice.SelectedIndex = current.ShowTrayIcon ? 1 : 0;
        trayDoubleLabel = CardLabel(mainCard, "托盘双击行为");
        SegmentAt(mainCard, trayDoubleChoice, "trayDouble", "双击托盘动作", 0, 0, 400, 30);
        trayDoubleChoice.SelectedIndex = current.TrayDoubleClick;
        clickThroughLabel = CardLabel(mainCard, "鼠标穿透");
        SegmentAt(mainCard, clickThroughChoice, "clickThrough", "鼠标穿透", 0, 0, 44, 24);
        clickThroughChoice.SelectedIndex = current.ClickThrough ? 1 : 0;
        mainNote = LabelAt(mainCard, "开启鼠标穿透时托盘图标保持可见，隐藏横条会自动恢复托盘。", 0, 0, 400, 16, smallFont);
        mainPage.Controls.Add(Card(displayCard, "显示位置"));
        mainMonitorLabel = CardLabel(displayCard, "停靠显示器");
        ComboAt(displayCard, mainMonitor, "mainMonitor", "主界面停靠显示器选择", 0, 0, 400);
        mainDisplayHint = LabelAt(displayCard, "", 0, 0, 400, 16, smallFont);
        mainDisplayHint.Name = "mainDisplayHint";
        PopulateMonitorCombos(current.MonitorId, current.MonitorPath, current.MonitorName);
        autoStartChoice.SelectedIndexChanged += delegate { if (initialized) Changed(); };
        trayIconChoice.SelectedIndexChanged += delegate { if (initialized) { if (trayIconChoice.SelectedIndex == 0 && clickThroughChoice.SelectedIndex == 1) clickThroughChoice.SelectedIndex = 0; Changed(); } };
        trayDoubleChoice.SelectedIndexChanged += delegate { if (initialized) Changed(); };
        clickThroughChoice.SelectedIndexChanged += delegate { if (initialized) { if (clickThroughChoice.SelectedIndex == 1 && trayIconChoice.SelectedIndex == 0) trayIconChoice.SelectedIndex = 1; Changed(); } };
    }

    private void BuildThresholdPage(out Label thresholdHint)
    {
        // 阈值页: threshold editor table.
        pageTitles[3] = LabelAt(thresholdPage, "阈值", 20, 16, 320, 28, titleFont); pageTitles[3].Name = "thresholdTitle"; pageTitles[3].MouseDown += DragWindow;
        pageDescs[3] = LabelAt(thresholdPage, "为数值型指标设置警告与严重阈值，超出后横条数值按档位变色。", 20, 44, 560, 18, smallFont); pageDescs[3].MouseDown += DragWindow;
        thresholdPage.Controls.Add(Card(thresholdCard, "数值阈值"));
        ConfigureThresholdGrid();
        thresholdGrid.Name = "thresholdGrid"; thresholdCard.Controls.Add(thresholdGrid);
        thresholdGrid.CellEndEdit += ThresholdEdited;
        SegmentAt(thresholdCard, thresholdScope, "thresholdScope", "阈值范围", 20, 0, 200, 30);
        thresholdScope.SelectedIndex = 0;
        ButtonAt(thresholdCard, thresholdPreset, "thresholdPreset", "推荐值", 0, 0, 80);
        ButtonAt(thresholdCard, thresholdClear, "thresholdClear", "清空", 0, 0, 64);
        thresholdScope.SelectedIndexChanged += delegate { if (initialized) { RebuildThresholdScope(); RefreshThresholds(); } };
        thresholdPreset.Click += delegate { if (!initialized) return; ApplyRecommendedThresholds(); RefreshThresholds(); Changed(); };
        thresholdClear.Click += delegate { if (!initialized) return; ClearVisibleThresholds(); RefreshThresholds(); Changed(); };
        thresholdHint = LabelAt(thresholdPage, "双击单元格填写数字；“—”表示未设置；严重阈值必须大于警告阈值。", 20, 0, 560, 16, smallFont);
        RefreshThresholds();
    }

    private void BuildAboutPage()
    {
        // 关于页: brand hero + metadata rows.
        pageTitles[5] = LabelAt(aboutPage, "关于", 20, 16, 320, 28, titleFont); pageTitles[5].Name = "aboutTitle"; pageTitles[5].MouseDown += DragWindow;
        pageDescs[5] = LabelAt(aboutPage, "版本、数据来源与设计参考。", 20, 44, 512, 18, smallFont); pageDescs[5].MouseDown += DragWindow;
        aboutPage.Controls.Add(Card(aboutCard, null));
        aboutCard.Paint += delegate(object sender, PaintEventArgs e) {
            if (colors == null) return;
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            Ui.BrandMark(g, new RectangleF(P(20), P(20), P(38), P(38)), colors, scale);
            int nameW = TextRenderer.MeasureText(g, "SideStrip", aboutValueFont, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
            TextRenderer.DrawText(g, "SideStrip", aboutValueFont, new Rectangle(P(68), P(17), nameW + P(4), P(24)), colors.Ink,
                TextFormatFlags.NoPadding | TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            var badge = new RectangleF(P(68) + nameW + P(10), P(20), P(44), P(20));
            Ui.Fill(g, colors.Selected, badge, P(10));
            TextRenderer.DrawText(g, AppInfo.Version, smallFont, Rectangle.Round(badge), colors.Accent,
                TextFormatFlags.NoPadding | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            TextRenderer.DrawText(g, "Windows 11 轻量副屏性能监控条", smallFont, new Rectangle(P(68), P(42), P(320), P(16)), colors.Muted,
                TextFormatFlags.NoPadding | TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        };
        LabelAt(aboutCard, "版本", 20, 90, 128, 30, bodyFont); LabelAt(aboutCard, AppInfo.Version, 164, 90, 300, 30, cardTitleFont);
        LabelAt(aboutCard, "运行时", 20, 122, 128, 30, bodyFont); LabelAt(aboutCard, ".NET Framework 4.x", 164, 122, 340, 30, bodyFont);
        LabelAt(aboutCard, "数据来源", 20, 154, 128, 30, bodyFont); LabelAt(aboutCard, "LibreHardwareMonitor · Windows PDH", 164, 154, 340, 30, bodyFont);
        LabelAt(aboutCard, "设计参考", 20, 186, 128, 30, bodyFont); LabelAt(aboutCard, "TDesign · 极简清爽信息架构", 164, 186, 340, 30, bodyFont);
    }

    private void Arrange()
    {
        if (!initialized) return;
        int clientW = ClientSize.Width, clientH = ClientSize.Height;
        int sideW = P(172), actionH = P(58);
        int contentW = Math.Max(P(320), clientW - sideW);
        int pageW = contentW, pageH = Math.Max(P(200), clientH - actionH);

        sidebar.SetBounds(0, 0, sideW, clientH);
        content.SetBounds(sideW, 0, contentW, clientH);
        actionBar.SetBounds(0, clientH - actionH, contentW, actionH);
        pageHost.SetBounds(0, 0, contentW, pageH);
        foreach (var page in new[] { mainPage, metricPage, appearancePage, thresholdPage, collectionPage, aboutPage })
            page.SetBounds(0, 0, pageW, pageH);

        int m = P(20), inner = Math.Max(P(120), pageW - P(40));
        for (int i = 0; i < navItems.Length; i++)
            navItems[i].SetBounds(P(10), P(82) + i * P(42), sideW - P(20), P(36));
        version.SetBounds(P(18), clientH - P(34), P(120), P(18));

        dismiss.SetBounds(pageW - P(44), P(14), P(30), P(30));
        dismiss.BringToFront();

        more.SetBounds(m, P(13), P(60), P(32));
        quitButton.SetBounds(more.Right + P(6), P(13), P(80), P(32));
        done.SetBounds(pageW - m - P(84), P(13), P(84), P(32));
        applyButton.SetBounds(done.Left - P(8) - P(76), P(13), P(76), P(32));
        cancel.SetBounds(applyButton.Left - P(8) - P(76), P(13), P(76), P(32));
        int statusLeft = quitButton.Right + P(10);
        status.SetBounds(statusLeft, P(20), Math.Max(P(64), cancel.Left - statusLeft - P(10)), P(18));

        int titleWidth = Math.Max(P(128), pageW - P(110));
        for (int i = 0; i < pageTitles.Length; i++)
        {
            pageTitles[i].SetBounds(m, P(16), titleWidth, P(28));
            pageDescs[i].SetBounds(m, P(44), inner, P(18));
        }

        // 监控项页
        int summaryH = P(44), detailH = P(112);
        int summaryTop = pageH - summaryH;
        summary.SetBounds(m, summaryTop, inner, summaryH);
        summary.BringToFront();
        int gridTop = P(70);
        int gridBottom = (detailPanel.Visible ? summaryTop - detailH - P(14) : summaryTop - P(10));
        detailPanel.SetBounds(m, summaryTop - detailH - P(6), inner, detailH);
        gridHost.Padding = new Padding(P(1));
        gridHost.SetBounds(m, gridTop, inner, Math.Max(P(120), gridBottom - gridTop));
        int summaryText = Math.Max(P(64), inner - P(112) - P(16));
        layoutPreview.SetBounds(0, P(4), summaryText, P(20));
        resultCount.SetBounds(0, P(24), summaryText, P(16));
        detailToggle.SetBounds(inner - P(112), P(7), P(112), P(30));
        details.SetBounds(P(12), P(10), inner - P(24), P(60));
        resetStyle.SetBounds(P(12), P(74), P(152), P(30));
        detailHint.SetBounds(P(172), P(81), Math.Max(P(64), inner - P(180)), P(16));

        int pad = P(20), mainRowH = P(38), ctrlH = P(30), cardGap = P(12), contentTop = P(72);
        int labelW = P(132), fieldOff = P(148), noteGap = P(6);
        int fieldW = Math.Max(P(160), inner - pad - fieldOff - pad);
        int toggleW = P(44), toggleH = P(24);
        int mainMid = (mainRowH - ctrlH) / 2, toggleMid = (mainRowH - toggleH) / 2;

        // 主界面：常规卡片 + 显示位置卡片。
        mainCard.SetBounds(m, contentTop, inner, 0);
        int cy = mainCard.HeaderHeight();
        autoStartLabel.SetBounds(pad, cy, labelW, mainRowH);
        autoStartChoice.SetBounds(inner - pad - toggleW, cy + toggleMid, toggleW, toggleH);
        int div1 = cy + mainRowH; cy += mainRowH;
        trayIconLabel.SetBounds(pad, cy, labelW, mainRowH);
        trayIconChoice.SetBounds(inner - pad - toggleW, cy + toggleMid, toggleW, toggleH);
        int div2 = cy + mainRowH; cy += mainRowH;
        trayDoubleLabel.SetBounds(pad, cy, labelW, mainRowH);
        trayDoubleChoice.SetBounds(pad + fieldOff, cy + mainMid, fieldW, ctrlH);
        int div3 = cy + mainRowH; cy += mainRowH;
        clickThroughLabel.SetBounds(pad, cy, labelW, mainRowH);
        clickThroughChoice.SetBounds(inner - pad - toggleW, cy + toggleMid, toggleW, toggleH);
        cy += mainRowH;
        mainNote.SetBounds(pad, cy + noteGap, inner - 2 * pad, P(16));
        mainCard.DividerYs = new[] { div1, div2, div3 };
        mainCard.SetBounds(m, contentTop, inner, cy + noteGap + P(16) + P(14));

        int dy = mainCard.Bottom + cardGap;
        displayCard.SetBounds(m, dy, inner, 0);
        cy = displayCard.HeaderHeight();
        mainMonitorLabel.SetBounds(pad, cy, labelW, mainRowH);
        mainMonitor.SetBounds(pad + fieldOff, cy + mainMid, fieldW, ctrlH); cy += mainRowH;
        mainDisplayHint.SetBounds(pad, cy + P(4), inner - 2 * pad, P(16));
        displayCard.SetBounds(m, dy, inner, cy + P(4) + P(16) + P(14));

        // 横条：外观与排版卡 + 横条预览卡。
        int barRowH = P(35), barMid = (barRowH - ctrlH) / 2;
        int ay = contentTop;
        styleCard.SetBounds(m, ay, inner, 0);
        cy = styleCard.HeaderHeight();
        themeLabel.SetBounds(pad, cy, labelW, barRowH);
        themeChoice.SetBounds(pad + fieldOff, cy + barMid, fieldW, ctrlH); cy += barRowH;
        accentLabel.Visible = false; accentChoice.Visible = false;
        monitorLabel.SetBounds(pad, cy, labelW, barRowH);
        monitor.SetBounds(pad + fieldOff, cy + barMid, fieldW, ctrlH); cy += barRowH;
        int styleDiv1 = cy + P(5); cy += P(10);
        fontLabel.SetBounds(pad, cy, labelW, barRowH);
        barFont.SetBounds(pad + fieldOff, cy + barMid, fieldW, ctrlH); cy += barRowH;
        sizeLabel.SetBounds(pad, cy, labelW, barRowH);
        barSize.SetBounds(pad + fieldOff, cy + barMid, fieldW, ctrlH); cy += barRowH;
        weightLabel.SetBounds(pad, cy, labelW, barRowH);
        barWeight.SetBounds(pad + fieldOff, cy + barMid, fieldW, ctrlH); cy += barRowH;
        int styleDiv2 = cy + P(5); cy += P(10);
        groupLabel.SetBounds(pad, cy, labelW, barRowH);
        int orderButton = ctrlH, buttonsW = orderButton * 2 + P(6);
        int pickerW = Math.Max(P(120), fieldW - buttonsW - P(8));
        groupPicker.SetBounds(pad + fieldOff, cy + barMid, pickerW, ctrlH);
        groupUp.SetBounds(groupPicker.Right + P(8), cy + barMid, orderButton, ctrlH);
        groupDown.SetBounds(groupUp.Right + P(6), cy + barMid, orderButton, ctrlH); cy += barRowH;
        groupStrip.SetBounds(pad + fieldOff, cy + P(2), fieldW, P(24)); cy += P(28);
        styleCard.DividerYs = new[] { styleDiv1, styleDiv2 };
        styleCard.SetBounds(m, ay, inner, cy + P(12));
        ay += styleCard.Height + cardGap;

        previewCard.SetBounds(m, ay, inner, 0);
        cy = previewCard.HeaderHeight();
        int previewMax = Math.Max(P(80), pageH - ay - P(8));
        preview.MaxHeight = Math.Max(P(32), previewMax - cy - P(14));
        preview.SetBounds(pad, cy, inner - 2 * pad, preview.Height);
        previewCaption.SetBounds(inner - pad - P(260), P(16), P(260), P(18));
        previewCard.SetBounds(m, ay, inner, Math.Min(cy + preview.Height + P(14), previewMax));

        // 阈值页
        int thTop = contentTop, thHintH = P(18);
        int thBottom = pageH - thHintH - P(10);
        thresholdCard.SetBounds(m, thTop, inner, Math.Max(P(200), thBottom - thTop));
        int thTool = thresholdCard.HeaderHeight();
        thresholdScope.SetBounds(pad, thTool, Math.Max(P(180), P(200)), ctrlH);
        thresholdPreset.SetBounds(inner - pad - P(80) - P(8) - P(64), thTool, P(80), ctrlH);
        thresholdClear.SetBounds(inner - pad - P(64), thTool, P(64), ctrlH);
        int thGridTop = thTool + ctrlH + P(10);
        thresholdGrid.SetBounds(pad, thGridTop, inner - 2 * pad, Math.Max(P(120), thresholdCard.Height - thGridTop - P(14)));
        thresholdHint.SetBounds(m, pageH - thHintH - P(2), inner, thHintH);

        // 硬件页
        int hy = contentTop;
        collectionCard.SetBounds(m, hy, inner, 0);
        cy = collectionCard.HeaderHeight();
        intervalLabel.SetBounds(pad, cy, labelW, barRowH);
        intervalChoice.SetBounds(pad + fieldOff, cy + barMid, fieldW, ctrlH);
        int colDiv = cy + barRowH + P(2); cy += barRowH + P(4);
        gpuLabel.SetBounds(pad, cy, labelW, barRowH);
        gpu.SetBounds(pad + fieldOff, cy + barMid, fieldW, ctrlH); cy += barRowH;
        gpuHint.SetBounds(pad, cy + P(2), inner - 2 * pad, P(16)); cy += P(18);
        collectionCard.DividerYs = new[] { colDiv };
        collectionCard.SetBounds(m, hy, inner, cy + P(16));
        hy += collectionCard.Height + cardGap;

        hardwareCard.SetBounds(m, hy, inner, 0);
        cy = hardwareCard.HeaderHeight();
        hardwareLabel.SetBounds(pad, cy, labelW, barRowH);
        statusFrame.SetBounds(pad + fieldOff, cy + barMid, fieldW, ctrlH);
        permission.SetBounds(P(24), (ctrlH - P(16)) / 2, Math.Max(P(40), statusFrame.Width - P(34)), P(16));
        cy += barRowH;
        permissionHint.SetBounds(pad, cy + P(2), inner - 2 * pad, P(16)); cy += P(18) + P(6);
        discover.SetBounds(inner - pad - P(160), cy, P(160), ctrlH);
        discoveryStatus.SetBounds(pad, cy, Math.Max(P(64), inner - 2 * pad - P(160) - P(12)), ctrlH);
        cy += ctrlH + P(8);
        collectionNote.SetBounds(pad, cy, inner - 2 * pad, P(16)); cy += P(16);
        hardwareCard.SetBounds(m, hy, inner, cy + P(16));

        // 关于页
        aboutCard.DividerYs = new[] { P(74) };
        aboutCard.SetBounds(m, contentTop, inner, P(234));
        UpdateGridColumnWidth();
        ThemeGridScrollbars();
    }

    internal void SelectPage(int index)
    {
        if (index < 0 || index >= 6) return;
        ShowPageAt(index);
    }
    private void ShowPage()
    {
        if (!initialized) return;
        int legacy = pageChoice.SelectedIndex;
        ShowPageAt(legacy == 1 ? 1 : legacy == 2 ? 4 : 2);
    }
    private void ShowPageAt(int index)
    {
        if (!initialized) return;
        if (!FinishEdit()) return;
        var pages = new[] { mainPage, appearancePage, metricPage, thresholdPage, collectionPage, aboutPage };
        index = Math.Max(0, Math.Min(5, index));
        if (dismiss.Parent != pages[index]) pages[index].Controls.Add(dismiss);
        dismiss.BringToFront();
        for (int i = 0; i < pages.Length; i++) { pages[i].Visible = i == index; if (i == index) pages[i].BringToFront(); }
        for (int i = 0; i < navItems.Length; i++) navItems[i].Selected = i == index;
        Arrange();
        if (index == 1) RefreshPreview();
        if (index == 3) RefreshThresholds();
        BeginPageFade(pages[index]);
    }
    private void BeginPageFade(Control page)
    {
        if (page == null || page.IsDisposed) return;
        var fading = page as PagePanel;
        if (fading != null) fading.Opacity = 1f;
    }
}
