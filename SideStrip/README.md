# SideStrip v2.3

用于 Windows 11 的轻量副屏性能监控条。顶部横条通过 Windows AppBar 预留工作区，普通最大化窗口使用剩余区域。单行高度为 **36 DIP**，每多一行增加 **28 DIP**；横条按类别分组装入独立圆角胶囊，左侧带语义色条、组标题为弱化色加粗小字，数值与弱化色小单位紧凑排在右侧。不显示历史折线，不保存传感器历史序列。v2.3 采用极简清爽设计语言重构设置窗与横条质感，并由 EXE 内嵌清单在启动时请求 Windows 管理员授权。

## 运行与设置

解压完整目录，双击 `SideStrip.exe`。不要只复制 EXE：同目录九个 DLL 是 LibreHardwareMonitor 采集依赖。EXE 内嵌 `requireAdministrator` 清单，由 Windows 在启动时请求管理员授权；保留标准 UAC，不添加服务或授权绕过，也不自行安装驱动。开机启动为可选开关（注册 `ONLOGON` 最高权限计划任务，默认关闭）。

- 横条右上为设置与“更多”按钮；托盘右键为系统菜单，提供打开设置、显示/隐藏、鼠标穿透开关与退出，托盘双击行为可在设置中选择。下拉与菜单弹窗统一自绘（`ChoicePopup`/`PopupMenu`）。再次运行 EXE 会唤出已有实例的设置。
- 设置窗口基准 **780 × 600 DIP**，屏幕放不下时自动收缩（1200 px 宽副屏实测 772 × 600 DIP）；左侧 **172 DIP** 导航栏分六页：**主界面 / 横条 / 监控项 / 阈值 / 硬件 / 关于**，右上角为窗口级关闭按钮，底部 **58 DIP** 操作栏提供“更多 / 退出程序 / 状态 / 取消 / 应用 / 完成”。
- “主界面”提供开机启动、显示托盘图标与鼠标穿透三个动画拨动开关，以及托盘双击行为。开启穿透（`WS_EX_TRANSPARENT`）时强制保留托盘图标；隐藏横条时若托盘被藏会自动恢复并气泡提示，避免锁死。
- “横条”提供浅色/深色/跟随系统主题、停靠显示器、数值字体（字族、字号 11–16、粗细）与分组顺序（下拉、上下按钮与可点击分组胶囊条）。主题、顺序与样式改动即时在共用 `StripRenderer` 的预览中反映。
- “监控项”按 DASH/CPU/GPU/HOST/BAT/DISK/NET/DATA 分组列出全部 **34 个逻辑监控项**：勾选即加入横条，简称、精度与组内顺序在行内完成。
- “阈值”为数值型指标提供警告/严重两档阈值，支持“已选/全部”范围切换、推荐值与清空，校验“严重 > 警告”；超限时横条胶囊边框与数值按档位着色，单位保持弱化色。取消勾选指标只停止采样，不清除已设阈值。
- “硬件”提供 0.5/1/2/5 秒刷新间隔、常用 GPU 默认显卡、带状态指示点的硬件读取状态与“刷新设备与指标”；硬件发现超过 45 秒无响应会提示超时并可重试。
- “应用”保存并保持窗口打开，“完成”保存并关闭，“取消”或关闭丢弃未应用更改；有未应用更改时关闭窗口先询问。设置写入 `%LOCALAPPDATA%\SideStrip\settings.json`：先写临时文件再原子替换；文件损坏时自动备份为 `.corrupt-时间戳` 并以默认配置启动。
- 所选显示器缺失时自动回退：启动回退到可用屏幕，运行中回退并气泡提示；副屏重接后下次启动回到原位。首次运行预选当前屏幕。

所有已选指标同时显示，不轮播或分页。默认分组顺序为 CPU / GPU / 内存 / 磁盘 / 网络 / 电池 / 系统 / 其他（可在设置中调整）：组标题使用 Microsoft YaHei UI 加粗弱化色小字（字号为数值字号 − 2），网络项以 `↓/↑`（今日流量为 `日↓/日↑`）、磁盘速率项以 `读/写`、系统及其他组以指标简称作前缀。数值字体、字号（默认 Segoe UI 13.5）与粗细可配置；数值使用主色，单位使用弱化色，百分比与摄氏度紧贴数值，其他单位留 2.5 DIP；缺失读数显示 `—`，时长整串显示不拆分。悬停分组高亮该胶囊并可查看组内各指标的完整名称与当前读数。

若总高度超过目标屏幕可预留空间，应用会明确报错并保留当前草稿及原有设置，至少为普通应用留出 **72 DIP** 高度，不会悄悄省略指标。隐藏横条会归还工作区并暂停周期采样；恢复后继续。退出时清理采集资源并归还空间。

## 指标范围

监控项页是固定目录：按 DASH/CPU/GPU/HOST/BAT/DISK/NET/DATA 分组列出 **34 个逻辑监控项**，新装默认选中 **11 项**（CPU 使用率/温度、GPU 使用率/温度/显存、内存、磁盘读/写、网络下行/上行、运行时间）。FPS 读取 AMD 驱动全屏帧率计数（仅全屏应用统计）；DATA 的今日上传/下载按本地日期累计、跨日归零并原子落盘至 `traffic.json`，归入网络分组显示。旧配置中的遗留 ID 会归入尾部“其他”组，仍可管理。

| 分组 | 监控项 |
|---|---|
| DASH | 主机名、当前时间、运行时间、内网 IP |
| CPU | 使用率、温度、频率、功耗、电压、风扇、水泵 |
| GPU | 使用率、温度、频率、功耗、风扇、显存 |
| HOST | 内存占用、FPS（占位）、主板温度、磁盘温度、机箱风扇 |
| BAT | 电量、功耗、电压、电流 |
| DISK | 磁盘读取、磁盘写入 |
| NET | 上传、下载 |
| DATA | 今日上传、今日下载（占位） |

持续采样时，LibreHardwareMonitor 只更新已选硬件组；已选硬件组变化时采集会话随之关闭重建，释放未用组的驱动句柄。PDH 磁盘查询仅在选用磁盘指标时保留，网络合计按需读取。CPU 名称及设备 ID 在发现后缓存，即使未选 CPU 硬件采样组，常用项仍保留设备身份。管理员会话历史证据为 **209 个 LHM 原始传感器**（`verification/v0.5/admin-validation-20261014/`）；它不代表每台机器的目录数量或可读性保证。

## 权限、数据口径与缺失值

`app.manifest` 中 `requestedExecutionLevel level="requireAdministrator"`、`uiAccess="false"`，由 Windows 标准 UAC 处理；程序不自动点击授权、不修改系统权限。普通权限下 CPU 频率等 PawnIO 项不可读。

- CPU 总使用率来自 `GetSystemTimes` 忙碌时间占比，可能不同于任务管理器的加权显示。
- 内存容量使用 GiB/MiB；网速与磁盘吞吐使用 KiB/s、MiB/s 或 GiB/s。网络合计中的虚拟网卡可能重复计数。
- 磁盘活动率为 `100 − % Idle Time`，不声称等于任务管理器读数。
- AMD "Fullscreen FPS" 仅是驱动全屏计数，0 可能表示未统计；跨品牌游戏 FPS、帧时间和主动 Ping 延迟未接入。
- 未采样、未检测到、当前不可读及首个差分周期均保留 `—`，不以 0 代替缺失值。设备暂时消失时保留已选 ID，不自动换成别的设备。

交互只有按需触发的 **220 ms** 短反馈，完成后共享动画计时器停止；尊重 Windows 客户区动画偏好。

## 构建与验证

构建前退出 SideStrip。在 PowerShell 7 中运行：

```powershell
.\build.ps1 -OutputPath bin-v2.3
.\build.ps1 -OutputPath bin-v2.3 -ZipPath .\dist\SideStrip-v2.3-win64.zip   # 出发布包
.\verification\v0.7\settings-apply-checks.ps1 -Run
.\verification\v0.6\settings-checks.ps1 -Run
.\verification\v0.4.1\compact-checks.ps1 -Run
```

`build.ps1` 使用 `/win32manifest` 将 `app.manifest` 编入 EXE，`/win32icon` 嵌入 `Assets\sidestrip.ico`，并把程序集版本（**2.3.0.0**，见 `AssemblyInfo.cs`）写进文件属性。运行环境仍是 Windows 自带 .NET Framework x64、WinForms/GDI+，没有 WebView、Electron 或额外前端运行时。`.vendor/LibreHardwareMonitor-0.9.6` 保留固定版本运行库、来源和许可证。`-ZipPath` 只把 `SideStrip.exe`、运行库 DLL 与 `PACKAGING.txt` 打进压缩包，截图和检查产物不进发布件。

当前定向检查共三项：`verification/v0.7/settings-apply-checks.ps1 -Run` 覆盖 **10 项设置行为与数据回归**（应用只回调一次、配置往返与迁移/损坏回退、非法草稿拦截、穿透与托盘互斥、分类导航、底部操作栏可见性、分组顺序变更持久化、核心/流量/分组映射修复、阈值行内编辑与校验、顺序边界按钮与强制关闭）；`verification/v0.6/settings-checks.ps1 -Run` 覆盖 **10 项设置 UI**；`verification/v0.4.1/compact-checks.ps1 -Run` 覆盖 **8 项横条紧凑布局**（其中第 1 项需 144 DPI 副屏环境）。三项都用 `csc.exe` 直接编译生产源文件，不启动采集器、不注册 AppBar、不写用户配置。套件说明与未自动化的人工验收项见 `verification/README.md`；早期版本（v0.2–v0.4）的报告已从工作区移除，历史版本见 git 记录。版本变更见 `CHANGELOG.md`。

早期 v0.3 三案评审稿已移除（仍可从 git 历史找回），其 72 DIP 横条与单页设置不代表当前实现。曾参考官方 LiteMonitor v1.3.6 的交互设计（下载来源及 SHA-256 记录见 `research/LiteMonitor/official-v1.3.6/provenance.json`），未复制其源码。

F11/视频全屏、独占游戏全屏、未测试硬件、多种 DPI 切换、热插拔和长期稳定性不作已验证承诺。界面规范见 `DESIGN.md`。

参考：[Windows AppBar](https://learn.microsoft.com/en-us/windows/win32/shell/application-desktop-toolbars)、[LibreHardwareMonitor 0.9.6](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/releases/tag/v0.9.6)、[Windows PDH](https://learn.microsoft.com/en-us/windows/win32/api/pdh/nf-pdh-pdhaddenglishcounterw)。
