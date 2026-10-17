# SideStrip v0.6 验证记录

日期：2026-10-14。Windows 11 / PowerShell 7.6.6 / .NET Framework x64。副屏 1200 × 1920 px，144 DPI；可用宽度 800 DIP。

## 交付内容

- `app.manifest` 使用 `requireAdministrator`、`uiAccess=false`，由 `build.ps1` 嵌入 EXE。普通启动即由 Windows 请求管理员权限；没有新增计划任务、服务、启动项或关闭 UAC。旧的手动管理员重启按钮已移除。
- 设置从左右双列表改为单表格，默认仅显示已选指标；每行可直接编辑简称、精度、显示开关和顺序。保留完整指标库、常用指标、搜索，并增加设备筛选。
- “添加常用 7 项”只追加尚未选择的常用项，保留现有项和顺序。来源、状态和稳定 ID 放在可展开详情中。
- 拆分为“横条指标 / 外观 / 采集”三页，默认 760 × 720 DIP。8 项能完整显示，不需要在两张列表之间切换。浅、深色遵循原有色彩与字体体系。
- “应用”保存并保持窗口；“完成”保存后关闭；“取消”只丢弃尚未应用的修改。输入简称时立即显示待应用状态，无须先按 Enter 或切换焦点。
- 常驻横条、自动换行、字号、无历史图表和按组选采保持原约束。没有一次性迁移 LiteMonitor 的全部功能；告警、启动项等不在本次实现内。

## LiteMonitor 实际查看

本轮从 [官方 v1.3.6 发布页](https://github.com/Diorser/LiteMonitor/releases/tag/v1.3.6) 下载并运行了 Windows x64 发布版本，包 SHA256 为 `966C60E0E327D995F8F6EDF59C630331A24FDC7AEB4C5765AB539CBF6A6471D7`，与 GitHub 资产摘要一致。文件位于 `research/LiteMonitor/official-v1.3.6/`，未直接复制其源码。

真实窗口中查看了主界面设置、监控项分组，以及“任务栏 / 横条模式”的“仅看显示项”列表。借鉴了同行编辑、显示开关、排序、精简已选视图以及固定应用按钮。工具可以读取管理员窗口，但自动点击未生效；用户辅助打开与切换了页面。没有把这些观察表述为完整自动交互测试，参考程序随后由用户正常退出。记录见 `litemonitor-observations.json`。

## 实际执行的验证

| 命令 / 入口 | 通过 | 失败 | 跳过 |
|---|---:|---:|---:|
| `build.ps1 -OutputPath bin-v0.6`，警告作为错误 | 1 次构建 | 0 | 0 |
| `verification/v0.6/settings-checks.ps1` 编译后运行 `settings-build/settings-checks.exe <v0.6目录>` | 10 | 0 | 0 |
| `verification/v0.5/core-checks.ps1`，结果复制至 v0.6 | 13 | 0 | 0 |
| `verification/v0.5/layout-checks.ps1` 编译后运行 `layout-checks.exe <v0.6/layout-checks.json>` | 6 | 0 | 0 |
| `verification/v0.4.1/compact-checks.ps1` 编译后运行 `compact-checks.exe <v0.6结果> <合成图片>` | 8 | 0 | 0 |
| `verification/v0.6/manifest-check.ps1` 读取实际 PE 清单资源 | 2 | 0 | 0 |
| `verification/verify.ps1` 核对本轮保存的证据 | 8 | 0 | 0 |

**39 项定向检查与 8 项证据核对通过，0 失败、0 跳过**；另有最终构建和 5 份相关 PowerShell 语法检查通过。`verify.ps1` 是证据核对，不代替新的桌面测试。

设置检查涵盖默认已选视图、实际 DPI 下 8 行完整显示、分类和设备筛选、简称/精度草稿、采样不覆盖编辑器与光标、复选框增删、常用项追加、全局顺序、应用后继续编辑、取消未应用更改、空选择恢复、失联指标保留和固定时长格式。它使用同一份生产 SettingsForm 源码与合成数据，不写用户配置，也不启动 AppBar 或硬件采集。

独立界面复核首轮发现“只输入简称时应用仍禁用”，已修正并新增真实进入 TextBox 编辑器的定向检查。复核对该问题给出 **resolved / ship**；该判定针对修复项，不等于管理员环境端到端交互认证。合成截图文件名均包含 `synthetic`；实际界面为 `settings-live.png`。

## 默认管理员与实际运行

在非管理员启动器中执行普通 `Start-Process bin/SideStrip.exe --settings`，未指定 `RunAs`。`launch.json` 记录启动器令牌为非管理员、显式 RunAs 为 false；读取新进程令牌得到 `IsElevated=true`、`Responding=true`，进程 **25812**。结果见 `token.json`。

实际横条与设置显示 CPU 封装 **53°C**、平均 **50°C**，截图为当时值，会随负载变化。用户原有 8 项全部保留；设置窗口 1140 × 1080 px，对应 760 × 720 DIP。横条仍为 2 行、96 px，副屏工作区顶部为 96 px，5 个可见性采样点通过。常用 7 项组合仍经生产布局路径验证为 1 行、54 px。

切换前旧实例正常退出时工作区顶部恢复 0。新实例启动前后配置文件逐字节相同；本轮没有替用户更改显示项、主题或采集间隔。二进制与源码哈希见 `build-manifest.json`；最终 EXE SHA256：`56CDD6A0200819D80A700466EFF282326B4227D46B50ECEA21F243D1C6F793FF`。

## 资源抽样

实际命令：`verification/measure.ps1 -TargetProcessId 25812 -Seconds 30 -OutputName 'v0.6/performance-settings-open'`。

以管理员运行、8 项 / 1 秒刷新，**设置窗口打开**状态抽样 30.445 秒。12 逻辑处理器整机归一化 CPU 平均 **0.1411%**、单秒峰值 **0.3862%**；平均工作集 **98.15 MiB**，平均专用内存 **59.29 MiB**，句柄初末均为 710。该条件与旧版“仅横条、未打开设置”的数据不同，不据此宣称内存回归或优化。原始数据见 `performance-settings-open.json/csv`。

## 边界

本轮未重新操作浏览器执行完整最大化流程；检查了保留的 AppBar 几何、工作区和可见性。未验证所有 DPI、显示器热插拔、IME 全部输入过程、长期运行、UAC 取消路径及其他硬件。管理员实机验证覆盖启动和读数显示；完整设置交互由同源码合成窗口检查覆盖，不能宣称在管理员生产窗口中全部自动操作过。

impeccable 上下文加载器仍报 `The system cannot find the batch label specified - cache_directory_failed`，按失败路径直接读取了项目规范；原生 WinForms 不运行 HTML/CSS 检测器。没有新增持续动画或后台线程。
