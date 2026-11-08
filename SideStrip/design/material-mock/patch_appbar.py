import io

p = r"E:\Projects\QQ wfii monitor\SideStrip\SettingsForm.cs"
raw = io.open(p, "rb").read()
bom = raw.startswith(b"\xef\xbb\xbf")
s = raw.decode("utf-8-sig")

pairs = [
    (
        "    private readonly GlyphButton dismiss=new GlyphButton();\n",
        "    private readonly GlyphButton dismiss=new GlyphButton();\n"
        "    private readonly Panel appBar=new Panel();\n"
        "    private readonly Label appBarTitle=new Label();\n"
        "    private Font appBarFont;\n",
    ),
    (
        "        Font=bodyFont;colors=Palette.For(current.Theme,current.Accent);\n",
        "        appBarFont=new Font(\"Microsoft YaHei UI\",18*scale,FontStyle.Regular,GraphicsUnit.Pixel);\n"
        "        Font=bodyFont;colors=Palette.For(current.Theme,current.Accent);\n",
    ),
    (
        "        // Left navigation rail: title, three keyboard-operable pages and a quiet version stamp.\n"
        "        sidebar.Name=\"settingsSidebar\";",
        "        // Material top app bar: title on the left, close affordance on the right.\n"
        "        appBar.Name=\"settingsAppBar\";appBar.TabIndex=0;appBar.BackColor=colors.AppBar;Controls.Add(appBar);\n"
        "        appBar.Paint+=delegate(object sender,PaintEventArgs e){if(colors==null)return;using(var pen=new Pen(Color.FromArgb(colors.Dark?64:26,0,0,0),1f))e.Graphics.DrawLine(pen,0,appBar.Height-1,appBar.Width,appBar.Height-1);};\n"
        "        appBarTitle.Name=\"appBarTitle\";appBarTitle.Text=\"设置\";appBarTitle.AutoSize=false;appBarTitle.Font=appBarFont;\n"
        "        appBarTitle.ForeColor=colors.AppBarInk;appBarTitle.BackColor=colors.AppBar;\n"
        "        appBarTitle.TextAlign=ContentAlignment.MiddleLeft;appBarTitle.MouseDown+=DragWindow;appBar.Controls.Add(appBarTitle);\n"
        "        // Left navigation rail: title, three keyboard-operable pages and a quiet version stamp.\n"
        "        sidebar.Name=\"settingsSidebar\";",
    ),
    (
        "        dismiss.Click+=delegate{Close();};Controls.Add(dismiss);",
        "        dismiss.Click+=delegate{Close();};appBar.Controls.Add(dismiss);",
    ),
    (
        "        int clientW=ClientSize.Width,clientH=ClientSize.Height;\n"
        "        int sideW=P(160),actionH=P(56);\n"
        "        int contentW=Math.Max(P(320),clientW-sideW);\n"
        "        int pageW=contentW,pageH=Math.Max(P(200),clientH-actionH);\n"
        "        sidebar.SetBounds(0,0,sideW,clientH);\n"
        "        content.SetBounds(sideW,0,contentW,clientH);",
        "        int clientW=ClientSize.Width,clientH=ClientSize.Height;\n"
        "        int sideW=P(160),actionH=P(56),appH=P(56);\n"
        "        int contentW=Math.Max(P(320),clientW-sideW);\n"
        "        int pageW=contentW,pageH=Math.Max(P(200),clientH-appH-actionH);\n"
        "        appBar.SetBounds(0,0,clientW,appH);\n"
        "        appBarTitle.SetBounds(P(20),0,Math.Max(P(120),clientW-P(120)),appH);\n"
        "        sidebar.SetBounds(0,appH,sideW,clientH-appH);\n"
        "        content.SetBounds(sideW,appH,contentW,clientH-appH);",
    ),
    (
        "        version.SetBounds(P(20),clientH-P(20)-P(16),P(120),P(16));",
        "        version.SetBounds(P(20),clientH-appH-P(20)-P(16),P(120),P(16));",
    ),
    (
        "        dismiss.SetBounds(ClientSize.Width-P(40),P(14),P(22),P(22));dismiss.BringToFront();",
        "        dismiss.SetBounds(appBar.Width-P(44),P(14),P(28),P(28));dismiss.BringToFront();",
    ),
    (
        "        actionBar.BackColor=colors.Surface;",
        "        actionBar.BackColor=colors.Surface;\n"
        "        appBar.BackColor=colors.AppBar;appBarTitle.BackColor=colors.AppBar;appBarTitle.ForeColor=colors.AppBarInk;\n"
        "        dismiss.Colors=colors;dismiss.BackColor=colors.AppBar;dismiss.ForeColor=colors.AppBarInk;",
    ),
]

for old, new in pairs:
    n = s.count(old)
    assert n == 1, "expected 1 match, got %d for: %r" % (n, old[:80])
    s = s.replace(old, new, 1)

io.open(p, "w", encoding="utf-8-sig" if bom else "utf-8", newline="\n").write(s)
print("patched SettingsForm.cs")
