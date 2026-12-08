using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

internal sealed partial class SettingsForm
{
    private static void SelectChoice(ThemedComboBox box, string key)
    { for (int i = 0; i < box.Items.Count; i++) if (((Choice)box.Items[i]).Key == key) { box.SelectedIndex = i; return; } }
    private string SelectedKey(ThemedComboBox box) { return box.SelectedItem == null ? "" : ((Choice)box.SelectedItem).Key; }
    private string ThemeChoice { get { return Themes[themeChoice.SelectedIndex]; } }
    private string AccentChoice { get { return accentChoice.SelectedIndex == 1 ? "Claude" : "Apple"; } }

    private void ShowMoreMenu()
    {
        if (monitorMenu == null || monitorMenu.Items.Count == 0) return;
        var items = new List<PopupMenu.Item>();
        foreach (ToolStripItem entry in monitorMenu.Items)
        {
            if (entry is ToolStripSeparator) { items.Add(PopupMenu.Item.Line()); continue; }
            var menuEntry = entry as ToolStripMenuItem;
            if (menuEntry != null && menuEntry.HasDropDownItems) continue;
            var source = entry;
            items.Add(new PopupMenu.Item(source.Text, delegate { source.PerformClick(); }, false));
        }
        var popup = new PopupMenu(items);
        popup.ShowAt(more, this, colors, scale, bodyFont);
    }
    public void UpdatePermission(string message)
    {
        permission.Text = string.IsNullOrEmpty(message) ? "等待检查硬件读取权限…" : message;
        permission.AccessibleDescription = permission.Text;
        permission.ScrollBars = ScrollBars.None;
        Native.SetWindowTheme(permission.Handle, colors != null && colors.Dark ? "DarkMode_Explorer" : null, null);
        statusFrame.Invalidate();
    }
    private AppSettings CurrentDraft()
    {
        var next = draft.Copy(); next.MetricIds = selectedIds.ToArray(); next.Theme = ThemeChoice; next.Accent = AccentChoice; next.IntervalMs = Intervals[intervalChoice.SelectedIndex];
        var fontChoice = barFont.SelectedItem as Choice; next.BarFont = fontChoice == null || string.IsNullOrEmpty(fontChoice.Key) ? "Segoe UI" : fontChoice.Key;
        next.BarFontSize = BarSizes[Math.Max(0, Math.Min(BarSizes.Length - 1, barSize.SelectedIndex))]; next.BarFontBold = barWeight.SelectedIndex == 1;
        next.AutoStart = autoStartChoice.SelectedIndex == 1; next.ShowTrayIcon = trayIconChoice.SelectedIndex == 1;
        next.TrayDoubleClick = trayDoubleChoice.SelectedIndex; next.ClickThrough = clickThroughChoice.SelectedIndex == 1;
        next.Thresholds = draft.Thresholds.ToDictionary(p => p.Key, p => p.Value.Copy(), StringComparer.Ordinal);
        var chosen = monitor.SelectedItem as MonitorChoice;
        if (chosen == null)
        {
            next.MonitorId = original.MonitorId; next.MonitorPath = original.MonitorPath; next.MonitorName = original.MonitorName;
        }
        else if (!chosen.IsOffline && string.IsNullOrEmpty(original.MonitorPath)
            && !string.IsNullOrEmpty(original.MonitorId)
            && string.Equals(chosen.MonitorId, original.MonitorId, StringComparison.OrdinalIgnoreCase))
        {
            next.MonitorId = original.MonitorId; next.MonitorPath = ""; next.MonitorName = original.MonitorName ?? "";
        }
        else
        {
            next.MonitorId = chosen.MonitorId; next.MonitorPath = chosen.MonitorPath; next.MonitorName = chosen.MonitorName;
        }
        next.GpuId = SelectedKey(gpu); return next;
    }
    private bool IsChanged()
    {
        var next = CurrentDraft();
        return next.Theme != original.Theme || next.Accent != original.Accent || next.BarFont != original.BarFont
            || next.BarFontSize != original.BarFontSize || next.BarFontBold != original.BarFontBold
            || next.DockEdge != original.DockEdge || next.BarAlign != original.BarAlign || next.BarDensity != original.BarDensity
            || next.BarOpacity != original.BarOpacity || next.ShowMicroBars != original.ShowMicroBars
            || next.PillClickAction != original.PillClickAction || next.AutoHideFullscreen != original.AutoHideFullscreen
            || next.AutoStart != original.AutoStart || next.ShowTrayIcon != original.ShowTrayIcon
            || next.TrayDoubleClick != original.TrayDoubleClick || next.ClickThrough != original.ClickThrough
            || !SameThresholds(next.Thresholds, original.Thresholds)
            || next.ThresholdHoldSec != original.ThresholdHoldSec
            || next.NetworkMode != original.NetworkMode || next.NetworkAdapterId != original.NetworkAdapterId
            || !SameMonitor(next, original) || next.GpuId != original.GpuId || next.IntervalMs != original.IntervalMs
            || !StripLayout.OrderGroups(next.GroupOrder).SequenceEqual(StripLayout.OrderGroups(original.GroupOrder))
            || !next.MetricIds.SequenceEqual(original.MetricIds)
            || next.MetricStyles.Count != original.MetricStyles.Count
            || next.MetricStyles.Any(p => !original.MetricStyles.ContainsKey(p.Key) || p.Value.Label != original.MetricStyles[p.Key].Label || p.Value.Decimals != original.MetricStyles[p.Key].Decimals);
    }
    private static bool SameMonitor(AppSettings a, AppSettings b)
    {
        if (DisplayMonitors.IsAuto(a) && DisplayMonitors.IsAuto(b)) return true;
        if (DisplayMonitors.IsAuto(a) || DisplayMonitors.IsAuto(b)) return false;
        if (!string.IsNullOrEmpty(a.MonitorPath) && !string.IsNullOrEmpty(b.MonitorPath))
            return string.Equals(a.MonitorPath, b.MonitorPath, StringComparison.OrdinalIgnoreCase);
        return string.Equals(a.MonitorId ?? "", b.MonitorId ?? "", StringComparison.OrdinalIgnoreCase)
            && string.Equals(a.MonitorPath ?? "", b.MonitorPath ?? "", StringComparison.OrdinalIgnoreCase);
    }
    private static bool SameThresholds(Dictionary<string, MetricThreshold> a, Dictionary<string, MetricThreshold> b)
    {
        if (a == null || b == null) return a == b;
        if (a.Count != b.Count) return false;
        foreach (var pair in a)
        {
            MetricThreshold other;
            if (!b.TryGetValue(pair.Key, out other) || pair.Value.Warn != other.Warn || pair.Value.Crit != other.Crit) return false;
        }
        return true;
    }
    private static string GroupDisplay(string key)
    {
        switch (key)
        {
            case "CPU": return "CPU";
            case "GPU": return "GPU";
            case "MEM": return "内存";
            case "DISK": return "磁盘";
            case "NET": return "网络";
            case "BAT": return "电池";
            case "SYS": return "系统";
            default: return "其他";
        }
    }
    private static string GroupLabel(string key)
    {
        string display = GroupDisplay(key);
        return display == key ? key : display + "（" + key + "）";
    }

    private void RefreshGroupPicker()
    {
        string selected = groupPicker.Items.Count > 0 ? Convert.ToString(groupPicker.SelectedItem) : null;
        updating = true;
        try
        {
            groupPicker.Items.Clear();
            string[] order = StripLayout.OrderGroups(draft.GroupOrder);
            foreach (string key in order) groupPicker.Items.Add(GroupLabel(key));
            groupPicker.SelectedIndex = 0;
            if (selected != null)
                for (int i = 0; i < groupPicker.Items.Count; i++)
                    if (Convert.ToString(groupPicker.Items[i]) == selected) { groupPicker.SelectedIndex = i; break; }
        }
        finally { updating = false; }
        SyncGroupStrip();
    }
    private void SyncGroupStrip()
    {
        string[] order = StripLayout.OrderGroups(draft.GroupOrder);
        int idx = groupPicker.SelectedIndex;
        string activeKey = idx >= 0 && idx < order.Length ? order[idx] : "";
        groupUp.Enabled = idx > 0;
        groupDown.Enabled = idx >= 0 && idx < order.Length - 1;
        groupStrip.SetOrder(order, activeKey);
    }
    private void SelectGroupByKey(string key)
    {
        string[] order = StripLayout.OrderGroups(draft.GroupOrder);
        int idx = Array.IndexOf(order, key);
        if (idx < 0 || idx >= groupPicker.Items.Count) return;
        groupPicker.SelectedIndex = idx;
        SyncGroupStrip();
    }
    private void MoveGroup(int direction)
    {
        int index = groupPicker.SelectedIndex;
        string[] order = StripLayout.OrderGroups(draft.GroupOrder);
        int target = index + direction;
        if (index < 0 || index >= order.Length || target < 0 || target >= order.Length) return;
        string moved = order[index]; order[index] = order[target]; order[target] = moved;
        draft.GroupOrder = order;
        string label = GroupLabel(moved);
        RefreshGroupPicker();
        for (int i = 0; i < groupPicker.Items.Count; i++)
            if (Convert.ToString(groupPicker.Items[i]) == label) { groupPicker.SelectedIndex = i; break; }
        SyncGroupStrip();
        Changed();
    }

    private void Changed() { formError = null; UpdatePreview(); UpdateStatus(); }
    private void UpdatePreview()
    {
        if (!initialized) return;
        var currentDraft = CurrentDraft();
        layoutPreview.Text = selectedIds.Count == 0 ? "请至少选择一项指标" : previewLayout == null ? "已显示 " + selectedIds.Count + " 项 · 按顺序自动换行" : previewLayout(currentDraft);
        tips.SetToolTip(layoutPreview, layoutPreview.Text + "\n实际读数变长时，行数可能增加。");
        DisplayTarget target; bool fallback;
        DisplayMonitors.Resolve(currentDraft, out target, out fallback);
        context.Text = (target == null ? "自动" : target.DisplayNumberLabel()) + (currentDraft.DockEdge == "Bottom" ? " · 底部停靠 · " : " · 顶部停靠 · ") + selectedIds.Count + " 项";
        UpdateDisplayHint(currentDraft, target, fallback);
        RefreshPreview();
    }
    private void UpdateDisplayHint(AppSettings currentDraft, DisplayTarget target, bool fallback)
    {
        if (mainDisplayHint == null || colors == null) return;
        var chosen = monitor.SelectedItem as MonitorChoice;
        if (chosen != null && chosen.IsOffline)
        {
            mainDisplayHint.Text = target == null
                ? "所选显示器当前未连接，接入后将自动迁回。"
                : "所选显示器暂未连接，临时停靠于 " + target.Caption() + "；重连后自动迁回。";
            mainDisplayHint.ForeColor = colors.Warn;
        }
        else if (DisplayMonitors.IsAuto(currentDraft))
        {
            if (target == null) { mainDisplayHint.Text = "正在检测可用显示器…"; mainDisplayHint.ForeColor = colors.Muted; }
            else if (fallback) { mainDisplayHint.Text = "未检测到副屏，暂将停靠于：" + target.Caption() + "（接入副屏后自动迁回）。"; mainDisplayHint.ForeColor = colors.Warn; }
            else { mainDisplayHint.Text = "当前自动停靠于：" + target.Caption() + "。"; mainDisplayHint.ForeColor = colors.Muted; }
        }
        else if (target != null)
        {
            mainDisplayHint.Text = "已绑定显示器：" + target.Caption() + "（重启或重排编号后自动识别）。";
            mainDisplayHint.ForeColor = colors.Muted;
        }
    }
    private void RefreshPreview()
    {
        if (!initialized) return;
        DisplayTarget target; bool fallback;
        DisplayMonitors.Resolve(CurrentDraft(), out target, out fallback);
        preview.SetTarget(CurrentDraft(), target);
        previewCaption.Text = preview.RenderScale > 0
            ? "按实际宽度缩放 " + (int)Math.Round(preview.RenderScale * 100) + "%；显示当前读数。"
            : "选择指标后显示横条预览。";
    }
    private void UpdateStatus()
    {
        if (!initialized) return;
        discover.Enabled = !discovering; discover.Text = discovering ? "正在发现…" : "刷新设备与指标";
        string hardwareError = lastMessage != null && (lastMessage.Contains("超时") || lastMessage.StartsWith("采集已暂停", StringComparison.Ordinal)) ? lastMessage : null;
        discoveryStatus.Text = discovering ? "正在发现设备与传感器…" : hardwareError ?? ("指标库 " + catalogue.Count + " 项。连接设备后可在此刷新。");
        discoveryStatus.ForeColor = hardwareError != null ? colors.Warning : colors.Muted;
        bool changed = IsChanged() || grid.IsCurrentCellDirty || thresholdGrid.IsCurrentCellDirty; applyButton.Enabled = changed && selectedIds.Count != 0; done.Enabled = selectedIds.Count != 0;
        string label = formError ?? (changed ? "有未应用的更改" : "已应用");
        status.Text = "● " + label;
        status.ForeColor = formError != null ? colors.Warning : changed ? colors.Accent : colors.Muted;
        status.AccessibleDescription = formError ?? lastMessage; tips.SetToolTip(status, formError ?? lastMessage);
    }
    private void ShowError(string message) { formError = message; UpdateStatus(); }
    public void ForceClose() { closeConfirmed = true; Close(); }
    private void Save(bool close)
    {
        formError = null;
        if (!FinishEdit()) return;
        if (formError != null) return;
        var next = CurrentDraft();
        try
        {
            next.Validate(); if (monitor.SelectedItem == null) throw new ArgumentException("请选择已连接的显示器。");
            if (IsChanged()) { apply(next); original = next.Copy(); draft = next.Copy(); }
        }
        catch (ArgumentException error) { ShowError(error.Message); return; }
        catch (IOException error) { ShowError("无法保存：" + error.Message); return; }
        catch (UnauthorizedAccessException error) { ShowError("无法写入设置：" + error.Message); return; }
        catch (System.ComponentModel.Win32Exception error) { ShowError("无法应用：" + error.Message); return; }
        catch (InvalidOperationException error) { ShowError("无法应用：" + error.Message); return; }
        formError = null; UpdateStatus(); if (close) Close();
    }

    private void PopulateMonitorCombos(string targetId, string targetPath, string targetName)
    {
        var list = new List<MonitorChoice>();
        list.Add(new MonitorChoice("", "", "", "自动（优先副屏）"));
        var all = DisplayMonitors.All();
        int match = DisplayMonitors.IsAuto(new AppSettings { MonitorId = targetId }) ? 0 : -1;
        foreach (var display in all)
        {
            var entry = new MonitorChoice(display.DeviceName, display.MonitorPath, display.Summary(), display.Caption());
            if (match < 0 && DisplayMonitors.Matches(display, targetId, targetPath)) match = list.Count;
            list.Add(entry);
        }
        if (match < 0 && !string.IsNullOrEmpty(targetId))
        {
            string savedLabel = !string.IsNullOrEmpty(targetName) ? targetName : targetId.Replace(@"\\.\DISPLAY", "显示器 ");
            match = list.Count;
            list.Add(new MonitorChoice(targetId, targetPath, targetName, "已保存（未连接）· " + savedLabel, true));
        }
        if (match < 0) match = 0;

        foreach (var combo in new[] { monitor, mainMonitor })
        {
            combo.Items.Clear();
            foreach (var entry in list) combo.Items.Add(entry);
            combo.SelectedIndex = match;
        }
    }
    private void OnMonitorComboChanged(ThemedComboBox source, ThemedComboBox mirror)
    {
        if (source.SelectedIndex >= 0 && source.SelectedIndex < mirror.Items.Count && mirror.SelectedIndex != source.SelectedIndex)
            mirror.SelectedIndex = source.SelectedIndex;
        Changed();
    }
    public void SyncMonitorFromExternal(AppSettings external)
    {
        if (external == null || IsDisposed || !initialized) return;
        bool hadMonitorEdit = !SameMonitor(CurrentDraft(), original);
        original.MonitorId = external.MonitorId ?? "";
        original.MonitorPath = external.MonitorPath ?? "";
        original.MonitorName = external.MonitorName ?? "";
        if (!hadMonitorEdit)
        {
            draft.MonitorId = original.MonitorId;
            draft.MonitorPath = original.MonitorPath;
            draft.MonitorName = original.MonitorName;
            PopulateMonitorCombos(original.MonitorId, original.MonitorPath, original.MonitorName);
            UpdatePreview();
            UpdateStatus();
        }
    }

    private sealed class MonitorChoice
    {
        public readonly string MonitorId, MonitorPath, MonitorName, Caption;
        public readonly bool IsOffline;
        public MonitorChoice(string monitorId, string monitorPath, string monitorName, string caption, bool isOffline = false)
        {
            MonitorId = monitorId ?? ""; MonitorPath = monitorPath ?? ""; MonitorName = monitorName ?? ""; Caption = caption ?? ""; IsOffline = isOffline;
        }
        public override string ToString() { return Caption; }
    }
}
