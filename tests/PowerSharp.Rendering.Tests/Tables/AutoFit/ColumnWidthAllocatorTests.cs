// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.Rendering.Tables;
using PowerSharp.Tables;

namespace PowerSharp.Rendering.Tests.Tables.AutoFit;

[TestClass]
[TestProperty("Requirement", "TR-TBL-014")]
public sealed class ColumnWidthAllocatorTests
{
    // Minimum widths 100 and 200, maximum widths 300 and 700.
    [TestMethod]
    [DataRow(2000, false, "600 1400")]
    [DataRow(2000, true, "300 700")]
    [DataRow(1000, false, "300 700")]
    [DataRow(650, false, "200 450")]
    [DataRow(300, false, "100 200")]
    [DataRow(150, false, "50 100")]
    [DataRow(1001, false, "300 701")]
    [DataRow(100, true, "33 67")]
    public void The_three_cases_add_up_to_the_target(int target, bool allowNarrower, string expected)
    {
        long[] widths = ColumnWidthAllocator.Allocate([new ContentWidth(100, 300), new ContentWidth(200, 700)], target, allowNarrower);

        Assert.AreEqual(expected, string.Join(' ', widths));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-TBL-150")]
    public void Columns_get_the_width_of_their_text_without_wrapping()
    {
        using var deck = new TableTestDeck();
        Table table = deck.Add([100, 100], [20]);
        TableTestDeck.Write(table[0, 0], "aa");
        TableTestDeck.Write(table[0, 1], "aaaa aaaa");
        long version = deck.Presentation.Version;

        ColumnFitResult result = TableAutoFit.AutoFitColumns(table, new ColumnFitOptions { Fonts = deck.Fonts, AllowNarrower = true });

        Assert.AreEqual(34.4, table.Columns[0].Width.ToPoints(), 0.03);
        Assert.AreEqual(104.4, table.Columns[1].Width.ToPoints(), 0.03);
        Assert.AreEqual(table.Columns[0].Width + table.Columns[1].Width, table.Transform!.Extent!.Value.Width);
        CollectionAssert.AreEqual(table.Columns.Select(static column => column.Width).ToArray(), result.ColumnWidths.ToArray());
        Assert.IsEmpty(result.OverflowingCells);
        Assert.AreEqual(version + 1, deck.Presentation.Version);

        TableLayout layout = deck.Layout(table);
        Assert.AreEqual(31.2, layout.EffectiveRowHeights[0].ToPoints(), 0.01);
        Assert.IsFalse(layout.Cells.Any(static cell => cell.Overflows));
    }

    [TestMethod]
    public void The_current_width_is_the_default_target()
    {
        using var deck = new TableTestDeck();
        Table table = deck.Add([100, 100.5, 37.3], [20]);
        TableTestDeck.Write(table[0, 1], "aaaa aaaa");
        Length width = table.Columns[0].Width + table.Columns[1].Width + table.Columns[2].Width;

        _ = TableAutoFit.AutoFitColumns(table, new ColumnFitOptions { Fonts = deck.Fonts });

        Assert.AreEqual(width, table.Columns[0].Width + table.Columns[1].Width + table.Columns[2].Width);
        Assert.IsGreaterThan(table.Columns[0].Width, table.Columns[1].Width);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-TBL-152")]
    public void Words_that_do_not_fit_are_reported_and_equal_input_gives_equal_widths()
    {
        using var deck = new TableTestDeck();
        Table table = deck.Add([100, 100], [20, 20]);
        TableTestDeck.Write(table[0, 0], "aaaaaaaaaaaaaaaaaaaa");
        TableTestDeck.Write(table[1, 1], "a");
        var options = new ColumnFitOptions { Fonts = deck.Fonts, TargetWidth = Length.FromPoints(119.4) };

        ColumnFitResult first = TableAutoFit.AutoFitColumns(table, options);
        ColumnFitResult second = TableAutoFit.AutoFitColumns(table, options);

        // 214.4 and 24.4 of 238.8, so every column gets half of what it needs.
        Assert.AreEqual(107.2, first.ColumnWidths[0].ToPoints(), 0.05);
        Assert.AreEqual("0,0 0,1 1,1", string.Join(' ', first.OverflowingCells.Select(static cell => $"{cell.Row},{cell.Column}")));
        CollectionAssert.AreEqual(first.ColumnWidths.ToArray(), second.ColumnWidths.ToArray());
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-TBL-302")]
    public void Cancellation_changes_nothing()
    {
        using var deck = new TableTestDeck();
        Table table = deck.Add([100, 50], [20]);

        Assert.ThrowsExactly<OperationCanceledException>(() => TableAutoFit.AutoFitColumns(table, new ColumnFitOptions { Fonts = deck.Fonts }, new CancellationToken(true)));
        Assert.AreEqual(100, table.Columns[0].Width.ToPoints());
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => TableAutoFit.AutoFitColumns(table, new ColumnFitOptions { TargetWidth = Length.Zero }));
    }
}
