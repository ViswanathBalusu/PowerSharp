// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Formats.Pptx.Tables;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Tables;
using PowerSharp.Testing;
using static PowerSharp.Tests.Formats.Pptx.Tables.TableHarness;

namespace PowerSharp.Tests.Formats.Pptx.Tables;

/// <summary>
/// Tests of the repair of damaged grids and merges (T13.01.07, FR-TBL-022, TR-TBL-006): one fixture for each case of spec 13 section 6.1. The merge markup of a table is drawn as a map with
/// one token for each cell: <c>.</c> is an ordinary cell, <c>2x3</c> a cell with <c>rowSpan="2" gridSpan="3"</c>, and <c>h</c>, <c>v</c> and <c>hv</c> the continuation flags, also behind
/// spans (<c>2x1h</c>). The expected maps are worked out by hand from the three steps of the section.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TBL-022")]
[Requirement("TR-TBL-006")]
public sealed class TableGridRepairTests
{
    private static string[] Tokens(string row)
    {
        return row.Split(' ', StringSplitOptions.RemoveEmptyEntries);
    }

    private static CellMergeState Parse(string token)
    {
        string spans = token.TrimEnd('h', 'v', '.');
        string flags = token[spans.Length..];
        string[] parts = spans.Length == 0 ? ["1", "1"] : spans.Split('x');
        return new CellMergeState(
            int.Parse(parts[0], CultureInfo.InvariantCulture),
            int.Parse(parts[1], CultureInfo.InvariantCulture),
            flags.Contains('h', StringComparison.Ordinal),
            flags.Contains('v', StringComparison.Ordinal));
    }

    private static string CellXml(string token)
    {
        CellMergeState state = Parse(token);
        string attributes = (state.RowSpan > 1 ? string.Create(CultureInfo.InvariantCulture, $" rowSpan=\"{state.RowSpan}\"") : string.Empty)
            + (state.ColumnSpan > 1 ? string.Create(CultureInfo.InvariantCulture, $" gridSpan=\"{state.ColumnSpan}\"") : string.Empty)
            + (state.HorizontalContinuation ? " hMerge=\"1\"" : string.Empty)
            + (state.VerticalContinuation ? " vMerge=\"1\"" : string.Empty);
        return "<a:tc" + attributes + ">" + Body + "</a:tc>";
    }

    private static Reading ReadMap(params string[] rows)
    {
        int[] widths = [.. Enumerable.Repeat(100, Tokens(rows[0]).Length)];
        return Read(Tbl(Grid(widths) + string.Concat(rows.Select(static row => Row([.. Tokens(row).Select(CellXml)])))));
    }

    private static string MapOf(Table table)
    {
        return string.Join(" / ", table.Rows.Select(static row => string.Join(' ', row.Cells.Select(static cell =>
        {
            CellMergeState state = cell.MergeState;
            string spans = state.RowSpan > 1 || state.ColumnSpan > 1 ? string.Create(CultureInfo.InvariantCulture, $"{state.RowSpan}x{state.ColumnSpan}") : string.Empty;
            string token = spans + (state.HorizontalContinuation ? "h" : string.Empty) + (state.VerticalContinuation ? "v" : string.Empty);
            return token.Length == 0 ? "." : token;
        }))));
    }

    private static Reading AssertRepair(string expected, int spanChanges, int mergeChanges, params string[] rows)
    {
        Reading reading = ReadMap(rows);

        Assert.AreEqual(expected, MapOf(reading.Table));
        Assert.AreEqual(spanChanges, reading.CountOf("PS1301"), "Changes of spans");
        Assert.AreEqual(mergeChanges, reading.CountOf("PS1302"), "Changes of areas");
        string[] codes = [.. new[] { (Code: "PS1301", Count: spanChanges), (Code: "PS1302", Count: mergeChanges) }.Where(static pair => pair.Count > 0).Select(static pair => pair.Code)];
        CollectionAssert.AreEquivalent(codes, reading.Codes, "Each code is delivered once for the table.");
        Assert.IsTrue(MergeMap.Build(reading.Table).IsConsistent, "The map of areas finds nothing left to repair.");

        // A repaired table is written as repaired and needs no repair when it is read again.
        Reading second = ReadPart(WritePart(reading, out _));
        AssertCodes(second);
        Assert.AreEqual(expected, MapOf(second.Table));
        return reading;
    }

    // ---- nothing to repair ----

    [TestMethod]
    [DataRow(". . / . .")]
    [DataRow("2x2 h . / v hv .")]
    [DataRow("2x2 2x1h . / 1x2v hv .")]
    [DataRow("1x3 h h / 2x1 . 2x1 / v . v")]
    [DataRow("1x2 h 1x2 h / 1x2 h 1x2 h")]
    public void ConsistentMarkup_IsLeftAlone(string map)
    {
        _ = AssertRepair(map, 0, 0, map.Split(" / "));
    }

    // ---- step 1: the number of cells of a row ----

    [TestMethod]
    public void Step1_ShortRow_IsFilledWithEmptyCells()
    {
        Reading reading = Read(Tbl(Grid(1, 1, 1) + Row(Cell) + Row(Cell, Cell, Cell)));

        AssertCodes(reading, "PS1301");
        Assert.AreEqual(3, reading.Table.Rows[0].Cells.Count);
        Assert.AreEqual(1, reading.CountOf("PS1301"));
        Assert.AreEqual(3, FrameOf(WritePart(reading, out _)).Descendants(System.Xml.Linq.XName.Get("tr", A)).First().Elements().Count());
    }

    [TestMethod]
    public void Step1_LongRow_KeepsItsExtraCellsOutsideTheModelAndWritesThemBack()
    {
        string content = Grid(1) + Row(Cell, "<a:tc id=\"extra\">" + Body + "</a:tc>") + Row(Cell);
        Reading reading = Read(Tbl(content));

        AssertCodes(reading, "PS1301");
        Assert.AreEqual(1, reading.Table.Rows[0].Cells.Count);
        Assert.AreEqual("tc", reading.Table.Rows[0].Preserved.Single().LocalName);
        AssertXml(Element(Tbl(content)), Write(reading), "The extra cell stays behind the cells of the grid");
    }

    [TestMethod]
    public void Step1_FilledCell_TakesItsPlaceInAnArea()
    {
        Reading reading = Read(Tbl(Grid(1, 1) + Row(CellXml("2x2")) + Row()));

        Assert.AreEqual("2x2 h / v hv", MapOf(reading.Table));
        Assert.AreEqual(2, reading.CountOf("PS1301"), "One for each short row");
        Assert.AreEqual(3, reading.CountOf("PS1302"), "One for each covered cell without its flags");
    }

    // ---- step 2: spans ----

    [TestMethod]
    public void Step2_ColumnSpanPastTheGrid_IsClamped()
    {
        _ = AssertRepair(". 1x2 h / . . .", 1, 0, ". 1x5 h", ". . .");
    }

    [TestMethod]
    public void Step2_RowSpanPastTheRows_IsClamped()
    {
        _ = AssertRepair(". . / 2x1 . / v .", 1, 0, ". .", "9x1 .", "v .");
    }

    [TestMethod]
    public void Step2_SpanThatIsClampedToOneCell_LeavesAnOrdinaryCell()
    {
        _ = AssertRepair(". . / . .", 1, 0, ". .", ". 3x3");
    }

    [TestMethod]
    public void Step2_SpansOfAContinuationCell_AreClampedToo()
    {
        _ = AssertRepair("2x2 2x1h / v hv", 1, 0, "2x2 2x7h", "v hv");
    }

    [TestMethod]
    public void Step2_LargestSpans_FillTheGridWithoutOverflow()
    {
        _ = AssertRepair("2x2 h / v hv", 1, 3, "2147483647x2147483647 .", ". .");
    }

    // ---- step 3: areas ----

    [TestMethod]
    public void Step3_CoveredCellsWithoutFlags_GetThem()
    {
        _ = AssertRepair("2x2 h . / v hv .", 0, 3, "2x2 . .", ". . .");
    }

    [TestMethod]
    public void Step3_CoveredCellsWithTheWrongFlags_GetTheRightOnes()
    {
        _ = AssertRepair("2x2 h / v hv", 0, 3, "2x2 hv", "hv h");
    }

    [TestMethod]
    public void Step3_ContinuationCoveredByNoOrigin_BecomesAnOrdinaryCell()
    {
        _ = AssertRepair(". . . / . . .", 0, 3, "h . v", ". hv .");
    }

    [TestMethod]
    public void Step3_UncoveredContinuationWithSpans_LosesThem()
    {
        _ = AssertRepair(". . / . .", 0, 1, "2x2h .", ". .");
    }

    [TestMethod]
    public void Step3_OriginInsideAnEarlierArea_BecomesAContinuation()
    {
        _ = AssertRepair("2x2 h . / v hv .", 0, 1, "2x2 h .", "v 1x2 .");
    }

    [TestMethod]
    public void Step3_LaterAreaThatRunsIntoAnEarlierOne_IsReducedToOneCell()
    {
        // The area of the second column starts in row 0; the one of the second row would reach into it from the left.
        _ = AssertRepair(". 2x1 . / . v .", 0, 1, ". 2x1 .", "1x2 v .");
    }

    [TestMethod]
    public void Step3_CellsOfTheReducedArea_BecomeOrdinaryCells()
    {
        // The 2 by 3 area of row 1 is refused, so that the flags of its other cells belong to nothing.
        _ = AssertRepair(". 2x1 . / . v . / . . .", 0, 5, ". 2x1 .", "2x3 v h", "v hv hv");
    }

    [TestMethod]
    public void Step3_ColumnSpanClampedByStep2_StillTakesItsCells()
    {
        _ = AssertRepair(". 2x2 h / . v hv", 1, 3, ". 2x9 .", ". . .");
    }

    // ---- what the repair leaves alone ----

    [TestMethod]
    public void Repair_KeepsTextFormatAndIdentifiersOfTheCells()
    {
        Reading reading = Read(Tbl(Grid(1, 1) + Row("<a:tc gridSpan=\"2\">" + Body + "</a:tc>", "<a:tc id=\"c2\">" + Body + "<a:tcPr marL=\"7\"/></a:tc>")));
        TableCell covered = reading.Table[0, 1];

        AssertCodes(reading, "PS1302");
        Assert.IsTrue(covered.IsHorizontalContinuation);
        Assert.AreEqual("c2", covered.CellId);
        Assert.AreEqual(new Length(7), covered.Format.MarginLeft);
        StringAssert.Contains(covered.PreservedTextBody!.Text, "<a:t>text</a:t>", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Repair_TwoTables_ReportsForEach()
    {
        string damaged = Tbl(Grid(1, 1) + Row(CellXml("1x2"), CellXml(".")));

        AssertCodes(Read(damaged + damaged.Replace("id=\"4\"", "id=\"5\"", StringComparison.Ordinal)), "PS1302", "PS1302");
    }

    [TestMethod]
    public void Repair_TableWithoutColumnsOrRows_DoesNothing()
    {
        var reporter = new DiagnosticsReporter(new CollectingDiagnosticsSink());

        Assert.IsFalse(TableGridRepair.RepairMerges(new Table(), reporter, default!, "key"));
        Assert.IsFalse(TableGridRepair.RepairMerges(new Table([new Length(1)], [new Length(1)]), reporter, default!, "key"));
        Assert.AreEqual(0, reporter.Complete().Entries.Count);
    }

    // ---- hostile and random markup ----

    [TestMethod]
    public void Repair_EveryCellClaimsTheWholeGrid_IsLinear()
    {
        // 300 by 300 cells that each claim all of them: walking every area would be 8.1 billion steps.
        var table = new Table([.. Enumerable.Repeat(new Length(1), 300)], [.. Enumerable.Repeat(new Length(1), 300)]);
        foreach (TableCell cell in table.Rows.SelectMany(static row => row.Cells))
        {
            _ = cell.SetMergeState(new CellMergeState(int.MaxValue, int.MaxValue, false, false));
        }

        Assert.IsTrue(TableGridRepair.RepairMerges(table, new DiagnosticsReporter(new CollectingDiagnosticsSink()), default!, "key"));

        Assert.AreEqual(new CellMergeState(300, 300, false, false), table[0, 0].MergeState);
        Assert.AreEqual(1, MergeMap.Build(table).Areas.Count);
    }

    [TestMethod]
    public void Repair_RandomMarkup_GivesTheAreasOfThePlainAlgorithm()
    {
        var random = new Random(130107);
        for (int round = 0; round < 500; round++)
        {
            int rows = random.Next(1, 7);
            int columns = random.Next(1, 7);
            var table = new Table([.. Enumerable.Repeat(new Length(1), columns)], [.. Enumerable.Repeat(new Length(1), rows)]);
            string?[,] expected = new string?[rows, columns];
            foreach (TableCell cell in table.Rows.SelectMany(static row => row.Cells))
            {
                bool merged = random.Next(3) == 0;
                _ = cell.SetMergeState(new CellMergeState(merged ? random.Next(1, 5) : 1, merged ? random.Next(1, 5) : 1, random.Next(6) == 0, random.Next(6) == 0));
            }

            ApplyPlainly(table, expected);
            _ = TableGridRepair.RepairMerges(table, new DiagnosticsReporter(new CollectingDiagnosticsSink()), default!, "key");

            var map = MergeMap.Build(table);
            Assert.IsTrue(map.IsConsistent, "Round " + round.ToString(CultureInfo.InvariantCulture));
            foreach (TableCell cell in table.Rows.SelectMany(static row => row.Cells))
            {
                string actual = map.AreaAt(cell.RowIndex, cell.ColumnIndex) is { } area
                    ? string.Create(CultureInfo.InvariantCulture, $"{area.Row},{area.Column}")
                    : string.Empty;
                Assert.AreEqual(expected[cell.RowIndex, cell.ColumnIndex] ?? string.Empty, actual, "Round " + round.ToString(CultureInfo.InvariantCulture));
            }
        }
    }

    // Section 6.1 steps 2 and 3 without any shortcut: the origin that covers each position, or null.
    private static void ApplyPlainly(Table table, string?[,] owners)
    {
        for (int r = 0; r < table.Rows.Count; r++)
        {
            for (int c = 0; c < table.Columns.Count; c++)
            {
                CellMergeState state = table[r, c].MergeState;
                int bottom = Math.Min(table.Rows.Count, r + state.RowSpan);
                int right = Math.Min(table.Columns.Count, c + state.ColumnSpan);
                if (owners[r, c] is not null || state.IsContinuation || (bottom - r == 1 && right - c == 1))
                {
                    continue;
                }

                (int Row, int Column)[] positions = [.. from y in Enumerable.Range(r, bottom - r) from x in Enumerable.Range(c, right - c) select (y, x)];
                if (positions.Any(position => owners[position.Row, position.Column] is not null))
                {
                    continue;
                }

                foreach ((int y, int x) in positions)
                {
                    owners[y, x] = string.Create(CultureInfo.InvariantCulture, $"{r},{c}");
                }
            }
        }
    }
}
