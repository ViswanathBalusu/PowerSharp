// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Rendering.Tests.Tables;
using PowerSharp.RichText;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;

namespace PowerSharp.Rendering.Tests.Scene.Tables;

/// <summary>Display-list snapshots of the layout cases of tables (spec 13, TR-TBL-007).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-TBL-007")]
public sealed class TableSnapshotTests
{
    [TestMethod]
    public void Borders_DashesAndCompoundLines()
    {
        Check("borders", static deck =>
        {
            Table table = deck.Add([100, 100], [40, 40]);
            table[0, 0].Format.BorderLeft = TableDrawing.Line(3, 10);
            table[0, 0].Format.BorderTop = TableDrawing.Line(3, 20) with { Dash = LineDash.Preset(PresetLineDash.Dash) };
            table[0, 1].Format.BorderRight = TableDrawing.Line(6, 30) with { Compound = CompoundLine.Double };
            table[1, 0].Format.BorderBottom = TableDrawing.Line(6, 40) with { Compound = CompoundLine.ThickThin };
        });
    }

    [TestMethod]
    public void Conflicts_BetweenNeighbours()
    {
        Check("conflicts", static deck =>
        {
            Table table = deck.Add([100, 100], [40, 40]);
            table[0, 0].Format.BorderRight = TableDrawing.Line(2, 10);
            table[0, 1].Format.BorderLeft = TableDrawing.Line(5, 20);
            table[0, 0].Format.BorderBottom = TableDrawing.Line(4, 30);
            table[1, 0].Format.BorderTop = TableDrawing.Line(1, 40);
        });
    }

    [TestMethod]
    public void Corners_WhereWideBordersMeet()
    {
        Check("corners", static deck =>
        {
            Table table = deck.Add([60, 60], [40, 40]);
            foreach (TableRow row in table.Rows)
            {
                foreach (TableCell cell in row.Cells)
                {
                    cell.Format.BorderLeft = cell.Format.BorderRight = TableDrawing.Line(8, 50);
                    cell.Format.BorderTop = cell.Format.BorderBottom = TableDrawing.Line(8, 90);
                }
            }
        });
    }

    [TestMethod]
    public void Diagonals_AlsoInAMergedCell()
    {
        Check("diagonals", static deck =>
        {
            Table table = deck.Add([60, 60, 60], [40, 40]);
            _ = table.MergeCells(new TableRange(0, 0, 2, 2));
            table[0, 0].Format.BorderDiagonalDown = TableDrawing.Line(2, 10);
            table[0, 0].Format.BorderDiagonalUp = TableDrawing.Line(2, 20);
            table[0, 2].Format.BorderDiagonalUp = TableDrawing.Line(1, 30);
        });
    }

    [TestMethod]
    public void Anchors_TopMiddleBottomAndCentered()
    {
        Check("anchors", static deck =>
        {
            Table table = deck.Add([80, 80, 80, 80], [90]);
            TextAnchor[] anchors = [TextAnchor.Top, TextAnchor.Center, TextAnchor.Bottom, TextAnchor.Center];
            for (int i = 0; i < anchors.Length; i++)
            {
                TableTestDeck.Write(table[0, i], "ab").Format.Anchor = anchors[i];
            }

            table[0, 3].Format.AnchorCenter = true;
        });
    }

    [TestMethod]
    public void VerticalText_EveryDirection()
    {
        Check("vertical", static deck =>
        {
            Table table = deck.Add([50, 50, 50], [100]);
            VerticalTextKind[] kinds = [VerticalTextKind.Vertical, VerticalTextKind.Vertical270, VerticalTextKind.Horizontal];
            for (int i = 0; i < kinds.Length; i++)
            {
                TableTestDeck.Write(table[0, i], "ab").Format.Vertical = kinds[i];
            }
        });
    }

    [TestMethod]
    public void Clipping_OfOverflowingText()
    {
        Check("clipping", static deck =>
        {
            Table table = deck.Add([40, 40], [40]);
            TableTestDeck.Write(table[0, 0], "abcdefgh").Format.HorizontalOverflow = TextHorizontalOverflow.Clip;
            TableTestDeck.Write(table[0, 1], "abcdefgh").Format.HorizontalOverflow = TextHorizontalOverflow.Overflow;
        });
    }

    [TestMethod]
    public void Transparency_OfBackgroundFillAndBorder()
    {
        Check("transparency", static deck =>
        {
            Table table = deck.Add([80, 80], [40]);
            table.Background = Fill.Solid(ColorSpec.FromSrgb(0, 0, 255));
            table[0, 0].Format.Fill = Fill.Solid(ColorSpec.FromSrgb(255, 0, 0).WithAlpha(Ratio.FromPercent(50)));
            table[0, 1].Format.BorderTop = new LineProperties(Length.FromPoints(4), fill: Fill.Solid(ColorSpec.FromSrgb(0, 255, 0).WithAlpha(Ratio.FromPercent(25))));
        });
    }

    [TestMethod]
    public void RightToLeft_MirrorsTheColumns()
    {
        Check("rightToLeft", static deck =>
        {
            Table table = deck.Add([60, 120], [40]);
            table.Options = table.Options with { RightToLeft = true };
            table[0, 0].Format.Fill = TableDrawing.Solid(100);
            table[0, 0].Format.BorderLeft = TableDrawing.Line(3, 10);
            _ = TableTestDeck.Write(table[0, 1], "ab");
        });
    }

    private static void Check(string name, Action<TableTestDeck> arrange)
    {
        using var deck = new TableTestDeck();
        arrange(deck);
        var sink = new RecordingDiagnosticsSink();
        ScenePage page = TableDrawing.Build(deck, sink);
        SceneSnapshot.Assert(page, "tables/" + name, [.. sink.Diagnostics.Select(static diagnostic => diagnostic.Code.ToString())]);
    }
}
