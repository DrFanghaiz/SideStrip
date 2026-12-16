// Event wiring, draft management, presets, popover dialogs, threshold editing, config import/export,
// and public contracts called by MonitorBar.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;
using System.Windows.Forms;

internal sealed partial class SettingsForm
{
    private void WireEvents()
    {
        topTabs.SelectedIndexChanged += delegate {
            if (!initialized || updating) return;
            ShowActiveTab(topTabs.SelectedIndex, "root");
        };

        themeQuickBtn.Click += delegate {
            string nextTheme = colors != null && colors.Dark ? "Light" : "Dark";
            draft.Theme = nextTheme;
            themePicker.SelectedIndex = nextTheme == "Dark" ? 1 : 0;
            ApplyPalette();
            Changed();
        };
        dismissBtn.Click += delegate { Close(); };

        presetChoice.SelectedIndexChanged += delegate {
            if (!initialized || updating) return;
            ApplyPreset(presetChoice.SelectedIndex);
        };

        contentStrip.MetricClicked += OpenMetricEditPopover;
        contentStrip.GroupReordered += OnStripGroupReordered;
        styleStrip.MetricClicked += OpenMetricEditPopover;
        styleStrip.GroupReordered += OnStripGroupReordered;

        // Tab 1: Style & Position
        monitorVisual.DockPicked += delegate(string monId, string monPath, string monName, string edge) {
            draft.MonitorId = monId ?? "";
            draft.MonitorPath = monPath ?? "";
            draft.MonitorName = monName ?? "";
            draft.DockEdge = edge == "Bottom" ? "Bottom" : "Top";
            RefreshMonitorVisual();
            Changed();
        };
        autoDockBtn.Click += delegate {
            draft.MonitorId = ""; draft.MonitorPath = ""; draft.MonitorName = "";
            RefreshMonitorVisual();
            Changed();
        };
        themePicker.ThemeSelected += delegate(int idx) {
            draft.Theme = Themes[Math.Max(0, Math.Min(2, idx))];
            ApplyPalette();
            Changed();
        };
        densityChoice.SelectedIndexChanged += delegate {
            if (!initialized || updating) return;
            draft.BarDensity = Densities[densityChoice.SelectedIndex];
            Changed();
        };
        opacitySlider.ValueChanged += delegate {
            if (!initialized || updating) return;
            draft.BarOpacity = opacitySlider.Value;
            opacityValueLabel.Text = draft.BarOpacity + "%";
            Changed();
        };
        microSwitch.SelectedIndexChanged += delegate {
            if (!initialized || updating) return;
            draft.ShowMicroBars = microSwitch.SelectedIndex == 1;
            Changed();
        };
        typoDisclosure.Click += delegate {
            typoExpanded = !typoExpanded;
            typoDisclosure.Chevron = typoExpanded ? "⌄" : "›";
            typoDisclosure.Invalidate();
            ArrangeStyleTab();
        };
        alignChoice.SelectedIndexChanged += delegate {
            if (!initialized || updating) return;
            draft.BarAlign = Alignments[alignChoice.SelectedIndex];
            UpdateTypoSummary();
            Changed();
        };
        barFont.SelectionChangeCommitted += delegate {
            if (!initialized || updating) return;
            var ch = barFont.SelectedItem as Choice;
            if (ch != null && !string.IsNullOrEmpty(ch.Key)) draft.BarFont = ch.Key;
            UpdateTypoSummary();
            Changed();
        };
        barWeight.SelectedIndexChanged += delegate {
            if (!initialized || updating) return;
            draft.BarFontBold = barWeight.SelectedIndex == 1;
            Changed();
        };
        fontSizeSlider.ValueChanged += delegate {
            if (!initialized || updating) return;
            draft.BarFontSize = fontSizeSlider.Value / 2f;
            fontSizeValLabel.Text = draft.BarFontSize.ToString("0.#", CultureInfo.InvariantCulture);
            UpdateTypoSummary();
            Changed();
        };

        // Tab 2: Prefs root
        autoStartSwitch.SelectedIndexChanged += delegate { if (initialized && !updating) { draft.AutoStart = autoStartSwitch.SelectedIndex == 1; Changed(); } };
        fullscreenSwitch.SelectedIndexChanged += delegate { if (initialized && !updating) { draft.AutoHideFullscreen = fullscreenSwitch.SelectedIndex == 1; Changed(); } };
        clickThroughSwitch.SelectedIndexChanged += delegate {
            if (!initialized || updating) return;
            draft.ClickThrough = clickThroughSwitch.SelectedIndex == 1;
            if (draft.ClickThrough && !draft.ShowTrayIcon)
            {
                updating = true; draft.ShowTrayIcon = true; trayIconSwitch.SelectedIndex = 1; updating = false;
            }
            RefreshPrefSummaries();
            Changed();
        };
        smartAlertSwitch.SelectedIndexChanged += delegate {
            if (!initialized || updating) return;
            if (smartAlertSwitch.SelectedIndex == 1)
            {
                if (stashedThresholds.Count > 0)
                    draft.Thresholds = stashedThresholds.ToDictionary(p => p.Key, p => p.Value.Copy(), StringComparer.Ordinal);
                else if (draft.Thresholds.Count == 0)
                    ApplyRecommendedThresholds();
            }
            else
            {
                if (draft.Thresholds.Count > 0)
                    stashedThresholds = draft.Thresholds.ToDictionary(p => p.Key, p => p.Value.Copy(), StringComparer.Ordinal);
                draft.Thresholds.Clear();
            }
            Changed();
        };
        customThreshBtn.Click += delegate { ShowPrefSub("thresh"); };
        navTrayRow.Click += delegate { ShowPrefSub("tray"); };
        navHwRow.Click += delegate { ShowPrefSub("hw"); };
        navBackupRow.Click += delegate { ShowPrefSub("backup"); };

        // Subviews back buttons
        threshBackBtn.Click += delegate { ShowPrefSub("root"); };
        trayBackBtn.Click += delegate { ShowPrefSub("root"); };
        hwBackBtn.Click += delegate { ShowPrefSub("root"); };
        backupBackBtn.Click += delegate { ShowPrefSub("root"); };

        // Threshold subview
        holdChoice.SelectedIndexChanged += delegate { if (initialized && !updating) { draft.ThresholdHoldSec = ThresholdHolds[holdChoice.SelectedIndex]; Changed(); } };
        threshScopeChoice.SelectedIndexChanged += delegate { if (initialized) RebuildThresholdRows(); };
        threshRecBtn.Click += delegate {
            ApplyRecommendedThresholds();
            updating = true; smartAlertSwitch.SelectedIndex = 1; updating = false;
            RebuildThresholdRows();
            Changed();
        };
        threshClearBtn.Click += delegate {
            draft.Thresholds.Clear();
            stashedThresholds.Clear();
            updating = true; smartAlertSwitch.SelectedIndex = 0; updating = false;
            RebuildThresholdRows();
            Changed();
        };

        // Tray subview
        trayIconSwitch.SelectedIndexChanged += delegate {
            if (!initialized || updating) return;
            draft.ShowTrayIcon = trayIconSwitch.SelectedIndex == 1;
            if (!draft.ShowTrayIcon && draft.ClickThrough)
            {
                updating = true; draft.ClickThrough = false; clickThroughSwitch.SelectedIndex = 0; updating = false;
            }
            RefreshPrefSummaries();
            Changed();
        };
        trayDoubleChoice.SelectedIndexChanged += delegate { if (initialized && !updating) { draft.TrayDoubleClick = trayDoubleChoice.SelectedIndex; RefreshPrefSummaries(); Changed(); } };
        pillClickChoice.SelectedIndexChanged += delegate { if (initialized && !updating) { draft.PillClickAction = PillActions[pillClickChoice.SelectedIndex]; RefreshPrefSummaries(); Changed(); } };

        // Hardware subview
        intervalChoice.SelectedIndexChanged += delegate { if (initialized && !updating) { draft.IntervalMs = Intervals[intervalChoice.SelectedIndex]; RefreshPrefSummaries(); Changed(); } };
        gpuCombo.SelectionChangeCommitted += delegate { if (initialized && !updating) { draft.GpuId = SelectedKey(gpuCombo); Changed(); } };
        netModeChoice.SelectedIndexChanged += delegate {
            if (!initialized || updating) return;
            draft.NetworkMode = NetworkModes[netModeChoice.SelectedIndex];
            if (draft.NetworkMode == "Adapter" && string.IsNullOrEmpty(draft.NetworkAdapterId) && nicCombo.Items.Count > 1)
            {
                nicCombo.SelectedIndex = 1;
                draft.NetworkAdapterId = SelectedKey(nicCombo);
            }
            ArrangePrefsTab();
            Changed();
        };
        nicCombo.SelectionChangeCommitted += delegate { if (initialized && !updating) { draft.NetworkAdapterId = SelectedKey(nicCombo); Changed(); } };
        discoverBtn.Click += delegate {
            PopulateNetworkAdapters(draft.NetworkAdapterId);
            discovering = true; formError = null;
            RefreshHardwareStatusUi();
            if (requestDiscovery != null) requestDiscovery();
        };

        // Backup & Quit subview
        exportBtn.Click += delegate { ExportConfigFile(); };
        importBtn.Click += delegate { ImportConfigFile(); };
        quitRow.Click += delegate {
            ToolStripItem exitItem = null;
            if (monitorMenu != null)
                foreach (ToolStripItem entry in monitorMenu.Items)
                    if (!(entry is ToolStripSeparator) && entry.Text != null && entry.Text.IndexOf("退出", StringComparison.Ordinal) >= 0) { exitItem = entry; break; }
            if (exitItem != null) exitItem.PerformClick(); else Close();
        };

        // Floating save pill + Overlay
        savePill.DiscardClicked += delegate { DiscardDraft(); };
        savePill.ApplyClicked += delegate { Save(false); };
        overlay.Dismissed += delegate { CloseOverlay(); };
        popCloseBtn.Click += delegate { CloseOverlay(); };

        Resize += delegate { if (initialized) Arrange(); };
    }

    private void LoadDraftIntoControls(AppSettings s)
    {
        updating = true;
        try
        {
            themePicker.SelectedIndex = Math.Max(0, Array.IndexOf(Themes, s.Theme));
            densityChoice.SelectedIndex = Math.Max(0, Array.IndexOf(Densities, s.BarDensity));
            opacitySlider.Value = Math.Max(60, Math.Min(100, s.BarOpacity));
            opacityValueLabel.Text = s.BarOpacity + "%";
            microSwitch.SelectedIndex = s.ShowMicroBars ? 1 : 0;
            alignChoice.SelectedIndex = Math.Max(0, Array.IndexOf(Alignments, s.BarAlign));
            SelectChoice(barFont, s.BarFont);
            if (SelectedKey(barFont) != s.BarFont && !string.IsNullOrEmpty(s.BarFont))
            {
                barFont.Items.Add(new Choice(s.BarFont, s.BarFont));
                barFont.SelectedIndex = barFont.Items.Count - 1;
            }
            barWeight.SelectedIndex = s.BarFontBold ? 1 : 0;
            int halfSize = Math.Max(22, Math.Min(32, (int)Math.Round(s.BarFontSize * 2f)));
            fontSizeSlider.Value = halfSize;
            fontSizeValLabel.Text = s.BarFontSize.ToString("0.#", CultureInfo.InvariantCulture);

            autoStartSwitch.SelectedIndex = s.AutoStart ? 1 : 0;
            fullscreenSwitch.SelectedIndex = s.AutoHideFullscreen ? 1 : 0;
            clickThroughSwitch.SelectedIndex = s.ClickThrough ? 1 : 0;
            smartAlertSwitch.SelectedIndex = s.Thresholds != null && s.Thresholds.Count > 0 ? 1 : 0;
            holdChoice.SelectedIndex = Math.Max(0, Array.IndexOf(ThresholdHolds, s.ThresholdHoldSec));

            trayIconSwitch.SelectedIndex = s.ShowTrayIcon ? 1 : 0;
            trayDoubleChoice.SelectedIndex = Math.Max(0, Math.Min(1, s.TrayDoubleClick));
            pillClickChoice.SelectedIndex = Math.Max(0, Array.IndexOf(PillActions, s.PillClickAction));

            intervalChoice.SelectedIndex = Math.Max(0, Array.IndexOf(Intervals, s.IntervalMs));
            SelectChoice(gpuCombo, s.GpuId ?? "");
            netModeChoice.SelectedIndex = Math.Max(0, Array.IndexOf(NetworkModes, s.NetworkMode));
            PopulateNetworkAdapters(s.NetworkAdapterId ?? "");

            SyncPresetSelection();
            UpdateTypoSummary();
            RefreshMonitorVisual();
            RefreshPrefSummaries();
        }
        finally { updating = false; }
    }

    private MetricInfo Find(string id)
    {
        MetricInfo item;
        if (catalogue.TryGetValue(id, out item)) return item;
        string legacy = MetricCatalog.LiteLegacyId(id);
        if (legacy.Length != 0 && catalogue.TryGetValue(legacy, out item)) return item;
        foreach (var m in MetricCatalog.LiteItems()) if (m.Id == id) return m;
        return MetricCatalog.Unknown(id);
    }

    private string ActiveIdFor(string liteId)
    {
        if (selectedIds.Contains(liteId)) return liteId;
        string legacy = MetricCatalog.LiteLegacyId(liteId);
        return legacy.Length != 0 && selectedIds.Contains(legacy) ? legacy : liteId;
    }

    private bool IsMetricOn(string liteId)
    {
        if (selectedIds.Contains(liteId)) return true;
        string legacy = MetricCatalog.LiteLegacyId(liteId);
        return legacy.Length != 0 && selectedIds.Contains(legacy);
    }

    private void ToggleMetric(string liteId)
    {
        string legacy = MetricCatalog.LiteLegacyId(liteId);
        if (selectedIds.Contains(liteId)) selectedIds.Remove(liteId);
        else if (legacy.Length != 0 && selectedIds.Contains(legacy)) selectedIds.Remove(legacy);
        else selectedIds.Add(liteId);
        NormalizeSelectedOrder();
        SyncPresetSelection();
        SyncAllViews();
        Changed();
    }

    private void OnModuleSwitchClicked(string moduleKey)
    {
        var def = Modules.FirstOrDefault(m => m.Key == moduleKey);
        if (def == null) return;
        var all = def.CoreIds.Concat(def.MoreIds).ToArray();
        bool anyOn = all.Any(IsMetricOn) || (moduleKey == "SYS" && LegacyExtraIds().Any());
        if (anyOn)
        {
            foreach (string id in all)
            {
                selectedIds.Remove(id);
                string legacy = MetricCatalog.LiteLegacyId(id);
                if (legacy.Length != 0) selectedIds.Remove(legacy);
            }
            if (moduleKey == "SYS")
                foreach (string extra in LegacyExtraIds().ToArray()) selectedIds.Remove(extra);
        }
        else
        {
            foreach (string id in def.CoreIds)
                if (!IsMetricOn(id)) selectedIds.Add(id);
        }
        NormalizeSelectedOrder();
        SyncPresetSelection();
        SyncAllViews();
        Changed();
    }

    private void OnMetricChipClicked(string id) { ToggleMetric(id); }

    private void ApplyPreset(int index)
    {
        if (index < 0 || index >= PresetMetricIds.Length) return;
        selectedIds.Clear();
        selectedIds.AddRange(PresetMetricIds[index]);
        NormalizeSelectedOrder();
        SyncAllViews();
        Changed();
    }

    private void SyncPresetSelection()
    {
        int match = -1;
        for (int i = 0; i < PresetMetricIds.Length; i++)
        {
            if (selectedIds.Count == PresetMetricIds[i].Length && PresetMetricIds[i].All(IsMetricOn)) { match = i; break; }
        }
        if (match < 0)
            match = selectedIds.Count <= 6 ? 0 : selectedIds.Count >= 13 ? 2 : 1;
        bool prev = updating; updating = true;
        presetChoice.SelectedIndex = match;
        updating = prev;
    }

    private void OnStripGroupReordered(string fromKey, string toKey)
    {
        var order = new List<string>(StripLayout.OrderGroups(draft.GroupOrder));
        int from = order.IndexOf(fromKey), to = order.IndexOf(toKey);
        if (from < 0 || to < 0 || from == to) return;
        order.RemoveAt(from);
        order.Insert(to, fromKey);
        draft.GroupOrder = order.ToArray();
        SyncHeroStrips();
        Changed();
    }

    private IEnumerable<string> LegacyExtraIds()
    {
        var known = new HashSet<string>(StringComparer.Ordinal);
        foreach (var def in Modules)
        {
            foreach (string id in def.CoreIds.Concat(def.MoreIds))
            {
                known.Add(id);
                string leg = MetricCatalog.LiteLegacyId(id);
                if (leg.Length != 0) known.Add(leg);
            }
        }
        return selectedIds.Where(id => !known.Contains(id));
    }

    private void NormalizeSelectedOrder()
    {
        var ordered = new List<string>();
        foreach (var def in Modules)
        {
            foreach (string id in def.CoreIds.Concat(def.MoreIds))
            {
                if (selectedIds.Contains(id)) ordered.Add(id);
                else
                {
                    string leg = MetricCatalog.LiteLegacyId(id);
                    if (leg.Length != 0 && selectedIds.Contains(leg)) ordered.Add(leg);
                }
            }
        }
        foreach (string id in selectedIds)
            if (!ordered.Contains(id)) ordered.Add(id);
        selectedIds.Clear();
        selectedIds.AddRange(ordered);
        draft.MetricIds = selectedIds.ToArray();
    }

    private void SyncAllViews()
    {
        SyncModuleCards();
        SyncHeroStrips();
        if (initialized) ArrangeContentTab();
    }

    private void SyncModuleCards()
    {
        for (int i = 0; i < Modules.Length; i++)
        {
            var def = Modules[i];
            var card = moduleCards[i];
            var allIds = def.CoreIds.Concat(def.MoreIds).ToArray();
            var extraLegacy = def.Key == "SYS" ? LegacyExtraIds().ToArray() : new string[0];
            bool anyOn = allIds.Any(IsMetricOn) || extraLegacy.Length > 0;

            var hero = Find(ActiveIdFor(def.HeroId));
            string heroRaw = MetricCatalog.Format(hero, draft.StyleFor(hero.Id));
            string hNum = heroRaw, hUnit = "";
            if (hero.Unit != "s") MetricCatalog.SplitValue(heroRaw, out hNum, out hUnit);
            card.HeroNumber = hNum;
            card.HeroUnit = hUnit;
            card.HeroIsText = hero.Unit == "s" || string.IsNullOrEmpty(hero.Unit);

            var extra = !string.IsNullOrEmpty(def.ExtraId) ? Find(ActiveIdFor(def.ExtraId)) : null;
            string extraRaw = extra != null ? MetricCatalog.Format(extra, draft.StyleFor(extra.Id)) : "—";
            card.ExtraText = extraRaw == "—" ? "" : extraRaw;

            var chips = new ModuleCard.ChipEntry[def.CoreIds.Length];
            for (int c = 0; c < def.CoreIds.Length; c++)
            {
                string cid = def.CoreIds[c];
                string lbl;
                if (!ShortChipLabels.TryGetValue(cid, out lbl)) lbl = Find(cid).Name;
                chips[c] = new ModuleCard.ChipEntry { Id = cid, Label = lbl, On = IsMetricOn(cid) };
            }
            card.CoreChips = chips;
            card.MoreTotalCount = def.MoreIds.Length + extraLegacy.Length;
            card.MoreSelectedCount = def.MoreIds.Count(IsMetricOn) + extraLegacy.Length;
            card.DotColor = def.DotFor(colors != null && colors.Dark);
            card.SetState(anyOn, initialized && contentPage.Visible);
        }
    }

    private void SyncHeroStrips()
    {
        var cur = CurrentDraft();
        contentStrip.SetDraft(cur);
        styleStrip.SetDraft(cur);
        int cnt = selectedIds.Count;
        heroCount.Text = cnt == 0 ? "已关闭全部" : cnt + " 项 · " + (cnt > 13 ? "约双行" : "单行");
        if (previewLayout != null && cnt > 0)
        {
            string info = previewLayout(cur);
            if (!string.IsNullOrEmpty(info)) tips.SetToolTip(heroCount, info);
        }
    }

    private void RefreshMonitorVisual()
    {
        var all = DisplayMonitors.All();
        monitorVisual.SetMonitors(all, draft.MonitorId, draft.MonitorPath, draft.MonitorName, draft.DockEdge);
        DisplayTarget target; bool fallback;
        DisplayMonitors.Resolve(draft, out target, out fallback);
        string monText = DisplayMonitors.IsAuto(draft)
            ? (target != null && !target.Primary ? "副屏 (自动)" : "自动")
            : (target != null ? (target.Primary ? "主屏" : target.DisplayNumberLabel()) : "离线屏幕");
        string edgeText = draft.DockEdge == "Bottom" ? "底部" : "顶部";
        string summary = monText + " · " + edgeText;
        dockReadout.Text = summary;
        styleHeroHint.Text = summary;
        autoDockBtn.Visible = !DisplayMonitors.IsAuto(draft);
    }

    private void UpdateTypoSummary()
    {
        string align = draft.BarAlign == "Center" ? "居中" : draft.BarAlign == "Spread" ? "分散" : "左对齐";
        typoDisclosure.RightText = (draft.BarFont ?? "Segoe UI") + " · " + draft.BarFontSize.ToString("0.#", CultureInfo.InvariantCulture) + " · " + align;
        typoDisclosure.Invalidate();
    }

    private void RefreshPrefSummaries()
    {
        string clickTxt = draft.PillClickAction == "Settings" ? "打开设置" : draft.PillClickAction == "None" ? "无" : "任务管理器";
        navTrayRow.RightText = (draft.ShowTrayIcon ? "已显示 · " : "已隐藏 · ") + clickTxt;
        navTrayRow.Invalidate();

        bool hwOk = lastPermission != null && lastPermission.IndexOf("可访问", StringComparison.Ordinal) >= 0;
        navHwRow.StatusDot = colors != null ? (hwOk ? colors.Success : colors.Warn) : (Color?)null;
        navHwRow.RightColor = colors != null && hwOk ? colors.Success : (Color?)null;
        string sec = (draft.IntervalMs / 1000.0).ToString("0.#", CultureInfo.InvariantCulture) + " 秒";
        navHwRow.RightText = (discovering ? "发现中 · " : hwOk ? "正常 · " : "受限 · ") + sec;
        navHwRow.Invalidate();

        navBackupRow.RightText = AppInfo.Version;
        navBackupRow.Invalidate();
    }

    private void RefreshHardwareStatusUi()
    {
        bool ok = lastPermission != null && lastPermission.IndexOf("可访问", StringComparison.Ordinal) >= 0;
        hwStatusTitle.Text = (ok ? "● " : "▲ ") + (string.IsNullOrEmpty(lastPermission) ? "等待检查硬件读取权限…" : lastPermission);
        if (colors != null) hwStatusTitle.ForeColor = ok ? colors.Success : colors.Warn;
        string err = lastMessage != null && (lastMessage.Contains("超时") || lastMessage.StartsWith("采集已暂停", StringComparison.Ordinal)) ? lastMessage : null;
        hwStatusDetail.Text = discovering ? "正在发现设备与传感器…" : (err ?? ("指标库 " + catalogue.Count + " 项 · 未选硬件组不持续采样"));
        discoverBtn.Enabled = !discovering;
        discoverBtn.Text = discovering ? "刷新中…" : "刷新设备";
        RefreshPrefSummaries();
    }

    // ===== On-Demand Popovers =====
    private void OpenModuleSensorsPopover(string moduleKey)
    {
        var def = Modules.FirstOrDefault(m => m.Key == moduleKey);
        if (def == null) return;
        activePopModule = moduleKey;
        activePopMetric = null;
        popDotColor = def.DotFor(colors.Dark);
        popTitle.Text = def.Name + " · 全部传感器";

        RebuildModulePopoverBody(def);
        ShowPopoverCard(P(388), P(46) + popBody.Height + P(16));
    }

    private static void DisposeChildren(Control parent)
    {
        // Disposing a child also removes it from its parent.
        for (int i = parent.Controls.Count - 1; i >= 0; i--)
            parent.Controls[i].Dispose();
    }

    private void RebuildModulePopoverBody(ModuleDef def)
    {
        DisposeChildren(popBody);
        var ids = def.CoreIds.Concat(def.MoreIds).ToList();
        if (def.Key == "SYS") ids.AddRange(LegacyExtraIds());

        int colW = P(172), rowH = P(36), gap = P(8);
        int rows = (ids.Count + 1) / 2;
        popBody.Size = new Size(colW * 2 + gap, Math.Max(rowH, rows * rowH + Math.Max(0, rows - 1) * gap));

        for (int i = 0; i < ids.Count; i++)
        {
            string id = ids[i];
            bool isOn = IsMetricOn(id);
            var m = Find(ActiveIdFor(id));
            string name;
            if (!ShortChipLabels.TryGetValue(id, out name)) name = m.Name;
            string val = MetricCatalog.Format(m, draft.StyleFor(m.Id));

            var btn = new ActionButton {
                Text = name + "   " + val,
                Font = isOn ? smallBoldFont : smallFont,
                Colors = colors,
                ScaleFactor = scale,
                Tinted = isOn,
                BackColor = colors.Surface
            };
            int r = i / 2, c = i % 2;
            btn.SetBounds(c * (colW + gap), r * (rowH + gap), colW, rowH);
            btn.Click += delegate {
                ToggleMetric(id);
                RebuildModulePopoverBody(def);
            };
            popBody.Controls.Add(btn);
        }
    }

    private void OpenMetricEditPopover(string metricId)
    {
        var m = Find(metricId);
        string groupKey = StripLayout.GroupKey(metricId);
        activePopMetric = metricId;
        activePopModule = null;
        popDotColor = colors.GroupAccent(groupKey);
        popTitle.Text = StripLayout.GroupTitle(groupKey) + " · " + m.Name;

        DisposeChildren(popBody);
        int bw = P(356);
        int y = 0;

        var shortLbl = new Label { Text = "横条简称", Font = bodyFont, ForeColor = colors.Ink, BackColor = colors.Surface, TextAlign = ContentAlignment.MiddleLeft };
        shortLbl.SetBounds(0, y, P(110), P(32));
        popBody.Controls.Add(shortLbl);

        var style = draft.StyleFor(metricId);
        var shortBox = new TextBox {
            Text = style.Label ?? "",
            Font = bodyFont,
            MaxLength = 24,
            BackColor = colors.SurfaceSubtle,
            ForeColor = colors.Ink,
            BorderStyle = BorderStyle.FixedSingle
        };
        shortBox.SetBounds(bw - P(170), y + P(4), P(170), P(24));
        shortBox.TextChanged += delegate {
            SetMetricLabel(metricId, shortBox.Text.Trim());
        };
        popBody.Controls.Add(shortBox);
        y += P(40);

        bool canDec = m.Unit != "s" && !string.IsNullOrEmpty(m.Unit);
        if (canDec)
        {
            var decLbl = new Label { Text = "显示精度", Font = bodyFont, ForeColor = colors.Ink, BackColor = colors.Surface, TextAlign = ContentAlignment.MiddleLeft };
            decLbl.SetBounds(0, y, P(110), P(30));
            popBody.Controls.Add(decLbl);

            var decSeg = new SegmentedChoice(new[] { "自动", "整数", "1 位", "2 位" }) { Colors = colors, ScaleFactor = scale, Font = smallFont, BackColor = colors.Surface };
            decSeg.SelectedIndex = Math.Max(0, Math.Min(3, style.Decimals + 1));
            decSeg.SetBounds(bw - P(196), y, P(196), P(28));
            decSeg.SelectedIndexChanged += delegate { SetMetricDecimals(metricId, decSeg.SelectedIndex - 1); };
            popBody.Controls.Add(decSeg);
            y += P(38);
        }

        if (!string.IsNullOrEmpty(m.Source))
        {
            var srcLbl = new Label { Text = "来源：" + m.Source, Font = smallFont, ForeColor = colors.Muted, BackColor = colors.Surface, AutoEllipsis = true };
            srcLbl.SetBounds(0, y, bw, P(22));
            popBody.Controls.Add(srcLbl);
            y += P(28);
        }

        var removeBtn = new ActionButton { Text = "从横条移除", Font = smallFont, Colors = colors, ScaleFactor = scale, DangerHover = true, Quiet = true, BackColor = colors.Surface };
        removeBtn.SetBounds(0, y + P(4), P(96), P(30));
        removeBtn.Click += delegate {
            CloseOverlay();
            ToggleMetric(metricId);
        };
        popBody.Controls.Add(removeBtn);

        var resetBtn = new ActionButton { Text = "恢复默认", Font = smallFont, Colors = colors, ScaleFactor = scale, BackColor = colors.Surface };
        resetBtn.SetBounds(bw - P(86), y + P(4), P(86), P(30));
        resetBtn.Click += delegate {
            draft.MetricStyles.Remove(metricId);
            SyncAllViews();
            Changed();
            OpenMetricEditPopover(metricId);
        };
        popBody.Controls.Add(resetBtn);
        y += P(38);

        popBody.Size = new Size(bw, y);
        ShowPopoverCard(P(388), P(46) + y + P(20));
    }

    private void ShowPopoverCard(int cardW, int cardH)
    {
        overlay.ShowOver(this);
        cardH = Math.Min(ClientSize.Height - P(40), cardH);
        popCard.SetBounds((overlay.Width - cardW) / 2, (overlay.Height - cardH) / 2, cardW, cardH);
        popTitle.SetBounds(P(32), P(4), cardW - P(76), P(38));
        popCloseBtn.SetBounds(cardW - P(38), P(9), P(28), P(28));
        popBody.Location = new Point(P(16), P(56));
        popCard.Invalidate();
    }

    private void CloseOverlay()
    {
        activePopModule = activePopMetric = null;
        if (overlay.Visible) overlay.HideOverlay();
        DisposeChildren(popBody);
    }

    private void SetMetricLabel(string id, string label)
    {
        var st = draft.StyleFor(id).Copy();
        st.Label = label ?? "";
        if (st.Label.Length == 0 && st.Decimals < 0) draft.MetricStyles.Remove(id);
        else draft.MetricStyles[id] = st;
        SyncHeroStrips();
        Changed();
    }

    private void SetMetricDecimals(string id, int decimals)
    {
        var st = draft.StyleFor(id).Copy();
        st.Decimals = decimals;
        if (st.Label.Length == 0 && st.Decimals < 0) draft.MetricStyles.Remove(id);
        else draft.MetricStyles[id] = st;
        SyncAllViews();
        Changed();
    }

    // ===== Threshold Subview Rows =====
    private void RebuildThresholdRows()
    {
        threshScroll.SuspendLayout();
        DisposeChildren(threshScroll);
        var numericCore = new[] { "CPU.Load", "CPU.Temp", "CPU.Power", "GPU.Load", "GPU.Temp", "GPU.VRAM", "GPU.Power", "MEM.Load", "DISK.Temp", "BAT.Percent" };
        var ids = threshScopeChoice.SelectedIndex == 0
            ? selectedIds.Where(id => { var m = Find(id); return m.Unit != "s" && !string.IsNullOrEmpty(m.Unit); }).ToList()
            : numericCore.Select(ActiveIdFor).ToList();

        int w = threshScroll.ClientSize.Width - (ids.Count > 5 ? SystemInformation.VerticalScrollBarWidth : 0);
        int headH = P(30);
        var head = new Panel { BackColor = colors.SurfaceSubtle };
        head.SetBounds(0, 0, w, headH);
        head.Paint += delegate(object s, PaintEventArgs e) {
            var g = e.Graphics; g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.DrawLine(Ui.PenOf(colors.Line, 1f), 0, head.Height - 1, head.Width, head.Height - 1);
            TextRenderer.DrawText(g, "监控指标", smallBoldFont, new Rectangle(P(14), 0, P(160), headH), colors.Muted, colors.SurfaceSubtle, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, "当前", smallBoldFont, new Rectangle(w - P(246), 0, P(70), headH), colors.Muted, colors.SurfaceSubtle, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            g.FillEllipse(Ui.BrushOf(colors.Warn), w - P(146), (headH - P(6)) / 2f, P(6), P(6));
            TextRenderer.DrawText(g, "警告", smallBoldFont, new Rectangle(w - P(166), 0, P(70), headH), colors.Muted, colors.SurfaceSubtle, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            g.FillEllipse(Ui.BrushOf(colors.Critical), w - P(66), (headH - P(6)) / 2f, P(6), P(6));
            TextRenderer.DrawText(g, "严重", smallBoldFont, new Rectangle(w - P(86), 0, P(70), headH), colors.Muted, colors.SurfaceSubtle, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        };
        threshScroll.Controls.Add(head);

        int rowH = P(42);
        int y = headH;
        for (int i = 0; i < ids.Count; i++)
        {
            string id = ids[i];
            var m = Find(id);
            MetricThreshold th;
            draft.Thresholds.TryGetValue(id, out th);

            var row = new Panel { BackColor = colors.Surface };
            row.SetBounds(0, y, w, rowH);
            int idx = i;
            row.Paint += delegate(object s, PaintEventArgs e) {
                if (idx > 0) e.Graphics.DrawLine(Ui.PenOf(colors.Line, 1f), P(14), 0, row.Width - P(14), 0);
            };

            var nameLbl = new Label {
                Text = m.Name + " (" + m.Unit + ")", Font = bodyFont, ForeColor = colors.Ink, BackColor = colors.Surface,
                TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true
            };
            nameLbl.SetBounds(P(14), P(4), Math.Max(P(100), w - P(264)), rowH - P(8));
            row.Controls.Add(nameLbl);

            var curLbl = new Label {
                Text = MetricCatalog.Format(m, draft.StyleFor(id)), Font = smallFont, ForeColor = colors.Muted, BackColor = colors.Surface,
                TextAlign = ContentAlignment.MiddleRight
            };
            curLbl.SetBounds(w - P(246), P(4), P(70), rowH - P(8));
            row.Controls.Add(curLbl);

            TextBox warnBox, critBox;
            var warnFrame = MakeThresholdFrame(th != null && th.Warn > 0 ? th.Warn.ToString("0.##", CultureInfo.InvariantCulture) : "", colors.Warn, out warnBox);
            warnFrame.SetBounds(w - P(166), (rowH - P(26)) / 2, P(70), P(26));
            tips.SetToolTip(warnBox, "警告阈值（留空表示不设）");
            row.Controls.Add(warnFrame);

            var critFrame = MakeThresholdFrame(th != null && th.Crit > 0 ? th.Crit.ToString("0.##", CultureInfo.InvariantCulture) : "", colors.Critical, out critBox);
            critFrame.SetBounds(w - P(86), (rowH - P(26)) / 2, P(70), P(26));
            tips.SetToolTip(critBox, "严重阈值（必须大于警告阈值）");
            row.Controls.Add(critFrame);

            EventHandler commit = delegate { CommitThresholdEdit(id, warnBox.Text, critBox.Text); };
            warnBox.Leave += commit;
            critBox.Leave += commit;
            warnBox.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { commit(s, e); e.SuppressKeyPress = true; } };
            critBox.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { commit(s, e); e.SuppressKeyPress = true; } };

            threshScroll.Controls.Add(row);
            y += rowH;
        }
        threshScroll.AutoScrollMinSize = new Size(0, y);
        threshScroll.ResumeLayout();
    }

    private Panel MakeThresholdFrame(string text, Color ink, out TextBox box)
    {
        var frame = new Panel { BackColor = colors.Surface };
        var inner = new TextBox {
            Text = text, Font = smallBoldFont, ForeColor = ink,
            BackColor = colors.SurfaceSubtle, BorderStyle = BorderStyle.None,
            TextAlign = HorizontalAlignment.Right
        };
        frame.Paint += delegate(object s, PaintEventArgs e) {
            var g = e.Graphics; g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            var rf = new RectangleF(0.5f, 0.5f, frame.Width - 1f, frame.Height - 1f);
            Ui.Fill(g, colors.SurfaceSubtle, rf, P(6));
            Ui.Stroke(g, inner.Focused ? colors.Accent : colors.BorderStrong, rf, P(6), 1f);
        };
        inner.Disposed += delegate { tips.SetToolTip(inner, null); };
        inner.GotFocus += delegate { frame.Invalidate(); };
        inner.LostFocus += delegate { frame.Invalidate(); };
        frame.Resize += delegate { inner.SetBounds(P(6), (frame.Height - inner.PreferredHeight) / 2, Math.Max(8, frame.Width - P(12)), inner.PreferredHeight); };
        frame.Click += delegate { inner.Focus(); };
        frame.Controls.Add(inner);
        box = inner;
        return frame;
    }

    private void CommitThresholdEdit(string id, string warnText, string critText)
    {
        double w = 0, c = 0;
        bool hasW = !string.IsNullOrWhiteSpace(warnText);
        bool hasC = !string.IsNullOrWhiteSpace(critText);
        if ((hasW && (!double.TryParse(warnText.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out w) || w <= 0))
            || (hasC && (!double.TryParse(critText.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out c) || c <= 0)))
        {
            threshErrBanner.Text = "请输入大于 0 的数字"; threshErrBanner.Visible = true;
            return;
        }
        if (w > 0 && c > 0 && c <= w)
        {
            threshErrBanner.Text = "严重阈值必须大于警告阈值"; threshErrBanner.Visible = true;
            return;
        }
        threshErrBanner.Visible = false;
        if (w <= 0 && c <= 0) draft.Thresholds.Remove(id);
        else draft.Thresholds[id] = new MetricThreshold { Warn = w, Crit = c };
        updating = true; smartAlertSwitch.SelectedIndex = draft.Thresholds.Count > 0 ? 1 : 0; updating = false;
        SyncHeroStrips();
        Changed();
    }

    private void ApplyRecommendedThresholds()
    {
        var rec = new Dictionary<string, double[]>(StringComparer.Ordinal) {
            { "CPU.Load", new[] { 75.0, 92.0 } }, { "CPU.Temp", new[] { 78.0, 90.0 } },
            { "GPU.Load", new[] { 85.0, 96.0 } }, { "GPU.Temp", new[] { 78.0, 88.0 } },
            { "MEM.Load", new[] { 80.0, 92.0 } }, { "DISK.Temp", new[] { 60.0, 70.0 } }
        };
        foreach (var pair in rec)
            draft.Thresholds[ActiveIdFor(pair.Key)] = new MetricThreshold { Warn = pair.Value[0], Crit = pair.Value[1] };
    }

    // ===== Network Adapters & GPU Choices =====
    private void PopulateNetworkAdapters(string savedId)
    {
        nicCombo.Items.Clear();
        nicCombo.Items.Add(new Choice("", "请选择网卡"));
        foreach (var a in NetworkSampler.ListAdapters())
        {
            string text = a.Alias + (a.IsPhysical ? " [物理]" : " [虚拟]") + (a.IsUp ? " · 在线" : " · 离线");
            nicCombo.Items.Add(new Choice(a.Id, text));
        }
        SelectChoice(nicCombo, savedId);
        if (SelectedKey(nicCombo) != savedId && !string.IsNullOrEmpty(savedId))
        {
            nicCombo.Items.Add(new Choice(savedId, "已保存网卡 · 暂不可用"));
            nicCombo.SelectedIndex = nicCombo.Items.Count - 1;
        }
        if (nicCombo.SelectedIndex < 0) nicCombo.SelectedIndex = 0;
    }

    private void RebuildGpuChoices(string savedGpuId)
    {
        gpuCombo.Items.Clear();
        gpuCombo.Items.Add(new Choice("", "自动选择"));
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var m in catalogue.Values)
        {
            if (m.SourceGroup == "GPU" && !string.IsNullOrEmpty(m.DeviceId) && seen.Add(m.DeviceId))
                gpuCombo.Items.Add(new Choice(m.DeviceId, string.IsNullOrEmpty(m.Device) ? m.DeviceId : m.Device));
        }
        SelectChoice(gpuCombo, savedGpuId);
        if (SelectedKey(gpuCombo) != savedGpuId && !string.IsNullOrEmpty(savedGpuId))
        {
            gpuCombo.Items.Add(new Choice(savedGpuId, "已保存显卡 · 暂不可用"));
            gpuCombo.SelectedIndex = gpuCombo.Items.Count - 1;
        }
        if (gpuCombo.SelectedIndex < 0) gpuCombo.SelectedIndex = 0;
    }

    private static void SelectChoice(ThemedComboBox box, string key)
    {
        for (int i = 0; i < box.Items.Count; i++)
            if (((Choice)box.Items[i]).Key == (key ?? "")) { box.SelectedIndex = i; return; }
    }
    private static string SelectedKey(ThemedComboBox box) { return box.SelectedItem == null ? "" : ((Choice)box.SelectedItem).Key; }

    // ===== Draft, Diff, Save, Discard, Import/Export =====
    private AppSettings CurrentDraft()
    {
        var next = draft.Copy();
        next.MetricIds = selectedIds.ToArray();
        return next;
    }

    private bool IsChanged()
    {
        var next = CurrentDraft();
        return next.Theme != original.Theme || next.Accent != original.Accent
            || next.BarFont != original.BarFont || Math.Abs(next.BarFontSize - original.BarFontSize) > 0.01f
            || next.BarFontBold != original.BarFontBold || next.DockEdge != original.DockEdge
            || next.BarAlign != original.BarAlign || next.BarDensity != original.BarDensity
            || next.BarOpacity != original.BarOpacity || next.ShowMicroBars != original.ShowMicroBars
            || next.PillClickAction != original.PillClickAction || next.AutoHideFullscreen != original.AutoHideFullscreen
            || next.AutoStart != original.AutoStart || next.ShowTrayIcon != original.ShowTrayIcon
            || next.TrayDoubleClick != original.TrayDoubleClick || next.ClickThrough != original.ClickThrough
            || next.ThresholdHoldSec != original.ThresholdHoldSec
            || next.NetworkMode != original.NetworkMode || next.NetworkAdapterId != original.NetworkAdapterId
            || next.GpuId != original.GpuId || next.IntervalMs != original.IntervalMs
            || !SameMonitor(next, original)
            || !SameThresholds(next.Thresholds, original.Thresholds)
            || !StripLayout.OrderGroups(next.GroupOrder).SequenceEqual(StripLayout.OrderGroups(original.GroupOrder))
            || !next.MetricIds.SequenceEqual(original.MetricIds)
            || next.MetricStyles.Count != original.MetricStyles.Count
            || next.MetricStyles.Any(p => !original.MetricStyles.ContainsKey(p.Key)
                || p.Value.Label != original.MetricStyles[p.Key].Label
                || p.Value.Decimals != original.MetricStyles[p.Key].Decimals);
    }

    private static bool SameMonitor(AppSettings a, AppSettings b)
    {
        if (DisplayMonitors.IsAuto(a) && DisplayMonitors.IsAuto(b)) return true;
        if (DisplayMonitors.IsAuto(a) || DisplayMonitors.IsAuto(b)) return false;
        if (!string.IsNullOrEmpty(a.MonitorPath) && !string.IsNullOrEmpty(b.MonitorPath))
            return string.Equals(a.MonitorPath, b.MonitorPath, StringComparison.OrdinalIgnoreCase);
        return string.Equals(a.MonitorId ?? "", b.MonitorId ?? "", StringComparison.OrdinalIgnoreCase);
    }

    private static bool SameThresholds(Dictionary<string, MetricThreshold> a, Dictionary<string, MetricThreshold> b)
    {
        if (a == null || b == null) return a == b;
        if (a.Count != b.Count) return false;
        foreach (var p in a)
        {
            MetricThreshold o;
            if (!b.TryGetValue(p.Key, out o) || Math.Abs(p.Value.Warn - o.Warn) > 0.0001 || Math.Abs(p.Value.Crit - o.Crit) > 0.0001) return false;
        }
        return true;
    }

    private void Changed()
    {
        formError = statusNote = null;
        SyncHeroStrips();
        UpdateSavePill();
    }

    private void UpdateSavePill()
    {
        if (!initialized) return;
        bool changed = IsChanged();
        bool show = changed || formError != null || statusNote != null;
        savePill.IsError = formError != null;
        savePill.ApplyEnabled = changed && selectedIds.Count > 0;
        savePill.Message = formError ?? statusNote ?? (selectedIds.Count == 0 ? "请至少开启一项监控指标" : "更改待应用");
        savePill.Visible = show;
        if (show) { PositionSavePill(); savePill.Invalidate(); }
    }

    private void DiscardDraft()
    {
        formError = statusNote = null;
        draft = original.Copy();
        selectedIds.Clear();
        selectedIds.AddRange(original.MetricIds);
        LoadDraftIntoControls(draft);
        ApplyPalette();
        SyncAllViews();
        if (subThresh.Visible) RebuildThresholdRows();
        UpdateSavePill();
    }

    private void Save(bool close)
    {
        formError = null;
        var next = CurrentDraft();
        try
        {
            next.Validate();
            if (IsChanged())
            {
                apply(next);
                original = next.Copy();
                draft = next.Copy();
            }
        }
        catch (ArgumentException error) { formError = error.Message; UpdateSavePill(); return; }
        catch (IOException error) { formError = "无法保存：" + error.Message; UpdateSavePill(); return; }
        catch (UnauthorizedAccessException error) { formError = "无法写入设置：" + error.Message; UpdateSavePill(); return; }
        catch (System.ComponentModel.Win32Exception error) { formError = "无法应用：" + error.Message; UpdateSavePill(); return; }
        catch (InvalidOperationException error) { formError = "无法应用：" + error.Message; UpdateSavePill(); return; }
        formError = statusNote = null;
        UpdateSavePill();
        if (close) { closeConfirmed = true; Close(); }
    }

    internal string ExportDraftJson()
    {
        var next = CurrentDraft();
        next.Validate();
        return new JavaScriptSerializer().Serialize(next);
    }

    internal void ImportDraftJson(string json)
    {
        var next = AppSettings.Parse(json);
        draft = next;
        selectedIds.Clear();
        selectedIds.AddRange(next.MetricIds);
        LoadDraftIntoControls(next);
        ApplyPalette();
        SyncAllViews();
        if (subThresh.Visible) RebuildThresholdRows();
        statusNote = "已导入草稿，点击应用生效";
        UpdateSavePill();
    }

    private void ExportConfigFile()
    {
        try
        {
            string json = ExportDraftJson();
            using (var dlg = new SaveFileDialog { Filter = "SideStrip 配置 (*.json)|*.json", FileName = "SideStrip-settings.json" })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                File.WriteAllText(dlg.FileName, json);
            }
            statusNote = "已导出当前配置草稿";
            UpdateSavePill();
        }
        catch (Exception error) { formError = "导出失败：" + error.Message; UpdateSavePill(); }
    }

    private void ImportConfigFile()
    {
        using (var dlg = new OpenFileDialog { Filter = "SideStrip 配置 (*.json)|*.json", CheckFileExists = true })
        {
            if (dlg.ShowDialog(this) != DialogResult.OK) return;
            try { ImportDraftJson(File.ReadAllText(dlg.FileName)); }
            catch (Exception error) { formError = "导入失败：" + error.Message; UpdateSavePill(); }
        }
    }

    // ===== Public Contracts Called by MonitorBar =====
    public void UpdateMetrics(MetricInfo[] metrics, string message, bool isDiscovering)
    {
        discovering = isDiscovering;
        lastMessage = message ?? "";
        if (metrics != null)
        {
            bool gpuListChanged = false;
            foreach (var m in metrics)
            {
                MetricInfo prev;
                if (!catalogue.TryGetValue(m.Id, out prev) || prev.DeviceId != m.DeviceId) gpuListChanged = true;
                catalogue[m.Id] = m.Copy();
            }
            if (gpuListChanged) RebuildGpuChoices(draft.GpuId);
        }
        int now = Environment.TickCount;
        if (!initialized || unchecked(now - lastSweep) >= 400)
        {
            lastSweep = now;
            SyncModuleCards();
            SyncHeroStrips();
            if (activePopModule != null && overlay.Visible)
            {
                var def = Modules.FirstOrDefault(x => x.Key == activePopModule);
                if (def != null) RebuildModulePopoverBody(def);
            }
        }
        RefreshHardwareStatusUi();
    }

    public void UpdatePermission(string message)
    {
        lastPermission = string.IsNullOrEmpty(message) ? "等待检查硬件读取权限…" : message;
        RefreshHardwareStatusUi();
    }

    public void SyncMonitorFromExternal(AppSettings external)
    {
        if (external == null || IsDisposed || !initialized) return;
        bool hadEdit = !SameMonitor(CurrentDraft(), original);
        original.MonitorId = external.MonitorId ?? "";
        original.MonitorPath = external.MonitorPath ?? "";
        original.MonitorName = external.MonitorName ?? "";
        if (!hadEdit)
        {
            draft.MonitorId = original.MonitorId;
            draft.MonitorPath = original.MonitorPath;
            draft.MonitorName = original.MonitorName;
            RefreshMonitorVisual();
            UpdateSavePill();
        }
    }

    public void ForceClose() { closeConfirmed = true; Close(); }
}
