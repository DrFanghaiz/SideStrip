import io

p = r"E:\Projects\QQ wfii monitor\SideStrip\SettingsForm.cs"
raw = io.open(p, "rb").read()
bom = raw.startswith(b"\xef\xbb\xbf")
s = raw.decode("utf-8-sig")

pairs = [
    ("        int sideW=P(160),actionH=P(56),appH=P(56);",
     "        int sideW=P(160),actionH=P(56),appH=P(48);"),
    ("            pageTitles[i].SetBounds(m,P(18),titleWidth,P(30));\n"
     "            pageDescs[i].SetBounds(m,P(48),inner,P(16));",
     "            pageTitles[i].SetBounds(m,P(14),titleWidth,P(30));\n"
     "            pageDescs[i].SetBounds(m,P(44),inner,P(16));"),
    ("        int gridTop=P(76);", "        int gridTop=P(68);"),
    ("        dismiss.SetBounds(appBar.Width-P(44),P(14),P(28),P(28));dismiss.BringToFront();",
     "        dismiss.SetBounds(appBar.Width-P(42),P(10),P(28),P(28));dismiss.BringToFront();"),
]
for old, new in pairs:
    n = s.count(old)
    assert n == 1, "expected 1, got %d: %r" % (n, old[:60])
    s = s.replace(old, new, 1)
io.open(p, "w", encoding="utf-8-sig" if bom else "utf-8", newline="\n").write(s)
print("ok")
