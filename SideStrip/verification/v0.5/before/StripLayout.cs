using System;
using System.Drawing;

internal sealed class StripCell
{
    public string Id;
    public Rectangle Bounds;
}

internal sealed class StripLayoutResult
{
    public StripCell[] Cells;
    public int Width, Height, RowCount;
}

internal static class StripLayout
{
    public static StripLayoutResult Create(string[] ids, int[] widths, int availableWidth, int maxHeight, float scale)
    {
        if (ids.Length == 0) throw new ArgumentException("请至少选择一项监控指标。");
        int padding = Pixels(8, scale), tools = Pixels(68, scale);
        if (availableWidth < padding * 2 + tools)
            throw new ArgumentException("显示器过窄，无法容纳设置和菜单按钮，请更换更宽的显示器。");

        var cells = new StripCell[ids.Length];
        int row = 0, x = padding, right = availableWidth - padding - tools;
        for (int i = 0; i < ids.Length; i++)
        {
            if (widths[i] > availableWidth - padding * 2)
                throw new ArgumentException("显示器无法完整容纳一个指标，请取消该指标或更换更宽的显示器。");
            if (x + widths[i] > right)
            {
                row++;
                x = padding;
                right = availableWidth - padding;
            }
            int top = Pixels(4 + row * 28, scale);
            int bottom = Pixels(4 + (row + 1) * 28, scale);
            cells[i] = new StripCell { Id = ids[i], Bounds = new Rectangle(x, top, widths[i], bottom - top) };
            x += widths[i];
        }
        int rows = row + 1, height = Pixels(8 + rows * 28, scale);
        if (height > maxHeight)
            throw new ArgumentException("已选 " + ids.Length + " 项需要 " + rows + " 行（" + height +
                " 像素），超过当前显示器可预留的 " + maxHeight + " 像素。请减少指标或更换显示器。");
        return new StripLayoutResult { Cells = cells, Width = availableWidth, Height = height, RowCount = rows };
    }

    private static int Pixels(int dip, float scale) { return (int)Math.Round(dip * scale); }
}
