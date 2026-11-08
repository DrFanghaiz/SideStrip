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

patch(base + "AppSettings.cs", [
    ('internal const string Version = "v2.2";', 'internal const string Version = "v2.3";'),
])

patch(base + "AssemblyInfo.cs", [
    ('AssemblyVersion("2.2.0.0")', 'AssemblyVersion("2.3.0.0")'),
    ('AssemblyFileVersion("2.2.0.0")', 'AssemblyFileVersion("2.3.0.0")'),
])

patch(base + "SettingsForm.cs", [
    (
        'LabelAt(aboutCard,"Apple HIG · Claude Design System · LiteMonitor",164,114,340,32,smallFont);',
        'LabelAt(aboutCard,"Material Design 3 · LiteMonitor 信息架构",164,114,340,32,smallFont);',
    ),
    (
        'if(child==statusFrame){statusFrame.BackColor=colors.Hover;permission.BackColor=colors.Hover;permission.ForeColor=colors.Ink;}',
        'if(child==statusFrame){statusFrame.BackColor=colors.Background;permission.BackColor=colors.Background;permission.ForeColor=colors.Ink;}',
    ),
])
