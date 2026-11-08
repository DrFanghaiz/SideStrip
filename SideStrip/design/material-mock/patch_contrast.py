import io

def patch(path, pairs):
    raw = io.open(path, "rb").read()
    bom = raw.startswith(b"\xef\xbb\xbf")
    s = raw.decode("utf-8-sig")
    for old, new in pairs:
        n = s.count(old)
        assert n == 1, "expected 1, got %d: %r" % (n, old[:70])
        s = s.replace(old, new, 1)
    io.open(path, "w", encoding="utf-8-sig" if bom else "utf-8", newline="\n").write(s)
    print("patched", path)

base = r"E:\Projects\QQ wfii monitor\SideStrip\\"

patch(base + "Appearance.cs", [
    (
        "        if(on)\n        {\n            Fill(g,action,target,radius);\n            using(var pen=new Pen(Color.White,1.35f*scale))",
        "        if(on)\n        {\n            Fill(g,action,target,radius);\n"
        "            // Material check mark: dark tick on a light (dark-theme) primary, white otherwise.\n"
        "            Color mark=(action.R*0.299f+action.G*0.587f+action.B*0.114f)>150f?Color.FromArgb(30,30,30):Color.White;\n"
        "            using(var pen=new Pen(mark,1.35f*scale))",
    ),
])

patch(base + "SettingsForm.cs", [
    (
        "                row.DefaultCellStyle.BackColor=colors.Hover;row.DefaultCellStyle.SelectionBackColor=colors.Hover;",
        "                row.DefaultCellStyle.BackColor=colors.Background;row.DefaultCellStyle.SelectionBackColor=colors.Background;",
    ),
])
