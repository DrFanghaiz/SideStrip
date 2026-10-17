using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

internal sealed class SettingsForm : Form
{
    private static readonly string[] Themes = { "Light", "Dark", "System" };
    private static readonly int[] Intervals = { 500, 1000, 2000, 5000 };
    private readonly AppSettings original;
    private readonly Action<AppSettings> apply;
    private readonly float scale;
    private readonly Font bodyFont, smallFont, titleFont;
    private readonly Panel content = new Panel(), footer = new Panel();
    private readonly ThemedComboBox monitor = new ThemedComboBox(), gpu = new ThemedComboBox();
    private readonly SwitchRow cpuSwitch = new SwitchRow(), gpuSwitch = new SwitchRow(), memorySwitch = new SwitchRow();
    private readonly SwitchRow networkSwitch = new SwitchRow(), temperatureSwitch = new SwitchRow(), chartSwitch = new SwitchRow();
    private readonly SegmentedChoice themeChoice = new SegmentedChoice(new[] { "浅色", "深色", "跟随系统" });
    private readonly SegmentedChoice intervalChoice = new SegmentedChoice(new[] { "0.5 秒", "1 秒", "2 秒", "5 秒" });
    private readonly GlyphButton dismiss = new GlyphButton();
    private readonly Label status = new Label(), context = new Label(), metricCount = new Label(), draftStatus = new Label();
    private readonly ActionButton save = new ActionButton(), cancel = new ActionButton(), barMenu = new ActionButton();
    private Palette colors;
    private string gpuListKey;
    private string formError, lastMessage;
    private HardwareReading lastReading;

    public SettingsForm(Screen screen, AppSettings current, HardwareReading reading, string message, Action<AppSettings> applySettings, Action exit, ContextMenuStrip monitorMenu)
    {
        original = current.Copy();
        apply = applySettings;
        Text = "SideStrip 设置";
        AccessibleName = "SideStrip 监控设置";
        FormBorderStyle = FormBorderStyle.None;
        AutoScaleMode = AutoScaleMode.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = true;
        Bounds = new Rectangle(screen.WorkingArea.Right - 454, screen.WorkingArea.Top + 12, 440, 760);
        scale = Native.GetDpiForWindow(Handle) / 96f;
        Size = new Size(Math.Min(P(440), screen.WorkingArea.Width - P(28)), Math.Min(P(760), screen.WorkingArea.Height - P(24)));
        Location = new Point(screen.WorkingArea.Right - Width - P(14), screen.WorkingArea.Top + P(12));
        bodyFont = new Font("Microsoft YaHei UI", 13 * scale, FontStyle.Regular, GraphicsUnit.Pixel);
        smallFont = new Font("Microsoft YaHei UI", 11 * scale, FontStyle.Regular, GraphicsUnit.Pixel);
        titleFont = new Font("Microsoft YaHei UI", 20 * scale, FontStyle.Bold, GraphicsUnit.Pixel);
        Font = bodyFont;
        colors = Palette.For(current.Theme);
        DoubleBuffered = true;
        int round = 2;
        Native.DwmSetWindowAttribute(Handle, 33, ref round, sizeof(int));

        content.Name = "settingsContent";
        content.Dock = DockStyle.Fill;
        content.AutoScroll = true;
        content.AutoScrollMinSize = new Size(P(440), P(696));
        content.Paint += PaintContent;
        content.MouseDown += DragHeader;
        footer.Name = "settingsFooter";
        footer.Dock = DockStyle.Bottom;
        footer.Height = P(64);
        footer.Paint += delegate(object sender, PaintEventArgs e)
        {
            using (var pen = new Pen(colors.Line)) e.Graphics.DrawLine(pen, 0, 0, footer.Width, 0);
        };
        Controls.Add(content);
        Controls.Add(footer);

        var heading = AddLabel("监控设置", 70, 24, 298, 29, titleFont);
        heading.MouseDown += DragWindow;
        ConfigureLabel(context, "", 70, 57, 304, 20, smallFont);
        context.Name = "monitorContext";
        context.MouseDown += DragWindow;
        dismiss.Name = "dismiss";
        dismiss.Glyph = "close";
        dismiss.RoundBackground = true;
        dismiss.SetBounds(P(390), P(24), P(26), P(26));
        dismiss.AccessibleName = "关闭设置，不保存更改";
        dismiss.Click += delegate { Close(); };
        content.Controls.Add(dismiss);

        AddLabel("外观", 24, 101, 392, 20, smallFont);
        themeChoice.Name = "themeChoice";
        themeChoice.AccessibleName = "外观主题";
        themeChoice.Font = bodyFont;
        themeChoice.ScaleFactor = scale;
        themeChoice.SetBounds(P(24), P(130), P(392), P(36));
        themeChoice.SelectedIndex = Array.IndexOf(Themes, current.Theme);
        content.Controls.Add(themeChoice);
        AddLabel("停靠显示器", 24, 183, 112, 25, bodyFont);
        ConfigureCombo(monitor, "monitor", "停靠显示器", 144, 179, 272);
        foreach (var item in Screen.AllScreens)
        {
            string caption = item.DeviceName.Replace(@"\\.\DISPLAY", "显示器 ") + (item.Primary ? " · 主屏" : " · 副屏");
            monitor.Items.Add(new Choice(item.DeviceName, caption));
        }
        SelectChoice(monitor, current.MonitorId);

        AddLabel("显示指标", 24, 246, 180, 20, smallFont);
        ConfigureLabel(metricCount, "", 256, 246, 160, 20, smallFont);
        metricCount.Name = "metricCount";
        metricCount.TextAlign = ContentAlignment.MiddleRight;
        ConfigureSwitch(cpuSwitch, "cpuSwitch", "CPU", "使用率", "cpu", 24, 275, 392, current.ShowCpu);
        ConfigureSwitch(gpuSwitch, "gpuSwitch", "GPU", "使用率", "gpu", 24, 315, 392, current.ShowGpu);
        ConfigureSwitch(memorySwitch, "memorySwitch", "内存", "已用 / 总量", "memory", 24, 355, 392, current.ShowMemory);
        ConfigureSwitch(networkSwitch, "networkSwitch", "网络", "下载 / 上传", "network", 24, 395, 392, current.ShowNetwork);
        ConfigureSwitch(temperatureSwitch, "temperatureSwitch", "温度", "", "temperature", 24, 453, 180, current.ShowTemperature);
        ConfigureSwitch(chartSwitch, "chartSwitch", "趋势", "", "chart", 236, 453, 180, current.ShowCharts);
        temperatureSwitch.AccessibleName = "显示 CPU 和 GPU 温度";
        chartSwitch.AccessibleName = "显示 CPU 和 GPU 趋势";

        AddLabel("采集", 24, 522, 392, 20, smallFont);
        AddLabel("监控显卡", 24, 554, 100, 25, bodyFont);
        ConfigureCombo(gpu, "gpu", "监控显卡", 131, 549, 285);
        gpu.Items.Add(new Choice(current.GpuId, "等待读取显卡…"));
        gpu.SelectedIndex = 0;
        gpu.Enabled = false;
        AddLabel("刷新间隔", 24, 598, 90, 25, bodyFont);
        intervalChoice.Name = "intervalChoice";
        intervalChoice.AccessibleName = "刷新间隔";
        intervalChoice.Font = bodyFont;
        intervalChoice.ScaleFactor = scale;
        intervalChoice.SetBounds(P(119), P(591), P(297), P(36));
        intervalChoice.SelectedIndex = Array.IndexOf(Intervals, current.IntervalMs);
        content.Controls.Add(intervalChoice);
        ConfigureLabel(status, "", 44, 640, 372, 36, smallFont);
        status.Name = "sensorStatus";
        status.AccessibleName = "传感器读取状态";
        ConfigureLabel(draftStatus, "保存后应用", 204, 678, 212, 17, smallFont);
        draftStatus.Name = "draftStatus";
        draftStatus.TextAlign = ContentAlignment.MiddleRight;

        ConfigureButton(barMenu, "barMenu", "更多", 20, 64);
        barMenu.Quiet = true;
        barMenu.AccessibleName = "SideStrip 菜单，隐藏横条或退出";
        ConfigureButton(cancel, "cancel", "取消", 252, 68);
        ConfigureButton(save, "save", "保存", 328, 88);
        save.Primary = true;
        cancel.Anchor = save.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        barMenu.Click += delegate { monitorMenu.Show(barMenu, new Point(0, barMenu.Height)); };
        cancel.Click += delegate { Close(); };
        save.Click += Save;
        CancelButton = cancel;
        AcceptButton = save;

        themeChoice.SelectedIndexChanged += SettingsChanged;
        intervalChoice.SelectedIndexChanged += SettingsChanged;
        foreach (var toggle in new[] { cpuSwitch, gpuSwitch, memorySwitch, networkSwitch, temperatureSwitch, chartSwitch })
            toggle.CheckedChanged += SettingsChanged;
        monitor.SelectionChangeCommitted += SettingsChanged;
        gpu.SelectionChangeCommitted += SettingsChanged;
        ApplyPalette();
        UpdateDraftStatus();
        UpdateReading(reading, message);
    }

    private int P(float value) { return (int)Math.Round(value * scale); }
    private Label AddLabel(string text, int x, int y, int w, int h, Font font)
    {
        var control = new Label();
        ConfigureLabel(control, text, x, y, w, h, font);
        return control;
    }
    private void ConfigureLabel(Label control, string text, int x, int y, int w, int h, Font font)
    {
        control.Text = text;
        control.Font = font;
        control.AutoEllipsis = true;
        control.SetBounds(P(x), P(y), P(w), P(h));
        content.Controls.Add(control);
    }
    private void ConfigureCombo(ThemedComboBox control, string name, string accessibleName, int x, int y, int w)
    {
        control.Name = name;
        control.AccessibleName = accessibleName;
        control.FlatStyle = FlatStyle.Flat;
        control.Font = bodyFont;
        control.ScaleFactor = scale;
        control.SetBounds(P(x), P(y), P(w), P(34));
        content.Controls.Add(control);
    }
    private void ConfigureSwitch(SwitchRow control, string name, string text, string hint, string icon, int x, int y, int w, bool selected)
    {
        control.Name = name;
        control.Text = text;
        control.AccessibleName = "显示" + text + (hint == "使用率" ? "使用率" : "");
        control.Hint = hint;
        control.IconName = icon;
        control.Font = bodyFont;
        control.Checked = selected;
        control.ScaleFactor = scale;
        control.SetBounds(P(x), P(y), P(w), P(36));
        content.Controls.Add(control);
    }
    private void ConfigureButton(ActionButton control, string name, string text, int x, int w)
    {
        control.Name = name;
        control.Text = text;
        control.Font = bodyFont;
        control.ScaleFactor = scale;
        control.SetBounds(P(x), P(16), P(w), P(32));
        footer.Controls.Add(control);
    }
    private static void SelectChoice(ThemedComboBox box, string key)
    {
        for (int i = 0; i < box.Items.Count; i++)
            if (((Choice)box.Items[i]).Key == key) { box.SelectedIndex = i; return; }
    }
    private string ThemeChoice { get { return Themes[themeChoice.SelectedIndex]; } }

    private void ApplyPalette()
    {
        colors = Palette.For(ThemeChoice);
        BackColor = content.BackColor = colors.Background;
        ForeColor = colors.Ink;
        footer.BackColor = colors.Surface;
        foreach (Control control in content.Controls)
        {
            control.BackColor = colors.Background;
            control.ForeColor = colors.Ink;
            var combo = control as ThemedComboBox;
            if (combo != null) { combo.BackColor = colors.Background; combo.Colors = colors; }
            var toggle = control as SwitchRow;
            if (toggle != null) toggle.Colors = colors;
            var segment = control as SegmentedChoice;
            if (segment != null) segment.Colors = colors;
            if (control is Label && control.Font == smallFont) control.ForeColor = colors.Muted;
            control.Invalidate();
        }
        dismiss.Colors = colors;
        foreach (var button in new[] { save, cancel, barMenu })
        {
            button.Colors = colors;
            button.BackColor = colors.Surface;
            button.ForeColor = colors.Ink;
            button.Invalidate();
        }
        if (formError != null) status.ForeColor = colors.Warning;
        content.Invalidate();
        footer.Invalidate();
    }

    private void SettingsChanged(object sender, EventArgs e)
    {
        if (sender == themeChoice) ApplyPalette();
        UpdateDraftStatus();
        ClearError();
    }
    private void UpdateDraftStatus()
    {
        int count = (cpuSwitch.Checked ? 1 : 0) + (gpuSwitch.Checked ? 1 : 0) + (memorySwitch.Checked ? 1 : 0) + (networkSwitch.Checked ? 1 : 0);
        metricCount.Text = "已选择 " + count + " 项";
        var selectedMonitor = monitor.SelectedItem as Choice;
        context.Text = selectedMonitor == null ? "请选择停靠显示器" : selectedMonitor.Caption + " · 顶部停靠";
        var selectedGpu = gpu.SelectedItem as Choice;
        bool changed = ThemeChoice != original.Theme || Intervals[intervalChoice.SelectedIndex] != original.IntervalMs ||
            (selectedMonitor != null && selectedMonitor.Key != original.MonitorId) ||
            (gpu.Enabled && selectedGpu != null && selectedGpu.Key != original.GpuId) ||
            cpuSwitch.Checked != original.ShowCpu || gpuSwitch.Checked != original.ShowGpu ||
            memorySwitch.Checked != original.ShowMemory || networkSwitch.Checked != original.ShowNetwork ||
            temperatureSwitch.Checked != original.ShowTemperature || chartSwitch.Checked != original.ShowCharts;
        draftStatus.Text = changed ? "有未保存的更改" : "保存后应用";
    }

    public void UpdateReading(HardwareReading reading, string message)
    {
        lastReading = reading;
        lastMessage = message;
        if (reading != null && reading.GpuIds != null)
        {
            string key = string.Join("|", reading.GpuIds);
            if (key != gpuListKey)
            {
                string desired = gpu.Enabled && gpu.SelectedItem != null ? ((Choice)gpu.SelectedItem).Key : original.GpuId;
                gpu.Items.Clear();
                gpu.SelectedIndex = -1;
                gpu.Items.Add(new Choice("", "自动选择"));
                for (int i = 0; i < reading.GpuIds.Length; i++) gpu.Items.Add(new Choice(reading.GpuIds[i], reading.GpuNames[i]));
                SelectChoice(gpu, desired);
                if (gpu.SelectedIndex < 0)
                {
                    gpu.Items.Add(new Choice(desired, original.ShowGpu ? "所选显卡当前不可用" : "已保存显卡 · 采集未启用"));
                    gpu.SelectedIndex = gpu.Items.Count - 1;
                }
                gpu.Enabled = true;
                gpuListKey = key;
            }
        }
        if (formError != null) { ShowError(formError); return; }
        status.ForeColor = colors.Muted;
        if (!string.IsNullOrEmpty(message)) status.Text = message;
        else if (reading == null) status.Text = "正在读取硬件。横条保持可用。";
        else
        {
            string cpuText = !original.ShowCpu || !original.ShowTemperature ? "CPU 温度采集未启用。" :
                reading.CpuTemperature.HasValue ? "CPU 温度 " + reading.CpuTemperature.Value.ToString("0") + " °C。" : "CPU 温度暂不可读，横条显示「—」。";
            string gpuText;
            if (!original.ShowGpu) gpuText = "GPU 采集未启用。";
            else if (string.IsNullOrEmpty(reading.ActiveGpuName)) gpuText = "GPU：" + reading.GpuStatus;
            else gpuText = "GPU：" + (reading.GpuLoad.HasValue ?
                (reading.GpuStatus.StartsWith("D3D", StringComparison.Ordinal) ? "最忙引擎负载可读" : "核心负载可读") : "负载不可读") +
                " · " + (reading.GpuTemperature.HasValue ? "温度可读" : "温度不可读");
            status.Text = cpuText + "\n" + gpuText;
            status.AccessibleDescription = reading.CpuTemperatureStatus + "\n" + reading.GpuStatus;
        }
        status.AccessibleName = "读取状态：" + status.Text;
        if (reading == null || !string.IsNullOrEmpty(message)) status.AccessibleDescription = status.Text;
    }

    private void ShowError(string message)
    {
        formError = message; status.Text = message; status.ForeColor = colors.Warning;
        status.AccessibleName = "设置错误：" + message; status.AccessibleDescription = message;
    }
    private void ClearError() { formError = null; UpdateReading(lastReading, lastMessage); }

    private void Save(object sender, EventArgs e)
    {
        ClearError();
        var next = original.Copy();
        next.Theme = ThemeChoice;
        next.IntervalMs = Intervals[intervalChoice.SelectedIndex];
        if (monitor.SelectedItem == null) { ShowError("请选择一块已连接的显示器。"); return; }
        next.MonitorId = ((Choice)monitor.SelectedItem).Key;
        if (gpu.Enabled && gpu.SelectedItem != null) next.GpuId = ((Choice)gpu.SelectedItem).Key;
        next.ShowCpu = cpuSwitch.Checked; next.ShowGpu = gpuSwitch.Checked;
        next.ShowMemory = memorySwitch.Checked; next.ShowNetwork = networkSwitch.Checked;
        next.ShowTemperature = temperatureSwitch.Checked; next.ShowCharts = chartSwitch.Checked;
        try { next.Validate(); }
        catch (ArgumentException error)
        {
            ShowError(error.Message);
            if (!next.ShowCpu && !next.ShowGpu && !next.ShowMemory && !next.ShowNetwork) cpuSwitch.Focus();
            return;
        }
        try { apply(next); }
        catch (IOException error) { ShowError("设置未保存：" + error.Message); return; }
        catch (UnauthorizedAccessException error) { ShowError("无法写入设置：" + error.Message); return; }
        Close();
    }

    private void DragWindow(object sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        Native.ReleaseCapture();
        Native.SendMessage(Handle, 0xA1, new IntPtr(2), IntPtr.Zero);
    }
    private void DragHeader(object sender, MouseEventArgs e)
    {
        if (e.Y - content.AutoScrollPosition.Y < P(88)) DragWindow(sender, e);
    }
    private void PaintContent(object sender, PaintEventArgs e)
    {
        var g = e.Graphics;
        g.TranslateTransform(content.AutoScrollPosition.X, content.AutoScrollPosition.Y);
        using (var pen = new Pen(colors.Line))
        {
            foreach (int y in new[] { 228, 443, 506 }) g.DrawLine(pen, P(24), P(y), P(416), P(y));
            g.DrawLine(pen, P(220), P(459), P(220), P(483));
        }
        using (var shape = Ui.Round(new RectangleF(P(24), P(25), P(34), P(34)), P(10)))
        using (var brush = new SolidBrush(colors.Surface))
        using (var pen = new Pen(colors.Line))
        {
            g.FillPath(brush, shape);
            g.DrawPath(pen, shape);
        }
        Ui.Icon(g, "pulse", colors.Ink, P(31), P(32), P(20));
        Ui.Icon(g, "info", colors.Muted, P(24), P(642), P(13));
    }
    protected override void WndProc(ref Message message)
    {
        if (message.Msg == 0x1A && colors != null && themeChoice.SelectedIndex == 2) ApplyPalette();
        base.WndProc(ref message);
    }
    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) { bodyFont.Dispose(); smallFont.Dispose(); titleFont.Dispose(); }
    }
    private sealed class Choice
    {
        public readonly string Key, Caption;
        public Choice(string key, string caption) { Key = key; Caption = caption; }
        public override string ToString() { return Caption; }
    }
}
