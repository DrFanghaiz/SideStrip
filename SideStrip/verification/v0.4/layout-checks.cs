using System;
using System.Collections.Generic;
using System.Drawing;
using System.Web.Script.Serialization;

internal static class LayoutChecks
{
    private static readonly List<object> results = new List<object>();
    private static int passed, failed;

    private static int Main()
    {
        Run("single-row", delegate
        {
            var result = StripLayout.Create(new[] { "cpu", "gpu" }, new[] { 100, 100 }, 300, 500, 1);
            Assert(result.Height == 36 && result.RowCount == 1, "Single row must be 36 DIP.");
            Assert(result.Cells[0].Bounds == new Rectangle(8, 4, 100, 28), "First cell bounds.");
            Assert(result.Cells[1].Bounds.X == 108, "Cells must not add extra spacing.");
            CheckBounds(result, new[] { "cpu", "gpu" }, 300, 1);
        });
        Run("add-remove-reflow", delegate
        {
            var added = StripLayout.Create(new[] { "a", "b", "c" }, new[] { 100, 100, 100 }, 300, 500, 1);
            Assert(added.RowCount == 2 && added.Height == 64 && added.Cells[2].Bounds.Y == 32, "Adding one item wraps.");
            var removed = StripLayout.Create(new[] { "a", "c" }, new[] { 100, 100 }, 300, 500, 1);
            Assert(removed.RowCount == 1 && removed.Height == 36, "Removing an item compacts rows.");
        });
        Run("exact-first-row-boundary", delegate
        {
            var exact = StripLayout.Create(new[] { "a" }, new[] { 200 }, 284, 500, 1);
            Assert(exact.RowCount == 1 && exact.Cells[0].Bounds.Right == 208, "Exact first-row fit.");
            var overflow = StripLayout.Create(new[] { "a", "b" }, new[] { 200, 1 }, 284, 500, 1);
            Assert(overflow.RowCount == 2 && overflow.Cells[1].Bounds.Y == 32, "One pixel over wraps.");
        });
        Run("later-row-full-width", delegate
        {
            var result = StripLayout.Create(new[] { "a", "b", "c" }, new[] { 216, 284, 1 }, 300, 500, 1);
            Assert(result.RowCount == 3 && result.Height == 92, "Later row exact fit and one-pixel overflow.");
            Assert(result.Cells[1].Bounds.Right == 292, "Later rows use tool space.");
            CheckBounds(result, new[] { "a", "b", "c" }, 300, 1);
        });
        Run("narrow-tools-rejected", delegate
        {
            Reject(delegate { StripLayout.Create(new[] { "a" }, new[] { 1 }, 83, 500, 1); }, "显示器过窄");
        });
        Run("tools-only-first-row", delegate
        {
            var result = StripLayout.Create(new[] { "a" }, new[] { 68 }, 84, 500, 1);
            Assert(result.RowCount == 2 && result.Cells[0].Bounds == new Rectangle(8, 32, 68, 28), "Allow an empty tool row.");
            CheckBounds(result, new[] { "a" }, 84, 1);
        });
        Run("oversize-cell-rejected", delegate
        {
            Reject(delegate { StripLayout.Create(new[] { "a" }, new[] { 185 }, 200, 500, 1); }, "无法完整容纳");
        });
        Run("height-boundary", delegate
        {
            var result = StripLayout.Create(new[] { "a", "b" }, new[] { 200, 200 }, 300, 64, 1);
            Assert(result.Height == 64, "Exact maximum height is allowed.");
            Reject(delegate { StripLayout.Create(new[] { "a", "b" }, new[] { 200, 200 }, 300, 63, 1); }, "请减少指标");
        });
        Run("dpi-150-percent", delegate
        {
            var ids = new[] { "a", "b", "c", "d" };
            var result = StripLayout.Create(ids, new[] { 300, 300, 300, 300 }, 1200, 500, 1.5f);
            Assert(result.RowCount == 2 && result.Height == 96, "Two rows at 150% must be 96 pixels.");
            Assert(result.Cells[0].Bounds == new Rectangle(12, 6, 300, 42), "First cell at 150%.");
            Assert(result.Cells[3].Bounds.Y == 48, "Second row at 150%.");
            CheckBounds(result, ids, 1200, 1.5f);
        });
        Run("empty-selection-rejected", delegate
        {
            Reject(delegate { StripLayout.Create(new string[0], new int[0], 800, 500, 1); }, "至少选择一项");
        });
        Run("deterministic-preserves-input", delegate
        {
            var ids = new[] { "cpu", "unavailable-device", "network" };
            var widths = new[] { 100, 200, 90 };
            var first = StripLayout.Create(ids, widths, 300, 500, 1);
            var second = StripLayout.Create(ids, widths, 300, 500, 1);
            Assert(first.Height == second.Height && first.RowCount == second.RowCount, "Deterministic summary.");
            for (int i = 0; i < ids.Length; i++)
                Assert(first.Cells[i].Id == second.Cells[i].Id && first.Cells[i].Bounds == second.Cells[i].Bounds, "Deterministic cells.");
            Assert(ids[1] == "unavailable-device" && widths[1] == 200, "Inputs must not change.");
            CheckBounds(first, ids, 300, 1);
        });
        Run("large-selection-and-fractional-dpi", delegate
        {
            foreach (int count in new[] { 40, 100 })
            foreach (float scale in new[] { 1f, 1.1f, 1.25f, 1.5f, 2f })
            {
                var ids = new string[count];
                var widths = new int[count];
                for (int i = 0; i < count; i++) { ids[i] = "metric-" + i; widths[i] = 70 + i % 4 * 10; }
                int width = (int)Math.Round(800 * scale);
                var result = StripLayout.Create(ids, widths, width, 10000, scale);
                CheckBounds(result, ids, width, scale);
                Assert(result.Height == (int)Math.Round((8 + 28 * result.RowCount) * scale), "Height scales once.");
            }
        });
        Console.WriteLine(new JavaScriptSerializer().Serialize(new { passed = passed, failed = failed, skipped = 0, checks = results }));
        return failed == 0 ? 0 : 1;
    }

    private static void CheckBounds(StripLayoutResult result, string[] ids, int width, float scale)
    {
        int padding = (int)Math.Round(8 * scale), top = (int)Math.Round(4 * scale), tools = (int)Math.Round(68 * scale);
        Assert(result.Cells.Length == ids.Length, "Every input item must be present.");
        var seen = new HashSet<string>();
        for (int i = 0; i < ids.Length; i++)
        {
            var cell = result.Cells[i];
            Assert(cell.Id == ids[i] && seen.Add(cell.Id), "IDs must appear once in input order.");
            Assert(cell.Bounds.Left >= padding && cell.Bounds.Right <= width - padding, "Cell exceeds horizontal content area.");
            Assert(cell.Bounds.Top >= top && cell.Bounds.Bottom <= result.Height, "Cell exceeds vertical content area.");
            if (cell.Bounds.Top == top) Assert(cell.Bounds.Right <= width - padding - tools, "First-row cell overlaps tools.");
            for (int j = 0; j < i; j++) Assert(!cell.Bounds.IntersectsWith(result.Cells[j].Bounds), "Cells overlap.");
        }
    }
    private static void Reject(Action action, string message)
    {
        try { action(); }
        catch (ArgumentException error) { Assert(error.Message.Contains(message), "Expected a clear Chinese boundary error."); return; }
        throw new Exception("Expected ArgumentException.");
    }
    private static void Assert(bool condition, string message) { if (!condition) throw new Exception(message); }
    private static void Run(string name, Action check)
    {
        try { check(); passed++; results.Add(new { name = name, status = "passed" }); }
        catch (Exception error) { failed++; results.Add(new { name = name, status = "failed", error = error.ToString() }); }
    }
}
