// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Tables;
using PowerSharp.Tables;
using PowerSharp.Testing.Diagnostics;

namespace PowerSharp.Rendering.Tests.Tables;

[TestClass]
public sealed class TableLayoutEngineTests
{
    [TestMethod]
    [TestProperty("Requirement", "FR-TBL-130")]
    public void Columns_have_the_widths_of_the_grid_and_another_frame_width_reports_PS1304()
    {
        using var deck = new TableTestDeck();
        Table table = deck.Add([60, 100, 40], [50, 70], frameWidth: 400);
        var sink = new RecordingDiagnosticsSink();

        TableLayout layout = TableLayoutEngine.Layout(table, deck.Options with { Diagnostics = new DiagnosticsOptions { Sink = sink } });

        CollectionAssert.AreEqual(new double[] { 0, 60, 160 }, TableTestDeck.Points(layout.ColumnOffsets));
        CollectionAssert.AreEqual(new double[] { 0, 50 }, TableTestDeck.Points(layout.RowOffsets));
        CollectionAssert.AreEqual(new double[] { 200, 120 }, TableTestDeck.Points([layout.Size.Width, layout.Size.Height]));
        Assert.HasCount(6, layout.Cells);
        Assert.AreEqual("PS1304", sink.Diagnostics.Single().Code.ToString());
    }

    [TestMethod]
    public void A_frame_with_the_width_of_the_grid_reports_nothing()
    {
        using var deck = new TableTestDeck();
        Table table = deck.Add([60, 100], [50]);
        var sink = new RecordingDiagnosticsSink();

        _ = TableLayoutEngine.Layout(table, deck.Options with { Diagnostics = new DiagnosticsOptions { Sink = sink } });

        Assert.IsEmpty(sink.Diagnostics);
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-TBL-134")]
    public void A_right_to_left_table_has_column_0_at_the_right()
    {
        using var deck = new TableTestDeck();
        Table table = deck.Add([60, 100, 40], [50, 50]);
        table.Options = table.Options with { RightToLeft = true };
        MergeMap.SetArea(table, new TableRange(1, 0, 1, 2));

        TableLayout layout = deck.Layout(table);

        CollectionAssert.AreEqual(new double[] { 140, 40, 0 }, TableTestDeck.Points(layout.ColumnOffsets));
        CollectionAssert.AreEqual(new double[] { 140, 0, 60, 50 }, TableTestDeck.Points(layout.GetCell(0, 0).Bounds));
        CollectionAssert.AreEqual(new double[] { 40, 50, 160, 50 }, TableTestDeck.Points(layout.GetCell(1, 1).Bounds));
    }

    // PowerPoint 16.0: a column of 72 pt with margins of 43 pt is 88 pt wide, and one of 10 pt with the default margins 16.4 pt.
    [TestMethod]
    public void A_column_is_at_least_as_wide_as_the_margins_and_2_points()
    {
        using var deck = new TableTestDeck();
        Table table = deck.Add([72, 10, 60], [50]);
        table[0, 0].Format.MarginLeft = table[0, 0].Format.MarginRight = Length.FromPoints(43);

        CollectionAssert.AreEqual(new double[] { 88, 16.4, 60 }, TableTestDeck.Points(deck.Layout(table).ColumnWidths));
    }

    // PowerPoint 16.0: two columns of 20 pt under a merged cell with margins of 40 pt are 42 pt wide.
    [TestMethod]
    public void Columns_share_what_a_merged_cell_lacks()
    {
        using var deck = new TableTestDeck();
        Table table = deck.Add([20, 20, 60], [50, 50]);
        MergeMap.SetArea(table, new TableRange(0, 0, 1, 2));
        table[0, 0].Format.MarginLeft = table[0, 0].Format.MarginRight = Length.FromPoints(40);

        CollectionAssert.AreEqual(new double[] { 42, 42, 60 }, TableTestDeck.Points(deck.Layout(table).ColumnWidths));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-TBL-302")]
    public void Layout_honours_cancellation()
    {
        using var deck = new TableTestDeck();
        Table table = deck.Add([60], [50]);

        Assert.ThrowsExactly<OperationCanceledException>(() => TableLayoutEngine.Layout(table, deck.Options, new CancellationToken(true)));
    }

    [TestMethod]
    public void An_empty_table_has_an_empty_layout()
    {
        using var deck = new TableTestDeck();

        TableLayout layout = deck.Layout(new Table());

        Assert.IsEmpty(layout.Cells);
        Assert.AreEqual(Length.Zero, layout.Size.Height);
    }
}
