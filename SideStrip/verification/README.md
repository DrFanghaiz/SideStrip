# SideStrip 验证套件

三层检查，全部**不修改用户设置、不接管任务栏、不联网**：

| 套件 | 位置 | 覆盖 | 当前结果 |
| --- | --- | --- | --- |
| 横条排布 | `verification/v0.4.1/compact-checks.ps1 -Run` | 直接实例化生产 `MonitorBar`：宽度预算、溢出省略、分隔线、分组标题、DPI 缩放 | 8/8 |
| 设置窗结构 | `verification/v0.6/settings-checks.ps1 -Run` | 34 项目录 + 8 组头、勾选与顺序、搜索/分类/设备筛选、精度编辑、六页排版与截图、深色主题 | 10/10 |
| 设置窗行为 | `verification/v0.7/settings-apply-checks.ps1 -Run` | 应用语义（只回调一次、无改动不改控制流）、配置往返与迁移/损坏回退、非法草稿拦截、穿透与托盘的互斥规则、分类导航、底部操作栏可见性、分组顺序持久化、核心/流量/分组映射修复、阈值行内编辑与校验、顺序边界按钮与强制关闭 | 10/10 |

三个脚本都用 `csc.exe` 直接编译 **生产源文件**（`SideStrip/*.cs`）后运行，所以断言反映的是真实代码，不是影子实现。新增源文件时同步改 `build.ps1` 与三个脚本顶部的 `$sources` 列表。

## 运行

```powershell
cd SideStrip
powershell -NoProfile -File verification/v0.4.1/compact-checks.ps1 -Run
powershell -NoProfile -File verification/v0.6/settings-checks.ps1 -Run
powershell -NoProfile -File verification/v0.7/settings-apply-checks.ps1 -Run
```

每个脚本都会写出同名 `*-checks.json` 报告；退出码 0 表示全绿。

## 未纳入自动化的部分

以下路径需要真实外设或系统级副作用，靠人工验收清单复核（见 `PRODUCT.md`「验收清单」）：

- AppBar 停靠/取消停靠在副屏或拔掉副屏后的回退
- 托盘菜单与鼠标穿透的交互（涉及前台激活权，无法在无窗口站合成）
- 计划任务开机自启（需要提权并写系统任务库）
- LibreHardwareMonitor 传感器实际读数可用性（取决于具体硬件）
- 安装包与解压后的首次运行（`dist/` 中的发布包需人工试跑）
