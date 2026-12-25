// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml.Linq;
using PowerSharp.AgentInterface.History;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Tests.Formats.Pptx.Tables;
using static PowerSharp.Tests.Agent.Refs.RefFixtures;

namespace PowerSharp.Tests.Tables;

/// <summary>The factories of tables, compared with a table that PowerPoint made (FR-TBL-100, IR-TBL-001).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TBL-100")]
[Requirement("IR-TBL-001")]
public sealed class AddTableTests
{
    private static readonly string[] s_volatile = ["colId", "rowId"];

    private static Rect2D Bounds(long x, long y, long width, long height)
    {
        return new Rect2D(new Length(x), new Length(y), new Length(width), new Length(height));
    }

    [TestMethod]
    public void ANewTable_IsWrittenAsPowerPointWritesIt()
    {
        byte[] package = MinimalPptx.CreateBuilder(MinimalPptxVariant.Transitional).Build();
        using var presentation = Presentation.Load(new MemoryStream(package, writable: false), new LoadOptions { Format = DocumentFormat.Pptx });
        Table table = presentation.Slides[0].Shapes.Shapes.AddTable(3, 3);
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx);
        using var zip = new ZipArchive(output, ZipArchiveMode.Read);
        using Stream part = zip.GetEntry("ppt/slides/slide1.xml")!.Open();

        XElement actual = XDocument.Load(part).Descendants().Single(static element => element.Name.LocalName == "graphicFrame");
        var expected = XElement.Parse(PowerPointTableXml.NewTable);
        // PowerPoint gives the frame a nominal height that the rows do not have, and puts that frame in the middle.
        XElement frame = expected.Descendants().Single(static element => element.Name.LocalName == "xfrm");
        frame.Elements().Single(static element => element.Name.LocalName == "ext").SetAttributeValue("cy", 3 * 370_840);
        frame.Elements().Single(static element => element.Name.LocalName == "off").SetAttributeValue("y", (6_858_000 - (3 * 370_840)) / 2);
        // The remainder of the width goes to the last column.
        expected.Descendants().Last(static element => element.Name.LocalName == "gridCol").SetAttributeValue("w", 2_709_334);
        // PowerPoint writes an empty a:tcPr, which the schema makes optional and which declares nothing.
        XElement[] empty = [.. expected.Descendants().Where(static element => element.Name.LocalName == "tcPr" && !element.HasAttributes && !element.HasElements)];
        Assert.HasCount(9, empty);
        empty.Remove();
        foreach (XElement root in new[] { expected, actual })
        {
            foreach (XElement id in root.Descendants().Where(static element => s_volatile.Contains(element.Name.LocalName)))
            {
                id.SetAttributeValue("val", "0");
            }

            XElement properties = root.Descendants().Single(static element => element.Name.LocalName == "cNvPr");
            // The name has the number before the identifier, as in PowerPoint; the slide of the test has shapes already.
            Assert.AreEqual("Table " + ((int)properties.Attribute("id")! - 1), (string?)properties.Attribute("name"));
            properties.SetAttributeValue("name", null);
            properties.SetAttributeValue("id", null);
            properties.Elements().Remove();
        }

        TableHarness.AssertXml(expected, actual, "graphic frame");
        Assert.HasCount(6, table.Columns.Select(static column => column.ColumnId).Concat(table.Rows.Select(static row => row.RowId)).OfType<uint>().Distinct());
        CollectionAssert.AllItemsAreNotNull(table.Rows.Select(static row => row.RowId).ToArray());
    }

    [TestMethod]
    public void Bounds_AreShared_AndTheLastOneTakesTheRemainder()
    {
        using Presentation presentation = NewPresentation();
        Table table = AddSlide(presentation).Shapes.Shapes.AddTable(2, 3, Bounds(10, 20, 1001, 501));

        CollectionAssert.AreEqual(new long[] { 333, 333, 335 }, table.Columns.Select(static column => column.Width.Emu).ToArray());
        CollectionAssert.AreEqual(new long[] { 250, 251 }, table.Rows.Select(static row => row.Height.Emu).ToArray());
        Assert.AreEqual(new Point2D(new Length(10), new Length(20)), table.Transform!.Offset);
        Assert.AreEqual(new Size2D(new Length(1001), new Length(501)), table.Transform.Extent);
    }

    [TestMethod]
    public void Options_GiveStyleRegionsAndWidths()
    {
        using Presentation presentation = NewPresentation();
        ShapeCollection shapes = AddSlide(presentation).Shapes.Shapes;
        var style = new BuiltInTableStyleReference(BuiltInTableStyle.ThemedStyle1Accent2);
        Table table = shapes.AddTable(1, 2, options: new AddTableOptions { Style = style, Options = default, ColumnWidths = [new Length(5), new Length(7)] });

        Assert.AreEqual(style, table.Style);
        Assert.AreEqual(default, table.Options);
        Assert.AreEqual(new Length(12), table.Transform!.Extent!.Value.Width);
        Assert.AreEqual(new BuiltInTableStyleReference(BuiltInTableStyle.DarkStyle2), shapes.AddTable(1, 1, BuiltInTableStyle.DarkStyle2).Style);
        presentation.TableStyles.DefaultStyleId = BuiltInTableStyleIds.IdOf(BuiltInTableStyle.LightStyle1);
        Assert.AreEqual(new BuiltInTableStyleReference(BuiltInTableStyle.LightStyle1), shapes.AddTable(1, 1).Style);
    }

    [TestMethod]
    public void Data_FillsTheCells_AndShortRowsLeaveCellsEmpty()
    {
        using Presentation presentation = NewPresentation();
        Table table = AddSlide(presentation).Shapes.Shapes.AddTableFromData([["Region", "Sales"], ["North"], [null, "a\nb"]]);

        Assert.AreEqual((3, 2), (table.Rows.Count, table.Columns.Count));
        Assert.AreEqual("Region;Sales;North;;;a|b", string.Join(';', table.Rows.SelectMany(static row => row.Cells).Select(TableEditFixtures.CellText)));
    }

    [TestMethod]
    public void InsertTable_TakesTheIndex_AndIsOneStep()
    {
        using Presentation presentation = NewPresentation();
        ShapeCollection shapes = AddSlide(presentation).Shapes.Shapes;
        Table front = shapes.AddTable(1, 1);
        PresentationHistory history = presentation.EnableHistory(HistoryOptions.Default);
        long version = presentation.Version;
        Table back = shapes.InsertTable(0, 2, 2);

        Assert.AreEqual(version + 1, presentation.Version);
        Assert.HasCount(1, history.ChangeSets);
        Assert.AreSame(back, shapes[0]);
        Assert.AreNotEqual(front.Name, back.Name);
        _ = history.Undo();
        Assert.AreSame(front, shapes.Single());
    }

    [TestMethod]
    public void WrongArguments_AreRefused_AndChangeNothing()
    {
        using Presentation presentation = NewPresentation();
        ShapeCollection shapes = AddSlide(presentation).Shapes.Shapes;
        long version = presentation.Version;

        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => shapes.AddTable(0, 1));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => shapes.AddTable(1, 0));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => shapes.InsertTable(1, 1, 1));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => shapes.AddTable(1, 1, Bounds(0, 0, -1, 0)));
        _ = Assert.ThrowsExactly<ArgumentException>(() => shapes.AddTable(1, 2, options: new AddTableOptions { ColumnWidths = [new Length(1)] }));
        _ = Assert.ThrowsExactly<ArgumentException>(() => shapes.AddTable(1, 1, options: new AddTableOptions { Fit = TableFitMode.Columns }));
        _ = Assert.ThrowsExactly<ArgumentException>(() => shapes.AddTableFromData([]));
        _ = Assert.ThrowsExactly<ArgumentException>(() => shapes.AddTableFromData([[]]));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => shapes.AddTableFromData(null!));
        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() => shapes.AddTable(int.MaxValue, 1));
        Assert.IsEmpty(shapes);
        Assert.AreEqual(version, presentation.Version);
    }
}
