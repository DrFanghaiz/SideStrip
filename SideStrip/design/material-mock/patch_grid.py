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

patch(base + "SettingsForm.cs", [
    (
        "        thresholdGrid.ColumnHeadersHeightSizeMode=DataGridViewColumnHeadersHeightSizeMode.DisableResizing;",
        "        thresholdGrid.ColumnHeadersBorderStyle=DataGridViewHeaderBorderStyle.None;thresholdGrid.EnableHeadersVisualStyles=false;\n"
        "        thresholdGrid.ColumnHeadersHeightSizeMode=DataGridViewColumnHeadersHeightSizeMode.DisableResizing;",
    ),
    (
        "        grid.ColumnHeadersDefaultCellStyle.BackColor=colors.Background;grid.ColumnHeadersDefaultCellStyle.ForeColor=colors.Muted;",
        "        grid.ColumnHeadersDefaultCellStyle.BackColor=colors.Surface;grid.ColumnHeadersDefaultCellStyle.ForeColor=colors.Muted;",
    ),
    (
        "        thresholdGrid.ColumnHeadersDefaultCellStyle.BackColor=colors.Background;thresholdGrid.ColumnHeadersDefaultCellStyle.ForeColor=colors.Muted;",
        "        thresholdGrid.ColumnHeadersDefaultCellStyle.BackColor=colors.Surface;thresholdGrid.ColumnHeadersDefaultCellStyle.ForeColor=colors.Muted;",
    ),
])
