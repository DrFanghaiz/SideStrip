# SideStrip v0.5 验证记录

日期：2026-10-14。环境：Windows 11、PowerShell 7.6.6、.NET Framework x64；副屏 1200 × 1920 px、144 DPI（800 DIP 宽）。

## 本轮实现

- 常用 26 项与完整指标库分层；本机普通会话仍发现 164 项，目录数量不代表全部可读。
- 详情可滚动、可复制，包含完整设备、采集来源、读取状态和稳定 ID。硬件来源保留实际匹配的传感器名称与路径；缺失仍显示 `—`。
- 每个指标支持独立简称及自动、整数、1 位、2 位精度。时长保持时分秒格式。样式按 ID 保存，取消不写入，恢复默认只影响当前项。
- 预计行数和高度使用实际横条的文字测量与换行路径；空选择、超高和断开的显示器返回可编辑的提示。预览不注册 AppBar、不修改运行配置或宽度缓存。
- PawnIO 访问在采集器创建时检查一次，手动刷新重建采集器后重查；不增加周期探测。区分安装记录缺失、设备打开失败、访问被拒绝、可访问但传感器没有数据。
- 新增用户显式点击的管理员重启入口。Windows 授权取消或启动失败保留原进程；新进程等待旧实例退出后取得单实例锁。该 UAC/管理员交接路径未做实机执行验证。
- CPU 身份在关闭该硬件组采样时保留，明确刷新目录时重新枚举。继续使用同一采集线程、按组选采和零历史，不新增服务或采集进程。

## 自动检查

| 实际执行的命令或入口 | 通过 | 失败 | 跳过 |
|---|---:|---:|---:|
| `build.ps1 -OutputPath bin-v0.5`，`/warnaserror+` | 1 次构建 | 0 | 0 |
| `verification/v0.5/core-checks.ps1` | 13 | 0 | 0 |
| `verification/v0.5/diagnostics-checks.ps1` | 9 | 0 | 0 |
| `verification/v0.5/settings-checks.ps1` | 9 | 0 | 0 |
| `verification/v0.5/layout-checks.ps1` 编译后在普通桌面运行生成的 `layout-checks.exe` | 6 | 0 | 0 |
| `verification/v0.4/core-checks.ps1`，结果另存 `legacy-core-checks.json` | 12 | 0 | 0 |
| `verification/v0.4.1/compact-checks.ps1` 编译后在普通桌面运行生成的 `compact-checks.exe` | 8 | 0 | 0 |
| `verification/verify.ps1` 核对本轮已保存证据 | 7 | 0 | 0 |

合计 **57 项定向/兼容检查 + 7 项证据核对通过**，另有 1 次最终成功构建。早期构建发现的 `StyleChanged` 继承名称冲突已修正；最终无编译警告。代码复核发现并修正了无效草稿预览异常、管理员启动失败退出原程序、关闭 CPU 采样后丢失设备身份三个问题。

纯表单与布局检查采用隐藏实例和合成指标，不读写用户设置、不注册 AppBar、不请求提权。`compact-synthetic.png` 是合成极值绘制检查，不是真实硬件读数。旧布局和兼容回归在本轮执行；最后的 CPU 静态身份修复由新增诊断检查覆盖，不改变格式化和几何代码。没有运行与本次修改无关的全仓测试。

## 实机结果

- 用户原始配置含 8 项，最后一项为 CPU 平均温度。当前普通会话温度缺失的精确诊断为 **PawnIO 已安装；设备访问被拒绝，Win32 5**。权限提示和显式重启按钮已显示。
- 常用 7 项组合经生产测量路径验证为 **1 行、36 DIP / 54 px**；宽度合计 963 px，首行可用 1074 px。字号未缩小。
- 用户 8 项配置实际为 **2 行、64 DIP / 96 px**；AppBar 和副屏工作区顶部一致为 96 px。最终横条的 5 个可见性采样点均未被遮挡。
- 实际通过设置将网络上传简称改为“上行”、精度改为 2，保存后显示 `上行 5.90 MiB/s`。完整单位可见，预览的 2 行/96 px 与真实窗口一致。证据为 `custom-settings.json`、`custom-bar.png/json`。
- 观察浅色指标页和深色权限页，长详情可滚动。深色为未保存草稿；未更改用户最终主题。截图见 `settings-light.png` 和 `settings-permission-dark.png`。
- 正常退出后副屏工作区顶部恢复 0，记录在 `restored.json`。测试前配置已逐字节恢复，`original-settings.json` 与 `final-settings.json` SHA256 相同。最终运行新版，无设置窗口。
- 本轮没有重新操作浏览器做最大化端到端验证；此前验证的 AppBar 机制保留，本轮直接检查了停靠区域、工作区、可见性及退出恢复。

## 最终构建资源占用

使用 `verification/measure.ps1 -TargetProcessId 25788 -Seconds 30 -OutputName 'v0.5/performance-clean'`。程序重新启动后，以原始 8 项、1 秒刷新采样 30.426 秒，期间不开设置、不做 UI 自动化。CPU 为 12 逻辑处理器的整机归一化口径。

| 项目 | 实测 |
|---|---:|
| 平均 CPU | 0.1498% |
| 单秒采样峰值 CPU | 0.2594% |
| 平均工作集 | 74.73 MiB |
| 平均专用内存 | 46.00 MiB |
| 峰值工作集 | 75.65 MiB |
| 句柄数（初 / 末） | 628 / 628 |

来源为 `performance-clean.json/csv`。最终 EXE SHA256：`6C51EE425C783347117F8D8DC0FE7AD26DD22C57152A09A0D2EB06AFAE1D9FA0`。源码哈希与资源进程 ID 见 `build-manifest.json`；早期 CPU 身份修复前样本单独保留，不用于上表。

## 验证边界

管理员 UAC 接受/取消、管理员进程交接以及提权后的 CPU 温度尚未实测；按钮不会自行触发，最终仍为普通会话。未测试多 CPU/GPU、显示器热插拔、所有 DPI、F11/独占全屏和长期稳定性。30 秒数据不能证明长期峰值或其他机器的占用。

impeccable 上下文工具启动失败，原始错误为 `The system cannot find the batch label specified - cache_directory_failed`；已按技能的失败路径直接读项目设计说明并完成原生截图检查，没有宣称外部设计检测通过。

本轮没有安装/运行 LiteMonitor、REA 引擎或新驱动，没有复制 LiteMonitor 的源码，没有修改系统 ACL、安全策略、服务或开机启动项。
