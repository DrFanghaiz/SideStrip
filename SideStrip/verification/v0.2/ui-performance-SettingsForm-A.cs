using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

internal sealed class SettingsForm : Form
{
    private readonly AppSettings original;
    private readonly Action<AppSettings> apply;
    private readonly float scale;
    private readonly Font bodyFont, smallFont, titleFont;
    private readonly ThemedComboBox monitor = new ThemedComboBox(), interval = new ThemedComboBox(), gpu = new ThemedComboBox();
    private readonly SwitchRow cpuSwitch = new SwitchRow(), gpuSwitch = new SwitchRow(), memorySwitch = new SwitchRow();
    private readonly SwitchRow networkSwitch = new SwitchRow(), temperatureSwitch = new SwitchRow(), chartSwitch = new SwitchRow();
    private readonly RadioButton light = new RadioButton(), dark = new RadioButton(), system = new RadioButton();
    private readonly GlyphButton dismiss = new GlyphButton();
    private readonly Label status = new Label();
    private readonly Button save = new Button(), cancel = new Button(), quit = new Button(), barMenu = new Button();
    private Palette colors;
    private string gpuListKey = "";
    private string formError, lastMessage;
    private HardwareReading lastReading;

    public SettingsForm(Screen screen, AppSettings current, HardwareReading reading, string message, Action<AppSettings> applySettings, Action exit, ContextMenuStrip monitorMenu)
    {
        original = current.Copy();
        apply = applySettings;
        Text = "SideStrip 设置";
        AccessibleName = Text;
        FormBorderStyle = FormBorderStyle.None;
        AutoScaleMode = AutoScaleMode.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = true;
        Bounds = new Rectangle(screen.WorkingArea.Left + 30, screen.WorkingArea.Top + 60, 600, 600);
        scale = Native.GetDpiForWindow(Handle) / 96f;
        AutoScroll = true;
        AutoScrollMinSize = new Size(P(600), P(608));
        Size = new Size(Math.Min(P(600), screen.WorkingArea.Width - P(24)), Math.Min(P(608), screen.WorkingArea.Height - P(24)));
        Location = new Point(screen.WorkingArea.Left + (screen.WorkingArea.Width - Width) / 2,
            screen.WorkingArea.Top + Math.Max(P(12), (screen.WorkingArea.Height - Height) / 2));
        bodyFont = new Font("Microsoft YaHei UI", 13 * scale, FontStyle.Regular, GraphicsUnit.Pixel);
        smallFont = new Font("Microsoft YaHei UI", 11 * scale, FontStyle.Regular, GraphicsUnit.Pixel);
        titleFont = new Font("Microsoft YaHei UI", 23 * scale, FontStyle.Bold, GraphicsUnit.Pixel);
        Font = bodyFont;
        colors = Palette.For(current.Theme);
        DoubleBuffered = true;
        int round = 2;
        Native.DwmSetWindowAttribute(Handle, 33, ref round, sizeof(int));

        var heading = AddLabel("偏好设置", 36, 30, 500, 36, titleFont);
        AddLabel("SideStrip · 自定义副屏监控栏", 37, 71, 470, 21, smallFont);
        heading.MouseDown += DragWindow;
        dismiss.SetBounds(P(544), P(28), P(30), P(30));
        dismiss.AccessibleName = "关闭设置，不保存更改";
        dismiss.Click += delegate { Close(); };
        Controls.Add(dismiss);

        AddLabel("外观", 36, 122, 110, 25, bodyFont);
        var themeButtons = new[] { light, dark, system };
        string[] labels = { "浅色", "深色", "跟随系统" };
        string[] themes = { "Light", "Dark", "System" };
        for (int i = 0; i < 3; i++)
        {
            var button = themeButtons[i];
            button.Text = labels[i]; button.Tag = themes[i];
            button.Appearance = Appearance.Button;
            button.TextAlign = ContentAlignment.MiddleCenter;
            button.FlatStyle = FlatStyle.Flat;
            button.FlatAppearance.BorderSize = 0;
            button.SetBounds(P(164 + i * 133), P(116), P(129), P(34));
            using (var path = Ui.Round(new RectangleF(0, 0, button.Width, button.Height), P(7))) button.Region = new Region(path);
            button.Checked = themes[i] == current.Theme;
            button.AccessibleName = labels[i] + "外观";
            Controls.Add(button);
        }
        AddLabel("显示器", 36, 171, 110, 24, bodyFont);
        ConfigureCombo(monitor, 164, 165, 395);
        foreach (var item in Screen.AllScreens)
        {
            string caption = item.DeviceName.Replace(@"\\.\DISPLAY", "显示器 ") + (item.Primary ? " · 主屏" : " · 副屏");
            monitor.Items.Add(new Choice(item.DeviceName, caption));
        }
        SelectChoice(monitor, current.MonitorId);
        AddLabel("刷新间隔", 36, 216, 110, 24, bodyFont);
        ConfigureCombo(interval, 164, 210, 395);
        interval.Items.AddRange(new object[] { new Choice("500", "0.5 秒 · 更及时"), new Choice("1000", "1 秒 · 均衡"),
            new Choice("2000", "2 秒 · 更省资源"), new Choice("5000", "5 秒 · 低频刷新") });
        SelectChoice(interval, current.IntervalMs.ToString());

        AddLabel("监控指标", 36, 277, 400, 26, bodyFont);
        ConfigureSwitch(cpuSwitch, "CPU 使用率", 36, 316, current.ShowCpu);
        ConfigureSwitch(gpuSwitch, "GPU 使用率", 318, 316, current.ShowGpu);
        ConfigureSwitch(memorySwitch, "内存", 36, 356, current.ShowMemory);
        ConfigureSwitch(networkSwitch, "网络速率", 318, 356, current.ShowNetwork);
        ConfigureSwitch(temperatureSwitch, "CPU / GPU 温度", 36, 396, current.ShowTemperature);
        ConfigureSwitch(chartSwitch, "CPU / GPU 趋势", 318, 396, current.ShowCharts);
        AddLabel("监控显卡", 36, 449, 110, 25, bodyFont);
        ConfigureCombo(gpu, 164, 442, 395);
        gpu.Items.Add(new Choice(current.GpuId, "正在读取显卡…"));
        gpu.SelectedIndex = 0;
        gpu.Enabled = false;

        status.SetBounds(P(36), P(489), P(522), P(54));
        status.Font = smallFont;
        status.AutoEllipsis = true;
        status.AccessibleName = "传感器读取状态";
        Controls.Add(status);
        ConfigureButton(quit, "退出 SideStrip", 34, 560, 125);
        ConfigureButton(barMenu, "横条菜单", 169, 560, 112);
        ConfigureButton(cancel, "取消", 361, 560, 82);
        ConfigureButton(save, "保存设置", 455, 560, 104);
        quit.Click += delegate { exit(); };
        barMenu.Click += delegate { monitorMenu.Show(barMenu, new Point(0, barMenu.Height)); };
        cancel.Click += delegate { Close(); };
        save.Click += Save;
        CancelButton = cancel;
        AcceptButton = save;
        foreach (var button in themeButtons)
            button.CheckedChanged += delegate { ApplyPalette(); ClearError(); };
        foreach (var toggle in new[] { cpuSwitch, gpuSwitch, memorySwitch, networkSwitch, temperatureSwitch, chartSwitch })
            toggle.CheckedChanged += delegate { ClearError(); };
        foreach (var combo in new[] { monitor, interval, gpu }) combo.SelectionChangeCommitted += delegate { ClearError(); };
        ApplyPalette();
        UpdateReading(reading, message);
    }

    private int P(float value) { return (int)Math.Round(value * scale); }
    private Label AddLabel(string text, int x, int y, int w, int h, Font font)
    {
        var control = new Label { Text = text, Font = font, AutoEllipsis = true };
        control.SetBounds(P(x), P(y), P(w), P(h));
        Controls.Add(control);
        return control;
    }
    private void ConfigureCombo(ThemedComboBox control, int x, int y, int w)
    {
        control.DropDownStyle = ComboBoxStyle.DropDownList;
        control.FlatStyle = FlatStyle.Flat;
        control.Font = bodyFont;
        control.ScaleFactor = scale;
        control.ItemHeight = P(25);
        control.SetBounds(P(x), P(y), P(w), P(32));
        using (var path = Ui.Round(new RectangleF(0, 0, control.Width, control.Height), P(7))) control.Region = new Region(path);
        Controls.Add(control);
    }
    private void ConfigureSwitch(SwitchRow control, string text, int x, int y, bool selected)
    {
        control.Text = control.AccessibleName = text;
        control.Font = bodyFont;
        control.Checked = selected;
        control.ScaleFactor = scale;
        control.SetBounds(P(x), P(y), P(240), P(31));
        Controls.Add(control);
    }
    private void ConfigureButton(Button control, string text, int x, int y, int w)
    {
        control.Text = text;
        control.FlatStyle = FlatStyle.Flat;
        control.FlatAppearance.BorderSize = 0;
        control.Cursor = Cursors.Hand;
        control.SetBounds(P(x), P(y), P(w), P(32));
        using (var path = Ui.Round(new RectangleF(0, 0, control.Width, control.Height), P(7))) control.Region = new Region(path);
        Controls.Add(control);
    }
    private static void SelectChoice(ComboBox box, string key)
    {
        for (int i = 0; i < box.Items.Count; i++)
            if (((Choice)box.Items[i]).Key == key) { box.SelectedIndex = i; return; }
    }
    private string ThemeChoice { get { return dark.Checked ? "Dark" : system.Checked ? "System" : "Light"; } }

    private void ApplyPalette()
    {
        colors = Palette.For(ThemeChoice);
        BackColor = colors.Background;
        ForeColor = colors.Ink;
        foreach (Control control in Controls)
        {
            control.BackColor = colors.Background;
            control.ForeColor = colors.Ink;
            var combo = control as ThemedComboBox;
            if (combo != null) { combo.BackColor = colors.Surface; combo.Colors = colors; }
            var toggle = control as SwitchRow;
            if (toggle != null) toggle.Colors = colors;
            var radio = control as RadioButton;
            if (radio != null) { radio.BackColor = radio.Checked ? colors.Selected : colors.Hover; radio.ForeColor = radio.Checked ? colors.Accent : colors.Muted; }
            if (control is Label && control.Font == smallFont) control.ForeColor = colors.Muted;
            control.Invalidate();
        }
        dismiss.Colors = colors;
        save.BackColor = colors.Accent;
        save.ForeColor = colors.Dark ? Color.FromArgb(20, 30, 42) : Color.White;
        cancel.BackColor = colors.Hover;
        quit.ForeColor = colors.Muted;
        barMenu.ForeColor = colors.Muted;
        if (formError != null) status.ForeColor = colors.Warning;
        Invalidate();
    }

    public void UpdateReading(HardwareReading reading, string message)
    {
        lastReading = reading;
        lastMessage = message;
        if (reading != null && reading.GpuIds != null && reading.GpuIds.Length != 0)
        {
            string key = string.Join("|", reading.GpuIds);
            if (key != gpuListKey)
            {
                string desired = gpu.Enabled && gpu.SelectedItem != null ? ((Choice)gpu.SelectedItem).Key : original.GpuId;
                if (string.IsNullOrEmpty(desired)) desired = reading.ActiveGpuId;
                gpu.Items.Clear();
                for (int i = 0; i < reading.GpuIds.Length; i++) gpu.Items.Add(new Choice(reading.GpuIds[i], reading.GpuNames[i]));
                SelectChoice(gpu, desired);
                if (gpu.SelectedIndex < 0) SelectChoice(gpu, reading.ActiveGpuId);
                gpu.Enabled = true;
                gpuListKey = key;
            }
        }
        if (formError != null) { status.Text = formError; status.ForeColor = colors.Warning; return; }
        status.ForeColor = colors.Muted;
        if (!string.IsNullOrEmpty(message)) status.Text = message;
        else if (reading == null) status.Text = "正在读取硬件。监控栏保持可用，设置将在保存后生效。";
        else status.Text = "CPU 温度：" + (reading.CpuTemperature.HasValue ? reading.CpuTemperature.Value.ToString("0") + " °C" :
            (!cpuSwitch.Checked || !temperatureSwitch.Checked ? "未启用" : "当前会话未读取到有效温度")) +
            "\nGPU：" + (string.IsNullOrEmpty(reading.ActiveGpuName) ? reading.GpuStatus : reading.ActiveGpuName +
                (reading.GpuLoad.HasValue ? (reading.GpuStatus.StartsWith("D3D", StringComparison.Ordinal) ? " · 最忙引擎" : " · 核心使用率") : " · 负载不可读"));
    }

    private void ShowError(string message) { formError = message; status.Text = message; status.ForeColor = colors.Warning; }
    private void ClearError() { formError = null; UpdateReading(lastReading, lastMessage); }

    private void Save(object sender, EventArgs e)
    {
        ClearError();
        var next = original.Copy();
        next.Theme = ThemeChoice;
        next.IntervalMs = int.Parse(((Choice)interval.SelectedItem).Key);
        if (monitor.SelectedItem == null) { ShowError("请选择一块已连接的显示器。"); return; }
        next.MonitorId = ((Choice)monitor.SelectedItem).Key;
        if (gpu.Enabled && gpu.SelectedItem != null) next.GpuId = ((Choice)gpu.SelectedItem).Key;
        next.ShowCpu = cpuSwitch.Checked; next.ShowGpu = gpuSwitch.Checked;
        next.ShowMemory = memorySwitch.Checked; next.ShowNetwork = networkSwitch.Checked;
        next.ShowTemperature = temperatureSwitch.Checked; next.ShowCharts = chartSwitch.Checked;
        try { next.Validate(); }
        catch (ArgumentException error) { ShowError(error.Message); return; }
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
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Y < P(100)) DragWindow(this, e); }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using (var pen = new Pen(colors.Line))
        {
            e.Graphics.TranslateTransform(AutoScrollPosition.X, AutoScrollPosition.Y);
            e.Graphics.DrawLine(pen, P(36), P(258), P(559), P(258));
            e.Graphics.DrawLine(pen, P(36), P(548), P(559), P(548));
        }
    }
    protected override void WndProc(ref Message message)
    {
        if (message.Msg == 0x1A && colors != null && system.Checked) ApplyPalette();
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
