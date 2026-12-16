# SideStrip v3.0

面向 Windows 11 的超轻量副屏性能监控横条。通过原生 Windows AppBar 在屏幕顶部或底部预留专属工作区，普通最大化窗口自动使用剩余空间，不遮挡内容、不轮播分页、不保存历史曲线。纯 **.NET Framework 4.x / WinForms + GDI+** 构建，无 Electron、无 WebView、零外部前端运行时，常驻独占物理内存约 **20 MiB**。

![SideStrip 浅色横条](SideStrip/verification/v0.8/bar-light-microbars.png)
![SideStrip 深色横条](SideStrip/verification/v0.8/bar-dark-microbars.png)

## 界面预览（v3.0 全新极简三页设置）

| 浅色模式 · 显示内容 | 深色模式 · 显示内容 |
| :---: | :---: |
| ![v3.0 浅色显示内容](SideStrip/verification/v0.10/shots/light-content.png) | ![v3.0 深色显示内容](SideStrip/verification/v0.10/shots/dark-content.png) |

| 样式与位置（视觉双屏停靠 + 主题色卡） | 偏好与下钻子视图 |
| :---: | :---: |
| ![v3.0 样式与位置](SideStrip/verification/v0.10/shots/light-style.png) | ![v3.0 偏好](SideStrip/verification/v0.10/shots/light-prefs.png) |

## v3.0 核心特性

- **极简三页设置架构（724 × 524 DIP）**：取消繁复的左侧六栏与长表格，收敛为顶部三段导航——**显示内容 / 样式与位置 / 偏好**；仅在草稿发生变更时于底部浮现深色保存胶囊（放弃 / 立即应用）。
- **所见即所得的交互式实时横条**：设置页顶部直接嵌入与真实横条同源的预览画布，支持**鼠标拖拽分组重排**，**点击任意数值即可内联编辑横条简称与小数精度**。
- **高留白模块化卡片 + 按需弹窗**：6 张核心硬件卡片（CPU / GPU / 内存 / 磁盘 / 网络 / 系统与电池）一屏直观开关高频指标，长尾传感器收纳于卡片 `+N` 按需弹窗，并内置一键快速预设。
- **视觉化停靠与外观**：可视化双屏停靠选择器（支持物理屏路径锁定，重启或热插拔重连自动迁回副屏）、视觉主题色卡（浅色 / 深色 / 跟随系统）、三档密度（30 / 36 / 42 DIP）、微进度条、不透明度滑块、外缘柔和投影（`BarShadow`）以及默认折叠的字体抽屉。
- **双主题 WCAG AA 对比度保障**：全新 Calm Neutral + Cobalt 配色体系，深浅主题所有文字与表面对比度经自动化检查均 **≥ 5.17:1**。
- **深度内存与性能优化**：常驻独占物理内存稳定在约 **20 MiB**，关键采集与绘制路径提速 **2.38×–8.86×**，并经独立压测确认无持续内存泄漏。

## 下载与快速开始

1. 前往本仓库 [Releases](https://github.com/DrFanghaiz/SideStrip/releases) 下载 `SideStrip-v3.0-win64.zip`（或在 [`SideStrip/dist/SideStrip-v3.0-win64.zip`](SideStrip/dist/SideStrip-v3.0-win64.zip) 获取）。
2. 解压完整目录后双击 `SideStrip.exe` 即可运行，无需安装。**请勿只复制单个 EXE**：同目录的 9 个 DLL 是 LibreHardwareMonitor 0.9.6 传感器采集依赖。
3. EXE 内嵌标准 `requireAdministrator` 清单，由 Windows UAC 提示管理员授权以读取完整硬件传感器；不安装后台服务、不绕过 UAC。
4. 如需开机自启，在 **偏好 → 开机自动启动** 中开启（注册 `ONLOGON` 最高权限计划任务，默认关闭，登录后不再反复弹 UAC）。
5. 再次双击 `SideStrip.exe` 会直接唤出已有实例的设置窗口；托盘右键提供打开设置、显示/隐藏、停靠显示器、鼠标穿透与退出。

## 设置功能一览

- **显示内容**
  - 顶部交互式横条：拖拽胶囊重排分组顺序，点击数值编辑简称与小数位数，悬停/预设即时联动。
  - 快速预设：一键切换精简办公、游戏监控、全能硬件或恢复默认。
  - 6 张模块卡片 + `+N` 传感器弹窗：覆盖全部 34 个逻辑监控项与设备级原始传感器。
- **样式与位置**
  - 停靠屏幕与边缘：点击物理显示器示意与顶部/底部停靠槽，支持「自动（优先副屏）」与断线回退/重连自动迁回。
  - 外观调节：浅色 / 深色 / 跟随系统主题色卡、左对齐 / 居中 / 两端分散、紧凑 / 标准 / 舒适密度、微进度条开关、平滑不透明度滑块，以及折叠式字体与字号抽屉（默认 Segoe UI 13.5）。
- **偏好**
  - 首页高频开关：开机自动启动、全屏时自动隐藏、鼠标穿透（开启穿透时强制保留托盘图标防锁死）、高温与高负载变色提醒。
  - 下钻子视图：**自定义告警阈值**（警告/严重两档着色 + 立即/3/5/10 秒持续防抖 + 推荐值/清空）、**托盘与点击行为**、**硬件采样与传感器**（0.5/1/2/5 秒刷新间隔、默认 GPU、物理/全部/指定网卡过滤、45 秒超时保护手动刷新）、**配置导入导出与关于**（JSON 草稿导入导出与退出程序）。

设置持久化至 `%LOCALAPPDATA%\SideStrip\settings.json`（临时文件原子替换，文件损坏时自动备份 `.corrupt-时间戳` 并以默认配置恢复）；今日累计流量独立写入同目录 `traffic.json`，跨本地午夜自动归零。

## 监控指标目录（34 项）

新装默认选中 **11 项**（CPU 使用率/温度、GPU 使用率/温度/显存、内存占用、磁盘读/写、网络下行/上行、运行时间）。所有已选指标同时展示，按常态读数形态预留稳定槽宽避免数字跳动；若总高度超出屏幕可预留空间（至少为普通应用保留 72 DIP），应用会明确提示而不静默丢项。

| 分组 | 监控项 |
| --- | --- |
| **DASH** | 主机名、当前时间、运行时间、内网 IP |
| **CPU** | 使用率、温度、频率、功耗、电压、风扇、水泵 |
| **GPU** | 使用率、温度、频率、功耗、风扇、显存 |
| **HOST** | 内存占用、FPS、主板温度、磁盘温度、机箱风扇 |
| **BAT** | 电量、功耗、电压、电流 |
| **DISK** | 磁盘读取、磁盘写入 |
| **NET** | 上传、下载 |
| **DATA** | 今日上传、今日下载 |

## 性能与内存工程

- **按需驱动加载与过滤**：启动阶段跳过未选用硬件组的 LibreHardwareMonitor 驱动发现；后台采样只生成已选传感器类型记录（实测本机单轮由 79 条降至 14 条，100 次采样累计内存分配减少约 45%）。
- **采集与绘制热路径优化**：
  - 网络采样按 LUID 缓存物理/虚拟属性，并在 15 秒周期内走原生 `GetIfEntry2` 快速路径（监听网络事件自动刷新）：`systemRead` **233.18 ms → 26.33 ms（8.86× 提速，0 GC）**。
  - 指标目录使用结构体去重键、`CompactName` 缓存与静态格式表：`hardwareCatalogue` **117.60 ms → 35.68 ms（3.30× 提速）**。
  - 横条绘制新增按字体签名分桶的有界 `TextWidth` 缓存：`drawGroup` **705.22 ms → 295.82 ms（2.38× 提速）**；PDH 磁盘采样复用非托管缓冲区，全屏检测 333 ms 节流。
- **低常驻内存与零泄漏保障**：工作集在启动、硬件发现及关闭设置窗后主动裁剪；实测常驻独占物理内存约 **20 MiB**（优化前总工作集 103.73 MB / 专用提交 63.07 MB）。画笔/画刷缓存均限定 256 项上限，阈值列表与弹窗重建/关闭时显式清理 `ToolTip` 引用并释放旧控件。

## 权限、数据口径与缺失值

- **CPU 总使用率**：基于 `GetSystemTimes` 忙碌时间占比，可能与任务管理器加权口径略有差异。
- **单位与网卡**：内存使用 GiB/MiB，网速与磁盘吞吐使用 KiB/s、MiB/s、GiB/s；默认仅统计物理网卡，切换全部网卡时虚拟接口可能导致重复计数。
- **磁盘活动率与 FPS**：磁盘活动率为 `100 − % Idle Time`；FPS 读取 AMD 驱动全屏计数，未涵盖跨品牌游戏帧时间或主动 Ping。
- **缺失值约定**：未采样、未检测到、权限不可读或首轮差分期间统一显示 `—`，绝不以 `0` 替代；设备暂时离线时保留原已选 ID，不静默替换其他设备。

## 构建与验证

无需安装 Visual Studio 或 .NET SDK——直接使用 Windows 自带 .NET Framework 4.x `csc.exe` 与 PowerShell 7 编译打包：

```powershell
cd SideStrip

# 日常开发构建（输出至 bin/）
.\build.ps1 -OutputPath bin

# 构建正式发布压缩包（仅含 SideStrip.exe、9 个运行库 DLL 与 PACKAGING.txt）
.\build.ps1 -OutputPath bin -ZipPath .\dist\SideStrip-v3.0-win64.zip

# 运行核心回归验证套件（v0.4.1 / v0.8 / v0.10，共 26 项）
.\verify.ps1

# 附带设置交互与采样性能探针
.\verify.ps1 -Perf
```

源码结构按职责划分于 [`SideStrip/src/`](SideStrip/src/)：`Core/`（设置、原生 Win32/AppBar、显示器管理）、`Collection/`（LHM/PDH/网卡/日流量采集与指标目录）、`Ui/`（主题、横条绘制、投影、v3.0 设置窗与控件）、`App/`（程序入口与主循环）。[`SideStrip/.vendor/LibreHardwareMonitor-0.9.6`](SideStrip/.vendor/LibreHardwareMonitor-0.9.6) 保存固定版本传感器运行库与第三方许可证。

更多细节请参阅：
- 界面设计与色彩规范：[SideStrip/DESIGN.md](SideStrip/DESIGN.md)
- 完整版本变更记录：[SideStrip/CHANGELOG.md](SideStrip/CHANGELOG.md)
- 自动化验证套件说明：[SideStrip/verification/README.md](SideStrip/verification/README.md)

参考：[Windows AppBar](https://learn.microsoft.com/en-us/windows/win32/shell/application-desktop-toolbars) · [LibreHardwareMonitor 0.9.6](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/releases/tag/v0.9.6) · [Windows PDH](https://learn.microsoft.com/en-us/windows/win32/api/pdh/nf-pdh-pdhaddenglishcounterw)
