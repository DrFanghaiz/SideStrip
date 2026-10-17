using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            if (!Native.SetProcessDpiAwarenessContext(new IntPtr(-4)))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "无法启用每显示器 DPI 感知。");
            bool created;
            using (var instance = new Mutex(true, @"Local\SideStrip.PerformanceBar", out created))
            {
                if (!created)
                {
                    var running = Native.FindWindow(null, "SideStrip — 副屏性能监控");
                    if (running != IntPtr.Zero)
                        Native.PostMessage(running, Native.RegisterWindowMessage("SideStrip.ShowSettings"), IntPtr.Zero, IntPtr.Zero);
                    return 0;
                }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
                var settings = AppSettings.Load();
                var screen = string.IsNullOrEmpty(settings.MonitorId)
                    ? Screen.AllScreens.FirstOrDefault(s => !s.Primary)
                    : Screen.AllScreens.FirstOrDefault(s => s.DeviceName == settings.MonitorId);
                if (screen == null)
                    throw new InvalidOperationException("未检测到所选副屏。请连接副屏并使用扩展显示模式。设置文件：" + AppSettings.FilePath);
                settings.MonitorId = screen.DeviceName;
                using (var bar = new MonitorBar(screen, settings, args.Contains("--settings"))) Application.Run(bar);
            }
            return 0;
        }
        catch (Exception error)
        {
            // Application boundary: display the failure instead of leaving a silent background process.
            MessageBox.Show(error.ToString(), "SideStrip 启动或运行失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }
}

internal sealed class Samples
{
    private ulong idle, kernel, user;
    private long lastTick;
    private Dictionary<string, long[]> network = new Dictionary<string, long[]>();
    public double Cpu, UsedGiB, TotalGiB, Download, Upload;
    public bool Ready;
    public string NetworkLabel = "等待采样";

    public Samples() { Read(); }

    public void Read()
    {
        ulong nextIdle, nextKernel, nextUser;
        if (!Native.GetSystemTimes(out nextIdle, out nextKernel, out nextUser))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "CPU 采样失败。");
        long now = Stopwatch.GetTimestamp();
        bool cpuReady = lastTick != 0;
        if (lastTick != 0)
        {
            ulong total = (nextKernel - kernel) + (nextUser - user);
            cpuReady = total != 0;
            if (cpuReady) Cpu = 100.0 * (total - (nextIdle - idle)) / total;
        }
        idle = nextIdle; kernel = nextKernel; user = nextUser;
        var memory = new Native.MemoryStatus();
        memory.Length = (uint)Marshal.SizeOf(memory);
        if (!Native.GlobalMemoryStatusEx(ref memory))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "内存采样失败。");
        TotalGiB = memory.TotalPhysical / 1073741824.0;
        UsedGiB = (memory.TotalPhysical - memory.AvailablePhysical) / 1073741824.0;

        long received = 0, sent = 0;
        var next = new Dictionary<string, long[]>();
        foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (adapter.OperationalStatus != OperationalStatus.Up ||
                (adapter.NetworkInterfaceType != NetworkInterfaceType.Ethernet &&
                 adapter.NetworkInterfaceType != NetworkInterfaceType.Wireless80211)) continue;
            var stats = adapter.GetIPStatistics();
            long[] previous;
            if (network.TryGetValue(adapter.Id, out previous))
            {
                // A reconnected adapter can reset its cumulative counters; start a new interval.
                if (stats.BytesReceived >= previous[0]) received += stats.BytesReceived - previous[0];
                if (stats.BytesSent >= previous[1]) sent += stats.BytesSent - previous[1];
            }
            next.Add(adapter.Id, new long[] { stats.BytesReceived, stats.BytesSent });
        }
        if (lastTick != 0)
        {
            double seconds = (now - lastTick) / (double)Stopwatch.Frequency;
            Download = received / seconds;
            Upload = sent / seconds;
            Ready = cpuReady;
        }
        NetworkLabel = next.Count == 0 ? "网卡未连接" : (next.Count == 1 ? "活动网卡" : "活动网卡合计");
        network = next;
        lastTick = now;
    }

    public static string Rate(double bytes)
    {
        if (bytes >= 1048576) return (bytes / 1048576).ToString("0.0", CultureInfo.InvariantCulture) + " MiB/s";
        return (bytes / 1024).ToString("0.0", CultureInfo.InvariantCulture) + " KiB/s";
    }
}

internal sealed class MonitorBar : Form
{
    private readonly uint callback = Native.RegisterWindowMessage("SideStrip.AppBar.Callback");
    private readonly uint taskbarCreated = Native.RegisterWindowMessage("TaskbarCreated");
    private readonly uint showSettingsMessage = Native.RegisterWindowMessage("SideStrip.ShowSettings");
    private readonly BackgroundWorker worker = new BackgroundWorker { WorkerSupportsCancellation = true, WorkerReportsProgress = true };
    private readonly AutoResetEvent wake = new AutoResetEvent(false);
    private Work requestedWork;
    private readonly Queue<double> cpuHistory = new Queue<double>(), gpuHistory = new Queue<double>();
    private readonly GlyphButton preferences = new GlyphButton { SettingsGlyph = true }, exit = new GlyphButton();
    private readonly ToolTip tip = new ToolTip();
    private readonly NotifyIcon tray = new NotifyIcon();
    private readonly ContextMenuStrip trayMenu = new ContextMenuStrip();
    private readonly ToolStripMenuItem visibilityItem = new ToolStripMenuItem("隐藏监控栏");
    private readonly Icon trayIcon;
    private readonly Font label = new Font("Microsoft YaHei UI", 10, FontStyle.Regular, GraphicsUnit.Pixel);
    private readonly Font value = new Font("Segoe UI", 21, FontStyle.Regular, GraphicsUnit.Pixel);
    private readonly Font networkValue = new Font("Segoe UI", 15, FontStyle.Regular, GraphicsUnit.Pixel);
    private readonly Font small = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Regular, GraphicsUnit.Pixel);
    private readonly Font brand = new Font("Segoe UI", 12, FontStyle.Bold, GraphicsUnit.Pixel);
    private AppSettings settings;
    private Palette colors;
    private SettingsForm settingsForm;
    private Reading reading;
    private Samples systemSamples; // Owned only by the persistent sampling worker.
    private HardwareSensors hardware; // Created, read and disposed on the same sampling thread.
    private string hardwareKey;
    private string samplingError;
    private int revision, retryRevision;
    private bool registered, positioning, fullscreen, barHidden, closingRequested, resourcesDisposed;
    private readonly bool openSettingsOnStart;
    private float scale = 1;

    public MonitorBar(Screen screen, AppSettings initial, bool openSettings)
    {
        settings = initial.Copy();
        openSettingsOnStart = openSettings;
        colors = Palette.For(settings.Theme);
        Text = "SideStrip — 副屏性能监控";
        AccessibleName = "SideStrip 副屏性能监控";
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        ShowInTaskbar = false;
        DoubleBuffered = true;
        Bounds = new Rectangle(screen.Bounds.Left, screen.Bounds.Top, screen.Bounds.Width, 72);
        preferences.AccessibleName = "打开 SideStrip 设置";
        exit.AccessibleName = "退出监控并恢复屏幕空间";
        preferences.TabIndex = 0; exit.TabIndex = 1;
        preferences.Click += delegate { OpenSettings(); };
        exit.Click += delegate { Close(); };
        tip.SetToolTip(preferences, "偏好设置");
        tip.SetToolTip(exit, "退出 SideStrip · 恢复屏幕空间");
        Controls.Add(preferences); Controls.Add(exit);
        trayIcon = CreateTrayIcon();
        tray.Icon = trayIcon;
        tray.Text = "SideStrip · 副屏性能监控";
        trayMenu.Items.Add("偏好设置…", null, delegate { OpenSettings(); });
        visibilityItem.Click += delegate { ToggleVisibility(); };
        trayMenu.Items.Add(visibilityItem);
        trayMenu.Items.Add(new ToolStripSeparator());
        trayMenu.Items.Add("退出 SideStrip", null, delegate { Close(); });
        tray.ContextMenuStrip = trayMenu;
        tray.DoubleClick += delegate { OpenSettings(); };
        worker.DoWork += Collect;
        worker.ProgressChanged += Sampled;
        worker.RunWorkerCompleted += Collected;
        UpdateColors();
    }

    protected override bool ShowWithoutActivation { get { return true; } }
    protected override CreateParams CreateParams
    {
        get { var p = base.CreateParams; p.ExStyle |= 0x80; return p; }
    }
    private Native.AppBarData Data()
    {
        return new Native.AppBarData { Size = Marshal.SizeOf(typeof(Native.AppBarData)), Window = Handle, Callback = callback, Edge = 1 };
    }
    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (!registered && !barHidden) Register();
        tray.Visible = true;
        BeginSample();
        if (openSettingsOnStart) BeginInvoke((Action)OpenSettings);
    }
    private void Register()
    {
        var data = Data();
        if (Native.SHAppBarMessage(0, ref data) == UIntPtr.Zero)
            throw new InvalidOperationException("Windows 拒绝注册顶部停靠栏。请在普通交互桌面会话中启动 SideStrip。");
        registered = true;
        PositionBar();
    }
    private void PositionBar()
    {
        if (!registered || positioning) return;
        var screen = Screen.AllScreens.FirstOrDefault(s => s.DeviceName == settings.MonitorId);
        if (screen == null) { Close(); return; }
        positioning = true;
        try
        {
            scale = Native.GetDpiForWindow(Handle) / 96f;
            int height = (int)Math.Round(72 * scale);
            var data = Data();
            data.Bounds = new Native.Rect { Left = screen.Bounds.Left, Top = screen.Bounds.Top, Right = screen.Bounds.Right, Bottom = screen.Bounds.Top + height };
            Native.SHAppBarMessage(2, ref data);
            data.Bounds.Bottom = data.Bounds.Top + height;
            Native.SHAppBarMessage(3, ref data);
            var r = data.Bounds;
            if (!Native.SetWindowPos(Handle, new IntPtr(fullscreen ? -2 : -1), r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top, 0x10))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "无法定位顶部停靠栏。");
            preferences.SetBounds(ClientSize.Width - P(76), P(21), P(30), P(30));
            exit.SetBounds(ClientSize.Width - P(40), P(21), P(30), P(30));
            Invalidate();
        }
        finally { positioning = false; }
    }
    private void Unregister()
    {
        if (!registered) return;
        registered = false;
        var data = Data();
        Native.SHAppBarMessage(1, ref data);
    }
    private void ToggleVisibility()
    {
        if (barHidden)
        {
            barHidden = false;
            Show();
            if (!registered) Register();
            BeginSample();
            visibilityItem.Text = "隐藏监控栏";
        }
        else
        {
            barHidden = true;
            Unregister();
            Hide();
            BeginSample();
            visibilityItem.Text = "显示监控栏";
        }
        if (settingsForm != null) settingsForm.UpdateReading(reading == null ? null : reading.Hardware, StatusMessage());
    }
    public void OpenSettings()
    {
        if (closingRequested) return;
        if (settingsForm != null && !settingsForm.IsDisposed) { settingsForm.Activate(); return; }
        var screen = Screen.AllScreens.First(s => s.DeviceName == settings.MonitorId);
        settingsForm = new SettingsForm(screen, settings, reading == null ? null : reading.Hardware, StatusMessage(), ApplySettings, delegate { Close(); }, trayMenu);
        settingsForm.FormClosed += delegate { settingsForm = null; };
        settingsForm.Show();
        settingsForm.Activate();
    }
    private string StatusMessage()
    {
        if (samplingError != null) return "采集已暂停：" + samplingError + "\n保存设置后可重试。";
        return barHidden ? "横条已隐藏，采样已暂停。可从托盘菜单重新显示。" : null;
    }
    private void ApplySettings(AppSettings next)
    {
        next.Validate();
        var target = Screen.AllScreens.FirstOrDefault(s => s.DeviceName == next.MonitorId);
        if (target == null) throw new InvalidOperationException("所选显示器已断开，请重新选择。");
        next.Save();
        bool monitorChanged = settings.MonitorId != next.MonitorId;
        if (monitorChanged) Unregister();
        if (samplingError != null) retryRevision++;
        samplingError = null;
        settings = next.Copy();
        revision++;
        reading = null;
        cpuHistory.Clear(); gpuHistory.Clear();
        UpdateColors();
        if (monitorChanged)
        {
            Bounds = new Rectangle(target.Bounds.Left, target.Bounds.Top, target.Bounds.Width, P(72));
            if (!barHidden) Register();
        }
        else PositionBar();
        BeginSample();
        Invalidate();
    }
    private void UpdateColors()
    {
        colors = Palette.For(settings.Theme);
        BackColor = colors.Background;
        ForeColor = colors.Ink;
        preferences.Colors = exit.Colors = colors;
        preferences.BackColor = exit.BackColor = colors.Background;
        preferences.Invalidate(); exit.Invalidate();
        Invalidate();
    }
    private void BeginSample()
    {
        if (closingRequested || samplingError != null) return;
        Interlocked.Exchange(ref requestedWork, new Work { Settings = settings.Copy(), Revision = revision, Retry = retryRevision, Hidden = barHidden });
        if (worker.IsBusy) wake.Set();
        else worker.RunWorkerAsync();
    }
    private void Collect(object sender, DoWorkEventArgs e)
    {
        try
        {
            while (!worker.CancellationPending)
            {
                var work = Interlocked.CompareExchange(ref requestedWork, null, null);
                if (work.Hidden) { systemSamples = null; wake.WaitOne(); continue; }
                var sample = ReadCycle(work);
                if (worker.CancellationPending) break;
                worker.ReportProgress(0, sample);
                wake.WaitOne(work.Settings.IntervalMs);
            }
        }
        finally
        {
            if (hardware != null) hardware.Dispose();
            hardware = null;
            hardwareKey = null;
            systemSamples = null;
        }
    }
    private Reading ReadCycle(Work work)
    {
        var options = work.Settings;
        bool cpuTemperature = options.ShowCpu && options.ShowTemperature;
        string key = cpuTemperature + "|" + options.ShowGpu + "|" + options.GpuId + "|" + work.Retry;
        if (key != hardwareKey)
        {
            if (hardware != null) { hardware.Dispose(); hardware = null; }
            if (cpuTemperature || options.ShowGpu) hardware = new HardwareSensors(cpuTemperature, options.ShowGpu, options.GpuId);
            hardwareKey = key;
        }
        if (systemSamples == null) systemSamples = new Samples();
        else systemSamples.Read();
        var device = hardware == null ? new HardwareReading { CpuTemperatureStatus = "未启用", GpuStatus = "未启用", GpuIds = new string[0], GpuNames = new string[0] } : hardware.Read();
        return new Reading { Revision = work.Revision, Cpu = systemSamples.Cpu, Ready = systemSamples.Ready,
            UsedGiB = systemSamples.UsedGiB, TotalGiB = systemSamples.TotalGiB, Download = systemSamples.Download,
            Upload = systemSamples.Upload, NetworkLabel = systemSamples.NetworkLabel, Hardware = device };
    }
    private void Collected(object sender, RunWorkerCompletedEventArgs e)
    {
        if (closingRequested) { if (!IsDisposed) Close(); return; }
        if (e.Error != null)
        {
            reading = null;
            samplingError = e.Error.GetBaseException().Message;
        }
        if (settingsForm != null) settingsForm.UpdateReading(null, StatusMessage());
        if (!barHidden) Invalidate();
    }
    private void Sampled(object sender, ProgressChangedEventArgs e)
    {
        if (closingRequested) return;
        var sample = (Reading)e.UserState;
        if (sample.Revision != revision) return;
            reading = sample;
            if (sample.Ready) Push(cpuHistory, sample.Cpu);
            if (sample.Hardware.GpuLoad.HasValue) Push(gpuHistory, sample.Hardware.GpuLoad.Value);
            string cpuText = sample.Ready ? sample.Cpu.ToString("0") + "%" : "等待采样";
            AccessibleDescription = string.Format(CultureInfo.InvariantCulture, "CPU {0}；内存 {1:0.0}/{2:0.0} GiB；GPU {3}；下载 {4}；上传 {5}。",
                cpuText, sample.UsedGiB, sample.TotalGiB, sample.Hardware.GpuLoad.HasValue ? sample.Hardware.GpuLoad.Value.ToString("0") + "%" : "不可用",
                sample.Ready ? Samples.Rate(sample.Download) : "等待采样", sample.Ready ? Samples.Rate(sample.Upload) : "等待采样");
            tray.Text = "SideStrip · CPU " + cpuText + " · 内存 " + sample.UsedGiB.ToString("0.0") + " GiB";
        if (settingsForm != null) settingsForm.UpdateReading(reading == null ? null : reading.Hardware, StatusMessage());
        if (!barHidden) Invalidate();
    }
    private static void Push(Queue<double> queue, double value)
    {
        queue.Enqueue(value);
        if (queue.Count > 60) queue.Dequeue();
    }
    protected override void WndProc(ref Message message)
    {
        if (message.Msg == showSettingsMessage) OpenSettings();
        else if (message.Msg == callback)
        {
            if (message.WParam.ToInt32() == 1) PositionBar();
            if (message.WParam.ToInt32() == 2)
            {
                fullscreen = message.LParam != IntPtr.Zero;
                Native.SetWindowPos(Handle, new IntPtr(fullscreen ? 1 : -1), 0, 0, 0, 0, 0x13);
            }
        }
        else if (message.Msg == taskbarCreated && registered) { registered = false; Register(); }
        else if ((message.Msg == 0x7E || message.Msg == 0x2E0) && registered) BeginInvoke((Action)PositionBar);
        else if (message.Msg == 0x1A && settings != null && settings.Theme == "System") UpdateColors();
        else if (message.Msg == 0x6 && registered) { var data = Data(); Native.SHAppBarMessage(6, ref data); }
        else if (message.Msg == 0x47 && registered) { var data = Data(); Native.SHAppBarMessage(9, ref data); }
        base.WndProc(ref message);
    }
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        closingRequested = true;
        worker.CancelAsync();
        wake.Set();
        Unregister();
        tray.Visible = false;
        if (settingsForm != null) settingsForm.Close();
        if (worker.IsBusy && e.CloseReason != CloseReason.WindowsShutDown)
        {
            e.Cancel = true;
            Hide(); // The work area is already restored; finish the current sensor read before disposing it.
        }
        base.OnFormClosing(e);
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing && !resourcesDisposed)
        {
            resourcesDisposed = true;
            closingRequested = true;
            Unregister();
            worker.CancelAsync();
            wake.Set();
            if (!worker.IsBusy) { worker.Dispose(); wake.Dispose(); }
            tray.Dispose(); trayMenu.Dispose(); trayIcon.Dispose(); tip.Dispose();
            label.Dispose(); value.Dispose(); networkValue.Dispose(); small.Dispose(); brand.Dispose();
        }
        base.Dispose(disposing);
    }
    private int P(float logical) { return (int)Math.Round(logical * scale); }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.ScaleTransform(scale, scale);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        float width = ClientSize.Width / scale;
        bool compact = width < 660;
        float start = compact ? 48 : 118;
        Ui.Pulse(g, colors.Accent, 17, 21, 0.8f);
        if (!compact)
        {
            Ui.Text(g, "SideStrip", brand, colors.Ink, new RectangleF(47, 21, 66, 20));
            Ui.Text(g, samplingError == null ? "实时监控" : "采集暂停", small, samplingError == null ? colors.Muted : colors.Warning, new RectangleF(18, 48, 96, 16));
        }
        int count = (settings.ShowCpu ? 1 : 0) + (settings.ShowGpu ? 1 : 0) + (settings.ShowMemory ? 1 : 0) + (settings.ShowNetwork ? 1 : 0);
        float segment = (width - start - 88) / count;
        float x = start;
        if (settings.ShowCpu)
        {
            string detail = settings.ShowTemperature ? Temperature(reading == null ? null : reading.Hardware.CpuTemperature) : "处理器使用率";
            Metric(g, x, segment, "CPU", reading != null && reading.Ready ? reading.Cpu.ToString("0") + "%" : "—", detail, cpuHistory);
            x += segment;
        }
        if (settings.ShowGpu)
        {
            string number = reading != null && reading.Hardware.GpuLoad.HasValue ? reading.Hardware.GpuLoad.Value.ToString("0") + "%" : "—";
            string detail = settings.ShowTemperature ? Temperature(reading == null ? null : reading.Hardware.GpuTemperature) : "图形处理器";
            Metric(g, x, segment, "GPU", number, detail, gpuHistory);
            x += segment;
        }
        if (settings.ShowMemory)
        {
            string number = reading == null ? "—" : reading.UsedGiB.ToString("0.0") + " GiB";
            string detail = reading == null ? "正在读取" : (reading.UsedGiB / reading.TotalGiB * 100).ToString("0") + "% · 共 " + reading.TotalGiB.ToString("0.0") + " GiB";
            Metric(g, x, segment, "内存", number, detail, null);
            x += segment;
        }
        if (settings.ShowNetwork)
        {
            Divider(g, x);
            Ui.Text(g, "网络", label, colors.Muted, new RectangleF(x + 14, 9, segment - 20, 16));
            Arrow(g, x + 17, 33, true);
            Arrow(g, x + 17, 55, false);
            Ui.Text(g, reading != null && reading.Ready ? Samples.Rate(reading.Download) : "—", networkValue, colors.Ink, new RectangleF(x + 30, 25, segment - 35, 23));
            Ui.Text(g, reading != null && reading.Ready ? Samples.Rate(reading.Upload) : "—", networkValue, colors.Muted, new RectangleF(x + 30, 47, segment - 35, 23));
        }
        using (var pen = new Pen(colors.Line, 1 / scale)) g.DrawLine(pen, 0, 72 - 1 / scale, width, 72 - 1 / scale);
    }
    private static string Temperature(float? temperature)
    {
        return temperature.HasValue ? temperature.Value.ToString("0") + " °C" : "温度 —";
    }
    private void Metric(Graphics g, float x, float width, string title, string number, string detail, Queue<double> history)
    {
        Divider(g, x);
        Ui.Text(g, title, label, colors.Muted, new RectangleF(x + 14, 9, width - 20, 17));
        Ui.Text(g, number, value, colors.Ink, new RectangleF(x + 14, 25, width - 20, 28));
        Ui.Text(g, detail, small, colors.Muted, new RectangleF(x + 14, 53, width - 20, 16));
        if (history == null || !settings.ShowCharts || history.Count < 2 || width < 145) return;
        var data = history.ToArray();
        float graphWidth = Math.Min(74, width - 87), graphX = x + width - graphWidth - 10;
        var points = new PointF[data.Length];
        for (int i = 0; i < data.Length; i++) points[i] = new PointF(graphX + i * graphWidth / (data.Length - 1), 44 - (float)data[i] * 0.19f);
        using (var pen = new Pen(colors.Accent, 1.25f)) g.DrawLines(pen, points);
    }
    private void Divider(Graphics g, float x)
    {
        using (var pen = new Pen(colors.Line, 1 / scale)) g.DrawLine(pen, x, 17, x, 55);
    }
    private void Arrow(Graphics g, float x, float y, bool down)
    {
        float sign = down ? 1 : -1;
        using (var pen = new Pen(colors.Muted, 1.2f))
        {
            g.DrawLine(pen, x, y - 4 * sign, x, y + 4 * sign);
            g.DrawLine(pen, x - 3, y + sign, x, y + 4 * sign);
            g.DrawLine(pen, x + 3, y + sign, x, y + 4 * sign);
        }
    }
    private static Icon CreateTrayIcon()
    {
        using (var bitmap = new Bitmap(32, 32))
        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = Ui.Round(new RectangleF(0, 0, 31, 31), 8))
            using (var brush = new SolidBrush(Color.FromArgb(0, 100, 205))) g.FillPath(brush, path);
            Ui.Pulse(g, Color.White, 5, 5, 0.85f);
            IntPtr handle = bitmap.GetHicon();
            try { using (var borrowed = Icon.FromHandle(handle)) return (Icon)borrowed.Clone(); }
            finally { Native.DestroyIcon(handle); }
        }
    }
    private sealed class Work { public AppSettings Settings; public int Revision, Retry; public bool Hidden; }
    private sealed class Reading
    {
        public int Revision;
        public bool Ready;
        public double Cpu, UsedGiB, TotalGiB, Download, Upload;
        public string NetworkLabel;
        public HardwareReading Hardware;
    }
}
