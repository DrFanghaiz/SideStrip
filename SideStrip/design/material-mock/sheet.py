import os
from PIL import Image, ImageDraw, ImageFont

shots = r"E:\Projects\QQ wfii monitor\SideStrip\bin-v2.2\screenshots-material"
pages = [("main", "主界面"), ("bar", "横条"), ("metrics", "监控项"),
         ("threshold", "阈值"), ("hardware", "硬件"), ("about", "关于")]
tw, th = 570, 435
cols, rows = 4, 3
pad, gap, labelh = 22, 16, 34
W = pad * 2 + cols * tw + (cols - 1) * gap
H = pad * 2 + rows * (th + labelh) + (rows - 1) * gap
sheet = Image.new("RGB", (W, H), "#E9EAEE")
d = ImageDraw.Draw(sheet)
font = None
for name in ("msyh.ttc", "msyhbd.ttc", "simhei.ttf"):
    p = os.path.join(r"C:\Windows\Fonts", name)
    if os.path.exists(p):
        font = ImageFont.truetype(p, 20)
        break
if font is None:
    font = ImageFont.load_default()

items = [("light-" + k, "浅色 · " + v) for k, v in pages] + \
        [("dark-" + k, "深色 · " + v) for k, v in pages]
for i, (key, label) in enumerate(items):
    path = os.path.join(shots, key + ".png")
    if not os.path.exists(path):
        continue
    im = Image.open(path).convert("RGB").resize((tw, th), Image.LANCZOS)
    c, r = i % cols, i // cols
    x = pad + c * (tw + gap)
    y = pad + r * (th + labelh + gap)
    d.text((x + 2, y + 6), label, fill="#33363B", font=font)
    sheet.paste(im, (x, y + labelh))
    d.rectangle([x, y + labelh, x + tw - 1, y + labelh + th - 1], outline="#C9CCD2")
out = os.path.join(shots, "00-overview.png")
sheet.save(out, "PNG")
print(out, sheet.size)
