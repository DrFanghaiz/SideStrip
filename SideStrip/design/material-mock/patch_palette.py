import io

p = r"E:\Projects\QQ wfii monitor\SideStrip\Appearance.cs"
raw = io.open(p, "rb").read()
bom = raw.startswith(b"\xef\xbb\xbf")
s = raw.decode("utf-8-sig")
lines = s.split("\n")

new = '''    public Color Background, Surface, Bar, Ink, Muted, Line, Accent, Action, Hover, Selected, SwitchOff, Warning, Warn, Critical;
    // Material 3 roles that have no Apple/Claude counterpart.
    public Color AppBar, AppBarInk, CardBorder, Track;
    public bool Dark;
    public static Palette For(string theme,string accent)
    {
        bool dark = theme == "Dark";
        if (theme == "System")
            using (var key = Registry.CurrentUser.OpenSubKey(@"Software\\Microsoft\\Windows\\CurrentVersion\\Themes\\Personalize"))
                dark = key != null && Convert.ToInt32(key.GetValue("AppsUseLightTheme", 1)) == 0;
        // Single Material palette: the legacy accent argument is accepted for settings
        // compatibility but no longer changes any colour.
        return dark ? new Palette {
            Dark = true, Background = Color.FromArgb(18,18,18), Surface = Color.FromArgb(30,30,30), Bar = Color.FromArgb(30,30,30),
            Ink = Color.FromArgb(230,224,233), Muted = Color.FromArgb(160,160,160), Line = Color.FromArgb(44,44,44),
            Accent = Color.FromArgb(144,202,249), Action = Color.FromArgb(144,202,249), Hover = Color.FromArgb(32,40,48),
            Selected = Color.FromArgb(30,58,95), SwitchOff = Color.FromArgb(74,74,74), Warning = Color.FromArgb(255,183,77),
            Warn = Color.FromArgb(255,183,77), Critical = Color.FromArgb(239,83,80),
            AppBar = Color.FromArgb(30,30,30), AppBarInk = Color.FromArgb(230,224,233),
            CardBorder = Color.FromArgb(31,255,255,255), Track = Color.FromArgb(58,58,58)
        } : new Palette {
            Background = Color.FromArgb(245,245,245), Surface = Color.White, Bar = Color.White,
            Ink = Color.FromArgb(33,33,33), Muted = Color.FromArgb(102,102,102), Line = Color.FromArgb(224,224,224),
            Accent = Color.FromArgb(25,118,210), Action = Color.FromArgb(21,101,192), Hover = Color.FromArgb(237,244,252),
            Selected = Color.FromArgb(227,242,253), SwitchOff = Color.FromArgb(189,189,189), Warning = Color.FromArgb(237,108,2),
            Warn = Color.FromArgb(237,108,2), Critical = Color.FromArgb(211,47,47),
            AppBar = Color.FromArgb(25,118,210), AppBarInk = Color.White,
            CardBorder = Color.Transparent, Track = Color.FromArgb(224,224,224)
        };
    }'''

assert lines[12].strip().startswith("public Color Background"), lines[12]
assert lines[47].strip() == "}" and lines[48].strip() == "}", (lines[47], lines[48])
out = lines[:12] + new.split("\n") + lines[48:]
data = "\n".join(out)
io.open(p, "w", encoding="utf-8-sig" if bom else "utf-8", newline="\n").write(data)
print("bom=%s ok" % bom)
