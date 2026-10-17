# SideStrip 原型验证记录

日期：2026-10-14，UTC+08:00。构建与测量均在用户当前 Windows 11 电脑上进行。

## 验收结果

| 项目 | 实测结果 |
| --- | --- |
| 副屏顶部预留 | 副屏物理分辨率 1200×1920，150% 缩放；横条占 108 像素，工作区顶部由 0 变为 108 |
| 主屏不受影响 | 工作区始终为 `(0,0)–(3840,2100)` |
| 浏览器最大化自动避让 | 独立 Edge 测试窗口最大化后，可见边框为 `(-1200,108)–(0,1920)`，与横条底边相接 |
| 持续可见 | 约 29.28 秒内逐秒取 30 次快照，每次横条中线 5 个检查点均命中 SideStrip；30/30 次浏览器均最大化且无顶边重叠 |
| 退出恢复 | 点击 × 后监控栏消失，副屏工作区恢复 `(-1200,0)–(0,1920)`；浏览器仍最大化，可见顶边自动恢复为 0 |
| 界面目检 | 实际监控栏截图 1200×108；当前 DPI 下文字、四组指标与退出按钮无截断和重叠 |

浏览器最大化与点击 × 由用户手动完成，窗口几何、遮挡采样和退出结果由工具只读核实。电脑操作工具因无法可靠识别本地测试页 URL 而停止，未将该工具调用算作成功。

使用 DWM 的可见边框进行判定：原始最大化窗口矩形包含不可见的调整边框，顶部可比可见边框小 11 像素，这不是遮挡。

## 自身资源占用

测量对象：`SideStrip.exe`，进程 ID 24640；所有采集与绘图都在该进程内，没有另起常驻采集器。

条件：预热后的常驻运行、每秒一次采样和绘制；CPU 共 12 个逻辑处理器。测量期间浏览器验证窗口已启动。以下结果是当前设备的一次短时测量，不能代表所有设备或长期稳定性。

| 指标 | 结果 |
| --- | ---: |
| 测量时长 | 60.740 秒 |
| 采样数 | 60 |
| 平均 CPU，占整机计算容量 | 0.0665% |
| 最高单次约一秒 CPU，占整机计算容量 | 0.2575% |
| 平均工作集 | 44.521 MiB |
| 峰值工作集 | 44.559 MiB |
| 平均私有提交内存 | 29.043 MiB |
| 峰值私有提交内存 | 29.082 MiB |
| 句柄数，首样本 → 末样本 | 328 → 329 |
| 末样本线程数 | 8 |

CPU = 进程 CPU 时间增量 / 实际墙钟时间 / 12 × 100%。工作集包含共享页，私有提交内存不等于独占物理内存；两者不能相加。短时句柄变化不足以判断是否存在长期泄漏。

## 执行的验证

```powershell
.\SideStrip\build.ps1
# Inspect.exe 由 Framework64 csc.exe 编译，引用 Native.cs 与 verification\Inspect.cs。
.\SideStrip\verification\Inspect.exe .\SideStrip\verification\baseline.json
.\SideStrip\verification\Inspect.exe .\SideStrip\verification\docked.json
.\SideStrip\verification\Inspect.exe .\SideStrip\verification\maximized.json
.\SideStrip\verification\Inspect.exe .\SideStrip\verification\maximized-visibility.json 30
.\SideStrip\verification\Inspect.exe .\SideStrip\verification\bar-preview.json --capture-bar
.\SideStrip\verification\Inspect.exe .\SideStrip\verification\restored.json
.\SideStrip\verification\measure.ps1 -TargetProcessId 24640 -Seconds 60
.\SideStrip\verification\verify.ps1
```

最终自动核对数量及二进制 SHA-256 保存于 `results.json`。构建成功，编译器使用 `/warnaserror+`；另有一次范围限定的只读代码审查，没有发现阻塞问题。

首次沙箱启动的 AppBar 注册被 Windows 拒绝；正常桌面会话启动后注册成功。完整副屏截图曾被自动审批因潜在私人内容风险拒绝，随后删除整屏采集路径，仅采集本应用横条。

## 未验证范围

F11/视频全屏、其他浏览器、跨 DPI 动态变化、显示器热插拔、Explorer 重启、长期内存稳定性及 GPU/温度采集不在本次验收范围。未运行与此独立原型无关的全仓测试。
