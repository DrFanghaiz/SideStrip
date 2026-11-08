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
        "internal sealed class GlyphButton : ActionButton\n{\n    public bool SettingsGlyph;\n    public string Glyph;",
        "internal sealed class GlyphButton : ActionButton\n{\n    public bool SettingsGlyph;\n    public string Glyph;\n    // Optional explicit tint for glyphs that sit on a coloured surface (the app bar).\n    public Color? Tint;",
    ),
    (
        "        Ui.Icon(g,Glyph??(SettingsGlyph?\"settings\":\"close\"),Colors.Muted,(Width-18*s)/2,(Height-18*s)/2,18*s);",
        "        Ui.Icon(g,Glyph??(SettingsGlyph?\"settings\":\"close\"),Tint??Colors.Muted,(Width-18*s)/2,(Height-18*s)/2,18*s);",
    ),
])

patch(base + "SettingsForm.cs", [
    (
        'Card(styleCard,"主题、配色与数值字体")',
        'Card(styleCard,"主题与数值字体")',
    ),
    (
        "        dismiss.Click+=delegate{Close();};appBar.Controls.Add(dismiss);",
        "        dismiss.Click+=delegate{Close();};dismiss.Tint=colors.AppBarInk;appBar.Controls.Add(dismiss);",
    ),
    (
        "        dismiss.Colors=colors;dismiss.BackColor=colors.AppBar;dismiss.ForeColor=colors.AppBarInk;",
        "        dismiss.Colors=colors;dismiss.BackColor=colors.AppBar;dismiss.ForeColor=colors.AppBarInk;dismiss.Tint=colors.AppBarInk;dismiss.Invalidate();",
    ),
])
