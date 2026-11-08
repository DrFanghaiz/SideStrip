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
        "            TextRenderer.DrawText(e.Graphics,Text,group.Font,ClientRectangle,Checked?group.Colors.AppBarInk:group.Colors.Ink,",
        "            var textColor=group.Colors.Ink;\n"
        "            if(Checked){var accent=group.Colors.Accent;textColor=(accent.R*0.299f+accent.G*0.587f+accent.B*0.114f)>150f?Color.FromArgb(30,30,30):Color.White;}\n"
        "            TextRenderer.DrawText(e.Graphics,Text,group.Font,ClientRectangle,textColor,",
    ),
])

patch(base + "SettingsForm.cs", [
    (
        "        accentLabel.SetBounds(pad,cy,labelW,rowH);\n"
        "        accentChoice.SetBounds(pad+fieldOff,cy+rowMid,fieldW,ctrlH);cy+=rowH;",
        "        // Material ships a single palette: the legacy accent picker stays alive for\n"
        "        // settings compatibility but is no longer shown.\n"
        "        accentLabel.Visible=false;accentChoice.Visible=false;",
    ),
])
