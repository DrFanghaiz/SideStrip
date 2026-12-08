using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

internal sealed partial class SettingsForm
{
    private void BuildGroupRows()
    {
        groupRows.Clear();
        foreach (string group in GroupOrder) groupRows[group] = new List<string>();
        foreach (var item in MetricCatalog.LiteItems())
        {
            List<string> rows;
            if (groupRows.TryGetValue(item.Group, out rows)) rows.Add(item.Id);
        }
    }
    private bool IsGroupedView
    { get { return scope.SelectedIndex == 0 && SelectedKey(groupFilter).Length == 0 && SelectedKey(deviceFilter).Length == 0; } }
    private static bool IsGroupRow(DataGridViewRow row) { return row != null && row.Tag is GroupHeaderInfo; }
    private bool IsGroupRow(int index) { return index >= 0 && index < grid.Rows.Count && IsGroupRow(grid.Rows[index]); }
    private string ActiveIdForLite(string liteId)
    {
        if (string.IsNullOrEmpty(liteId)) return null;
        if (selectedIds.Contains(liteId)) return liteId;
        string alias = MetricCatalog.LiteLegacyId(liteId);
        return alias.Length != 0 && selectedIds.Contains(alias) ? alias : liteId;
    }
    private bool IsLiteChecked(string liteId)
    {
        if (MetricCatalog.LiteIsUnsupported(liteId)) return false;
        if (selectedIds.Contains(liteId)) return true;
        string alias = MetricCatalog.LiteLegacyId(liteId);
        return alias.Length != 0 && selectedIds.Contains(alias);
    }
    private void RefreshOtherRows()
    {
        var represented = new HashSet<string>(StringComparer.Ordinal);
        foreach (string group in GroupOrder)
        {
            List<string> rows;
            if (!groupRows.TryGetValue(group, out rows)) continue;
            foreach (string id in rows)
            {
                represented.Add(id);
                string alias = MetricCatalog.LiteLegacyId(id);
                if (alias.Length != 0) represented.Add(alias);
            }
        }
        var order = new List<string>();
        foreach (string id in otherRows)
            if (selectedIds.Contains(id) && !represented.Contains(id)) order.Add(id);
        foreach (string id in selectedIds)
            if (!represented.Contains(id) && !order.Contains(id)) order.Add(id);
        otherRows.Clear(); otherRows.AddRange(order);
    }
    private void NormalizeSelectedOrder()
    {
        var order = new List<string>();
        var represented = new HashSet<string>(StringComparer.Ordinal);
        foreach (string group in GroupOrder)
        {
            List<string> rows;
            if (!groupRows.TryGetValue(group, out rows)) continue;
            foreach (string liteId in rows)
            {
                represented.Add(liteId);
                string alias = MetricCatalog.LiteLegacyId(liteId);
                if (alias.Length != 0) represented.Add(alias);
                if (MetricCatalog.LiteIsUnsupported(liteId)) continue;
                if (selectedIds.Contains(liteId)) order.Add(liteId);
                else if (alias.Length != 0 && selectedIds.Contains(alias)) order.Add(alias);
            }
        }
        RefreshOtherRows();
        foreach (string id in otherRows)
        {
            represented.Add(id);
            if (selectedIds.Contains(id)) order.Add(id);
        }
        foreach (string id in selectedIds.ToArray())
            if (!represented.Contains(id) && !order.Contains(id)) order.Add(id);
        selectedIds.Clear(); selectedIds.AddRange(order);
    }
    private bool GroupPosition(string id, out int index, out int count)
    {
        index = -1; count = 0;
        if (string.IsNullOrEmpty(id)) return false;
        foreach (string group in GroupOrder)
        {
            List<string> rows;
            if (!groupRows.TryGetValue(group, out rows)) continue;
            int found = rows.IndexOf(id);
            if (found < 0) continue;
            index = found; count = rows.Count; return true;
        }
        int other = otherRows.IndexOf(id);
        if (other >= 0) { index = other; count = otherRows.Count; return true; }
        return false;
    }
    private string GroupText(string group, int count)
    {
        string title;
        return GroupTitles.TryGetValue(group, out title) ? group + " · " + title : group;
    }
    private int NextMetricRow(int from, int direction)
    {
        for (int index = from + direction; index >= 0 && index < grid.Rows.Count; index += direction)
            if (!IsGroupRow(index)) return index;
        return -1;
    }
    private void EnsureMetricSelection()
    {
        if (updating || redirectingSelection || grid.CurrentCell == null) return;
        int from = grid.CurrentCell.RowIndex;
        if (!IsGroupRow(from)) { lastMetricRow = from; return; }
        if (!IsHandleCreated) return;
        redirectingSelection = true;
        try
        {
            BeginInvoke((Action)delegate {
                try
                {
                    if (IsDisposed || updating || grid.CurrentCell == null) return;
                    int current = grid.CurrentCell.RowIndex;
                    if (!IsGroupRow(current)) return;
                    int direction = lastMetricRow >= 0 && current > lastMetricRow ? 1 : -1;
                    int target = NextMetricRow(current, direction);
                    if (target < 0) target = NextMetricRow(current, -direction);
                    if (target >= 0) { grid.CurrentCell = grid.Rows[target].Cells["metric"]; lastMetricRow = target; }
                }
                finally { redirectingSelection = false; }
            });
        }
        catch (InvalidOperationException) { redirectingSelection = false; }
    }
    private int FirstMetricRow()
    {
        for (int index = 0; index < grid.Rows.Count; index++) if (!IsGroupRow(index)) return index;
        return -1;
    }
    private DataGridViewRow RowForMetricId(string id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        foreach (DataGridViewRow row in grid.Rows)
        {
            if (IsGroupRow(row)) continue;
            string tag = row.Tag as string;
            if (tag == null) continue;
            if (tag == id) return row;
            if (MetricCatalog.IsLite(tag) && ActiveIdForLite(tag) == id) return row;
        }
        return null;
    }

    private void ThemeGridScrollbars()
    {
        if (!initialized || colors == null) return;
        Ui.ThemeScrollbars(grid, colors.Dark);
    }

    private void UpdateGridColumnWidth()
    {
        if (!initialized || IsDisposed || grid.IsDisposed) return;
        var column = grid.Columns["metric"]; if (column == null) return;
        int fixedWidth = P(48) + P(96) + P(80) + P(96) + P(40) + P(40);
        int rowsHeight = grid.ColumnHeadersHeight;
        foreach (DataGridViewRow row in grid.Rows) rowsHeight += row.Height;
        int scrollbar = rowsHeight > grid.ClientSize.Height ? SystemInformation.VerticalScrollBarWidth : 0;
        int available = grid.ClientSize.Width - scrollbar;
        if (available <= 0) return;
        column.Width = Math.Max(P(120), available - fixedWidth);
    }

    private void ConfigureGrid()
    {
        grid.Name = "metricGrid"; grid.AccessibleName = "指标列表，直接修改简称、精度、显示开关和顺序"; grid.Dock = DockStyle.Fill;
        grid.Font = bodyFont; grid.AutoGenerateColumns = false; grid.AllowUserToAddRows = false; grid.AllowUserToDeleteRows = false; grid.AllowUserToResizeRows = false;
        grid.AllowUserToResizeColumns = false; grid.RowHeadersVisible = false; grid.MultiSelect = false; grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        grid.EditMode = DataGridViewEditMode.EditOnEnter; grid.BorderStyle = BorderStyle.None; grid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
        grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None; grid.EnableHeadersVisualStyles = false; grid.ScrollBars = ScrollBars.Vertical;
        grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing; grid.ColumnHeadersHeight = P(32); grid.RowTemplate.Height = P(40);
        grid.DefaultCellStyle.Padding = new Padding(P(8), 0, P(8), 0);
        grid.ColumnHeadersDefaultCellStyle.Padding = new Padding(P(8), 0, P(8), 0);
        grid.Columns.Add(new DataGridViewCheckBoxColumn { Name = "enabled", HeaderText = "显示", Width = P(48), SortMode = DataGridViewColumnSortMode.NotSortable });
        grid.Columns["enabled"].HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleCenter;
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "metric", HeaderText = "指标 / 设备", ReadOnly = true, AutoSizeMode = DataGridViewAutoSizeColumnMode.None, Width = P(148), MinimumWidth = P(120), SortMode = DataGridViewColumnSortMode.NotSortable });
        grid.Columns["metric"].DefaultCellStyle.WrapMode = DataGridViewTriState.True;
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "label", HeaderText = "横条简称", Width = P(96), MaxInputLength = 24, SortMode = DataGridViewColumnSortMode.NotSortable });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "precision", HeaderText = "精度", Width = P(80), ReadOnly = true, SortMode = DataGridViewColumnSortMode.NotSortable });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "value", HeaderText = "显示效果", ReadOnly = true, Width = P(96), SortMode = DataGridViewColumnSortMode.NotSortable });
        grid.Columns["value"].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        grid.Columns["value"].HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleRight;
        foreach (string name in new[] { "up", "down" }) grid.Columns.Add(new DataGridViewButtonColumn { Name = name, HeaderText = name == "up" ? "排序" : "", Text = name == "up" ? "上移" : "下移", UseColumnTextForButtonValue = true, Width = P(40), FlatStyle = FlatStyle.Flat, SortMode = DataGridViewColumnSortMode.NotSortable });
        grid.CurrentCellDirtyStateChanged += delegate { if (grid.IsCurrentCellDirty && (grid.CurrentCell is DataGridViewCheckBoxCell || grid.CurrentCell is DataGridViewComboBoxCell)) grid.CommitEdit(DataGridViewDataErrorContexts.Commit); else { formError = null; UpdateStatus(); } };
        grid.CellValueChanged += GridValueChanged;
        grid.CellValidating += delegate(object sender, DataGridViewCellValidatingEventArgs e) { if (e.RowIndex < 0 || IsGroupRow(e.RowIndex) || grid.Columns[e.ColumnIndex].Name != "label") return; string label = Convert.ToString(e.FormattedValue); if (label.Length > 24 || label.Any(char.IsControl)) { e.Cancel = true; ShowError("简称最多 24 个字符，不能包含换行或控制字符。"); } };
        grid.CellBeginEdit += delegate(object sender, DataGridViewCellCancelEventArgs e) { if (IsGroupRow(e.RowIndex)) { e.Cancel = true; return; } string id = grid.Rows[e.RowIndex].Tag as string; if (MetricCatalog.LiteIsUnsupported(id) && grid.Columns[e.ColumnIndex].Name == "label") e.Cancel = true; };
        grid.CellContentClick += delegate(object sender, DataGridViewCellEventArgs e) { if (e.RowIndex < 0 || IsGroupRow(e.RowIndex)) return; string name = grid.Columns[e.ColumnIndex].Name; if (name == "up" || name == "down") MoveMetric(grid.Rows[e.RowIndex].Tag as string, name == "up" ? -1 : 1); };
        grid.CellClick += delegate(object sender, DataGridViewCellEventArgs e) { if (e.RowIndex >= 0 && !IsGroupRow(e.RowIndex) && grid.Columns[e.ColumnIndex].Name == "precision") OpenPrecision(e.RowIndex); };
        grid.SelectionChanged += delegate { if (!updating) UpdateDetail(); };
        grid.CurrentCellChanged += delegate { if (!updating) { EnsureMetricSelection(); UpdateDetail(); } };
        grid.SizeChanged += delegate { if (initialized) UpdateGridColumnWidth(); };
        grid.CellPainting += PaintCell;
        Ui.EnableDoubleBuffer(grid);
        grid.RowPostPaint += PaintGroupRow;
        grid.CellMouseEnter += delegate(object sender, DataGridViewCellEventArgs e) { SetHoverCell(e.RowIndex, e.ColumnIndex); };
        grid.MouseLeave += delegate { SetHoverCell(-1, -1); };
        grid.EditingControlShowing += delegate(object sender, DataGridViewEditingControlShowingEventArgs e) { e.Control.BackColor = colors.Surface; e.Control.ForeColor = colors.Ink; e.Control.Font = bodyFont; };
        grid.KeyDown += delegate(object sender, KeyEventArgs e) { if (e.Alt && (e.KeyCode == Keys.Up || e.KeyCode == Keys.Down)) { MoveMetric(CurrentId, e.KeyCode == Keys.Up ? -1 : 1); e.Handled = true; e.SuppressKeyPress = true; } };
    }

    private void PaintCell(object sender, DataGridViewCellPaintingEventArgs e)
    {
        if (e.ColumnIndex < 0 || colors == null) return;
        string column = grid.Columns[e.ColumnIndex].Name;
        if (e.RowIndex < 0)
        {
            e.Graphics.FillRectangle(Ui.BrushOf(colors.SurfaceSubtle), e.CellBounds);
            e.Graphics.DrawLine(Ui.PenOf(colors.Line, 1f), e.CellBounds.Left, e.CellBounds.Bottom - 1, e.CellBounds.Right, e.CellBounds.Bottom - 1);
            if (column == "up" || column == "down")
            {
                var upRect = grid.GetColumnDisplayRectangle(grid.Columns["up"].Index, true);
                var downRect = grid.GetColumnDisplayRectangle(grid.Columns["down"].Index, true);
                var span = new Rectangle(upRect.X, e.CellBounds.Y, upRect.Width + downRect.Width, e.CellBounds.Height);
                TextRenderer.DrawText(e.Graphics, "排序", smallFont, span, colors.Muted,
                    TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
            else if (column == "enabled")
            {
                TextRenderer.DrawText(e.Graphics, "显示", smallFont, e.CellBounds, colors.Muted,
                    TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
            else if (column == "value")
            {
                var r = new Rectangle(e.CellBounds.X + P(8), e.CellBounds.Y, Math.Max(1, e.CellBounds.Width - P(16)), e.CellBounds.Height);
                TextRenderer.DrawText(e.Graphics, "显示效果", smallFont, r, colors.Muted,
                    TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
            }
            else
            {
                var r = new Rectangle(e.CellBounds.X + P(8), e.CellBounds.Y, Math.Max(1, e.CellBounds.Width - P(16)), e.CellBounds.Height);
                TextRenderer.DrawText(e.Graphics, grid.Columns[e.ColumnIndex].HeaderText, smallFont, r, colors.Muted,
                    TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
            }
            e.Handled = true;
            return;
        }
        if (IsGroupRow(e.RowIndex)) { e.Handled = true; return; }

        var row = grid.Rows[e.RowIndex]; string liteId = row.Tag as string;
        bool unsupported = MetricCatalog.LiteIsUnsupported(liteId);
        e.PaintBackground(e.ClipBounds, true); e.Paint(e.ClipBounds, DataGridViewPaintParts.Border);
        var bounds = e.CellBounds;
        string activeId = MetricCatalog.IsLite(liteId) ? ActiveIdForLite(liteId) : liteId;

        if (column == "value")
        {
            string valText = unsupported ? "—" : Convert.ToString(e.Value);
            Color valColor = unsupported || valText == "—" ? colors.Muted : colors.Ink;
            var r = new Rectangle(bounds.X + P(4), bounds.Y, Math.Max(1, bounds.Width - P(12)), bounds.Height);
            TextRenderer.DrawText(e.Graphics, valText, bodyFont, r, valColor,
                TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.Right | TextFormatFlags.EndEllipsis);
            e.Paint(e.ClipBounds, DataGridViewPaintParts.Focus); e.Handled = true; return;
        }
        if (column == "enabled")
        {
            bool on = !unsupported && Convert.ToBoolean(e.Value ?? false);
            int size = P(16);
            var box = new Rectangle(bounds.X + (bounds.Width - size) / 2, bounds.Y + (bounds.Height - size) / 2, size, size);
            Ui.Check(e.Graphics, box, on, colors.Surface, unsupported ? colors.Muted : colors.Action, unsupported ? colors.Muted : colors.BorderStrong, colors.Muted, scale);
            e.Paint(e.ClipBounds, DataGridViewPaintParts.Focus); e.Handled = true; return;
        }
        if (column == "up" || column == "down")
        {
            int groupIndex, groupCount; bool grouped = GroupPosition(liteId, out groupIndex, out groupCount);
            int order = selectedIds.IndexOf(activeId);
            bool enabled = !unsupported && (grouped ? (column == "up" ? groupIndex > 0 : groupIndex < groupCount - 1) :
                (column == "up" ? order > 0 : order >= 0 && order < selectedIds.Count - 1));
            Color arrowColor = enabled ? colors.Ink : Ui.Blend(colors.Line, colors.Muted, 0.35f);
            Ui.Icon(e.Graphics, column, arrowColor, bounds.X + (bounds.Width - P(16)) / 2f, bounds.Y + (bounds.Height - P(16)) / 2f, P(16));
        }
        else if (column == "precision")
        {
            int value = Convert.ToInt32(e.Value); bool duration = Find(activeId).Unit == "s";
            string text = unsupported ? "—" : duration ? "时分秒" : value < 0 ? "自动" : value == 0 ? "整数" : value + " 位";
            TextRenderer.DrawText(e.Graphics, text, bodyFont, new Rectangle(bounds.X + P(8), bounds.Y, Math.Max(1, bounds.Width - P(8) - P(22)), bounds.Height), unsupported ? colors.Muted : colors.Ink,
                TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter);
            if (!duration && !unsupported) Ui.Icon(e.Graphics, "down", colors.Muted, bounds.Right - P(22), bounds.Y + (bounds.Height - P(15)) / 2f, P(15));
        }
        else if (column == "metric")
        {
            string[] lines = Convert.ToString(e.Value).Split('\n');
            int left = bounds.X + P(8), width = Math.Max(1, bounds.Width - P(16));
            Color titleColor = unsupported ? colors.Muted : colors.Ink;
            if (lines.Length > 1)
            {
                TextRenderer.DrawText(e.Graphics, lines[0], bodyFont, new Rectangle(left, bounds.Y + P(2), width, P(22)), titleColor,
                    TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                TextRenderer.DrawText(e.Graphics, lines[1], smallFont, new Rectangle(left, bounds.Y + P(23), width, P(15)), colors.Muted,
                    TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            }
            else TextRenderer.DrawText(e.Graphics, lines[0], bodyFont, new Rectangle(left, bounds.Y, width, bounds.Height), titleColor,
                TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
        else if (column == "label" && unsupported)
        {
            TextRenderer.DrawText(e.Graphics, Convert.ToString(e.Value), bodyFont, new Rectangle(bounds.X + P(8), bounds.Y, Math.Max(1, bounds.Width - P(16)), bounds.Height), colors.Muted,
                TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
        else
        {
            e.PaintContent(e.ClipBounds);
            if ((hoverRow == e.RowIndex && hoverColumn == e.ColumnIndex)
                || (grid.IsCurrentCellInEditMode && grid.CurrentCellAddress == new Point(e.ColumnIndex, e.RowIndex)))
                e.Graphics.DrawLine(Ui.PenOf(Ui.Blend(colors.Accent, colors.Line, 0.45f), 1.5f), bounds.Left + P(8), bounds.Bottom - P(7), bounds.Right - P(8), bounds.Bottom - P(7));
        }
        e.Paint(e.ClipBounds, DataGridViewPaintParts.Focus); e.Handled = true;
    }

    private void PaintGroupRow(object sender, DataGridViewRowPostPaintEventArgs e)
    {
        if (colors == null || e.RowIndex < 0 || e.RowIndex >= grid.Rows.Count) return;
        var row = grid.Rows[e.RowIndex];
        var header = row.Tag as GroupHeaderInfo;
        if (header == null) return;
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        var bounds = new Rectangle(0, e.RowBounds.Y, e.RowBounds.Width, e.RowBounds.Height);
        g.FillRectangle(Ui.BrushOf(colors.SurfaceSubtle), bounds);
        g.DrawLine(Ui.PenOf(colors.Line, 1f), bounds.Left, bounds.Bottom - 1, bounds.Right, bounds.Bottom - 1);
        float dotD = Math.Max(5f, P(6));
        Color dot = colors.GroupAccent(StripLayout.GroupKey(header.Group));
        g.FillEllipse(Ui.BrushOf(dot), bounds.X + P(12), bounds.Y + (bounds.Height - dotD) / 2f, dotD, dotD);
        TextRenderer.DrawText(g, GroupText(header.Group, header.Count), groupFont,
            new Rectangle(bounds.X + P(24), bounds.Y, Math.Max(1, bounds.Width - P(92)), bounds.Height), colors.Ink,
            TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        TextRenderer.DrawText(g, header.Count + " 项", smallFont,
            new Rectangle(Math.Max(0, bounds.Right - P(68)), bounds.Y, P(56), bounds.Height), colors.Muted,
            TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
    }

    private void SetHoverCell(int row, int column)
    {
        if (row == hoverRow && column == hoverColumn) return;
        int old = hoverRow; hoverRow = row; hoverColumn = column;
        int label = grid.Columns["label"].Index;
        if (old >= 0) grid.InvalidateCell(label, old);
        if (row >= 0 && row != old) grid.InvalidateCell(label, row);
        if (old != row) { ApplyHover(old); ApplyHover(row); }
    }
    private void ApplyHover(int index)
    {
        if (colors == null || index < 0 || index >= grid.Rows.Count) return;
        var row = grid.Rows[index];
        if (IsGroupRow(row)) { row.DefaultCellStyle.BackColor = colors.SurfaceSubtle; return; }
        row.DefaultCellStyle.BackColor = index == hoverRow && !row.Selected ? Ui.Blend(colors.Surface, colors.Hover, 0.7f) : Color.Empty;
    }
    private string CurrentId
    {
        get
        {
            var cell = grid.CurrentCell;
            var row = cell == null ? null : cell.OwningRow;
            if (row == null || IsGroupRow(row)) return null;
            string lite = row.Tag as string;
            return lite == null ? null : ActiveIdForLite(lite);
        }
    }
    private MetricInfo Find(string id) { MetricInfo item; return catalogue.TryGetValue(id, out item) ? item : MetricCatalog.Unknown(id); }
    private IEnumerable<MetricInfo> Filtered()
    {
        IEnumerable<MetricInfo> items = scope.SelectedIndex == 0 ? selectedIds.Select(Find) : catalogue.Values.Where(m => scope.SelectedIndex == 2 || commonIds.Contains(m.Id));
        string query = search.Text.Trim(), group = SelectedKey(groupFilter), device = SelectedKey(deviceFilter);
        return items.Where(m => (group.Length == 0 || m.Group == group) && (device.Length == 0 || m.DeviceId == device) &&
            (query.Length == 0 || (m.Name + " " + m.ShortName + " " + draft.StyleFor(m.Id).Label + " " + m.Device + " " + m.Unit).IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0));
    }
    private bool FinishEdit() { return grid.EndEdit() && thresholdGrid.EndEdit(); }
    private void RebuildGrid()
    {
        if (!initialized || updating || !FinishEdit()) return;
        string selected = CurrentId; int oldIndex = grid.CurrentRow == null ? 0 : grid.CurrentRow.Index;
        int top = grid.FirstDisplayedScrollingRowIndex;
        string topGroup = null, topId = null;
        if (top >= 0 && top < grid.Rows.Count)
        {
            var topRow = grid.Rows[top];
            var topHeader = topRow.Tag as GroupHeaderInfo;
            if (topHeader != null) topGroup = topHeader.Group; else topId = topRow.Tag as string;
        }
        bool grouped = IsGroupedView;
        var items = Filtered().ToArray();
        string query = search.Text.Trim();
        int visibleMetrics = items.Length;
        updating = true; grid.SuspendLayout(); grid.Rows.Clear(); hoverRow = hoverColumn = -1; lastMetricRow = -1;
        if (grouped)
        {
            RefreshOtherRows();
            visibleMetrics = 0;
            foreach (string group in GroupOrder.Concat(new[] { OtherGroup }))
            {
                var source = group == OtherGroup ? otherRows : groupRows[group];
                var rows = source.Where(id => MatchesGroupedMetric(id, group, query)).ToArray();
                if (rows.Length == 0) continue;
                visibleMetrics += rows.Length;
                AddGroupHeader(group, rows.Length);
                foreach (string id in rows) AddMetricRow(id);
            }
        }
        else
        {
            foreach (var metric in items) AddMetricRow(metric.Id);
        }
        if (grid.Rows.Count != 0)
        {
            var chosen = RowForMetricId(selected);
            if (chosen == null)
            {
                int candidate = oldIndex;
                if (candidate < 0 || candidate >= grid.Rows.Count || IsGroupRow(candidate))
                {
                    int next = NextMetricRow(Math.Min(candidate, grid.Rows.Count - 1), 1);
                    candidate = next >= 0 ? next : FirstMetricRow();
                }
                if (candidate >= 0 && candidate < grid.Rows.Count && !IsGroupRow(candidate)) chosen = grid.Rows[candidate];
            }
            if (chosen == null) chosen = grid.Rows.Cast<DataGridViewRow>().FirstOrDefault(r => !IsGroupRow(r));
            if (chosen != null)
            {
                grid.CurrentCell = chosen.Cells["metric"]; lastMetricRow = chosen.Index;
            }
            int restored = -1;
            if (topGroup != null)
                foreach (DataGridViewRow row in grid.Rows)
                {
                    var header = row.Tag as GroupHeaderInfo;
                    if (header != null && header.Group == topGroup) { restored = row.Index; break; }
                }
            else if (topId != null)
            {
                var row = RowForMetricId(topId);
                if (row != null) restored = row.Index;
            }
            if (restored < 0 && top >= 0) restored = Math.Min(top, grid.Rows.Count - 1);
            if (restored >= 0) grid.FirstDisplayedScrollingRowIndex = restored;
        }
        grid.ResumeLayout(); updating = false;
        UpdateGridColumnWidth();
        emptyState.Visible = visibleMetrics == 0;
        emptyState.Text = visibleMetrics == 0 && selectedIds.Count == 0 && query.Length == 0
            ? "还没有显示指标\n勾选指标目录中的项目即可加入横条。"
            : "没有匹配的指标\n调整筛选条件后再试。";
        if (emptyState.Visible) emptyState.BringToFront();
        addResults.Enabled = items.Any(m => !selectedIds.Contains(m.Id)); removeResults.Enabled = items.Any(m => selectedIds.Contains(m.Id));
        bool filtered = scope.SelectedIndex != 0 || search.Text.Length != 0 || SelectedKey(groupFilter).Length != 0 || SelectedKey(deviceFilter).Length != 0;
        if (grouped)
        {
            int catalogueCount = 0; foreach (string group in GroupOrder) { List<string> rows; if (groupRows.TryGetValue(group, out rows)) catalogueCount += rows.Count; }
            resultCount.Text = query.Length != 0 || metricFilterChoice.SelectedIndex == 1
                ? "当前列表 " + visibleMetrics + " 项 · 已勾选 " + selectedIds.Count + " 项"
                : catalogueCount + " 项目录 · 已勾选 " + selectedIds.Count + " 项" +
                (otherRows.Count == 0 ? "" : " · 另有 " + otherRows.Count + " 项旧配置") + " · 行内编辑简称和精度 · Alt+↑/↓ 排序";
        }
        else
            resultCount.Text = (filtered ? "已显示 " + selectedIds.Count + " 项 · 当前列表 " + items.Length + " 项" : "已显示 " + selectedIds.Count + " 项 · 行内编辑简称和精度") + " · Alt+↑/↓ 排序";
        ThemeGridScrollbars();
        UpdateDetail();
    }
    private bool MatchesGroupedMetric(string id, string group, string query)
    {
        bool lite = MetricCatalog.IsLite(id);
        if (metricFilterChoice.SelectedIndex == 1 && !(lite ? IsLiteChecked(id) : selectedIds.Contains(id))) return false;
        if (query.Length == 0) return true;
        var item = Find(id);
        string active = lite ? ActiveIdForLite(id) : id;
        return (item.Name + " " + item.ShortName + " " + draft.StyleFor(active).Label + " " + item.Device + " " + Find(active).Device
            + " " + item.Group + " " + GroupTitles[group] + " " + id + " " + active).IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
    }
    private void AddGroupHeader(string group, int count)
    {
        int index = grid.Rows.Add(); var row = grid.Rows[index];
        row.Tag = new GroupHeaderInfo(group, count); row.Height = P(32); row.ReadOnly = true;
        row.DefaultCellStyle.BackColor = colors.SurfaceSubtle; row.DefaultCellStyle.SelectionBackColor = colors.SurfaceSubtle;
        row.DefaultCellStyle.ForeColor = colors.Muted; row.DefaultCellStyle.SelectionForeColor = colors.Muted;
        foreach (DataGridViewCell cell in row.Cells) cell.ReadOnly = true;
    }
    private void AddMetricRow(string id)
    {
        int index = grid.Rows.Add(); var row = grid.Rows[index]; row.Tag = id; row.Height = P(40); SyncRow(row, true);
    }
    private void SyncRow(DataGridViewRow row, bool styles)
    {
        string id = row.Tag as string; if (id == null) return;
        string active = MetricCatalog.IsLite(id) ? ActiveIdForLite(id) : id;
        bool unsupported = MetricCatalog.LiteIsUnsupported(id);
        bool isLite = MetricCatalog.IsLite(id);
        var item = Find(id); var live = Find(active); var style = draft.StyleFor(active);
        string name = id.StartsWith("lhm:", StringComparison.Ordinal) ? item.ShortName + (item.Unit.Length == 0 ? "" : " · " + item.Unit) : item.Name.Replace("（所选显卡）", "").Replace("活动 Ethernet/Wi-Fi ", "");
        string title = unsupported ? name + "\n当前版本未接入" : name + (item.Device.Length == 0 ? "" : "\n" + item.Device);
        if (Convert.ToString(row.Cells["metric"].Value) != title) row.Cells["metric"].Value = title;
        string value = unsupported ? "—" : MetricCatalog.Format(live, style);
        if (Convert.ToString(row.Cells["value"].Value) != value) row.Cells["value"].Value = value;
        string metricTip = item.Name + "\n" + item.Device + "\n" + MetricCatalog.SourceOf(item) + "\n" + item.Status;
        if (row.Cells["metric"].ToolTipText != metricTip) row.Cells["metric"].ToolTipText = metricTip;
        string valueTip = unsupported ? "当前版本未接入；保留行但不读取数值。" : item.Status;
        if (row.Cells["value"].ToolTipText != valueTip) row.Cells["value"].ToolTipText = valueTip;
        if (styles)
        {
            bool on = isLite ? IsLiteChecked(id) : selectedIds.Contains(id);
            row.Cells["enabled"].Value = on;
            row.Cells["enabled"].ReadOnly = unsupported;
            row.Cells["label"].Value = style.Label.Length == 0 ? item.ShortName : style.Label;
            row.Cells["label"].ToolTipText = unsupported ? "当前版本未接入，名称不可编辑。" : "直接修改；清空恢复默认：" + item.ShortName;
            row.Cells["label"].ReadOnly = unsupported;
            row.Cells["precision"].Value = style.Decimals;
            row.Cells["precision"].ToolTipText = unsupported ? "当前版本未接入。" : item.Unit == "s" ? "时长固定使用时分秒格式" : "只影响显示精度，保留真实单位";
            row.DefaultCellStyle.ForeColor = Color.Empty; row.DefaultCellStyle.SelectionForeColor = Color.Empty;
        }
        int groupIndex, groupCount; bool grouped = GroupPosition(id, out groupIndex, out groupCount);
        int order = selectedIds.IndexOf(active);
        string upTip = unsupported ? "当前版本未接入。" : grouped ? (groupIndex > 0 ? "在分组内上移一位" : "已在分组首行") : order < 0 ? "先勾选此指标，再调整顺序" : "在完整横条顺序中上移一位";
        string downTip = unsupported ? "当前版本未接入。" : grouped ? (groupIndex < groupCount - 1 ? "在分组内下移一位" : "已在分组末行") : order < 0 ? "先勾选此指标，再调整顺序" : "在完整横条顺序中下移一位";
        if (row.Cells["up"].ToolTipText != upTip) row.Cells["up"].ToolTipText = upTip;
        if (row.Cells["down"].ToolTipText != downTip) row.Cells["down"].ToolTipText = downTip;
        bool canUp = !unsupported && (grouped ? groupIndex > 0 : order > 0);
        bool canDown = !unsupported && (grouped ? groupIndex < groupCount - 1 : order >= 0 && order < selectedIds.Count - 1);
        Color upColor = canUp ? colors.Ink : colors.Muted, downColor = canDown ? colors.Ink : colors.Muted;
        if (row.Cells["up"].Style.ForeColor != upColor) row.Cells["up"].Style.ForeColor = upColor;
        if (row.Cells["down"].Style.ForeColor != downColor) row.Cells["down"].Style.ForeColor = downColor;
    }
    private void GridValueChanged(object sender, DataGridViewCellEventArgs e)
    {
        if (updating || e.RowIndex < 0 || e.ColumnIndex < 0) return;
        var row = grid.Rows[e.RowIndex]; if (IsGroupRow(row)) return;
        string id = row.Tag as string; if (id == null) return;
        string column = grid.Columns[e.ColumnIndex].Name;
        if (column == "enabled")
        {
            if (MetricCatalog.LiteIsUnsupported(id))
            {
                updating = true; row.Cells[column].Value = false; updating = false; return;
            }
            bool enabled = Convert.ToBoolean(row.Cells[column].Value);
            if (MetricCatalog.IsLite(id))
            {
                string alias = MetricCatalog.LiteLegacyId(id);
                if (enabled) { if (!selectedIds.Contains(id)) selectedIds.Add(id); }
                else { selectedIds.Remove(id); if (alias.Length != 0) selectedIds.Remove(alias); }
            }
            else if (enabled) { if (!selectedIds.Contains(id)) selectedIds.Add(id); }
            else selectedIds.Remove(id);
            NormalizeSelectedOrder();
            BeginInvoke((Action)delegate { if (!IsDisposed) { RebuildGrid(); Changed(); } });
        }
        else if (column == "label" || column == "precision")
        {
            if (MetricCatalog.LiteIsUnsupported(id)) return;
            string active = MetricCatalog.IsLite(id) ? ActiveIdForLite(id) : id;
            var style = draft.StyleFor(active).Copy();
            if (column == "label") { style.Label = Convert.ToString(row.Cells[column].Value).Trim(); if (style.Label == Find(id).ShortName) style.Label = ""; }
            else style.Decimals = Convert.ToInt32(row.Cells[column].Value);
            if (style.Label.Length == 0 && style.Decimals == -1) draft.MetricStyles.Remove(active); else draft.MetricStyles[active] = style;
            updating = true; SyncRow(row, false); updating = false; Changed(); UpdateDetail();
        }
    }
    private void MoveMetric(string id, int direction)
    {
        if (id == null || !FinishEdit()) return;
        string lite = id;
        if (!MetricCatalog.IsLite(lite))
        {
            string mapped = MetricCatalog.LiteIdForLegacy(lite);
            if (mapped != null) lite = mapped;
        }
        List<string> target = null;
        foreach (string group in GroupOrder)
        {
            List<string> rows; if (!groupRows.TryGetValue(group, out rows)) continue;
            if (rows.Contains(lite)) { target = rows; break; }
        }
        if (target == null && otherRows.Contains(id)) target = otherRows;
        if (target != null)
        {
            int index = target.IndexOf(lite); if (index < 0) index = target.IndexOf(id);
            int next = index + direction;
            if (index < 0 || next < 0 || next >= target.Count) return;
            string swap = target[index]; target[index] = target[next]; target[next] = swap;
            NormalizeSelectedOrder(); RebuildGrid();
            var row = RowForMetricId(lite); if (row != null) grid.CurrentCell = row.Cells["metric"];
            Changed(); return;
        }
        int order = selectedIds.IndexOf(id), moved = order + direction;
        if (order < 0 || moved < 0 || moved >= selectedIds.Count) return;
        selectedIds.RemoveAt(order); selectedIds.Insert(moved, id); RebuildGrid();
        var selectedRow = RowForMetricId(id); if (selectedRow != null) grid.CurrentCell = selectedRow.Cells["metric"];
        Changed();
    }
    private void OpenPrecision(int rowIndex)
    {
        if (rowIndex < 0 || rowIndex >= grid.Rows.Count || IsGroupRow(rowIndex)) return;
        string id = grid.Rows[rowIndex].Tag as string; if (id == null || MetricCatalog.LiteIsUnsupported(id)) return;
        string active = MetricCatalog.IsLite(id) ? ActiveIdForLite(id) : id;
        if (Find(active).Unit == "s") return;
        int current = Convert.ToInt32(grid.Rows[rowIndex].Cells["precision"].Value);
        var menu = new ChoicePopup(new[] { "自动", "整数", "1 位小数", "2 位小数" }, current < 0 ? 0 : current + 1);
        menu.Chosen += delegate(int choice) { var target = RowForMetricId(id); if (target == null) return; target.Cells["precision"].Value = choice - 1; grid.Focus(); };
        var rect = grid.GetCellDisplayRectangle(grid.Columns["precision"].Index, rowIndex, false);
        menu.ShowAt(grid.RectangleToScreen(rect), FindForm(), colors, scale, bodyFont);
    }
    private void ShowSelected() { scope.SelectedIndex = 0; search.Text = ""; groupFilter.SelectedIndex = deviceFilter.SelectedIndex = 0; RebuildGrid(); }

    private void UpdateDetail()
    {
        resetStyle.Enabled = CurrentId != null;
        if (!detailPanel.Visible) return;
        if (CurrentId == null) { details.Text = "选择一行查看指标详情。"; return; }
        var item = Find(CurrentId);
        string text = item.Name + " · " + MetricCatalog.Format(item, draft.StyleFor(item.Id)) + "\r\n设备：" + (item.Device.Length == 0 ? "系统" : item.Device) +
            "\r\n来源：" + MetricCatalog.SourceOf(item) + "\r\n状态：" + item.Status +
            (MetricCatalog.LiteIsUnsupported(item.Id) ? "\r\n接入：当前版本未接入；保留行，勾选框不可用。" : "") + "\r\nID：" + item.Id;
        if (details.Text == text) return;
        int scroll = (int)Native.SendMessage(details.Handle, 0xCE, IntPtr.Zero, IntPtr.Zero); details.Text = text;
        Native.SendMessage(details.Handle, 0xB6, IntPtr.Zero, new IntPtr(scroll)); details.AccessibleDescription = text;
        ScrollToFit(details);
    }
    private void ScrollToFit(TextBox box)
    {
        if (colors == null) return;
        var size = TextRenderer.MeasureText(box.Text, box.Font, new Size(Math.Max(1, box.ClientSize.Width - 2), int.MaxValue),
            TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl);
        var wanted = size.Height > box.ClientSize.Height - 4 ? ScrollBars.Vertical : ScrollBars.None;
        if (box.ScrollBars != wanted) { box.ScrollBars = wanted; Native.SetWindowTheme(box.Handle, colors.Dark ? "DarkMode_Explorer" : null, null); }
    }
    public void UpdateMetrics(MetricInfo[] metrics, string message, bool isDiscovering)
    {
        lastMessage = message; discovering = isDiscovering;
        if (metrics != null)
        {
            string definition = string.Join("|", metrics.Select(m => m.Id + ":" + m.Group + ":" + m.DeviceId + ":" + m.Unit));
            catalogue.Clear();
            foreach (var lite in MetricCatalog.LiteItems()) catalogue[lite.Id] = lite;
            foreach (var legacy in MetricCatalog.Common()) catalogue[legacy.Id] = legacy;
            foreach (var item in metrics) catalogue[item.Id] = item;
            if (definition != lastDefinition)
            {
                lastDefinition = definition; RebuildChoices(); RebuildGrid(); UpdatePreview();
            }
            else if (metricPage.Visible && TickElapsed(ref lastValueSweep, 200))
            {
                updating = true; foreach (DataGridViewRow row in grid.Rows) { if (IsGroupRow(row)) continue; SyncRow(row, false); } updating = false;
                UpdateDetail();
            }
        }
        if (initialized && appearancePage.Visible) RefreshPreview();
        UpdateStatus();
    }
    private static bool TickElapsed(ref int stamp, int minimumMs)
    {
        int now = Environment.TickCount;
        if (unchecked(now - stamp) < minimumMs) return false;
        stamp = now; return true;
    }
    private void RebuildChoices(string gpuId = null)
    {
        string group = SelectedKey(groupFilter), device = SelectedKey(deviceFilter);
        gpuId = gpuId ?? SelectedKey(gpu);
        groupFilter.Items.Clear(); groupFilter.SelectedIndex = -1; groupFilter.Items.Add(new Choice("", "全部分类"));
        foreach (string name in catalogue.Values.Select(m => m.Group).Distinct()) groupFilter.Items.Add(new Choice(name, name));
        SelectChoice(groupFilter, group); if (groupFilter.SelectedIndex < 0) groupFilter.SelectedIndex = 0;
        deviceFilter.Items.Clear(); deviceFilter.SelectedIndex = -1; deviceFilter.Items.Add(new Choice("", "全部设备"));
        foreach (var item in catalogue.Values.Where(m => m.DeviceId.Length != 0).GroupBy(m => m.DeviceId)) deviceFilter.Items.Add(new Choice(item.Key, item.First().Device));
        SelectChoice(deviceFilter, device); if (deviceFilter.SelectedIndex < 0) deviceFilter.SelectedIndex = 0;
        gpu.Items.Clear(); gpu.SelectedIndex = -1; gpu.Items.Add(new Choice("", "自动选择"));
        foreach (var item in catalogue.Values.Where(m => m.Group == "GPU" && m.Id.StartsWith("lhm:", StringComparison.Ordinal)).GroupBy(m => m.DeviceId)) gpu.Items.Add(new Choice(item.Key, item.First().Device));
        SelectChoice(gpu, gpuId); if (gpu.SelectedIndex < 0) { gpu.Items.Add(new Choice(gpuId, "已保存显卡 · 暂不可用")); gpu.SelectedIndex = gpu.Items.Count - 1; }
    }
    private void ConfigureThresholdGrid()
    {
        thresholdGrid.AllowUserToAddRows = false; thresholdGrid.AllowUserToDeleteRows = false; thresholdGrid.AllowUserToResizeRows = false;
        thresholdGrid.RowHeadersVisible = false; thresholdGrid.MultiSelect = false;
        thresholdGrid.SelectionMode = DataGridViewSelectionMode.CellSelect;
        thresholdGrid.EditMode = DataGridViewEditMode.EditOnKeystrokeOrF2;
        thresholdGrid.BorderStyle = BorderStyle.None; thresholdGrid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
        thresholdGrid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None; thresholdGrid.EnableHeadersVisualStyles = false;
        thresholdGrid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
        thresholdGrid.ColumnHeadersHeight = P(32); thresholdGrid.RowTemplate.Height = P(40);
        thresholdGrid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
        thresholdGrid.DefaultCellStyle.Padding = new Padding(P(8), 0, P(8), 0);
        thresholdGrid.ColumnHeadersDefaultCellStyle.Padding = new Padding(P(8), 0, P(8), 0);
        thresholdGrid.Font = bodyFont;
        thresholdGrid.CellPainting += ThresholdCellPainting;
        thresholdGrid.CurrentCellDirtyStateChanged += delegate { formError = null; UpdateStatus(); };
        thresholdGrid.EditingControlShowing += delegate(object sender, DataGridViewEditingControlShowingEventArgs e) {
            e.Control.BackColor = colors.Surface; e.Control.ForeColor = colors.Ink; e.Control.Font = bodyFont;
            var tb = e.Control as TextBox;
            if (tb != null && tb.Text == "—") tb.Text = "";
        };
        Ui.EnableDoubleBuffer(thresholdGrid);
        var metricCol = new DataGridViewTextBoxColumn { Name = "thresholdMetric", HeaderText = "指标", ReadOnly = true, AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, MinimumWidth = P(160), SortMode = DataGridViewColumnSortMode.NotSortable };
        var warnCol = new DataGridViewTextBoxColumn { Name = "thresholdWarn", HeaderText = "警告", Width = P(96), SortMode = DataGridViewColumnSortMode.NotSortable };
        warnCol.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        warnCol.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleRight;
        var critCol = new DataGridViewTextBoxColumn { Name = "thresholdCrit", HeaderText = "严重", Width = P(96), SortMode = DataGridViewColumnSortMode.NotSortable };
        critCol.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        critCol.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleRight;
        thresholdGrid.Columns.AddRange(new DataGridViewColumn[] { metricCol, warnCol, critCol });
    }
    private bool ThresholdScopeAll { get { return thresholdScope != null && thresholdScope.SelectedIndex == 1; } }

    private List<string> ThresholdIds()
    {
        var ids = new List<string>();
        if (ThresholdScopeAll)
        {
            foreach (var item in MetricCatalog.LiteItems())
            {
                if (item.Unit.Length == 0 || MetricCatalog.LiteIsUnsupported(item.Id)) continue;
                ids.Add(item.Id);
            }
            foreach (var key in draft.Thresholds.Keys)
                if (!ids.Contains(key) && Find(key).Unit.Length != 0) ids.Add(key);
        }
        else ids.AddRange(selectedIds);
        return ids;
    }

    private void RefreshThresholds()
    {
        if (colors == null) return;
        updating = true;
        try
        {
            thresholdGrid.Rows.Clear();
            foreach (string id in ThresholdIds())
            {
                var item = Find(id);
                if (item.Unit.Length == 0) continue;
                MetricThreshold threshold; draft.Thresholds.TryGetValue(id, out threshold);
                int row = thresholdGrid.Rows.Add(item.Name + " (" + item.Unit + ")",
                    threshold == null ? "—" : ThresholdText(threshold.Warn), threshold == null ? "—" : ThresholdText(threshold.Crit));
                thresholdGrid.Rows[row].Tag = id;
                if (!selectedIds.Contains(id)) thresholdGrid.Rows[row].Cells[0].Style.ForeColor = colors.Muted;
            }
            thresholdGrid.ClearSelection(); thresholdGrid.CurrentCell = null;
        }
        finally { updating = false; }
    }

    private void RebuildThresholdScope() { }

    private void ApplyRecommendedThresholds()
    {
        foreach (string id in ThresholdIds())
        {
            var item = Find(id);
            double warn = 0, crit = 0;
            string unit = item.Unit;
            if (unit == "%")
            {
                if (item.Id == "memory.used" || item.Id == "MEM.Load") { warn = 85; crit = 95; }
                else if (item.Id == "GPU.Load" || item.Id == "gpu.usage") { warn = 85; crit = 95; }
                else { warn = 80; crit = 95; }
            }
            else if (unit == "°C")
            {
                if (item.Id == "CPU.Temp" || item.Id == "cpu.temperature") { warn = 80; crit = 90; }
                else if (item.Id == "GPU.Temp" || item.Id == "gpu.temperature") { warn = 78; crit = 86; }
                else { warn = 80; crit = 90; }
            }
            else if (unit == "W")
            {
                if (item.Id == "CPU.Power") { warn = 90; crit = 110; }
                else if (item.Id == "GPU.Power") { warn = 130; crit = 150; }
            }
            else continue;
            if (warn <= 0 || crit <= warn) continue;
            MetricThreshold threshold;
            if (!draft.Thresholds.TryGetValue(id, out threshold)) { threshold = new MetricThreshold(); draft.Thresholds[id] = threshold; }
            threshold.Warn = warn; threshold.Crit = crit;
        }
    }

    private void ClearVisibleThresholds()
    {
        foreach (string id in ThresholdIds()) draft.Thresholds.Remove(id);
    }
    private static string ThresholdText(double value) { return value > 0 ? value.ToString("0.##") : "—"; }

    private void ThresholdCellPainting(object sender, DataGridViewCellPaintingEventArgs e)
    {
        if (colors == null) return;
        if (e.RowIndex < 0)
        {
            e.Graphics.FillRectangle(Ui.BrushOf(colors.SurfaceSubtle), e.CellBounds);
            e.Graphics.DrawLine(Ui.PenOf(colors.Line, 1f), e.CellBounds.Left, e.CellBounds.Bottom - 1, e.CellBounds.Right, e.CellBounds.Bottom - 1);
            if (e.ColumnIndex == 0)
            {
                var r = new Rectangle(e.CellBounds.X + P(8), e.CellBounds.Y, Math.Max(1, e.CellBounds.Width - P(16)), e.CellBounds.Height);
                TextRenderer.DrawText(e.Graphics, "指标", smallFont, r, colors.Muted,
                    TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
            }
            else
            {
                string text = e.ColumnIndex == 1 ? "警告" : "严重";
                Color dot = e.ColumnIndex == 1 ? colors.Warn : colors.Critical;
                var r = new Rectangle(e.CellBounds.X + P(8), e.CellBounds.Y, Math.Max(1, e.CellBounds.Width - P(16)), e.CellBounds.Height);
                int tw = TextRenderer.MeasureText(e.Graphics, text, smallFont, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
                float dotD = Math.Max(5f, P(5));
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                e.Graphics.FillEllipse(Ui.BrushOf(dot), r.Right - tw - P(5) - dotD, r.Y + (r.Height - dotD) / 2f, dotD, dotD);
                TextRenderer.DrawText(e.Graphics, text, smallFont, r, colors.Muted,
                    TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
            }
            e.Handled = true;
            return;
        }
        if (e.ColumnIndex < 1) return;
        string val = Convert.ToString(e.Value);
        e.PaintBackground(e.ClipBounds, true);
        e.Paint(e.ClipBounds, DataGridViewPaintParts.Border);
        var cellRect = new Rectangle(e.CellBounds.X + P(4), e.CellBounds.Y, Math.Max(1, e.CellBounds.Width - P(12)), e.CellBounds.Height);
        if (val == "—")
        {
            TextRenderer.DrawText(e.Graphics, "—", smallFont, cellRect, colors.Muted,
                TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
        }
        else
        {
            Color colColor = e.ColumnIndex == 1 ? colors.Warn : colors.Critical;
            TextRenderer.DrawText(e.Graphics, val, bodyFont, cellRect, colColor,
                TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
        }
        e.Paint(e.ClipBounds, DataGridViewPaintParts.Focus);
        e.Handled = true;
    }

    private void ThresholdEdited(object sender, DataGridViewCellEventArgs e)
    {
        if (updating || e.RowIndex < 0 || e.ColumnIndex < 1) return;
        string id = thresholdGrid.Rows[e.RowIndex].Tag as string; if (id == null) return;
        string column = thresholdGrid.Columns[e.ColumnIndex].Name;
        string text = Convert.ToString(thresholdGrid.Rows[e.RowIndex].Cells[e.ColumnIndex].Value).Trim();
        if (text == "—") text = "";
        double value = 0;
        if (text.Length != 0 && (!double.TryParse(text, out value) || value < 0 || value > 1000000))
        { ShowError("阈值必须是 0 到 1000000 的数字；留空表示不启用。"); RefreshThresholds(); return; }
        MetricThreshold threshold;
        if (!draft.Thresholds.TryGetValue(id, out threshold)) { threshold = new MetricThreshold(); draft.Thresholds[id] = threshold; }
        if (column == "thresholdWarn") threshold.Warn = value; else threshold.Crit = value;
        if (threshold.Warn > 0 && threshold.Crit > 0 && threshold.Crit <= threshold.Warn)
        { ShowError("严重阈值必须大于警告阈值。"); RefreshThresholds(); return; }
        if (threshold.Warn <= 0 && threshold.Crit <= 0) draft.Thresholds.Remove(id);
        updating = true;
        thresholdGrid.Rows[e.RowIndex].Cells[e.ColumnIndex].Value = ThresholdText(value);
        updating = false;
        formError = null; Changed();
    }
}
