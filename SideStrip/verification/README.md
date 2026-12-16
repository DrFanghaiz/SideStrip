# SideStrip 验证套件

核心自动化检查与可选性能探针。功能检查使用合成指标读数与本机显示器和网卡清单，不修改用户设置、不接管任务栏、不联网。

## `verify.ps1` 核心回归（共 26 项）

| 套件 | 位置 | 覆盖 | 当前结果 |
| --- | --- | --- | --- |
| 横条排布 | `verification/v0.4.1/compact-checks.ps1 -Run` | 直接实例化生产 `MonitorBar`：宽度预算、溢出处理、分隔线、分组标题、DPI 缩放 | 8/8 |
| 横条升级 | `verification/v0.8/strip-upgrade-checks.ps1 -Run` | 设置迁移、密度与对齐、读数位置稳定、全屏判定、悬浮信息、微进度条及外投影边界 | 9/9 |
| v3.0 设置与资源 | `verification/v0.10/v30-ui-checks.ps1 -Run` | 双主题 WCAG AA 对比度（≥ 5.17:1）、预设/模块/芯片开关、按需弹窗与内联编辑、动态控件释放与 GDI 缓存上限（256）、浮动保存胶囊、样式/视觉停靠/字体抽屉、偏好开关与下钻子视图、JSON 导入导出、双主题 144 DPI 实机截图 | 9/9 |

## 性能探针（`verify.ps1 -Perf`）

| 探针 | 位置 | 说明 |
| --- | --- | --- |
| 设置交互耗时 | `verification/perf/perf-timing.ps1` | 测量切页、设置选项刷新、采样通知与整窗重绘耗时 |
| 采样与绘制耗时 | `verification/perf/sampling-bench.ps1` | 测量 `systemRead`、`hardwareCatalogue`、`drawGroup` 及过滤前后硬件读数一致性 |

> 历史套件 `v0.6`、`v0.7`、`v0.9` 对应旧版六页表格设置架构，已由 `v0.10` 取代，源码仍保留在仓库历史目录中供查阅。

## 运行

```powershell
cd SideStrip
.\verify.ps1
.\verify.ps1 -Perf
```

横条排布首项需要宽 1200 px、144 DPI 的实际副屏。各套件写出同名 JSON 报告至 `out/`（已由 `.gitignore` 忽略），`verify.ps1` 汇总结果并在失败时返回非零退出码。v3.0 双主题实机截图保存于 `verification/v0.10/shots/`。

## 未纳入自动化的部分

以下路径需要真实外设或系统级副作用，靠人工验收复核：

- AppBar 停靠/取消停靠在副屏或热插拔断开后的回退与自动迁回
- 托盘菜单与鼠标穿透的交互（涉及前台激活权）
- 计划任务开机自启（需要提权并写系统任务库）
- LibreHardwareMonitor 传感器实际读数可用性（取决于具体硬件）
- 正式发布包 `dist/SideStrip-v3.0-win64.zip` 解压试跑
