from PIL import Image, ImageDraw
S = 1024
img = Image.new("RGBA", (S, S), (0,0,0,0))
d = ImageDraw.Draw(img)
u = S/100.0
accent = (25,118,210,255)
d.rounded_rectangle([0,0,S-1,S-1], radius=22*u, fill=accent)
# three ascending bars, bottom-aligned
bars = [(21,46,74),(43,30,74),(65,14,74)]
w = 14*u
for x0,yt,yb in bars:
    d.rounded_rectangle([x0*u, yt*u, x0*u+w, yb*u], radius=4.5*u, fill=(255,255,255,255))
# baseline strip
d.rounded_rectangle([21*u, 82*u, 79*u, 87*u], radius=2.5*u, fill=(255,255,255,255))
img.save(r"E:\Projects\QQ wfii monitor\SideStrip\Assets\sidestrip.ico", format="ICO", sizes=[(16,16),(20,20),(24,24),(32,32),(40,40),(48,48),(64,64),(128,128),(256,256)])
img.resize((256,256), Image.LANCZOS).save(r"E:\Projects\QQ wfii monitor\SideStrip\Assets\sidestrip-256.png")
for sz in (16,24,32,48):
    img.resize((sz,sz), Image.LANCZOS).save(r"E:\Projects\QQ wfii monitor\SideStrip\Assets\preview-%d.png" % sz)
print("ok")
