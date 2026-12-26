// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using PowerSharp.Tests.Tables;
using static PowerSharp.Tests.Agent.Refs.RefFixtures;

namespace PowerSharp.Tests.Agent.Views;

/// <summary>The Layout, Style and Full fields of tables (spec 13 section 12.1, FR-TBL-431, TR-TBL-009).</summary>
[TestClass]
public sealed class TableDescriberLevelsTests
{
    [TestMethod]
    public void Layout_WithAProvider_NamesTheCellsThatOverflow()
    {
        using Presentation deck = NewPresentation();
        Table table = TableEditFixtures.Add(deck, 2, 2);
        var layout = new FixedOverflow(ElementRef.Of(table[1, 0]), 12.34);

        DeckViewNode frame = TableDescriberTests.Tables(deck.Describe(new DescribeOptions(DetailLevel.Layout) { Layout = layout })).Single();

        StringAssert.Contains(frame["tableLayout"].ToString(), """"overflow":[{"row":1,"column":0,"overflowPt":12.3}]"""");
    }

    private sealed class FixedOverflow(ElementRef cell, double points) : ILayoutProvider
    {
        public ElementMeasurement? Measure(Shape shape, CancellationToken cancellationToken)
        {
            return null;
        }

        public IReadOnlyList<ElementMeasurement> MeasureParts(Shape shape, CancellationToken cancellationToken)
        {
            var box = new RectangleF(0, 0, 10, 10);
            return [new ElementMeasurement(cell, box, box, 0, new TextMeasurement(box, box, points, 1, 2))];
        }
    }

    [TestMethod]
    public void Layout_HasTheSizes_AndNoOverflowWithoutAProvider()
    {
        using Presentation deck = NewPresentation();
        _ = TableEditFixtures.Add(deck, 2, 3);

        DeckViewNode frame = TableDescriberTests.Frame(deck, DetailLevel.Layout);

        // The fixture's columns are 1000, 1001 and 1002 wide and its rows 500 and 501 high.
        Assert.AreEqual("""{"columnWidths":[1000,1001,1002],"rowHeights":[500,501],"width":3003,"height":1001}""", frame["tableLayout"].ToString());
        Assert.IsFalse(frame.TryGetField("tableStyle", out _));
        Assert.IsFalse(TableDescriberTests.Frame(deck, DetailLevel.Content).TryGetField("tableLayout", out _));
    }

    [TestMethod]
    public void Style_HasNameIdOptionsAndTheRegionsThatShow()
    {
        using Presentation deck = NewPresentation();
        Table table = TableEditFixtures.Add(deck, 2, 2);
        table.Style = new BuiltInTableStyleReference(BuiltInTableStyle.MediumStyle2Accent1);
        table.Options = new TableOptions(FirstRow: true, FirstColumn: false, LastRow: false, LastColumn: false, BandedRows: true, BandedColumns: false, RightToLeft: false);

        DeckViewObject style = TableDescriberTests.Frame(deck, DetailLevel.Style)["tableStyle"].AsObject();

        Assert.AreEqual("Medium Style 2 - Accent 1", style["name"].AsString());
        Assert.AreEqual("{5C22544A-7EE6-4342-B048-85BDC9FD1C3A}", style["id"].AsString());
        Assert.AreEqual("firstRow,bandedRows", string.Join(',', style["options"].AsArray().Select(static option => option.AsString())));
        string[] regions = [.. style["regions"].AsObject().Members.Select(static member => member.Key)];
        CollectionAssert.Contains(regions, "wholeTable");
        CollectionAssert.Contains(regions, "firstRow");
        CollectionAssert.Contains(regions, "band1Horizontal");
        CollectionAssert.DoesNotContain(regions, "lastRow");
        CollectionAssert.DoesNotContain(regions, "firstColumn");
        DeckViewObject header = style["regions"].AsObject()["firstRow"].AsObject();
        Assert.AreEqual("solid", header["type"].AsString());
        Assert.AreEqual("accent1", header["color"].AsObject()["theme"].AsString());
        Assert.IsFalse(style.TryGetValue("directCells", out _));
    }

    [TestMethod]
    public void Style_ListsOnlyTheCellsWithTheirOwnFillOrBorders()
    {
        using Presentation deck = NewPresentation();
        Table table = TableEditFixtures.Add(deck, 2, 2);
        table.Style = new NoTableStyle();
        table[1, 0].Format.Fill = new SolidFill(ColorSpec.FromSrgb(0xC0, 0x00, 0x10));
        table[0, 1].Format.Anchor = PowerSharp.RichText.TextAnchor.Bottom;

        DeckViewObject style = TableDescriberTests.Frame(deck, DetailLevel.Style)["tableStyle"].AsObject();

        Assert.AreEqual("none", style["name"].AsString());
        Assert.IsFalse(style.TryGetValue("id", out _));
        Assert.AreEqual("""[{"row":1,"column":0,"fill":{"type":"solid","color":{"hex":"#C00010"}}}]""", style["directCells"].ToString());
    }

    [TestMethod]
    public void Style_ListsBorders()
    {
        using Presentation deck = NewPresentation();
        Table table = TableEditFixtures.Add(deck, 1, 1);
        table[0, 0].Format.BorderBottom = new LineProperties { Fill = new SolidFill(ColorSpec.FromSrgb(0, 0, 0)), Width = Length.FromPoints(2) };

        DeckViewObject cell = TableDescriberTests.Frame(deck, DetailLevel.Style)["tableStyle"].AsObject()["directCells"].AsArray().Single().AsObject();

        Assert.AreEqual("""{"bottom":{"type":"solid","color":{"hex":"#000000","nearest":"tx1"},"width":2}}""", cell["borders"].ToString());
        Assert.IsFalse(cell.TryGetValue("fill", out _));
    }

    [TestMethod]
    public void Full_HasTheCustomDefinitionIdentifiersAnd3D()
    {
        using Presentation deck = NewPresentation();
        Table table = TableEditFixtures.Add(deck, 1, 2);
        TableStyle custom = deck.TableStyles.AddCustom("Ours", deck.TableStyles.EnsureBuiltIn(BuiltInTableStyle.MediumStyle2Accent1));
        table.Style = new TableStyleIdReference(custom.StyleId);
        table.Columns[1].ColumnId = 77;
        table[0, 1].Format.Cell3D = new Cell3D(null, null, PresetMaterial.Metal);

        DeckViewObject details = TableDescriberTests.Frame(deck, DetailLevel.Full)["tableDetails"].AsObject();

        Assert.AreEqual("Ours", details["definition"].AsObject()["name"].AsString());
        Assert.IsTrue(details["definition"].AsObject()["regions"].AsArray().Any(static region => region.AsString() == "firstRow"));
        Assert.AreEqual("[null,77]", details["columnIds"].ToString());
        Assert.AreEqual("""[{"row":0,"column":1,"bevel":false,"light":false,"material":"metal"}]""", details["cell3D"].ToString());
        Assert.IsFalse(TableDescriberTests.Frame(deck, DetailLevel.Style).TryGetField("tableDetails", out _));
    }

    [TestMethod]
    public void Full_OfABuiltInStyle_HasNoDefinition()
    {
        using Presentation deck = NewPresentation();
        Table table = TableEditFixtures.Add(deck, 1, 1);
        table.Style = new BuiltInTableStyleReference(BuiltInTableStyle.MediumStyle2Accent1);
        DeckViewNode frame = TableDescriberTests.Frame(deck, DetailLevel.Full);
        Assert.IsTrue(!frame.TryGetField("tableDetails", out DeckViewValue? details) || !details.AsObject().TryGetValue("definition", out _));
    }
}
