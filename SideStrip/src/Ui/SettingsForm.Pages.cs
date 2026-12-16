// Builds and lays out the three v5 settings tabs (显示内容 / 样式与位置 / 偏好),
// drill-in subviews, in-window popovers, and theme propagation.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

internal sealed partial class SettingsForm
{
    private void BuildHeader()
    {
        header.Name = "v5Header";
        header.MouseDown += DragWindow;
        header.Paint += delegate(object sender, PaintEventArgs e) {
            if (colors == null) return;
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            Ui.BrandMark(g, new RectangleF(P(16), (header.Height - P(22)) / 2f, P(22), P(22)), colors, scale);
            g.DrawLine(Ui.PenOf(colors.Line, 1f), 0, header.Height - 1, header.Width, header.Height - 1);
        };
        Controls.Add(header);

        brandLabel.Name = "brandTitle"; brandLabel.Text = AppInfo.ProductName; brandLabel.Font = brandFont;
        brandLabel.TextAlign = ContentAlignment.MiddleLeft; brandLabel.MouseDown += DragWindow;
        header.Controls.Add(brandLabel);

        topTabs.Name = "topTabs"; topTabs.AccessibleName = "主导航"; topTabs.Font = bodyFont; topTabs.ScaleFactor = scale;
        header.Controls.Add(topTabs);

        themeQuickBtn.Name = "themeQuickBtn"; themeQuickBtn.AccessibleName = "切换浅色或深色主题"; themeQuickBtn.ScaleFactor = scale;
        tips.SetToolTip(themeQuickBtn, "切换浅色 / 深色主题");
        header.Controls.Add(themeQuickBtn);

        dismissBtn.Name = "dismiss"; dismissBtn.AccessibleName = "关闭设置窗口"; dismissBtn.ScaleFactor = scale;
        header.Controls.Add(dismissBtn);
    }

    private void BuildPages(AppSettings current)
    {
        pageHost.Name = "settingsPages";
        Controls.Add(pageHost);
        foreach (var p in new[] { contentPage, stylePage, prefsPage })
        {
            p.Visible = false;
            p.MouseDown += DragWindow;
            pageHost.Controls.Add(p);
        }
        contentPage.Name = "contentPage";
        stylePage.Name = "stylePage";
        prefsPage.Name = "prefsPage";

        BuildContentTab();
        BuildStyleTab(current);
        BuildPrefsTab(current);
    }

    private void BuildContentTab()
    {
        heroCard.Name = "heroCard"; heroCard.ScaleFactor = scale;
        contentPage.Controls.Add(heroCard);

        heroTitle.Text = "副屏横条"; heroTitle.Font = smallBoldFont; heroTitle.TextAlign = ContentAlignment.MiddleLeft;
        heroCard.Controls.Add(heroTitle);

        heroCount.Name = "heroCount"; heroCount.Font = smallFont; heroCount.TextAlign = ContentAlignment.MiddleLeft;
        heroCard.Controls.Add(heroCount);

        presetChoice.Name = "presetChoice"; presetChoice.AccessibleName = "快速预设";
        presetChoice.Font = smallFont; presetChoice.ScaleFactor = scale;
        heroCard.Controls.Add(presetChoice);

        contentStrip.Name = "contentStrip"; contentStrip.ScaleFactor = scale; contentStrip.Lookup = Find;
        tips.SetToolTip(contentStrip, "左右拖拽分组胶囊调整顺序；点击数值可改简称与精度");
        heroCard.Controls.Add(contentStrip);

        for (int i = 0; i < Modules.Length; i++)
        {
            var def = Modules[i];
            var card = new ModuleCard {
                Name = "module_" + def.Key,
                ModuleKey = def.Key,
                ModuleName = def.Name,
                ScaleFactor = scale
            };
            card.ModuleSwitchClicked += OnModuleSwitchClicked;
            card.ChipClicked += OnMetricChipClicked;
            card.MoreClicked += OpenModuleSensorsPopover;
            contentPage.Controls.Add(card);
            moduleCards[i] = card;
        }
    }

    private void BuildStyleTab(AppSettings current)
    {
        styleHeroCard.Name = "styleHeroCard"; styleHeroCard.ScaleFactor = scale;
        stylePage.Controls.Add(styleHeroCard);

        styleHeroTitle.Text = "实时效果"; styleHeroTitle.Font = smallBoldFont; styleHeroTitle.TextAlign = ContentAlignment.MiddleLeft;
        styleHeroCard.Controls.Add(styleHeroTitle);
        styleHeroHint.Name = "styleHeroHint"; styleHeroHint.Font = smallFont; styleHeroHint.TextAlign = ContentAlignment.MiddleLeft;
        styleHeroCard.Controls.Add(styleHeroHint);

        styleStrip.Name = "styleStrip"; styleStrip.ScaleFactor = scale; styleStrip.Lookup = Find;
        styleHeroCard.Controls.Add(styleStrip);

        // Visual Monitor Dock Card
        dockCard.Name = "dockCard"; dockCard.ScaleFactor = scale;
        stylePage.Controls.Add(dockCard);
        dockTitle.Text = "停靠屏幕与边缘"; dockTitle.Font = smallBoldFont; dockTitle.TextAlign = ContentAlignment.MiddleLeft;
        dockCard.Controls.Add(dockTitle);
        dockReadout.Name = "dockReadout"; dockReadout.Font = smallFont; dockReadout.TextAlign = ContentAlignment.MiddleRight;
        dockCard.Controls.Add(dockReadout);
        autoDockBtn.Name = "autoDockBtn"; autoDockBtn.Text = "自动副屏"; autoDockBtn.Font = smallFont; autoDockBtn.ScaleFactor = scale; autoDockBtn.Quiet = true;
        dockCard.Controls.Add(autoDockBtn);
        monitorVisual.Name = "monitorVisual"; monitorVisual.ScaleFactor = scale;
        dockCard.Controls.Add(monitorVisual);

        // Visual Theme Swatches Card
        themeCard.Name = "themeCard"; themeCard.ScaleFactor = scale;
        stylePage.Controls.Add(themeCard);
        themeTitle.Text = "外观主题"; themeTitle.Font = smallBoldFont; themeTitle.TextAlign = ContentAlignment.MiddleLeft;
        themeCard.Controls.Add(themeTitle);
        themePicker.Name = "themePicker"; themePicker.ScaleFactor = scale;
        themeCard.Controls.Add(themePicker);

        // Clean Style Controls Card
        styleOptionsCard.Name = "styleOptionsCard"; styleOptionsCard.ScaleFactor = scale;
        stylePage.Controls.Add(styleOptionsCard);

        InitLabel(styleOptionsCard, densityLabel, "尺寸密度", bodyFont);
        densityChoice.Name = "densityChoice"; densityChoice.Font = smallFont; densityChoice.ScaleFactor = scale;
        styleOptionsCard.Controls.Add(densityChoice);

        InitLabel(styleOptionsCard, opacityLabel, "不透明度", bodyFont);
        opacitySlider.Name = "opacitySlider"; opacitySlider.ScaleFactor = scale;
        styleOptionsCard.Controls.Add(opacitySlider);
        opacityValueLabel.Name = "opacityValueLabel"; opacityValueLabel.Font = smallBoldFont; opacityValueLabel.TextAlign = ContentAlignment.MiddleRight;
        styleOptionsCard.Controls.Add(opacityValueLabel);

        InitLabel(styleOptionsCard, microLabel, "负载微进度条", bodyFont);
        microSwitch.Name = "microSwitch"; microSwitch.Font = smallFont; microSwitch.ScaleFactor = scale;
        styleOptionsCard.Controls.Add(microSwitch);

        typoDisclosure.Name = "typoDisclosure"; typoDisclosure.Title = "排版与对齐细节"; typoDisclosure.Font = bodyFont;
        typoDisclosure.RightFont = smallFont; typoDisclosure.ScaleFactor = scale;
        styleOptionsCard.Controls.Add(typoDisclosure);

        typoDrawer.Name = "typoDrawer"; typoDrawer.Visible = false;
        styleOptionsCard.Controls.Add(typoDrawer);

        InitLabel(typoDrawer, alignLabel, "对齐方式", bodyFont);
        alignChoice.Name = "alignChoice"; alignChoice.Font = smallFont; alignChoice.ScaleFactor = scale;
        typoDrawer.Controls.Add(alignChoice);

        InitLabel(typoDrawer, fontLabel, "数值字体与粗细", bodyFont);
        barFont.Name = "barFont"; barFont.Font = smallFont; barFont.ScaleFactor = scale;
        PopulateFontChoices(current.BarFont);
        typoDrawer.Controls.Add(barFont);
        barWeight.Name = "barWeight"; barWeight.Font = smallFont; barWeight.ScaleFactor = scale;
        typoDrawer.Controls.Add(barWeight);

        InitLabel(typoDrawer, fontSizeLabel, "数值字号", bodyFont);
        fontSizeSlider.Name = "fontSizeSlider"; fontSizeSlider.ScaleFactor = scale;
        typoDrawer.Controls.Add(fontSizeSlider);
        fontSizeValLabel.Font = smallBoldFont; fontSizeValLabel.TextAlign = ContentAlignment.MiddleRight;
        typoDrawer.Controls.Add(fontSizeValLabel);
    }

    private void PopulateFontChoices(string currentFont)
    {
        barFont.Items.Clear();
        string[] preferred = { "Segoe UI", "Segoe UI Variable Text", "Microsoft YaHei UI", "Cascadia Mono", "Consolas", "Arial", "Calibri" };
        var installed = new HashSet<string>(FontFamily.Families.Select(f => f.Name), StringComparer.OrdinalIgnoreCase);
        var list = new List<string>();
        foreach (string f in preferred) if (installed.Contains(f)) list.Add(f);
        if (!string.IsNullOrEmpty(currentFont) && !list.Contains(currentFont, StringComparer.OrdinalIgnoreCase)) list.Insert(0, currentFont);
        foreach (string f in list) barFont.Items.Add(new Choice(f, f));
        SelectChoice(barFont, currentFont);
    }

    private void BuildPrefsTab(AppSettings current)
    {
        // Root view
        prefsRoot.Name = "prefsRoot";
        prefsPage.Controls.Add(prefsRoot);

        prefsCoreCard.Name = "prefsCoreCard"; prefsCoreCard.ScaleFactor = scale;
        prefsRoot.Controls.Add(prefsCoreCard);
        InitLabel(prefsCoreCard, autoStartLabel, "开机自动启动", bodyFont);
        autoStartSwitch.Name = "autoStartSwitch"; autoStartSwitch.ScaleFactor = scale; prefsCoreCard.Controls.Add(autoStartSwitch);

        InitLabel(prefsCoreCard, fullscreenLabel, "全屏时自动隐藏", bodyFont);
        fullscreenSwitch.Name = "fullscreenSwitch"; fullscreenSwitch.ScaleFactor = scale; prefsCoreCard.Controls.Add(fullscreenSwitch);

        InitLabel(prefsCoreCard, clickThroughLabel, "鼠标穿透", bodyFont);
        clickThroughSwitch.Name = "clickThroughSwitch"; clickThroughSwitch.ScaleFactor = scale; prefsCoreCard.Controls.Add(clickThroughSwitch);

        InitLabel(prefsCoreCard, smartAlertLabel, "高温与高负载变色提醒", bodyFont);
        customThreshBtn.Name = "customThreshBtn"; customThreshBtn.Text = "自定义阈值"; customThreshBtn.Font = smallFont; customThreshBtn.ScaleFactor = scale;
        prefsCoreCard.Controls.Add(customThreshBtn);
        smartAlertSwitch.Name = "smartAlertSwitch"; smartAlertSwitch.ScaleFactor = scale; prefsCoreCard.Controls.Add(smartAlertSwitch);

        prefsNavCard.Name = "prefsNavCard"; prefsNavCard.ScaleFactor = scale;
        prefsRoot.Controls.Add(prefsNavCard);
        navTrayRow.Name = "navTrayRow"; navTrayRow.Title = "托盘与点击行为"; navTrayRow.Font = bodyFont; navTrayRow.RightFont = smallFont; navTrayRow.ScaleFactor = scale;
        navHwRow.Name = "navHwRow"; navHwRow.Title = "硬件采样与传感器"; navHwRow.Font = bodyFont; navHwRow.RightFont = smallFont; navHwRow.ScaleFactor = scale;
        navBackupRow.Name = "navBackupRow"; navBackupRow.Title = "配置导入导出与关于"; navBackupRow.Font = bodyFont; navBackupRow.RightFont = smallFont; navBackupRow.ScaleFactor = scale;
        prefsNavCard.Controls.AddRange(new Control[] { navTrayRow, navHwRow, navBackupRow });

        // Subview 1: Thresholds
        subThresh.Name = "subThresh"; subThresh.Visible = false; prefsPage.Controls.Add(subThresh);
        SetupSubHeader(subThresh, threshBackBtn, subThreshTitle, "自定义告警阈值");
        threshRecBtn.Text = "恢复推荐"; threshRecBtn.Font = smallFont; threshRecBtn.ScaleFactor = scale; subThresh.Controls.Add(threshRecBtn);
        threshClearBtn.Text = "清空"; threshClearBtn.Font = smallFont; threshClearBtn.ScaleFactor = scale; threshClearBtn.Quiet = true; subThresh.Controls.Add(threshClearBtn);

        holdCard.ScaleFactor = scale; subThresh.Controls.Add(holdCard);
        InitLabel(holdCard, holdLabel, "持续超限防抖", bodyFont);
        holdChoice.Name = "holdChoice"; holdChoice.Font = smallFont; holdChoice.ScaleFactor = scale; holdCard.Controls.Add(holdChoice);
        threshScopeChoice.Name = "threshScopeChoice"; threshScopeChoice.Font = smallFont; threshScopeChoice.ScaleFactor = scale; subThresh.Controls.Add(threshScopeChoice);

        threshErrBanner.Font = smallFont; threshErrBanner.Visible = false; threshErrBanner.TextAlign = ContentAlignment.MiddleLeft;
        subThresh.Controls.Add(threshErrBanner);

        threshListCard.ScaleFactor = scale; subThresh.Controls.Add(threshListCard);
        threshListCard.Controls.Add(threshScroll);

        // Subview 2: Tray & Click
        subTray.Name = "subTray"; subTray.Visible = false; prefsPage.Controls.Add(subTray);
        SetupSubHeader(subTray, trayBackBtn, subTrayTitle, "托盘与点击行为");
        trayCard.ScaleFactor = scale; subTray.Controls.Add(trayCard);
        InitLabel(trayCard, trayIconLabel, "显示托盘图标", bodyFont);
        trayIconSwitch.Name = "trayIconSwitch"; trayIconSwitch.ScaleFactor = scale; trayCard.Controls.Add(trayIconSwitch);
        InitLabel(trayCard, trayDoubleLabel, "双击托盘", bodyFont);
        trayDoubleChoice.Name = "trayDoubleChoice"; trayDoubleChoice.Font = smallFont; trayDoubleChoice.ScaleFactor = scale; trayCard.Controls.Add(trayDoubleChoice);
        InitLabel(trayCard, pillClickLabel, "点击横条", bodyFont);
        pillClickChoice.Name = "pillClickChoice"; pillClickChoice.Font = smallFont; pillClickChoice.ScaleFactor = scale; trayCard.Controls.Add(pillClickChoice);

        // Subview 3: Hardware & Sampling
        subHw.Name = "subHw"; subHw.Visible = false; prefsPage.Controls.Add(subHw);
        SetupSubHeader(subHw, hwBackBtn, subHwTitle, "硬件采样与传感器");
        discoverBtn.Name = "discoverBtn"; discoverBtn.Text = "刷新设备"; discoverBtn.Font = smallFont; discoverBtn.ScaleFactor = scale; subHw.Controls.Add(discoverBtn);

        hwCard.ScaleFactor = scale; subHw.Controls.Add(hwCard);
        InitLabel(hwCard, intervalLabel, "刷新间隔", bodyFont);
        intervalChoice.Name = "intervalChoice"; intervalChoice.Font = smallFont; intervalChoice.ScaleFactor = scale; hwCard.Controls.Add(intervalChoice);
        InitLabel(hwCard, gpuLabel, "默认显卡", bodyFont);
        gpuCombo.Name = "gpuCombo"; gpuCombo.Font = smallFont; gpuCombo.ScaleFactor = scale; hwCard.Controls.Add(gpuCombo);
        gpuCombo.Items.Add(new Choice("", "自动选择"));
        if (!string.IsNullOrEmpty(current.GpuId)) gpuCombo.Items.Add(new Choice(current.GpuId, "已保存显卡 · 暂不可用"));
        SelectChoice(gpuCombo, current.GpuId ?? "");

        InitLabel(hwCard, netModeLabel, "网络统计", bodyFont);
        netModeChoice.Name = "netModeChoice"; netModeChoice.Font = smallFont; netModeChoice.ScaleFactor = scale; hwCard.Controls.Add(netModeChoice);
        InitLabel(hwCard, nicLabel, "指定网卡", bodyFont);
        nicCombo.Name = "nicCombo"; nicCombo.Font = smallFont; nicCombo.ScaleFactor = scale; hwCard.Controls.Add(nicCombo);

        hwStatusCard.ScaleFactor = scale; subHw.Controls.Add(hwStatusCard);
        InitLabel(hwStatusCard, hwStatusTitle, "等待检查硬件读取权限…", bodyBoldFont);
        InitLabel(hwStatusCard, hwStatusDetail, "未选用的硬件组不持续采样；隐藏横条会暂停周期采样。", smallFont);

        // Subview 4: Backup & About
        subBackup.Name = "subBackup"; subBackup.Visible = false; prefsPage.Controls.Add(subBackup);
        SetupSubHeader(subBackup, backupBackBtn, subBackupTitle, "配置与关于");
        backupCard.ScaleFactor = scale; subBackup.Controls.Add(backupCard);
        InitLabel(backupCard, backupLabel, "配置备份 (JSON)", bodyFont);
        exportBtn.Name = "exportBtn"; exportBtn.Text = "导出"; exportBtn.Font = smallFont; exportBtn.ScaleFactor = scale; backupCard.Controls.Add(exportBtn);
        importBtn.Name = "importBtn"; importBtn.Text = "导入"; importBtn.Font = smallFont; importBtn.ScaleFactor = scale; backupCard.Controls.Add(importBtn);
        InitLabel(backupCard, verKeyLabel, "版本", bodyFont);
        InitLabel(backupCard, verValLabel, AppInfo.ProductName + " " + AppInfo.Version + " · LibreHardwareMonitor 0.9.6", smallFont);
        verValLabel.TextAlign = ContentAlignment.MiddleRight;
        InitLabel(backupCard, srcKeyLabel, "数据来源", bodyFont);
        InitLabel(backupCard, srcValLabel, "LibreHardwareMonitor · Windows PDH", smallFont);
        srcValLabel.TextAlign = ContentAlignment.MiddleRight;
        quitRow.Name = "quitRow"; quitRow.Title = "退出 SideStrip"; quitRow.RightText = "归还副屏空间"; quitRow.Chevron = "";
        quitRow.Font = bodyFont; quitRow.RightFont = smallFont; quitRow.ScaleFactor = scale;
        backupCard.Controls.Add(quitRow);
    }

    private void SetupSubHeader(Panel parent, ActionButton backBtn, Label titleLbl, string title)
    {
        backBtn.Text = "‹ 偏好"; backBtn.Font = bodyBoldFont; backBtn.ScaleFactor = scale; backBtn.Quiet = true;
        parent.Controls.Add(backBtn);
        titleLbl.Text = title; titleLbl.Font = subTitleFont; titleLbl.TextAlign = ContentAlignment.MiddleCenter;
        parent.Controls.Add(titleLbl);
    }

    private void InitLabel(Control parent, Label label, string text, Font font)
    {
        label.Text = text; label.Font = font; label.AutoEllipsis = true; label.TextAlign = ContentAlignment.MiddleLeft;
        parent.Controls.Add(label);
    }

    private void BuildOverlayAndSavePill()
    {
        savePill.Name = "savePill"; savePill.Font = smallFont; savePill.ScaleFactor = scale; savePill.Visible = false;
        Controls.Add(savePill);

        overlay.Name = "overlay"; overlay.ScaleFactor = scale;
        Controls.Add(overlay);

        popCard.Name = "popCard"; popCard.ScaleFactor = scale;
        popCard.Paint += delegate(object sender, PaintEventArgs e) {
            if (colors == null) return;
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            g.DrawLine(Ui.PenOf(colors.Line, 1f), 1, P(46), popCard.Width - 2, P(46));
            if (popDotColor != Color.Transparent)
                g.FillEllipse(Ui.BrushOf(popDotColor), P(16), (P(46) - P(8)) / 2f, P(8), P(8));
        };
        overlay.Controls.Add(popCard);

        popTitle.Font = subTitleFont; popTitle.TextAlign = ContentAlignment.MiddleLeft;
        popCard.Controls.Add(popTitle);
        popCloseBtn.ScaleFactor = scale;
        popCard.Controls.Add(popCloseBtn);
        popCard.Controls.Add(popBody);
    }

    private void Arrange()
    {
        int w = ClientSize.Width, h = ClientSize.Height;
        int headH = P(50);
        header.SetBounds(0, 0, w, headH);
        brandLabel.SetBounds(P(46), P(4), P(110), headH - P(8));
        int tabW = P(246), tabH = P(32);
        topTabs.SetBounds((w - tabW) / 2, (headH - tabH) / 2, tabW, tabH);
        dismissBtn.SetBounds(w - P(14) - P(30), (headH - P(30)) / 2, P(30), P(30));
        themeQuickBtn.SetBounds(dismissBtn.Left - P(4) - P(30), (headH - P(30)) / 2, P(30), P(30));

        pageHost.SetBounds(0, headH, w, Math.Max(10, h - headH));
        foreach (var p in new[] { contentPage, stylePage, prefsPage })
            p.SetBounds(0, 0, pageHost.Width, pageHost.Height);

        ArrangeContentTab();
        ArrangeStyleTab();
        ArrangePrefsTab();
        PositionSavePill();
        if (overlay.Visible) overlay.Bounds = ClientRectangle;
    }

    private void ArrangeContentTab()
    {
        int padX = P(20), padTop = P(16), w = contentPage.Width - 2 * padX;
        int stripH = Math.Max(P(40), contentStrip.ContentHeight);
        int heroH = P(46) + stripH + P(12);
        heroCard.SetBounds(padX, padTop, w, heroH);
        heroTitle.SetBounds(P(14), P(10), P(66), P(26));
        heroCount.SetBounds(P(82), P(10), Math.Max(P(60), w - P(260)), P(26));
        presetChoice.SetBounds(w - P(14) - P(146), P(10), P(146), P(26));
        contentStrip.SetBounds(P(14), P(44), w - P(28), stripH);
        contentStrip.SetDraft(CurrentDraft());

        // Re-measure in case wrapping changed strip height
        int measuredH = Math.Max(P(40), contentStrip.ContentHeight);
        if (measuredH != stripH)
        {
            heroH = P(46) + measuredH + P(12);
            heroCard.Height = heroH;
            contentStrip.Height = measuredH;
        }

        int gap = P(12);
        int gridTop = heroCard.Bottom + P(14);
        int cardW = (w - 2 * gap) / 3;
        int availH = Math.Max(P(220), contentPage.Height - gridTop - P(18));
        int cardH = Math.Min(P(134), Math.Max(P(106), (availH - gap) / 2));

        for (int i = 0; i < moduleCards.Length; i++)
        {
            int row = i / 3, col = i % 3;
            int cw = col == 2 ? (w - 2 * (cardW + gap)) : cardW;
            moduleCards[i].SetBounds(padX + col * (cardW + gap), gridTop + row * (cardH + gap), cw, cardH);
            moduleCards[i].LayoutHitRects();
        }
    }

    private void ArrangeStyleTab()
    {
        int padX = P(20), padTop = P(12);
        int w = stylePage.ClientSize.Width - 2 * padX;

        int stripH = Math.Max(P(38), styleStrip.ContentHeight);
        styleHeroCard.SetBounds(padX, padTop, w, P(40) + stripH + P(10));
        styleHeroTitle.SetBounds(P(14), P(8), P(68), P(24));
        styleHeroHint.SetBounds(P(84), P(8), w - P(100), P(24));
        styleStrip.SetBounds(P(14), P(36), w - P(28), stripH);
        styleStrip.SetDraft(CurrentDraft());
        int measuredH = Math.Max(P(38), styleStrip.ContentHeight);
        if (measuredH != stripH) { styleHeroCard.Height = P(40) + measuredH + P(10); styleStrip.Height = measuredH; }

        int gap = P(10);
        int midY = styleHeroCard.Bottom + P(10);
        int halfW = (w - gap) / 2;
        int rightW = w - gap - halfW;
        int midH = P(134);

        dockCard.SetBounds(padX, midY, halfW, midH);
        dockTitle.SetBounds(P(14), P(9), P(110), P(22));
        dockReadout.SetBounds(halfW - P(14) - P(110), P(9), P(110), P(22));
        autoDockBtn.SetBounds(P(122), P(8), P(66), P(24));
        monitorVisual.SetBounds(P(10), P(34), halfW - P(20), midH - P(40));

        themeCard.SetBounds(padX + halfW + gap, midY, rightW, midH);
        themeTitle.SetBounds(P(14), P(9), P(100), P(22));
        themePicker.SetBounds(P(14), P(35), rightW - P(28), midH - P(46));

        int optY = midY + midH + P(10);
        int rowH = P(40);
        int drawerH = typoExpanded ? rowH * 3 : 0;
        styleOptionsCard.SetBounds(padX, optY, w, rowH * 4 + drawerH);
        styleOptionsCard.DividerYs = new[] { rowH, rowH * 2, rowH * 3 };

        densityLabel.SetBounds(P(16), P(4), P(140), rowH - P(8));
        densityChoice.SetBounds(w - P(16) - P(174), (rowH - P(26)) / 2, P(174), P(26));

        opacityLabel.SetBounds(P(16), rowH + P(4), P(140), rowH - P(8));
        opacityValueLabel.SetBounds(w - P(16) - P(42), rowH + P(4), P(42), rowH - P(8));
        opacitySlider.SetBounds(opacityValueLabel.Left - P(10) - P(118), rowH + (rowH - P(24)) / 2, P(118), P(24));

        microLabel.SetBounds(P(16), rowH * 2 + P(4), P(180), rowH - P(8));
        microSwitch.SetBounds(w - P(16) - P(38), rowH * 2 + (rowH - P(22)) / 2, P(38), P(22));

        typoDisclosure.SetBounds(P(2), rowH * 3 + P(2), w - P(4), rowH - P(4));

        typoDrawer.Visible = typoExpanded;
        if (typoExpanded)
        {
            typoDrawer.SetBounds(1, rowH * 4, w - 2, drawerH - 1);
            int dw = typoDrawer.Width;
            alignLabel.SetBounds(P(16), P(4), P(130), rowH - P(8));
            alignChoice.SetBounds(dw - P(16) - P(186), (rowH - P(26)) / 2, P(186), P(26));

            fontLabel.SetBounds(P(16), rowH + P(4), P(130), rowH - P(8));
            barWeight.SetBounds(dw - P(16) - P(96), rowH + (rowH - P(26)) / 2, P(96), P(26));
            barFont.SetBounds(barWeight.Left - P(8) - P(146), rowH + (rowH - P(26)) / 2, P(146), P(26));

            fontSizeLabel.SetBounds(P(16), rowH * 2 + P(4), P(130), rowH - P(8));
            fontSizeValLabel.SetBounds(dw - P(16) - P(38), rowH * 2 + P(4), P(38), rowH - P(8));
            fontSizeSlider.SetBounds(fontSizeValLabel.Left - P(10) - P(118), rowH * 2 + (rowH - P(24)) / 2, P(118), P(24));
        }

        stylePage.AutoScrollMinSize = typoExpanded ? new Size(0, styleOptionsCard.Bottom + P(54)) : Size.Empty;
    }

    private void ArrangePrefsTab()
    {
        int availW = prefsPage.ClientSize.Width;
        int colW = Math.Min(P(560), availW - P(40));
        int left = (availW - colW) / 2;
        int top = P(18);
        int rowH = P(46);

        // Root view
        prefsRoot.SetBounds(left, top, colW, P(360));
        prefsCoreCard.SetBounds(0, 0, colW, rowH * 4);
        prefsCoreCard.DividerYs = new[] { rowH, rowH * 2, rowH * 3 };

        autoStartLabel.SetBounds(P(16), P(4), colW - P(90), rowH - P(8));
        autoStartSwitch.SetBounds(colW - P(16) - P(38), (rowH - P(22)) / 2, P(38), P(22));

        fullscreenLabel.SetBounds(P(16), rowH + P(4), colW - P(90), rowH - P(8));
        fullscreenSwitch.SetBounds(colW - P(16) - P(38), rowH + (rowH - P(22)) / 2, P(38), P(22));

        clickThroughLabel.SetBounds(P(16), rowH * 2 + P(4), colW - P(90), rowH - P(8));
        clickThroughSwitch.SetBounds(colW - P(16) - P(38), rowH * 2 + (rowH - P(22)) / 2, P(38), P(22));

        smartAlertLabel.SetBounds(P(16), rowH * 3 + P(4), colW - P(180), rowH - P(8));
        smartAlertSwitch.SetBounds(colW - P(16) - P(38), rowH * 3 + (rowH - P(22)) / 2, P(38), P(22));
        customThreshBtn.SetBounds(smartAlertSwitch.Left - P(10) - P(82), rowH * 3 + (rowH - P(26)) / 2, P(82), P(26));

        prefsNavCard.SetBounds(0, prefsCoreCard.Bottom + P(14), colW, rowH * 3);
        prefsNavCard.DividerYs = new[] { rowH, rowH * 2 };
        navTrayRow.SetBounds(P(2), P(2), colW - P(4), rowH - P(3));
        navHwRow.SetBounds(P(2), rowH + P(2), colW - P(4), rowH - P(3));
        navBackupRow.SetBounds(P(2), rowH * 2 + P(2), colW - P(4), rowH - P(4));

        // Subview 1: Thresholds
        int subH = Math.Max(P(380), prefsPage.Height - top - P(16));
        subThresh.SetBounds(left, top, colW, subH);
        threshBackBtn.SetBounds(0, 0, P(66), P(28));
        subThreshTitle.SetBounds(P(70), 0, colW - P(220), P(28));
        threshRecBtn.SetBounds(colW - P(72), P(1), P(72), P(26));
        threshClearBtn.SetBounds(threshRecBtn.Left - P(6) - P(44), P(1), P(44), P(26));

        holdCard.SetBounds(0, P(38), colW, rowH);
        holdLabel.SetBounds(P(16), P(4), P(130), rowH - P(8));
        holdChoice.SetBounds(colW - P(16) - P(216), (rowH - P(28)) / 2, P(216), P(28));

        threshScopeChoice.SetBounds(0, holdCard.Bottom + P(10), P(154), P(26));
        threshErrBanner.SetBounds(P(164), holdCard.Bottom + P(10), colW - P(164), P(26));

        int listTop = threshScopeChoice.Bottom + P(10);
        int listH = Math.Max(P(140), subH - listTop - P(46));
        threshListCard.SetBounds(0, listTop, colW, listH);
        threshScroll.SetBounds(P(2), P(2), colW - P(4), listH - P(4));

        // Subview 2: Tray
        subTray.SetBounds(left, top, colW, P(260));
        trayBackBtn.SetBounds(0, 0, P(66), P(28));
        subTrayTitle.SetBounds(P(70), 0, colW - P(140), P(28));
        trayCard.SetBounds(0, P(38), colW, rowH * 3);
        trayCard.DividerYs = new[] { rowH, rowH * 2 };
        trayIconLabel.SetBounds(P(16), P(4), P(160), rowH - P(8));
        trayIconSwitch.SetBounds(colW - P(16) - P(38), (rowH - P(22)) / 2, P(38), P(22));
        trayDoubleLabel.SetBounds(P(16), rowH + P(4), P(130), rowH - P(8));
        trayDoubleChoice.SetBounds(colW - P(16) - P(188), rowH + (rowH - P(28)) / 2, P(188), P(28));
        pillClickLabel.SetBounds(P(16), rowH * 2 + P(4), P(130), rowH - P(8));
        pillClickChoice.SetBounds(colW - P(16) - P(214), rowH * 2 + (rowH - P(28)) / 2, P(214), P(28));

        // Subview 3: Hardware
        subHw.SetBounds(left, top, colW, P(360));
        hwBackBtn.SetBounds(0, 0, P(66), P(28));
        subHwTitle.SetBounds(P(70), 0, colW - P(160), P(28));
        discoverBtn.SetBounds(colW - P(78), P(1), P(78), P(26));

        bool showNic = netModeChoice.SelectedIndex == 2;
        nicLabel.Visible = nicCombo.Visible = showNic;
        int hwRows = showNic ? 4 : 3;
        hwCard.SetBounds(0, P(38), colW, rowH * hwRows);
        hwCard.DividerYs = showNic ? new[] { rowH, rowH * 2, rowH * 3 } : new[] { rowH, rowH * 2 };
        intervalLabel.SetBounds(P(16), P(4), P(110), rowH - P(8));
        intervalChoice.SetBounds(colW - P(16) - P(216), (rowH - P(28)) / 2, P(216), P(28));
        gpuLabel.SetBounds(P(16), rowH + P(4), P(110), rowH - P(8));
        gpuCombo.SetBounds(colW - P(16) - P(230), rowH + (rowH - P(28)) / 2, P(230), P(28));
        netModeLabel.SetBounds(P(16), rowH * 2 + P(4), P(110), rowH - P(8));
        netModeChoice.SetBounds(colW - P(16) - P(216), rowH * 2 + (rowH - P(28)) / 2, P(216), P(28));
        if (showNic)
        {
            nicLabel.SetBounds(P(16), rowH * 3 + P(4), P(110), rowH - P(8));
            nicCombo.SetBounds(colW - P(16) - P(270), rowH * 3 + (rowH - P(28)) / 2, P(270), P(28));
        }

        hwStatusCard.SetBounds(0, hwCard.Bottom + P(12), colW, P(70));
        hwStatusTitle.SetBounds(P(16), P(12), colW - P(32), P(22));
        hwStatusDetail.SetBounds(P(16), P(36), colW - P(32), P(20));

        // Subview 4: Backup & About
        subBackup.SetBounds(left, top, colW, P(280));
        backupBackBtn.SetBounds(0, 0, P(66), P(28));
        subBackupTitle.SetBounds(P(70), 0, colW - P(140), P(28));
        backupCard.SetBounds(0, P(38), colW, rowH * 4);
        backupCard.DividerYs = new[] { rowH, rowH * 2, rowH * 3 };
        backupLabel.SetBounds(P(16), P(4), P(160), rowH - P(8));
        importBtn.SetBounds(colW - P(16) - P(64), (rowH - P(28)) / 2, P(64), P(28));
        exportBtn.SetBounds(importBtn.Left - P(8) - P(64), (rowH - P(28)) / 2, P(64), P(28));
        verKeyLabel.SetBounds(P(16), rowH + P(4), P(80), rowH - P(8));
        verValLabel.SetBounds(P(100), rowH + P(4), colW - P(116), rowH - P(8));
        srcKeyLabel.SetBounds(P(16), rowH * 2 + P(4), P(90), rowH - P(8));
        srcValLabel.SetBounds(P(110), rowH * 2 + P(4), colW - P(126), rowH - P(8));
        quitRow.SetBounds(P(2), rowH * 3 + P(2), colW - P(4), rowH - P(4));
    }

    private void PositionSavePill()
    {
        if (!savePill.Visible) return;
        int pw;
        using (var g = CreateGraphics()) pw = savePill.ComputePreferredWidth(g);
        int ph = P(38);
        savePill.SetBounds((ClientSize.Width - pw) / 2, ClientSize.Height - ph - P(12), pw, ph);
        savePill.BringToFront();
    }

    public void SelectTab(int tab, string prefSub = "root")
    {
        int clamped = Math.Max(0, Math.Min(2, tab));
        bool prev = updating;
        updating = true;
        topTabs.SelectedIndex = clamped;
        updating = prev;
        ShowActiveTab(clamped, prefSub);
    }

    public void SelectPage(int index)
    {
        // Map legacy page indices gracefully:
        // 0 or 2 -> 显示内容; 1 -> 样式与位置; 3 -> 偏好(阈值); 4 -> 偏好(硬件); 5 -> 偏好(关于)
        int tab = 0;
        string prefSub = "root";
        if (index == 1) tab = 1;
        else if (index == 3) { tab = 2; prefSub = "thresh"; }
        else if (index == 4) { tab = 2; prefSub = "hw"; }
        else if (index == 5) { tab = 2; prefSub = "backup"; }
        SelectTab(tab, prefSub);
    }

    private void ShowActiveTab(int tab, string prefSub)
    {
        CloseOverlay();
        contentPage.Visible = tab == 0;
        stylePage.Visible = tab == 1;
        prefsPage.Visible = tab == 2;
        if (tab == 0) ArrangeContentTab();
        else if (tab == 1) { RefreshMonitorVisual(); ArrangeStyleTab(); }
        else ShowPrefSub(prefSub ?? "root");
        if (savePill.Visible) savePill.BringToFront();
    }

    private void ShowPrefSub(string sub)
    {
        activePrefSub = sub;
        prefsRoot.Visible = sub == "root";
        subThresh.Visible = sub == "thresh";
        subTray.Visible = sub == "tray";
        subHw.Visible = sub == "hw";
        subBackup.Visible = sub == "backup";
        if (sub == "thresh") RebuildThresholdRows();
        if (sub == "root") RefreshPrefSummaries();
        ArrangePrefsTab();
    }

    private void ApplyPalette()
    {
        string theme = draft != null ? draft.Theme : "Light";
        colors = Palette.For(theme, draft != null ? draft.Accent : "Apple");
        BackColor = colors.Background;
        ForeColor = colors.Ink;

        if (IsHandleCreated)
        {
            int borderColor = ColorTranslator.ToWin32(colors.Dark ? colors.BorderStrong : colors.Line);
            Native.DwmSetWindowAttribute(Handle, 34, ref borderColor, sizeof(int));
        }

        header.BackColor = colors.Surface;
        brandLabel.BackColor = colors.Surface; brandLabel.ForeColor = colors.Ink;
        topTabs.Colors = colors; topTabs.BackColor = colors.Surface; topTabs.Invalidate();
        themeQuickBtn.Glyph = colors.Dark ? "moon" : "sun";
        themeQuickBtn.Colors = colors; themeQuickBtn.BackColor = colors.Surface; themeQuickBtn.Invalidate();
        dismissBtn.Colors = colors; dismissBtn.BackColor = colors.Surface; dismissBtn.Invalidate();

        pageHost.BackColor = colors.Background;
        contentPage.BackColor = colors.Background;
        stylePage.BackColor = colors.Background;
        prefsPage.BackColor = colors.Background;
        prefsRoot.BackColor = colors.Background;
        foreach (var p in new[] { subThresh, subTray, subHw, subBackup }) p.BackColor = colors.Background;

        Ui.ThemeScrollbars(stylePage, colors.Dark);
        Ui.ThemeScrollbars(prefsPage, colors.Dark);
        Ui.ThemeScrollbars(threshScroll, colors.Dark);

        ApplyTreeColors(pageHost);

        // Card-specific overrides
        foreach (var card in new[] { heroCard, styleHeroCard, dockCard, themeCard, styleOptionsCard,
            prefsCoreCard, prefsNavCard, holdCard, threshListCard, trayCard, hwCard, hwStatusCard, backupCard, popCard })
        {
            card.Colors = colors; card.BackColor = colors.Background;
            foreach (Control child in card.Controls) SetSurfaceChildColors(child, colors.Surface);
            card.Invalidate();
        }

        typoDrawer.BackColor = colors.Background;
        foreach (Control child in typoDrawer.Controls) SetSurfaceChildColors(child, colors.Background);

        heroCount.ForeColor = colors.Muted;
        styleHeroHint.ForeColor = colors.Muted;
        dockTitle.ForeColor = colors.Muted;
        dockReadout.ForeColor = colors.Muted;
        themeTitle.ForeColor = colors.Muted;
        verValLabel.ForeColor = colors.Muted;
        srcValLabel.ForeColor = colors.Muted;
        hwStatusDetail.ForeColor = colors.Muted;
        threshErrBanner.ForeColor = colors.Critical;
        quitRow.TitleColor = colors.Critical;
        threshScroll.BackColor = colors.Surface;

        foreach (var m in moduleCards)
        {
            var def = Modules.First(x => x.Key == m.ModuleKey);
            m.Colors = colors; m.BackColor = colors.Background; m.DotColor = def.DotFor(colors.Dark);
            m.Invalidate();
        }
        contentStrip.Colors = colors; contentStrip.BackColor = colors.Surface; contentStrip.Invalidate();
        styleStrip.Colors = colors; styleStrip.BackColor = colors.Surface; styleStrip.Invalidate();
        monitorVisual.Colors = colors; monitorVisual.BackColor = colors.Surface; monitorVisual.Invalidate();
        themePicker.Colors = colors; themePicker.BackColor = colors.Surface; themePicker.Invalidate();

        savePill.Colors = colors; savePill.BackColor = colors.Background; savePill.Invalidate();
        overlay.Colors = colors;
        popCard.BackColor = colors.Surface;
        popTitle.BackColor = colors.Surface; popTitle.ForeColor = colors.Ink;
        popCloseBtn.Colors = colors; popCloseBtn.BackColor = colors.Surface;
        popBody.BackColor = colors.Surface;

        RefreshHardwareStatusUi();
        RefreshPrefSummaries();
        if (subThresh.Visible) RebuildThresholdRows();
        Invalidate(true);
    }

    private void ApplyTreeColors(Control parent)
    {
        foreach (Control c in parent.Controls)
        {
            var ab = c as ActionButton; if (ab != null) { ab.Colors = colors; ab.BackColor = parent.BackColor; }
            var sc = c as SegmentedChoice; if (sc != null) { sc.Colors = colors; sc.BackColor = parent.BackColor; }
            var sl = c as SmoothSlider; if (sl != null) { sl.Colors = colors; sl.BackColor = parent.BackColor; }
            var dr = c as DrillRow; if (dr != null) { dr.Colors = colors; }
            var lb = c as Label; if (lb != null) { lb.BackColor = parent.BackColor; lb.ForeColor = colors.Ink; }
            if (!(c is CleanCard) && !(c is ModuleCard)) ApplyTreeColors(c);
        }
    }

    private void SetSurfaceChildColors(Control c, Color bg)
    {
        c.BackColor = bg;
        var lb = c as Label; if (lb != null) lb.ForeColor = lb.Font == smallFont ? colors.Muted : colors.Ink;
        var ab = c as ActionButton; if (ab != null) { ab.Colors = colors; ab.Invalidate(); }
        var sc = c as SegmentedChoice; if (sc != null) { sc.Colors = colors; sc.Invalidate(); }
        var sl = c as SmoothSlider; if (sl != null) { sl.Colors = colors; sl.Invalidate(); }
        var dr = c as DrillRow; if (dr != null) { dr.Colors = colors; dr.Invalidate(); }
    }
}
