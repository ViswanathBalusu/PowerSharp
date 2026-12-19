// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Formats.Pptx.Tables;
using PowerSharp.Formatting;
using PowerSharp.Packaging.Opc;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using PowerSharp.Testing;
using static PowerSharp.Tests.Formats.Pptx.Tables.TableHarness;

namespace PowerSharp.Tests.Formats.Pptx.Tables;

/// <summary>
/// Tests of the writer of <c>a:tbl</c> (T13.01.06, SR-TBL-009, SR-TBL-010, SR-TBL-040): the written XML, with the order of its attributes, against markup written out here from ECMA-376
/// Part 1 and against slides that PowerPoint wrote, and read-write-read identity.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-TBL-001")]
[Requirement("SR-TBL-002")]
[Requirement("SR-TBL-003")]
[Requirement("SR-TBL-006")]
[Requirement("SR-TBL-007")]
[Requirement("SR-TBL-008")]
[Requirement("SR-TBL-009")]
[Requirement("SR-TBL-010")]
[Requirement("SR-TBL-040")]
public sealed class TableWriterTests
{
    private const string Mc = "<mc:AlternateContent><mc:Choice Requires=\"a16\">";
    private const string McEnd = "</mc:Choice><mc:Fallback/></mc:AlternateContent>";
    private const string Unknown = "<a:ext uri=\"{11111111-2222-3333-4444-555555555555}\"><x:k/></a:ext>";
    private const string List = "<a:extLst>" + Unknown + "</a:extLst>";
    private const string Red = "<a:solidFill><a:srgbClr val=\"FF0000\"/></a:solidFill>";
    private const string StyleId = "<a:tableStyleId>{5C22544A-7EE6-4342-B048-85BDC9FD1C3A}</a:tableStyleId>";
    private const string ColumnId = "<a:ext uri=\"{9D8B030D-6E8A-4147-A177-3AD203B41FA5}\"><a16:colId val=\"4294967295\"/></a:ext>";
    private const string RowId = "<a:ext uri=\"{0D108BD9-81ED-4DB2-BD59-A6C34878D82A}\"><a16:rowId val=\"10001\"/></a:ext>";

    private static readonly string[] s_fakeBody = ["bodyPr", "p"];
    private static readonly Fill s_blue = Fill.Solid(ColorSpec.FromSrgb(0x00, 0x00, 0xFF));

    private static Table NewTable(int columns, int rows)
    {
        return new Table([.. Enumerable.Range(1, columns).Select(static i => new Length(i * 100))], [.. Enumerable.Repeat(new Length(500), rows)]);
    }

    private static string TransformOf(XElement frame)
    {
        XElement xfrm = frame.Element(XName.Get("xfrm", P))!;
        return string.Join(' ', xfrm.Elements().SelectMany(static element => element.Attributes()).Select(static attribute => attribute.Value));
    }

    // ---- read, write, read ----

    [TestMethod]
    [DataRow("2 by 2", "<a:tblPr/><a:tblGrid><a:gridCol w=\"100\"/><a:gridCol w=\"200\"/></a:tblGrid><a:tr h=\"5\">" + Cell + Cell + "</a:tr><a:tr h=\"0\">" + Cell + Cell + "</a:tr>")]
    [DataRow("no tblPr", "<a:tblGrid><a:gridCol w=\"300\"/></a:tblGrid><a:tr h=\"5\">" + Cell + "</a:tr>")]
    [DataRow("no rows", "<a:tblPr/><a:tblGrid><a:gridCol w=\"300\"/></a:tblGrid>")]
    [DataRow("empty grid", "<a:tblPr/><a:tblGrid/><a:tr h=\"5\"/>")]
    [DataRow("options", "<a:tblPr rtl=\"1\" firstRow=\"1\" firstCol=\"0\" lastRow=\"1\" lastCol=\"0\" bandRow=\"0\" bandCol=\"1\"/><a:tblGrid/>")]
    [DataRow("fill, effects, style, extension", "<a:tblPr firstRow=\"1\" x:note=\"n\">" + Red + "<a:effectLst><a:blur rad=\"5\"/></a:effectLst>" + StyleId + List + "</a:tblPr><a:tblGrid/>")]
    [DataRow("picture fill", "<a:tblPr><a:blipFill><a:blip r:embed=\"rId2\"/><a:stretch/></a:blipFill></a:tblPr><a:tblGrid/>")]
    [DataRow("group fill", "<a:tblPr><a:grpFill/></a:tblPr><a:tblGrid/>")]
    [DataRow("effect DAG", "<a:tblPr><a:effectDag><a:blur rad=\"5\"/></a:effectDag></a:tblPr><a:tblGrid/>")]
    [DataRow(
        "inline style",
        "<a:tblPr><a:tableStyle styleId=\"{5C22544A-7EE6-4342-B048-85BDC9FD1C3A}\" styleName=\"S\"><a:wholeTbl><a:tcStyle/></a:wholeTbl></a:tableStyle></a:tblPr><a:tblGrid/>")]
    [DataRow(
        "identifiers",
        "<a:tblGrid><a:gridCol w=\"1\"><a:extLst>" + Unknown + ColumnId + "</a:extLst></a:gridCol></a:tblGrid><a:tr h=\"2\">" + Cell + "<a:extLst>" + RowId + Unknown + "</a:extLst></a:tr>")]
    [DataRow(
        "merged",
        "<a:tblGrid><a:gridCol w=\"1\"/><a:gridCol w=\"2\"/></a:tblGrid><a:tr h=\"2\"><a:tc rowSpan=\"2\" gridSpan=\"2\" id=\"c\">" + Body + "</a:tc><a:tc rowSpan=\"2\" hMerge=\"1\">" + Body
            + "</a:tc></a:tr><a:tr h=\"2\"><a:tc gridSpan=\"2\" vMerge=\"1\">" + Body + "</a:tc><a:tc hMerge=\"1\" vMerge=\"1\">" + Body + "</a:tc></a:tr>")]
    [DataRow(
        "explicit merge defaults",
        "<a:tblGrid><a:gridCol w=\"1\"/><a:gridCol w=\"1\"/></a:tblGrid><a:tr h=\"2\"><a:tc rowSpan=\"1\" gridSpan=\"1\" hMerge=\"0\" vMerge=\"0\">" + Body + "</a:tc><a:tc gridSpan=\"1\">" + Body
            + "</a:tc></a:tr>")]
    [DataRow(
        "cell format",
        "<a:tblGrid><a:gridCol w=\"1\"/></a:tblGrid><a:tr h=\"2\"><a:tc>" + Body
            + "<a:tcPr marL=\"9\" anchor=\"ctr\"><a:lnL w=\"12700\">" + Red + "</a:lnL><a:blipFill><a:blip r:embed=\"rId2\"/><a:stretch/></a:blipFill>" + List + "</a:tcPr></a:tc></a:tr>")]
    [DataRow(
        "unknown content",
        "<a:tblGrid x:g=\"1\"><a:gridCol w=\"1\" x:c=\"1\"><x:in/>" + List + "</a:gridCol><x:grid/></a:tblGrid><x:table/><a:tr h=\"1\" x:r=\"1\"><x:first/><a:tc x:d=\"1\">" + Body
            + "<x:mid/><a:tcPr/><x:cell/>" + List + "</a:tc><x:row/>" + List + "</a:tr><x:end/>")]
    [DataRow(
        "repeated elements",
        "<a:tblPr firstRow=\"1\"/><a:tblPr lastRow=\"1\"/><a:tblGrid><a:gridCol w=\"1\"/></a:tblGrid><a:tblGrid/><a:tr h=\"1\"><a:tc>" + Body + Body
            + "<a:tcPr marL=\"1\"/><a:tcPr marL=\"2\"/></a:tc></a:tr>")]
    [DataRow("grid behind the rows", "<a:tr h=\"1\">" + Cell + Cell + "</a:tr><a:tblGrid><a:gridCol w=\"1\"/></a:tblGrid>")]
    public void RoundTrip_WritesTheTableBackAndReadsTheSameModel(string name, string content)
    {
        string frame = Tbl(content);
        Reading first = Read(frame);
        XElement written = Write(first);
        AssertXml(Element(frame), written, name);

        Reading second = ReadPart(WritePart(first, out _));
        Assert.AreEqual(Describe(first.Table), Describe(second.Table), name);
        CollectionAssert.AreEqual(first.Codes, second.Codes, name);
    }

    [TestMethod]
    [DataRow("no table", "<x:other/>")]
    [DataRow("two tables", "<a:tbl><a:tblGrid/></a:tbl><a:tbl/>")]
    [DataRow("content around the table", "<x:before/><a:tbl><a:tblGrid/></a:tbl><x:after/>")]
    public void RoundTrip_OtherGraphicData_IsWrittenBack(string name, string graphicData)
    {
        AssertXml(Element(Frame(graphicData)), Write(Read(Frame(graphicData))), name);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void RoundTrip_PowerPointSlide_IsIdentical(bool merged)
    {
        string part = merged ? PowerPointTables.Merged : PowerPointTables.Split;
        Reading first = ReadPart(part);

        AssertCodes(first);
        Assert.AreEqual(3, first.Table.Rows.Count);
        Assert.AreEqual(merged ? 4 : 3, first.Table.Columns.Count);
        XElement written = Write(first);
        AssertXml(FrameOf(part), written, "The frame that PowerPoint wrote");
        Assert.AreEqual(Describe(first.Table), Describe(ReadPart(WritePart(first, out _)).Table));
    }

    [TestMethod]
    public void RoundTrip_StrictPart_IsWrittenWithTransitionalNames()
    {
        string content = "<a:tblPr firstRow=\"1\">" + Red + "</a:tblPr>" + Grid(100, 200) + Row("<a:tc gridSpan=\"2\"/>", "<a:tc hMerge=\"1\"/>");
        Reading reading = Read(
            Tbl(content).Replace(TableUri, "http://purl.oclc.org/ooxml/drawingml/table", StringComparison.Ordinal),
            ConformanceClass.Strict);
        Assert.AreEqual(1, reading.Table.Rows.Count);

        XElement frame = Write(reading);

        Assert.AreEqual(TableUri, Child(frame, "graphicData").Attribute("uri")!.Value);
        AssertXml(Element("<a:tblPr firstRow=\"1\">" + Red + "</a:tblPr>"), Child(frame, "tblPr"), "The properties");
        Assert.AreEqual(2, Child(frame, "tr").Elements(XName.Get("tc", A)).Count());
    }

    // ---- new tables ----

    [TestMethod]
    public void NewTable_HasEveryRequiredPart()
    {
        Table table = NewTable(2, 2);
        Reading reading = Attach(table);
        reading.Transforms.Set(table, new DeclaredTransform(new Point2D(new Length(7), new Length(8)), new Size2D(new Length(1), new Length(900)), null, null, null));

        const string NewCell = "<a:tc>" + EmptyBody + "</a:tc>";
        const string NewRow = "<a:tr h=\"500\">" + NewCell + NewCell + "</a:tr>";
        AssertXml(
            Element(Frame(
                "<a:tbl><a:tblPr/>" + Grid(100, 200) + NewRow + NewRow + "</a:tbl>",
                "<p:xfrm><a:off x=\"7\" y=\"8\"/><a:ext cx=\"300\" cy=\"900\"/></p:xfrm>")),
            Write(reading),
            "SR-TBL-009, SR-TBL-010, SR-TBL-040");
    }

    [TestMethod]
    public void NewTable_WithoutATransform_HasTheSizeOfItsGrid()
    {
        Assert.AreEqual("0 0 300 1000", TransformOf(Write(Attach(NewTable(2, 2)))));
    }

    [TestMethod]
    public void NewTable_Merged_HasSpansOnTheOriginAndFlagsOnTheOtherCells()
    {
        Table table = NewTable(3, 2);
        MergeMap.SetArea(table, new TableRange(0, 1, 2, 2));

        XElement frame = Write(Attach(table));

        string[] attributes = [.. frame.Descendants(XName.Get("tc", A)).Select(static cell => string.Join(' ', cell.Attributes().Select(static a => a.Name.LocalName + "=" + a.Value)))];
        CollectionAssert.AreEqual(new[] { string.Empty, "rowSpan=2 gridSpan=2", "hMerge=1", string.Empty, "vMerge=1", "hMerge=1 vMerge=1" }, attributes);
        Assert.IsTrue(frame.Descendants(XName.Get("tc", A)).All(static cell => cell.Descendants(XName.Get("p", A)).Any()), "Every cell has a paragraph, also the covered ones.");
    }

    [TestMethod]
    public void NewTable_EverythingSet_IsWrittenInSchemaOrderAndReadBack()
    {
        Table table = NewTable(1, 1);
        table.Options = new TableOptions(FirstRow: true, FirstColumn: false, LastRow: false, LastColumn: false, BandedRows: false, BandedColumns: true, RightToLeft: true);
        table.Background = new PictureFill(new Blip { Image = Png });
        table.Columns[0].ColumnId = 5;
        table.Rows[0].RowId = 6;
        table[0, 0].CellId = "id1";
        table[0, 0].Format.Fill = s_blue;
        table[0, 0].Format.MarginLeft = new Length(3);

        string part = WritePart(Attach(table), out string[] codes);
        XElement frame = FrameOf(part);

        Assert.AreEqual(0, codes.Length);
        Assert.AreEqual("rtl firstRow bandCol", string.Join(' ', Child(frame, "tblPr").Attributes().Select(static a => a.Name.LocalName)));
        Assert.AreEqual("rId2", Child(frame, "blip").Attribute(XName.Get("embed", "http://schemas.openxmlformats.org/officeDocument/2006/relationships"))!.Value);
        AssertXml(
            Element("<a:gridCol w=\"100\"><a:extLst>" + ColumnId.Replace("4294967295", "5", StringComparison.Ordinal) + "</a:extLst></a:gridCol>"),
            Child(frame, "gridCol"),
            "The column");
        AssertXml(
            Element(
                "<a:tr h=\"500\"><a:tc id=\"id1\">" + EmptyBody + "<a:tcPr marL=\"3\"><a:solidFill><a:srgbClr val=\"0000FF\"/></a:solidFill></a:tcPr></a:tc><a:extLst>"
                + RowId.Replace("10001", "6", StringComparison.Ordinal) + "</a:extLst></a:tr>"),
            Child(frame, "tr"),
            "The row");
        Reading second = ReadPart(part);
        AssertCodes(second);
        Assert.AreEqual(table.Options, second.Table.Options);
        Assert.AreEqual(5u, second.Table.Columns[0].ColumnId);
        Assert.AreEqual(6u, second.Table.Rows[0].RowId);
        Assert.AreEqual(s_blue, second.Table[0, 0].Format.Fill);
        Assert.AreEqual(ShapeLockFlags.Grouping, second.Table.Locks);
    }

    // ---- the width of the frame (SR-TBL-010) ----

    [TestMethod]
    public void FrameWidth_ColumnResized_IsTheSumOfTheColumns()
    {
        Reading reading = Read(Tbl(Grid(100, 200) + Row(Cell, Cell)));
        reading.Table.Columns[1].Width = new Length(250);

        Assert.AreEqual("10 20 350 400", TransformOf(Write(reading)));
    }

    [TestMethod]
    public void FrameWidth_OfAnUneditedTable_StaysAsRead()
    {
        Reading reading = Read(Tbl(Grid(100, 250) + Row(Cell, Cell)));
        reading.Table[0, 0].Format.MarginLeft = new Length(1);

        Assert.AreEqual("10 20 300 400", TransformOf(Write(reading)), "Neither the grid nor the frame changed.");
    }

    [TestMethod]
    public void FrameWidth_FrameMoved_IsTheSumOfTheColumns()
    {
        Reading reading = Read(Tbl(Grid(100, 250) + Row(Cell, Cell)));
        DeclaredTransform read = reading.Transforms.Get(reading.Table)!;
        reading.Transforms.Set(reading.Table, read with { Offset = new Point2D(new Length(1), new Length(2)) });

        Assert.AreEqual("1 2 350 400", TransformOf(Write(reading)));
    }

    [TestMethod]
    public void FrameWidth_PastTheLargestCoordinate_IsClamped()
    {
        Table table = new([Length.MaxCoordinate, Length.MaxCoordinate], [new Length(1)]);

        Assert.AreEqual("0 0 " + Length.MaxCoordinate.Emu.ToString(CultureInfo.InvariantCulture) + " 1", TransformOf(Write(Attach(table))));
    }

    // ---- edits of a table that was read ----

    [TestMethod]
    public void Edit_FillAndEffectsAdded_StandInFrontOfTheStyle()
    {
        Reading reading = Read(Tbl("<a:tblPr bandRow=\"1\">" + StyleId + List + "</a:tblPr>" + Grid(300)));
        reading.Table.Background = s_blue;
        reading.Table.Effects = Read(Tbl("<a:tblPr><a:effectLst><a:blur rad=\"5\"/></a:effectLst></a:tblPr><a:tblGrid/>")).Table.Effects;

        AssertXml(
            Element("<a:tblPr bandRow=\"1\"><a:solidFill><a:srgbClr val=\"0000FF\"/></a:solidFill><a:effectLst><a:blur rad=\"5\"/></a:effectLst>" + StyleId + List + "</a:tblPr>"),
            Child(Write(reading), "tblPr"),
            "CT_TableProperties");
    }

    [TestMethod]
    public void Edit_OptionDeclaredInTheFile_IsWrittenAsItsDefault()
    {
        Reading reading = Read(Tbl("<a:tblPr firstRow=\"1\"/>" + Grid(300)));
        reading.Table.Options = default;

        AssertXml(Element("<a:tblPr firstRow=\"0\"/>"), Child(Write(reading), "tblPr"), "Like the attributes of the non-visual properties");
    }

    [TestMethod]
    public void Edit_FillThatCouldNotBeRead_IsReplaced()
    {
        Reading reading = Read(Tbl("<a:tblPr><a:solidFill/>" + StyleId + "</a:tblPr>" + Grid(300)));
        AssertXml(Element("<a:tblPr><a:solidFill/>" + StyleId + "</a:tblPr>"), Child(Write(reading), "tblPr"), "Unedited");

        reading.Table.Background = s_blue;
        AssertXml(
            Element("<a:tblPr><a:solidFill><a:srgbClr val=\"0000FF\"/></a:solidFill>" + StyleId + "</a:tblPr>"),
            Child(Write(reading), "tblPr"),
            "One fill");
    }

    [TestMethod]
    public void Edit_OptionsOfATableWithoutTblPr_AddsTheElementInFront()
    {
        Reading reading = Read(Tbl("<x:first/>" + Grid(300)));
        reading.Table.Options = default(TableOptions) with { LastRow = true };

        AssertXml(Element("<a:tbl><a:tblPr lastRow=\"1\"/><x:first/>" + Grid(300) + "</a:tbl>"), Child(Write(reading), "tbl"), "CT_Table");
    }

    // ---- text bodies ----

    [TestMethod]
    public void TextBody_MissingInTheFile_IsWrittenWithOneParagraph()
    {
        XElement frame = Write(Read(Tbl(Grid(150, 150) + Row("<a:tc/>", "<a:tc><a:tcPr/></a:tc>"))));

        AssertXml(Element(Row("<a:tc>" + EmptyBody + "</a:tc>", "<a:tc>" + EmptyBody + "<a:tcPr/></a:tc>")), Child(frame, "tr"), "FR-TBL-007");
    }

    [TestMethod]
    public void TextBody_BehindTheCellProperties_MovesInFrontOfThem()
    {
        XElement frame = Write(Read(Tbl(Grid(300) + Row("<a:tc><a:tcPr marL=\"1\"/>" + Body + "</a:tc>"))));

        AssertXml(Element("<a:tc>" + Body + "<a:tcPr marL=\"1\"/></a:tc>"), Child(frame, "tc"), "CT_TableCell");
    }

    [TestMethod]
    public void TextBody_OfTheModel_IsWrittenByTheRegisteredWriter()
    {
        var bodies = new FakeTextBodies();
        Reading reading = Read(
            Tbl(Grid(150, 150) + Row("<a:tc>" + Body + "<x:mid/><a:tcPr/></a:tc>", Cell)),
            textBodies: (_, _, cell) => bodies.Cells.Count == 0 && bodies.Cells.Add(cell));
        Assert.AreEqual(1, bodies.Cells.Count);

        XElement frame = Write(reading, bodies);

        AssertXml(
            Element(Row("<a:tc><a:txBody><a:bodyPr/><a:p/></a:txBody><x:mid/><a:tcPr/></a:tc>", Cell)),
            Child(frame, "tr"),
            "The body of the model counts as a child; the other cell keeps its payload");
        Assert.AreEqual(1, bodies.Planned);
        Assert.AreEqual(1, bodies.Registered);
    }

    // ---- alternate content ----

    [TestMethod]
    public void AlternateContent_WhoseContentWasRead_IsNotWrittenTwice()
    {
        Reading reading = Read(Tbl(Grid(300) + Mc + Row(Cell) + McEnd));
        Assert.AreEqual(1, reading.Table.Rows.Count);

        XElement frame = FrameOf(WritePart(reading, out string[] codes));

        AssertXml(Element("<a:tbl>" + Grid(300) + Row(Cell) + "</a:tbl>"), Child(frame, "tbl"), "The row stands once");
        Assert.AreEqual("PS2112", codes.Single());
    }

    // ---- registration ----

    [TestMethod]
    public void Register_AsksTheEarlierWriterFirstAndLeavesOtherFramesAlone()
    {
        var seams = new ShapeTreeWriteSeams();
        int asked = 0;
        seams.GraphicData = (_, _) =>
        {
            asked++;
            return true;
        };
        var host = new RelationshipBlipWriteHost(new RelationshipCollection(PartName.Parse("/ppt/slides/slide1.xml")), static _ => null);
        new TableWriter(host).Register(seams);

        Assert.IsTrue(seams.GraphicData(null!, NewTable(1, 1)));
        Assert.AreEqual(1, asked);
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => new TableWriter(host).Register(seams));
    }

    [TestMethod]
    public void Plan_TableInAGroup_IsPlannedAndWritten()
    {
        string frame = Tbl("<a:tblPr>" + StyleId + "</a:tblPr>" + Grid(300) + Row(Cell));
        Reading reading = Read(
            "<p:grpSp><p:nvGrpSpPr><p:cNvPr id=\"3\" name=\"G\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>" + frame + "</p:grpSp>");

        AssertXml(Element(frame), Write(reading), "The frame in the group");
    }

    // Writes a fixed body for the cells that it was told to hold.
    private sealed class FakeTextBodies : ICellTextBodyWriter
    {
        public HashSet<TableCell> Cells { get; } = [];

        public int Planned { get; private set; }

        public int Registered { get; private set; }

        public bool HasTextBody(TableCell cell)
        {
            return Cells.Contains(cell);
        }

        public void Plan(PreservedXmlEmitter emitter, TableCell cell)
        {
            Planned++;
        }

        public void RegisterNamespaces(NamespaceOrder namespaces, TableCell cell)
        {
            Registered++;
        }

        public void Write(ShapeWriteServices services, TableCell cell)
        {
            services.Writer.StartElement("a", "txBody");
            foreach (string child in s_fakeBody)
            {
                services.Writer.StartElement("a", child);
                services.Writer.EndElement();
            }

            services.Writer.EndElement();
        }
    }
}
