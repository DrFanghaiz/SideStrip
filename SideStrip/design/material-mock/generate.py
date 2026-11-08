# -*- coding: utf-8 -*-
"""Generate 1:1 (760x580 DIP) Material / MUI style mockups of the SideStrip settings window."""
import io, os

OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "pages")
os.makedirs(OUT, exist_ok=True)

LIGHT = dict(
    primary="#1976D2", primary_dark="#1565C0", primary_a08="rgba(25,118,210,0.08)",
    primary_a50="rgba(25,118,210,0.5)", paper="#FFFFFF", bg="#F5F5F5",
    text="#000000DE", text2="#00000099", text3="#00000061",
    divider="#0000001F", outline="#0000003B", track="#0000003D",
    warn="#ED6C02", err="#D32F2F", ok="#2E7D32",
    appbar_bg="#1976D2", appbar_fg="#FFFFFF", card_border="transparent",
)
DARK = dict(
    primary="#90CAF9", primary_dark="#42A5F5", primary_a08="rgba(144,202,249,0.12)",
    primary_a50="rgba(144,202,249,0.5)", paper="#1E1E1E", bg="#121212",
    text="#FFFFFFDE", text2="#FFFFFF99", text3="#FFFFFF61",
    divider="#FFFFFF1F", outline="#FFFFFF3B", track="#FFFFFF3D",
    warn="#FFB74D", err="#EF5350", ok="#81C784",
    appbar_bg="#1E1E1E", appbar_fg="#E6E0E9", card_border="#FFFFFF1F",
)

def css(c):
    return f"""
*{{box-sizing:border-box;margin:0;padding:0}}
html,body{{width:760px;height:580px;overflow:hidden}}
body{{font-family:Roboto,'Segoe UI',sans-serif;background:{c['bg']};color:{c['text']};
  -webkit-font-smoothing:antialiased;display:flex;flex-direction:column}}
.appbar{{height:48px;flex:0 0 48px;background:{c['appbar_bg']};display:flex;align-items:center;
  padding:0 8px 0 16px;color:{c['appbar_fg']};box-shadow:0 1px 3px rgba(0,0,0,.2),0 1px 1px rgba(0,0,0,.14)}}
.appbar .t{{font-size:15px;font-weight:500;letter-spacing:.15px;flex:1}}
.iconbtn{{width:36px;height:36px;border-radius:50%;display:flex;align-items:center;justify-content:center}}
.iconbtn svg{{width:18px;height:18px;fill:{c['appbar_fg']}}}
.iconbtn.mini{{width:30px;height:30px}}
.iconbtn.mini svg{{width:18px;height:18px;fill:{c['text2']}}}
.main{{flex:1;display:flex;min-height:0}}
.drawer{{width:180px;flex:0 0 180px;background:{c['paper']};border-right:1px solid {c['divider']};
  padding:8px;display:flex;flex-direction:column}}
.brand{{padding:8px 12px 14px 12px}}
.brand .n{{font-size:14px;font-weight:500;letter-spacing:.1px}}
.brand .s{{font-size:11px;color:{c['text2']};margin-top:2px}}
.nav{{display:flex;align-items:center;gap:12px;height:40px;padding:0 12px;border-radius:4px;
  border:0;outline:0;font-size:13px;color:{c['text']};margin-bottom:2px}}
.nav svg{{width:18px;height:18px;fill:{c['text2']};flex:0 0 18px}}
.nav.on{{background:{c['primary_a08']};color:{c['primary']};font-weight:500}}
.nav.on svg{{fill:{c['primary']}}}
.ver{{margin-top:auto;padding:8px 12px;font-size:11px;color:{c['text3']}}}
.content{{flex:1;overflow:hidden;padding:16px;display:flex;flex-direction:column;gap:12px}}
.card{{background:{c['paper']};border:1px solid {c['card_border']};border-radius:4px;box-shadow:0 1px 3px rgba(0,0,0,.10),0 1px 1px rgba(0,0,0,.06);
  padding:14px 16px}}
.ct{{font-size:13px;font-weight:500;letter-spacing:.15px;margin-bottom:6px}}
.cap{{font-size:11px;color:{c['text2']};line-height:1.45}}
.row{{display:flex;align-items:center;height:38px;gap:12px}}
.row .lab{{font-size:13px;flex:1;min-width:0}}
.row .sub{{font-size:11px;color:{c['text2']};margin-top:1px}}
.divider{{height:1px;background:{c['divider']};margin:4px 0}}
/* switch */
.sw{{width:40px;height:24px;border-radius:12px;background:{c['track']};position:relative;flex:0 0 40px}}
.sw::after{{content:'';position:absolute;width:18px;height:18px;border-radius:50%;background:#FAFAFA;
  top:3px;left:3px;box-shadow:0 1px 2px rgba(0,0,0,.35)}}
.sw.on{{background:{c['primary_a50']}}}
.sw.on::after{{left:19px;background:{c['primary']}}}
/* select */
.sel{{min-width:150px;height:36px;border:1px solid {c['outline']};border-radius:4px;display:flex;
  align-items:center;padding:0 8px 0 12px;font-size:13px;color:{c['text']};flex:0 0 auto;gap:8px}}
.sel .v{{flex:1}}
.sel svg{{width:16px;height:16px;fill:{c['text2']}}}
/* toggle group */
.tg{{display:flex;border:1px solid {c['outline']};border-radius:4px;overflow:hidden;height:32px}}
.tg span{{padding:0 14px;display:flex;align-items:center;font-size:12px;color:{c['text']}}}
.tg span.on{{background:{c['primary_a08']};color:{c['primary']};font-weight:500}}
.tg span+span{{border-left:1px solid {c['outline']}}}
/* chips */
.chips{{display:flex;gap:8px;flex-wrap:wrap;margin-bottom:4px}}
.chip{{height:28px;padding:0 12px;border:1px solid {c['outline']};border-radius:14px;display:flex;
  align-items:center;font-size:12px;color:{c['text']}}}
.chip.on{{background:{c['primary']};border-color:{c['primary']};color:#fff}}
/* table */
table{{width:100%;border-collapse:collapse;table-layout:fixed}}
th{{font-size:11px;font-weight:500;color:{c['text2']};text-align:left;padding:8px 8px;border-bottom:1px solid {c['divider']}}}
td{{font-size:13px;padding:0 8px;height:36px;border-bottom:1px solid {c['divider']};white-space:nowrap;
  overflow:hidden;text-overflow:ellipsis}}
td.num{{text-align:right;font-variant-numeric:tabular-nums}}
td .u{{font-size:11px;color:{c['text2']}}}
.cb{{width:16px;height:16px;border:2px solid {c['text3']};border-radius:2px;display:inline-block;vertical-align:-3px}}
.cb.on{{background:{c['primary']};border-color:{c['primary']};position:relative}}
.cb.on::after{{content:'';position:absolute;left:4.5px;top:1px;width:3.5px;height:8px;
  border:solid #fff;border-width:0 2px 2px 0;transform:rotate(45deg)}}
/* buttons */
.btn{{height:34px;padding:0 16px;border-radius:4px;font-size:12px;font-weight:500;letter-spacing:.4px;
  display:flex;align-items:center;justify-content:center}}
.btn.contained{{background:{c['primary']};color:#fff;box-shadow:0 1px 3px rgba(0,0,0,.2)}}
.btn.outlined{{border:1px solid {c['outline']};color:{c['primary']}}}
.btn.text{{color:{c['primary']}}}
.warn{{color:{c['warn']}}}.err{{color:{c['err']}}}
.status{{border:1px solid {c['divider']};border-radius:4px;padding:10px 12px;display:flex;align-items:center;gap:8px;
  font-size:12px;color:{c['text']}}}
.dot{{width:8px;height:8px;border-radius:50%;background:{c['ok']};flex:0 0 8px}}
.bar{{background:{c['paper']};border:1px solid {c['divider']};border-radius:10px;padding:9px 12px;
  display:flex;align-items:baseline;gap:7px;font-size:11.5px;font-variant-numeric:tabular-nums;
  white-space:nowrap;overflow:hidden}}
.bar .g{{font-size:10px;font-weight:500;color:{c['text2']};letter-spacing:.3px}}
.bar .sep{{width:1px;height:12px;background:{c['divider']};flex:0 0 1px;align-self:center}}
.bar .u{{font-size:9.5px;color:{c['text2']};margin-left:1px}}
.actions{{margin-top:auto;display:flex;justify-content:flex-end;gap:8px;padding-top:4px}}
"""

ICON = {
 "tune": '<svg viewBox="0 0 24 24"><path d="M3 17v2h6v-2H3zM3 5v2h10V5H3zm10 16v-2h8v-2h-8v-2h-2v6h2zM7 9v2H3v2h4v2h2V9H7zm14 4v-2H11v2h10zm-6-4h2V7h4V5h-4V3h-2v6z"/></svg>',
 "dash": '<svg viewBox="0 0 24 24"><path d="M3 3h8v8H3V3zm10 0h8v5h-8V3zM3 13h8v8H3v-8zm10 7v-8h8v8h-8z"/></svg>',
 "list": '<svg viewBox="0 0 24 24"><path d="M3 13h2v-2H3v2zm0 4h2v-2H3v2zm0-8h2V7H3v2zm4 4h14v-2H7v2zm0 4h14v-2H7v2zM7 7v2h14V7H7z"/></svg>',
 "warn": '<svg viewBox="0 0 24 24"><path d="M1 21h22L12 2 1 21zm12-3h-2v-2h2v2zm0-4h-2v-4h2v4z"/></svg>',
 "chip": '<svg viewBox="0 0 24 24"><path d="M15 9H9v6h6V9zm-2 4h-2v-2h2v2zm8-2V9h-2V7a2 2 0 0 0-2-2h-2V3h-2v2h-2V3H7v2H5a2 2 0 0 0-2 2v2H1v2h2v2H1v2h2v2a2 2 0 0 0 2 2h2v2h2v-2h2v2h2v-2h2a2 2 0 0 0 2-2v-2h2v-2h-2v-2h2zm-4 6H7V7h10v10z"/></svg>',
 "info": '<svg viewBox="0 0 24 24"><path d="M11 7h2v2h-2V7zm0 4h2v6h-2v-6zm1-9a10 10 0 1 0 0 20 10 10 0 0 0 0-20z"/></svg>',
 "close": '<svg viewBox="0 0 24 24"><path d="M19 6.4L17.6 5 12 10.6 6.4 5 5 6.4 10.6 12 5 17.6 6.4 19 12 13.4 17.6 19 19 17.6 13.4 12z"/></svg>',
 "down": '<svg viewBox="0 0 24 24"><path d="M7 10l5 5 5-5z"/></svg>',
 "up": '<svg viewBox="0 0 24 24"><path d="M7 14l5-5 5 5z"/></svg>',
}

def shell(theme, page, content, title="设置"):
    c = DARK if theme == "dark" else LIGHT
    navs = [("tune","主界面"),("dash","横条"),("list","监控项"),("warn","阈值"),("chip","硬件"),("info","关于")]
    nav = "".join(
        f'<div class="nav{" on" if n==page else ""}">{ICON[k]}<span>{n}</span></div>'
        for k,n in navs)
    return f"""<!doctype html><html><head><meta charset="utf-8"><style>{css(c)}</style></head><body>
<div class="appbar"><div class="t">{title}</div><div class="iconbtn">{ICON['close']}</div></div>
<div class="main">
  <div class="drawer">
    <div class="brand"><div class="n">SideStrip</div><div class="s">副屏性能监控</div></div>
    {nav}
    <div class="ver">v2.3</div>
  </div>
  <div class="content">{content}</div>
</div></body></html>"""

def sw(on): return f'<div class="sw{" on" if on else ""}"></div>'
def sel(v):
    return f'<div class="sel"><span class="v">{v}</span>{ICON["down"]}</div>'
def row(lab, ctrl, sub=None):
    s = f'<div class="sub">{sub}</div>' if sub else ""
    return f'<div class="row"><div class="lab">{lab}{s}</div>{ctrl}</div>'

PAGE_MAIN = f"""
<div class="card">
  <div class="ct">启动与托盘</div>
  {row("开机启动", sw(True), "以计划任务在登录时启动，最高权限")}
  {row("显示托盘图标", sw(True))}
  {row("双击托盘", sel("打开设置"))}
  {row("鼠标穿透", sw(False))}
</div>
<div class="card">
  <div class="ct">窗口</div>
  {row("启动时停靠显示器", sel("DISPLAY2 · 副屏"))}
  {row("记住窗口位置", sw(True))}
  <div class="divider"></div>
  <div class="cap">开启鼠标穿透时会强制保留托盘图标，可从托盘菜单随时恢复，避免窗口点不到也退不出。</div>
</div>
"""

PAGE_BAR = f"""
<div class="card">
  <div class="ct">外观</div>
  {row("主题", sel("浅色"))}
  {row("配色", sel("Material Blue"))}
  {row("停靠显示器", sel("DISPLAY2 · 副屏"))}
</div>
<div class="card">
  <div class="ct">数值字体</div>
  {row("字体", sel("Roboto"))}
  {row("字号", sel("13.5"))}
  {row("粗细", '<div class="tg"><span>常规</span><span class="on">加粗</span></div>')}
  {row("分组顺序", '<div style="display:flex;align-items:center;gap:6px">' +
      '<div class="sel" style="min-width:120px"><span class="v">CPU</span>' + ICON["down"] + '</div>' +
      '<div class="iconbtn mini">' + ICON["up"] + '</div>' +
      '<div class="iconbtn mini">' + ICON["down"] + '</div></div>')}
</div>
<div class="card">
  <div class="ct">预览</div>
  <div class="bar">
    <span class="g">CPU</span><span>15<span class="u">%</span></span><span>53<span class="u">°C</span></span>
    <span class="sep"></span>
    <span class="g">GPU</span><span>27<span class="u">%</span></span><span>53<span class="u">°C</span></span>
    <span class="sep"></span>
    <span class="g">内存</span><span>17.4<span class="u">GiB</span></span>
    <span class="sep"></span>
    <span class="g">网络</span><span>↑1.5<span class="u">KiB/s</span></span><span>↓2.3<span class="u">KiB/s</span></span>
  </div>
</div>
"""

def metric_rows():
    rows = [
        (True,"CPU 使用率","CPU","自动","15%"),
        (True,"CPU 温度","CPU温","自动","53°C"),
        (True,"GPU 使用率","GPU","自动","27%"),
        (True,"GPU 温度","GPU温","自动","53°C"),
        (True,"已用物理内存","内存","自动","17.4 GiB"),
        (True,"磁盘读取","读","自动","11.4 MB/s"),
        (True,"网络下行","↓","自动","1.5 KiB/s"),
        (True,"运行时间","运行","自动","4天 12:03"),
        (False,"今日上传合计","日上传","自动","2.1 GiB"),
        (False,"今日下载合计","日下载","自动","8.7 GiB"),
    ]
    out = ""
    for on, name, short, prec, val in rows:
        out += (f'<tr><td style="width:34px"><span class="cb{" on" if on else ""}"></span></td>'
                f'<td>{name}</td><td style="color:#00000099">{short}</td>'
                f'<td style="color:#00000099">{prec}</td><td class="num">{val}</td>'
                f'<td style="width:64px;color:#00000061">↑ ↓</td></tr>')
    return out

PAGE_METRICS = f"""
<div class="card" style="padding-bottom:8px">
  <div class="chips">
    <div class="chip on">全部</div><div class="chip">DASH</div><div class="chip">CPU</div>
    <div class="chip">GPU</div><div class="chip">HOST</div><div class="chip">NET</div><div class="chip">DATA</div>
  </div>
  <table>
    <colgroup><col style="width:34px"><col><col style="width:72px"><col style="width:56px"><col style="width:92px"><col style="width:64px"></colgroup>
    <thead><tr><th></th><th>指标</th><th>简称</th><th>精度</th><th style="text-align:right">当前值</th><th>顺序</th></tr></thead>
    <tbody>{metric_rows()}</tbody>
  </table>
  <div class="cap" style="padding-top:8px">34 项目录 · 已勾选 8 项 · 顺序即横条从左到右</div>
</div>
"""

PAGE_THRESH = f"""
<div class="card">
  <div style="display:flex;align-items:center;gap:8px;margin-bottom:8px">
    <div class="tg"><span class="on">已选指标</span><span>全部指标</span></div>
    <div style="flex:1"></div>
    <div class="btn text">推荐值</div><div class="btn text">清空</div>
  </div>
  <table>
    <colgroup><col><col style="width:110px"><col style="width:110px"></colgroup>
    <thead><tr><th>指标</th><th>警告</th><th>严重</th></tr></thead>
    <tbody>
      <tr><td>CPU 使用率 <span class="u">%</span></td><td class="num warn">80</td><td class="num err">95</td></tr>
      <tr><td>CPU 温度 <span class="u">°C</span></td><td class="num warn">80</td><td class="num err">90</td></tr>
      <tr><td>GPU 使用率 <span class="u">%</span></td><td class="num warn">85</td><td class="num err">95</td></tr>
      <tr><td>GPU 温度 <span class="u">°C</span></td><td class="num warn">78</td><td class="num err">86</td></tr>
      <tr><td>已用物理内存 <span class="u">GiB</span></td><td class="num warn">27</td><td class="num err">30</td></tr>
      <tr><td>CPU 频率 <span class="u">GHz</span></td><td class="num" style="color:#00000061">—</td><td class="num" style="color:#00000061">—</td></tr>
      <tr><td>网络下行 <span class="u">KiB/s</span></td><td class="num" style="color:#00000061">—</td><td class="num" style="color:#00000061">—</td></tr>
    </tbody>
  </table>
  <div class="cap" style="padding-top:8px">数值 ≥ 警告变琥珀色，≥ 严重变红色；留空表示不告警。</div>
</div>
"""

PAGE_HW = f"""
<div class="card">
  <div class="ct">采集</div>
  {row("刷新间隔", sel("1 秒"))}
  {row("默认显卡", sel("AMD Radeon RX 5600 XT"))}
</div>
<div class="card">
  <div class="ct">硬件权限</div>
  <div class="status"><span class="dot"></span><span style="flex:1">已获得管理员权限，PawnIO 设备可访问</span>
    <div class="btn outlined">刷新设备</div></div>
  <div class="cap" style="padding-top:8px">普通权限下 CPU 频率、部分风扇等传感器不可读，对应项会显示 “—”。</div>
</div>
<div class="card">
  <div class="ct">传感器</div>
  <div class="cap">已连接 LibreHardwareMonitor 0.9.6 · 209 个原始传感器 · 采集进程内存占用 38 MB</div>
</div>
"""

PAGE_ABOUT = f"""
<div class="card">
  <div style="display:flex;align-items:baseline;gap:12px;margin-bottom:10px">
    <div style="font-size:34px;font-weight:400;letter-spacing:-.5px">v2.3</div>
    <div class="cap">Material 版设置界面</div>
  </div>
  <div class="divider"></div>
  {row("运行时", '<span class="cap">.NET Framework 4.x · WinForms</span>')}
  {row("数据来源", '<span class="cap">LibreHardwareMonitor · Windows PDH</span>')}
  {row("设计参考", '<span class="cap">Material Design 3 · MUI</span>')}
  {row("许可", '<span class="cap">MPL 2.0（LibreHardwareMonitor）</span>')}
</div>
"""

PAGES = [
    ("main", "主界面", PAGE_MAIN),
    ("bar", "横条", PAGE_BAR),
    ("metrics", "监控项", PAGE_METRICS),
    ("threshold", "阈值", PAGE_THRESH),
    ("hardware", "硬件", PAGE_HW),
    ("about", "关于", PAGE_ABOUT),
]

for theme in ("light", "dark"):
    names = [p for p in PAGES] if theme == "light" else [p for p in PAGES if p[0] in ("main","metrics")]
    for key, title, content in names:
        html = shell(theme, title, content)
        path = os.path.join(OUT, f"{theme}-{key}.html")
        io.open(path, "w", encoding="utf-8").write(html)
        print(path)
