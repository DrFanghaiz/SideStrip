import io

def patch(path, pairs):
    raw = io.open(path, "rb").read()
    bom = raw.startswith(b"\xef\xbb\xbf")
    s = raw.decode("utf-8-sig")
    for old, new in pairs:
        n = s.count(old)
        assert n == 1, "expected 1, got %d: %r" % (n, old[:60])
        s = s.replace(old, new, 1)
    io.open(path, "w", encoding="utf-8-sig" if bom else "utf-8", newline="\n").write(s)
    print("patched", path)

base = r"E:\Projects\QQ wfii monitor\SideStrip\\"

# ---------- README ----------
patch(base + "README.md", [
    ("Apple 蓝（默认）/Claude 陶土配色",
     "Material 蓝色主色（浅/深）"),
])

# ---------- PRODUCT ----------
patch(base + "PRODUCT.md", [
    ("配色（Apple 蓝，默认；Claude 陶土，可选）",
     "配色（Material 蓝色主色）"),
    ("视觉默认 Apple 系统蓝，可选 Claude 陶土；两套共用同一结构规则：发丝环、双层微光阴影、聚焦环与光晕、8/10 圆角阶梯、220 ms 可中断反馈。",
     "视觉遵循 Material Design 3：48 DIP 蓝色 AppBar、4 DIP 圆角卡片与两级 elevation、水平发丝分隔线、MUI 开关与轮廓式选择器、220 ms 可中断反馈；深色使用 #121212 表面阶梯。"),
])

# ---------- DESIGN ----------
old_theme = ("默认使用 Apple 系统蓝配色（近中性灰表面 + 系统蓝），可在“横条 > 配色”切换为对齐 [open-claude-ui](https://github.com/Caho1/open-claude-ui) CDS 的 Claude 陶土配色。两套共用同一结构规则：1 px 发丝环、双层微光阴影、1.5 DIP 聚焦环加柔和光晕、8/10 圆角阶梯；层级靠字重、留白和极轻阴影，不使用装饰渐变，交互反馈 220 ms、先快后慢且可中断。")
new_theme = ("视觉遵循 Material Design 3：浅色 `#F5F5F5` 页面、白色卡片、4 DIP 圆角，48 DIP 蓝色 AppBar，主色 `#1976D2`（深色 `#90CAF9`）。层级靠留白、卡片 elevation 与字重，不使用装饰渐变；交互反馈 220 ms、先快后慢且可中断。Apple 与 Claude 两套配色已移除。")

old_bar = ("“横条”页提供浅色/深色/跟随系统、Apple 蓝/Claude 陶土配色、停靠显示器与数值字体（字族下拉、字号 11–16 分段、粗细分段）。")
new_bar = ("“横条”页提供浅色/深色/跟随系统、Material 蓝色主色（浅/深自动）、停靠显示器与数值字体（字族下拉、字号 11–16 分段、粗细分段）。")

old_block = """| Token | Apple 浅 | Apple 深 | Claude 浅 | Claude 深 |
|---|---|---|---|---|
| Background | `#F5F5F7` | `#1C1C1E` | `#F9F9F7` | `#151515` |
| Surface | `#FFFFFF` | `#2C2C2E` | `#FFFFFF` | `#1A1A19` |
| Bar | `#FBFBFD` | `#000000` | `#FCFCFB` | `#0B0B0B` |
| Ink | `#1D1D1F` | `#F5F5F7` | `#151515` | `#F5F5F5` |
| Muted | `#6E6E73` | `#98989D` | `#6D6B67` | `#A3A3A3` |
| Line | `#D2D2D7` | `#38383A` | `#E7E6E1` | `#2A2A2A` |
| Accent | `#007AFF` | `#0A84FF` | `#D97757` | `#D97757` |
| Action | `#0071E3` | `#0A84FF` | `#C6613F` | `#C6613F` |
| Hover | `#ECECF0` | `#3A3A3C` | `#F0EFEC` | `#232322` |
| Selected | `#FFFFFF` | `#48484A` | `#FFFFFF` | `#2C2C2A` |
| SwitchOff | `#C7C7CC` | `#5A5A5E` | `#C3C2B7` | `#5F5E5A` |
| Warning | `#D70015` | `#FF453A` | `#B42318` | `#F87171` |
| Warn（阈值警告） | `#B57500` | `#FFB340` | `#B57500` | `#FFC46B` |
| Critical（阈值严重） | `#C03030` | `#FF6961` | `#B42318` | `#FF6961` |

默认 Apple；`Action` 用于主操作和已选复选框，`Accent` 用于聚焦环与光晕。两套配色的表面阶梯和文字色随配色切换，结构、圆角、发丝环与阴影规则保持一致。Warn/Critical 用于横条数值超过警告/严重阈值时的着色。

输入框、下拉、分段底片与预览卡用表面色加 1 px 发丝环和约 1 px 的双层低透明度阴影分离；键盘焦点绘制 1.5 DIP 陶土环与 6 px 柔和光晕。表格只保留低对比横向分隔线，页脚与表头靠表面差和留白分界。

设置标题为 Microsoft YaHei UI 22 DIP/Bold，正文及按钮 13 DIP，辅助和状态 11 DIP；导航项高 40 DIP，表格行高 40 DIP、表头 32 DIP。普通按钮高 32 DIP、圆角 8 DIP；分段控件与选择器高 32 DIP，轨道圆角 8 DIP、选中底片圆角 6 DIP；预览卡为 10 DIP 面板圆角。窗口圆角采用 Windows DWM 偏好，不自绘装饰性投影。保留的 `SwitchOff` 色值不是当前指标页的开关样式承诺。"""

new_block = """| Token | Material 浅 | Material 深 |
|---|---|---|
| Background | `#F5F5F5` | `#121212` |
| Surface（卡片） | `#FFFFFF` | `#1E1E1E` |
| AppBar | `#1976D2` | `#1E1E1E` |
| Ink | `#212121` | `#E6E0E9` |
| Muted | `#666666` | `#A0A0A0` |
| Line | `#E0E0E0` | `#2C2C2C` |
| Accent（primary） | `#1976D2` | `#90CAF9` |
| Action | `#1565C0` | `#90CAF9` |
| Hover | `#EDF4FC` | `#202830` |
| Selected | `#E3F2FD` | `#1E3A5F` |
| SwitchOff | `#BDBDBD` | `#4A4A4A` |
| Warn（阈值警告） | `#ED6C02` | `#FFB74D` |
| Critical（阈值严重） | `#D32F2F` | `#EF5350` |

`Accent` 是 Material primary，用于 AppBar、选中段、开关轨道与聚焦；`Action` 用于主按钮与已勾选复选框。Warn/Critical 用于横条数值超过警告/严重阈值时的着色。

卡片用 4 DIP 圆角配两级 elevation 阴影（深色下以 1 px `#FFFFFF1F` 描边代替阴影）；表格只保留水平发丝分隔线，表头在卡片表面色上以 11 DIP 灰字呈现；页脚与页头靠表面差和留白分界。

设置标题为 Microsoft YaHei UI 22 DIP/Bold，正文及按钮 13 DIP，辅助和状态 11 DIP；导航项高 40 DIP（选中为 8% 主色底 + 主色文字，4 DIP 圆角），表格行高 40 DIP、表头 32 DIP。普通按钮高 32 DIP、圆角 4 DIP；分段控件与选择器高 32 DIP，轨道圆角 4 DIP、选中段为主色实心 4 DIP 圆角；预览卡为 4 DIP 圆角。窗口圆角采用 Windows DWM 偏好，不自绘装饰性投影。"""

patch(base + "DESIGN.md", [
    (old_theme, new_theme),
    (old_bar, new_bar),
    (old_block, new_block),
])
