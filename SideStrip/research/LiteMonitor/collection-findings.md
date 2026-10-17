# LiteMonitor 采集机制只读调查

日期：2026-10-14。源码快照：`Diorser/LiteMonitor@169e90a2ccaa68ca29d0b549d10c6c59634c1b49`。

范围：主程序权限、硬件采集、传感器映射、刷新与缓存。只读源码和微软 API 文档；没有运行 LiteMonitor、安装驱动或测量其 CPU/内存。以下路径以 `source/` 为根；SideStrip 路径以 `SideStrip/` 为根。源码事实不等于运行性能结论。

## 1. CPU 温度的权限路线是主程序整体管理员运行

- 证据：`LiteMonitor.csproj:11` 绑定 `app.manifest`；manifest 真正生效的 `requestedExecutionLevel` 位于 `app.manifest:19`，值为 `requireAdministrator`，前面几行只是 XML 注释中的示例。
- `src/System/Program.cs:88-94` 在创建 `MainForm` 前调用 `DriverInstaller.CheckPawnIOBeforeHardware`；`src/UI/UIController.cs:43` 直接在 UI 所在进程创建 `HardwareMonitor`。
- `src/System/HardwareServices/DriverInstaller.cs:499-523` 按 CPU 项是否启用、注册表安装信息及版本判断 PawnIO 是否需要安装/升级。其 `Ready` 是安装/版本状态，不能直接当作每种设备读取权限和温度有效性的实测。
- 适用：SideStrip 可以借鉴“权限/驱动状态明确显示、需要时提供管理员重启入口”，解决当前只显示“不可读”的解释不足。
- 代价：整套 UI 都获得管理员权限，启动需要 UAC；它没有为我们示范“普通权限 UI + 独立提权采集 helper”的架构。若要这种分离，需要另行实现进程通信、生命周期和失败状态，不能把它归为现成可复用能力。

## 2. 轮询按需求和设备缩小范围，慢速硬件分频

- 证据：`src/System/HardwareMonitor.cs:419-450` 根据可见/启用指标组计算 `NeedCpu/Gpu/Mem/Net/Disk/Bat`；启用 Windows 性能计数器时可跳过 LHM 内存更新；磁盘温度或指定磁盘才需要额外 LHM 路径。开启 WebServer 会 `ForceAll`。
- `src/System/HardwareMonitor.cs:197-236,559-565` 只更新需要的组；GPU 默认只更新当前选中的那张卡；主板/SuperIO 通过慢速分支更新。注意初始化 `Computer` 仍然启用了 CPU/GPU/内存/网络/存储/主板等许多组（`62-85`），不能说它启动时仅枚举已选项。
- 适用：SideStrip 已有按组开启、隐藏暂停、磁盘按需创建（`SideStrip.cs:281-331`），可进一步做到同组按设备选取，尤其多 GPU、多个存储设备；温度/风扇可以独立采用较慢更新频率，网速/占用率保持用户频率。
- 代价：慢速项延迟增加，需要展示采样时效；传感器动态出现和设备热插拔要使索引失效。LiteMonitor 的慢速条件是 `_secondsCounter % 3 == 0`（`HardwareMonitor.cs:190-193,394-416`），并非独立截止时间，亚秒刷新时同一秒可能重复触发，不能原样视为严格“三秒一次”；建议采用单调时间的下次到期时间。

## 3. 缓存映射和单次采样值，避免 UI 重复取数；关闭 LHM 历史

- 证据：`src/System/HardwareServices/SensorMap.cs:45-50` 除显式重建外十分钟检查重建；`HardwareValueProvider.cs:190-212` 采样周期开始清空帧缓存并按设备配置变化重建；`259-278` 优先读取本轮缓存。
- `src/UI/UIController.cs:179-186` 用 `_busy` 防止并发轮询并将采集放到后台任务；UI 取得采样结果后再绘制。`src/System/HardwareMonitor.cs:612-629` 通过反射将 LHM 的 `ValuesTimeWindow` 设为零。
- 适用：SideStrip 已用单个后台采集循环、值快照和 `ValuesTimeWindow=Zero`（`HardwareSensors.cs:161-187`），这些已经同向实现，不需要为“借鉴”再重构一遍。今后若多个 UI 同时显示同一指标，复用一份采样快照即可。
- 取舍：LiteMonitor `HardwareValueProvider.cs:266-274` 获取锁失败时返回上次值；SideStrip若采用类似做法，应标出过期时间，不能让旧值看起来仍是实时值。LiteMonitor 外层采集还存在 `catch { }`（`HardwareMonitor.cs:248`），不应照搬。它另有 `HardwareHistoryLogger.RecordSnapshot`（`UIController.cs:233`），故“关闭 LHM 历史”也不能误说成该软件完全不保留历史。

## 4. 标准指标与具体传感器分层，允许设备/传感器偏好

- 证据：`src/System/HardwareServices/SensorMatcher.cs:24-109` 将不同硬件名字映射到 `CPU.Temp/CPU.Power/GPU.Load/GPU.VRAM.*` 等稳定逻辑键，并区分部分核显共享内存与独显专用显存；`SensorMap.cs:103-119` 按 GPU 偏好选择硬件；`HardwareValueProvider.cs:202-211` 检测风扇、泵、主板温度、磁盘、网卡偏好变更并重建缓存。
- 适用：SideStrip 的 164 项原始指标库之上可增加“常用指标”层和明确的设备/来源选择，例如 CPU 封装温度、GPU 核心温度、独显显存、当前网卡，保留高级原始传感器列表，减少用户从长名单里猜测。
- 代价：厂商命名和传感器语义并不统一。LiteMonitor 的 `GPU.Temp` 候选包含 core、hot spot、soc、vr（`SensorMatcher.cs:75`），不能把这些直接等同成一个温度。SideStrip 应分别命名热点/核心/显存，并显示实际来源，不直接复制泛化规则。现有 SideStrip CPU 已有严格候选次序（`HardwareSensors.cs:103-110`），适合在它之上加手动指定，而不是更宽松匹配后悄悄改变指标含义。

## 5. 通用 FPS 是可选的额外采集器，必须按需启停

- 证据：`src/System/HardwareServices/FpsCounter.cs:150-166` 首次请求时启动；`258-277` 超过五秒无请求时销毁；`303-336` 检查管理员权限、必要时下载并启动 `LiteMonitorFPS.exe`，以标准输出接收 PresentMon 数据。
- 适用：这为 SideStrip 尚缺的通用 FPS 提供可参考方向：仅用户选择 FPS/帧时间时启动独立采集，取消后停止。不能把 SideStrip 当前的 AMD `Fullscreen FPS` 原始传感器包装成已经有了通用 FPS。
- 代价：额外进程、ETW 会话、权限及持续事件数据开销；需独立验证游戏选择和帧时间语义。LiteMonitor `GetFps` 在未启动/无结果时返回 `0f`（`162-166`），另有自动选择最高 FPS 进程和多级平滑（`169-237,409-516`），这些不等于用户当前游戏的原始实时 FPS；SideStrip应提供明确进程目标和“无数据”状态。

## 6. 不建议复制工作集修剪来制造很低的内存数字

- 证据：`src/System/HardwareServices/SystemOptimizer.cs:79-105` 定时调用 `GC.Collect`，且工作集超过 30 MiB 时调用 `EmptyWorkingSet`；其独立 `CleanMemory` 功能还枚举全部进程并尝试修剪（`21-59`）。调查没有执行这些代码。
- 微软定义：`EmptyWorkingSet` 从进程工作集中移除尽可能多的页面；工作集是当前驻留物理内存的页。被移出的页仍可能保留为 RAM 中的过渡页，后续访问会产生页错误；不代表分配和提交内存被释放。
- 适用：SideStrip继续以真实采集 CPU、工作集、私有内存及响应延迟衡量成本，不增加定时强制 GC 或工作集清空。必要优化应减少持续采样/分配，而非追求任务管理器数字短暂变小。
- 代价判断：这类修剪可能增加后续页面重新进入工作集的成本，不能仅凭源码证明具体机器上更慢或更快，也不能用 LiteMonitor 宣传内存数字与 SideStrip 现有测试直接比较。
- 官方文档：[EmptyWorkingSet](https://learn.microsoft.com/en-us/windows/win32/api/psapi/nf-psapi-emptyworkingset)、[Working Set](https://learn.microsoft.com/en-us/windows/win32/memory/working-set)。

## 推荐顺序与验证边界

1. 先完善 SideStrip 的权限/驱动/不可用原因提示和按需管理员重启，做一次用户授权的温度读数验证。
2. 增加常用指标层、指标实际来源和设备选择，保持原始传感器可选。
3. 在确有多设备或慢速项需求时，再做按设备采集与分频；已有缓存、后台采集和无历史路径保留。
4. 通用 FPS 独立作为可选功能；不将其后台成本隐含在默认七项中。

本调查共记录六项源码发现；没有构建或运行参考程序，没有 CPU/内存对比结果，未对整个仓库进行安全审计。静态检查通过只读文件/`rg` 完成，不将代码阅读计作自动化测试通过数。
