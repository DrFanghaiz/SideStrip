import io

def patch(path, pairs):
    raw = io.open(path, "rb").read()
    bom = raw.startswith(b"\xef\xbb\xbf")
    s = raw.decode("utf-8-sig")
    for old, new in pairs:
        n = s.count(old)
        assert n == 1, "expected 1 match, got %d for: %s" % (n, old[:70])
        s = s.replace(old, new, 1)
    io.open(path, "w", encoding="utf-8-sig" if bom else "utf-8", newline="\n").write(s)
    print("patched", path)

base = r"E:\Projects\QQ wfii monitor\SideStrip\\"

# ---------- SettingCard + NavItem (SettingsControls.cs) ----------
patch(base + "SettingsControls.cs", [
    (
        "        if(selected)Ui.Fill(g,Colors.Hover,bounds,8*ScaleFactor);\n"
        "        else if(hover.Value>0)Ui.Fill(g,Ui.Blend(BackColor,Colors.Hover,hover.Value*0.6f),bounds,8*ScaleFactor);",
        "        if(selected)Ui.Fill(g,Colors.Hover,bounds,4*ScaleFactor);\n"
        "        else if(hover.Value>0)Ui.Fill(g,Ui.Blend(BackColor,Colors.Hover,hover.Value*0.6f),bounds,4*ScaleFactor);",
    ),
    (
        "        TextRenderer.DrawText(g,Text,Font,textRect,selected?Colors.Ink:Colors.Muted,",
        "        TextRenderer.DrawText(g,Text,Font,textRect,selected?Colors.Accent:Colors.Ink,",
    ),
    (
        "    private int Pad{get{return (int)Math.Round(20*ScaleFactor);}}",
        "    private int Pad{get{return (int)Math.Round(16*ScaleFactor);}}",
    ),
    (
        "        var bounds=new RectangleF(0,0,Width-1,Height-1);\n"
        "        Ui.Fill(g,Colors.Surface,bounds,10*ScaleFactor);\n"
        "        using(var path=Ui.Round(bounds,10*ScaleFactor))using(var pen=new Pen(Colors.Line,1f))g.DrawPath(pen,path);",
        "        // Material 3 elevated surface: 4 DIP radius, soft shadow in light, hairline in dark.\n"
        "        var bounds=new RectangleF(0,1,Width-1,Height-2);\n"
        "        if(!Colors.Dark)Ui.Lift(g,bounds,4*ScaleFactor,26);\n"
        "        Ui.Fill(g,Colors.Surface,bounds,4*ScaleFactor);\n"
        "        if(Colors.CardBorder.A>0)using(var path=Ui.Round(bounds,4*ScaleFactor))using(var pen=new Pen(Colors.CardBorder,1f))g.DrawPath(pen,path);",
    ),
])

# ---------- SegmentedChoice (Appearance.cs) ----------
patch(base + "Appearance.cs", [
    (
        "        Ui.Fill(g,Colors.Hover,new RectangleF(0,0,Width-1,Height-1),8*ScaleFactor);\n"
        "        float inset=3*ScaleFactor,width=(Width-2*inset)/options.Length;\n"
        "        var thumb=new RectangleF(inset+indicator.Value*width,inset,width,Height-2*inset);\n"
        "        Ui.Lift(g,thumb,6*ScaleFactor,14);\n"
        "        Ui.Fill(g,Colors.Selected,thumb,6*ScaleFactor);",
        "        // Material 3 segmented button: outlined track, filled primary segment, 4 DIP radius.\n"
        "        float radius=4*ScaleFactor;\n"
        "        var track=new RectangleF(0.5f,0.5f,Width-1,Height-1);\n"
        "        Ui.Fill(g,Colors.Surface,track,radius);\n"
        "        using(var path=Ui.Round(track,radius))using(var pen=new Pen(Ui.Blend(Colors.Line,Colors.Muted,0.3f),1f))g.DrawPath(pen,path);\n"
        "        float inset=2*ScaleFactor,width=(Width-2*inset)/options.Length;\n"
        "        var thumb=new RectangleF(inset+indicator.Value*width,inset,width,Height-2*inset);\n"
        "        Ui.Fill(g,Colors.Accent,thumb,radius);",
    ),
    (
        "            TextRenderer.DrawText(e.Graphics,Text,group.Font,ClientRectangle,Checked?group.Colors.Ink:group.Colors.Muted,",
        "            TextRenderer.DrawText(e.Graphics,Text,group.Font,ClientRectangle,Checked?group.Colors.AppBarInk:group.Colors.Ink,",
    ),
])
