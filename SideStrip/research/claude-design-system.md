# Claude Design System 参考（open-claude-ui）

来源：[Caho1/open-claude-ui](https://github.com/Caho1/open-claude-ui)（MIT）。本地参考包由用户提供（`open-claude-ui-main.zip`）。本文件只记录与本项目相关的 token 与原则，不引入其 React 代码。SideStrip 默认使用 Apple 系统蓝；“外观 > 配色”可切换到本文件描述的 Claude 陶土配色。

## 核心结论

- Claude 桌面端明确弃用高饱和蓝/紫，主品牌色为陶土 `#d97757`，桌面品牌深陶土 `#c6613f`；底色是接近白的暖灰 `#f9f9f7` / `#fcfcfb`，暗色为 `#151515` / `#1a1a19` / `#0b0b0b`。
- “廉价感”主要来自边框过粗过硬、单层死黑阴影；CDS 用 1 px 发丝环 + 双层微光阴影。
- 聚焦环为 1.5 px 陶土环 + 6 px 柔和光晕，不使用系统默认蓝框。
- 圆角阶梯 2/4/6/8/10/12/16：面板 10，控件 8，输入容器 20。
- 字号 7 档（桌面缩放 16/17）：caption 10.35、footnote 11.29、body 12.24、heading 13.18、title 18.82。
- 动效曲线：swift `cubic-bezier(.16,1,.3,1)`、enter `(.22,1,.36,1)`、out `(.165,.84,.44,1)`、overshoot `(.34,1.3,.64,1)`；按钮按压 `scale(.975)`。

## 本项目映射

| CDS token | SideStrip |
| --- | --- |
| surface-0 / surface-1 / surface-2 | Background / Bar / Surface |
| clay / fill-brand | Accent / Action |
| text-primary / secondary / muted | Ink / Muted |
| border alpha 8–10% | Line |
| panel radius 10 | 预览卡 |
| radius 8 | 按钮、字段、分段轨道 |
| focus ring + glow | 1.5 DIP Accent 环 + 光晕 |
| shadow-sm（双层） | `Ui.Lift` |

## 未采用

- 可变字重、`opsz` 轴与暗色字重补偿：WinForms 只支持固定字重。
- 毛玻璃 / `backdrop-filter`：GDI+ 没有背景模糊，改用不透明度与阴影近似。
- React 组件、弹簧物理与滚动吸顶：只借鉴静态视觉、时长与曲线。
- 衬线标题：Windows 中文衬线回退不稳定，界面继续使用微软雅黑。
