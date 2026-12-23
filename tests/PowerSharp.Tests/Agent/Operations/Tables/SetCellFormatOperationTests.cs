// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using System.Text.Json;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Tables;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Tables;
using PowerSharp.Testing;
using static PowerSharp.Tests.Agent.Operations.Tables.TableOps;
using static PowerSharp.Tests.Tables.TableEditFixtures;

namespace PowerSharp.Tests.Agent.Operations.Tables;

/// <summary>The operation <c>setCellFormat</c> (spec 13 section 12.3, FR-TBL-417).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TBL-417")]
public sealed class SetCellFormatOperationTests
{
    private static CellFormatSpecJson Format(string json)
    {
        return JsonSerializer.Deserialize(json, TableOperationJsonContext.Default.CellFormatSpecJson)!;
    }

    private static SetCellFormatOperation On(Table table, int row, int column, int rows, int columns, string json)
    {
        return new SetCellFormatOperation { Target = Ref(table), Range = new CellRangeJson { Row = row, Column = column, RowSpan = rows, ColumnSpan = columns }, Format = Format(json) };
    }

    // The declared borders of every cell as widths in points: left, top, right, bottom, with - for none.
    private static string Borders(Table table)
    {
        return string.Join(" / ", table.Rows.Select(static row => string.Join(' ', row.Cells.Select(static cell =>
            W(cell.FormatOrNull?.BorderLeft) + W(cell.FormatOrNull?.BorderTop) + W(cell.FormatOrNull?.BorderRight) + W(cell.FormatOrNull?.BorderBottom)))));

        static string W(LineProperties? line)
        {
            return line?.Width is { } width ? width.ToPoints().ToString(System.Globalization.CultureInfo.InvariantCulture) : "-";
        }
    }

    // The expected strings: a border is on both sides of an edge, so the neighbors of the range have it too.
    [TestMethod]
    [DataRow("outer", "---- ---1 ---1 / --1- 11-- -11- / --1- 1--1 --11")]
    [DataRow("all", "---- ---1 ---1 / --1- 1111 1111 / --1- 1111 1111")]
    [DataRow("insideHorizontal", "---- ---- ---- / ---- ---1 ---1 / ---- -1-- -1--")]
    [DataRow("insideVertical", "---- ---- ---- / ---- --1- 1--- / ---- --1- 1---")]
    [DataRow("left", "---- ---- ---- / --1- 1--- ---- / --1- 1--- ----")]
    [DataRow("bottom", "---- ---- ---- / ---- ---- ---- / ---- ---1 ---1")]
    public void Borders_ExpandToTheEdgesOfTheRange(string member, string expected)
    {
        (Presentation deck, Table table) = Run(t => On(t, 1, 1, 2, 2, "{\"borders\":{\"" + member + "\":{\"color\":\"#000000\",\"width\":\"1pt\"}}}"));

        Assert.AreEqual(expected, Borders(table));
        deck.Dispose();
    }

    [TestMethod]
    public void ASingleSide_WinsOverTheWideMembers()
    {
        (Presentation deck, Table table) = Run(
            t => On(t, 0, 0, 1, 2, """{"borders":{"all":{"color":"#000000","width":"1pt"},"outer":{"width":"2pt"},"top":{"width":"3pt"}}}"""), rows: 1, columns: 2);

        Assert.AreEqual("2312 1322", Borders(table));
        deck.Dispose();
    }

    [TestMethod]
    public void ARangeThatCutsAMergedArea_CountsTheWholeArea()
    {
        (Presentation deck, Table table) = Run(
            t => On(t, 0, 0, 1, 1, """{"borders":{"right":{"color":"#000000","width":"1pt"}},"fill":"accent1"}"""), static t => Merge(t, 0, 0, 2, 2));

        for (int row = 0; row < 2; row++)
        {
            Assert.AreEqual(Length.FromPoints(1), table[row, 2].Format.BorderLeft!.Width);
            Assert.IsNotNull(table.GetEffectiveCellFormat(row, 1).BorderRight.Value);
        }

        Assert.IsNull(table[2, 1].FormatOrNull?.BorderRight);
        Assert.AreEqual(ColorSpec.FromScheme(SchemeColor.Accent1), ((SolidFill)table[0, 0].Format.Fill!).Color);
        deck.Dispose();
    }

    [TestMethod]
    public void OnlyAWidth_KeepsTheColorThatShows_OrGetsTheTextColor()
    {
        (Presentation deck, Table table) = Run(t => On(t, 0, 0, 1, 1, """{"borders":{"bottom":{"width":"4pt"}}}"""), static t => t.Style = new NoTableStyle());

        Assert.AreEqual(ColorSpec.FromScheme(SchemeColor.Text1), ((SolidFill)table[0, 0].Format.BorderBottom!.Fill!).Color);
        deck.Dispose();

        (deck, table) = Run(t => On(t, 0, 0, 1, 1, """{"borders":{"bottom":{"width":"4pt"}}}"""), static t =>
        {
            t.Style = new BuiltInTableStyleReference(BuiltInTableStyle.MediumStyle2Accent1);
            t.Options = t.Options with { FirstRow = true };
        });

        // The header of this style has a line in the light color below it, 3 points wide.
        Assert.AreEqual(ColorSpec.FromScheme(SchemeColor.Light1), ((SolidFill)table[0, 0].Format.BorderBottom!.Fill!).Color);
        Assert.AreEqual(Length.FromPoints(4), table[0, 0].Format.BorderBottom!.Width);
        deck.Dispose();
    }

    [TestMethod]
    public void Targets_AreFormattedOneByOne_AndInheritGivesTheStyleBack()
    {
        (Presentation deck, Table table) = Run(
            t => new SetCellFormatOperation { Targets = [Ref(t[0, 0]), Ref(t[2, 2])], Format = Format("""{"fill":"inherit","borders":{"all":"inherit"},"anchor":"bottom"}""") },
            static t =>
            {
                t[0, 0].Format.Fill = Fill.None;
                t[0, 0].Format.BorderRight = new LineProperties { Fill = Fill.None };
            });

        Assert.IsNull(table[0, 0].Format.Fill);
        Assert.IsNull(table[0, 0].Format.BorderRight);
        Assert.IsNull(table[0, 1].FormatOrNull?.BorderLeft);
        Assert.AreEqual(PowerSharp.RichText.TextAnchor.Bottom, table[2, 2].Format.Anchor);
        deck.Dispose();
    }

    [TestMethod]
    public void Wrong_IsReported()
    {
        (Presentation deck, Table table) = Deck(2, 2);
        const string Plain = """{"fill":"accent1"}""";

        _ = Fails(deck, On(table, 1, 1, 2, 1, Plain), "PSA1301");
        _ = Fails(deck, On(table, 0, 0, 0, 1, Plain), "PSA1301");
        _ = Fails(deck, new SetCellFormatOperation { Format = Format(Plain) }, "PSA3805");
        _ = Fails(deck, new SetCellFormatOperation { Target = Ref(table), Format = Format(Plain) }, "PSA3805");
        _ = Fails(deck, new SetCellFormatOperation { Targets = [Ref(table)], Format = Format(Plain) }, "PSA1307");
        _ = Fails(deck, On(table, 0, 0, 1, 1, "{}"), "PSA3805");
        deck.Dispose();
    }
}
