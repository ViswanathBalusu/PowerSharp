// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Xml;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Formats.Pptx.Tables;
using PowerSharp.Formatting;
using PowerSharp.Packaging.Opc;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Tables;

/// <summary>
/// Tests of the reader of <c>a:tbl</c> (T13.01.04, SR-TBL-001 to SR-TBL-004, SR-TBL-006 to SR-TBL-008, FR-TBL-005, FR-TBL-006, FR-TBL-007, FR-TBL-010), through the shape-tree reader
/// that it registers with. The documents are written by hand from the content models of ECMA-376 Part 1 (<c>CT_Table</c>, <c>CT_TableProperties</c>, <c>CT_TableGrid</c>,
/// <c>CT_TableRow</c>, <c>CT_TableCell</c>) and the extensions of [MS-ODRAWXML] 2.10, and the expected values are read off them.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-TBL-001")]
[Requirement("SR-TBL-002")]
[Requirement("SR-TBL-003")]
[Requirement("SR-TBL-004")]
[Requirement("SR-TBL-006")]
[Requirement("SR-TBL-007")]
[Requirement("SR-TBL-008")]
[Requirement("FR-TBL-005")]
[Requirement("FR-TBL-006")]
[Requirement("FR-TBL-007")]
[Requirement("FR-TBL-010")]
public sealed class TableReaderTests
{
    private const string SlidePart = "/ppt/slides/slide1.xml";
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string AStrict = "http://purl.oclc.org/ooxml/drawingml/main";
    private const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string ImageType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/image";
    private const string TableUri = "http://schemas.openxmlformats.org/drawingml/2006/table";
    private const string A16 = "xmlns:a16=\"http://schemas.microsoft.com/office/drawing/2014/main\"";
    private const string UnknownExtension = "<a:ext uri=\"{11111111-2222-3333-4444-555555555555}\"><x:k/></a:ext>";
    private const string Body = "<a:txBody><a:bodyPr/><a:lstStyle/><a:p><a:r><a:t>text</a:t></a:r></a:p></a:txBody>";
    private const string Cell = "<a:tc>" + Body + "<a:tcPr/></a:tc>";
    private const string Red = "<a:solidFill><a:srgbClr val=\"FF0000\"/></a:solidFill>";

    // Reported for the x: content of the fixtures, whose namespace is neither understood nor ignorable; the recorder keeps it.
    private const string PreservedContentCode = "PS0653";
    private const string PreservedExtensionCode = "PS2110";

    private static readonly Fill s_red = Fill.Solid(ColorSpec.FromSrgb(0xFF, 0x00, 0x00));
    private static readonly ImageReference s_png = new(BlobId.Compute(Encoding.UTF8.GetBytes("png bytes")), "image/png", "/ppt/media/image1.png");

    // ---- harness ----

    private sealed class Run
    {
        public required ShapeTree Tree { get; init; }

        public required string[] Codes { get; init; }

        public Table Table => (Table)Tree.Shapes[0];

        public TablePreservation Kept
        {
            get
            {
                Assert.IsTrue(TablePreservation.TryGet(Table, out TablePreservation? preservation), "The table was read by the reader.");
                return preservation;
            }
        }
    }

    private static Run Read(
        string treeContent,
        ResourceLimits? limits = null,
        CellTextBodyReader? textBodyReader = null,
        ConformanceClass conformance = ConformanceClass.Transitional)
    {
        string xml = "<p:sld xmlns:p=\"" + P + "\" xmlns:a=\"" + (conformance == ConformanceClass.Strict ? AStrict : A) + "\" xmlns:r=\"" + R + "\" xmlns:x=\"urn:x\">"
            + "<p:cSld><p:spTree>" + treeContent + "</p:spTree></p:cSld></p:sld>";
        var relationships = new RelationshipCollection(PartName.Parse(SlidePart));
        _ = relationships.Add(ImageType, "../media/image1.png", TargetMode.Internal, "rId2");
        var host = new RelationshipBlipHost(relationships, static part => string.Equals(part.Value, s_png.PartName, StringComparison.Ordinal) ? s_png : null);

        var sink = new CollectingDiagnosticsSink();
        using var scope = new OperationScope(limits ?? ResourceLimits.Server, new DiagnosticsReporter(sink));
        var context = new PptxReadContext(scope, conformance: conformance);
        var tree = new ShapeTree();
        using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), SlidePart, ownsStream: true);
        var recorder = new PreservedXmlRecorder(reader, tree, scope);
        while (reader.Read() && !(reader.NodeType == XmlNodeType.Element && reader.LocalName == "spTree"))
        {
        }

        var nonVisual = new NonVisualPropertiesReader();
        var transforms = new ShapeTransformTable();
        var tables = new TableReader(host, nonVisual, transforms) { TextBodyReader = textBodyReader };
        var seams = new ShapeTreeSeams();
        nonVisual.Register(seams);
        _ = seams.RegisterChild(ShapeElementKind.GraphicFrame, "xfrm", transforms.CreateGraphicFrameReader());
        tables.Register(seams);
        _ = new ShapeTreeReader(context, reader, recorder, preserver: null, seams).Read(tree);
        while (reader.Read())
        {
        }

        recorder.Complete();
        tables.CompleteFrames();
        Assert.AreEqual(1, tree.Shapes.Count);
        return new Run { Tree = tree, Codes = [.. sink.Diagnostics.Select(static d => d.Code.Value).Where(static code => code is not (PreservedContentCode or PreservedExtensionCode))] };
    }

    private static string Frame(
        string graphicData,
        string afterGraphic = "",
        string frameAttributes = "",
        string cNvPr = "<p:cNvPr id=\"4\" name=\"Table 3\"/>",
        string graphicDataAttributes = "")
    {
        return "<p:graphicFrame" + frameAttributes + "><p:nvGraphicFramePr>" + cNvPr
            + "<p:cNvGraphicFramePr><a:graphicFrameLocks noGrp=\"1\"/></p:cNvGraphicFramePr><p:nvPr/></p:nvGraphicFramePr>"
            + "<p:xfrm><a:off x=\"10\" y=\"20\"/><a:ext cx=\"30\" cy=\"40\"/></p:xfrm>"
            + "<a:graphic><a:graphicData uri=\"" + TableUri + "\"" + graphicDataAttributes + ">" + graphicData + "</a:graphicData></a:graphic>" + afterGraphic + "</p:graphicFrame>";
    }

    private static string Grid(int columns)
    {
        return "<a:tblGrid>" + string.Concat(Enumerable.Range(1, columns).Select(static i => "<a:gridCol w=\"" + (i * 100).ToString(CultureInfo.InvariantCulture) + "\"/>"))
            + "</a:tblGrid>";
    }

    private static string Row(params string[] cells)
    {
        return "<a:tr h=\"500\">" + string.Concat(cells) + "</a:tr>";
    }

    private static string Tbl(string content)
    {
        return Frame("<a:tbl>" + content + "</a:tbl>");
    }

    private static string NamesOf(ModelNode node)
    {
        return string.Join(",", (node.PreservedOrNull ?? Enumerable.Empty<PreservedPayload>()).Select(static payload => payload.LocalName));
    }

    private static PreservedAnchor AnchorOf(ModelNode node, string localName)
    {
        return node.Preserved.Single(payload => payload.LocalName == localName).Anchor;
    }

    private static void AssertCodes(Run run, params string[] expected)
    {
        CollectionAssert.AreEqual(expected, run.Codes, "Diagnostics: " + string.Join(", ", run.Codes));
    }

    // ---- SR-TBL-001, SR-TBL-002: the frame and the table ----

    [TestMethod]
    public void Table_TwoByTwo_HasItsGridRowsAndCells()
    {
        Run run = Read(Tbl("<a:tblPr/>" + Grid(2) + Row(Cell, Cell) + "<a:tr h=\"700\">" + Cell + Cell + "</a:tr>"));
        Table table = run.Table;

        AssertCodes(run);
        Assert.AreEqual(ShapeKind.Table, table.Kind);
        Assert.AreEqual(2, table.Columns.Count);
        Assert.AreEqual(new Length(100), table.Columns[0].Width);
        Assert.AreEqual(new Length(200), table.Columns[1].Width);
        Assert.AreEqual(2, table.Rows.Count);
        Assert.AreEqual(new Length(500), table.Rows[0].Height);
        Assert.AreEqual(new Length(700), table.Rows[1].Height);
        Assert.AreSame(table.Rows[1].Cells[0], table[1, 0]);
        Assert.AreEqual(1, table[1, 1].RowIndex);
        Assert.AreEqual(1, table[1, 1].ColumnIndex);
        Assert.IsTrue(run.Kept.HasTableElement && run.Kept.HasProperties && run.Kept.HasGrid);
        foreach (TableElementNode node in run.Kept.Nodes)
        {
            Assert.AreEqual(string.Empty, NamesOf(node));
        }
    }

    [TestMethod]
    public void Frame_PropertiesBeforeTheGraphic_AreTakenOver()
    {
        Run run = Read(Frame(
            "<a:tbl>" + Grid(1) + Row(Cell) + "</a:tbl>",
            frameAttributes: " bwMode=\"gray\"",
            cNvPr: "<p:cNvPr id=\"4\" name=\"Table 3\" descr=\"Sales\" title=\"T\" hidden=\"1\"/>"));
        Table table = run.Table;

        AssertCodes(run);
        Assert.AreEqual(4u, table.Id);
        Assert.AreEqual("Table 3", table.Name);
        Assert.AreEqual("Sales", table.AltText);
        Assert.AreEqual("T", table.AltTextTitle);
        Assert.IsTrue(table.IsHidden);
        Assert.AreEqual(ShapeLockFlags.Grouping, table.Locks);
        Assert.AreEqual("gray", table.BlackWhiteModeToken);
    }

    [TestMethod]
    public void Frame_ContentBehindTheGraphic_MovesToTheTable()
    {
        Run run = Read(Frame(
            "<a:tbl>" + Grid(1) + Row(Cell) + "</a:tbl>",
            "<x:late/><p:extLst><p:ext uri=\"{11111111-2222-3333-4444-555555555555}\"><x:k/></p:ext></p:extLst>"));

        PreservedPayload[] payloads = [.. run.Table.Preserved];
        Assert.AreEqual(1, payloads.Count(static payload => payload is { Kind: PreservedKind.Element, LocalName: "late" }));
        Assert.AreEqual(1, payloads.Count(static payload => payload.Kind == PreservedKind.Extension));
    }

    [TestMethod]
    public void GraphicData_WithoutATable_IsAnEmptyTableThatKeepsTheContent()
    {
        Run run = Read(Frame("<x:other/>"));

        AssertCodes(run, "PS0410");
        Assert.AreEqual(0, run.Table.Columns.Count);
        Assert.AreEqual(0, run.Table.Rows.Count);
        Assert.IsFalse(run.Kept.HasTableElement);
        Assert.AreEqual("other", NamesOf(run.Kept.GraphicData));
    }

    [TestMethod]
    public void GraphicData_Empty_StaysAnUnknownFrame()
    {
        Run run = Read(
            "<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"4\" name=\"n\"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr><p:xfrm/>"
            + "<a:graphic><a:graphicData uri=\"" + TableUri + "\"/></a:graphic></p:graphicFrame>");

        Assert.IsInstanceOfType<UnknownGraphicFrame>(run.Tree.Shapes[0]);
    }

    // ---- SR-TBL-003, SR-TBL-004: a:tblPr ----

    [TestMethod]
    [DataRow("rtl", 1)]
    [DataRow("firstRow", 2)]
    [DataRow("firstCol", 4)]
    [DataRow("lastRow", 8)]
    [DataRow("lastCol", 16)]
    [DataRow("bandRow", 32)]
    [DataRow("bandCol", 64)]
    public void Properties_EachAttribute_SetsItsOptionOnly(string attribute, int bit)
    {
        var flag = (TableOptionAttributes)bit;
        var options = new TableOptions(
            FirstRow: attribute == "firstRow",
            FirstColumn: attribute == "firstCol",
            LastRow: attribute == "lastRow",
            LastColumn: attribute == "lastCol",
            BandedRows: attribute == "bandRow",
            BandedColumns: attribute == "bandCol",
            RightToLeft: attribute == "rtl");

        Run on = Read(Tbl("<a:tblPr " + attribute + "=\"1\"/>" + Grid(1)));
        Assert.AreEqual(options, on.Table.Options);
        Assert.AreEqual(flag, on.Kept.DeclaredOptions);

        Run off = Read(Tbl("<a:tblPr " + attribute + "=\"0\"/>" + Grid(1)));
        Assert.AreEqual(default, off.Table.Options);
        Assert.AreEqual(flag, off.Kept.DeclaredOptions);
    }

    [TestMethod]
    public void Properties_FillEffectsStyleAndExtensions_AreMappedOrKept()
    {
        Run run = Read(Tbl(
            "<a:tblPr x:note=\"n\">" + Red + "<a:effectLst><a:blur rad=\"5\"/></a:effectLst><a:tableStyleId>{5C22544A-7EE6-4342-B048-85BDC9FD1C3A}</a:tableStyleId><a:extLst>"
            + UnknownExtension + "</a:extLst></a:tblPr>" + Grid(1)));

        AssertCodes(run);
        Assert.AreEqual(s_red, run.Table.Background);
        Assert.IsInstanceOfType<EffectList>(run.Table.Effects);
        Assert.IsNotNull(run.Kept.BackgroundDetails);
        Assert.IsNotNull(run.Kept.EffectDetails);
        PreservedPayload style = run.Kept.Properties.Preserved.Single(static payload => payload.LocalName == "tableStyleId");
        Assert.AreEqual(PreservedAnchor.BeforeChild(2), style.Anchor);
        StringAssert.Contains(style.Text, "{5C22544A-7EE6-4342-B048-85BDC9FD1C3A}", StringComparison.Ordinal);
        Assert.AreEqual(1, run.Kept.Properties.Preserved.Count(static payload => payload.Kind == PreservedKind.Extension));
        Assert.AreEqual(1, run.Kept.Properties.Preserved.Count(static payload => payload.Kind == PreservedKind.Attribute));
        Assert.IsTrue(run.Kept.ExtensionLists.ContainsKey(run.Kept.Properties));
        Assert.IsFalse(run.Table.Preserved.Any(static payload => payload.LocalName is "note" or "tableStyleId"), "The content of a:tblPr must not land on the graphic frame.");
    }

    [TestMethod]
    public void Properties_PictureFillAndGroupFill_AreMapped()
    {
        var fill = (PictureFill)Read(Tbl("<a:tblPr><a:blipFill><a:blip r:embed=\"rId2\"/><a:stretch/></a:blipFill></a:tblPr>" + Grid(1))).Table.Background!;
        Assert.AreEqual(s_png, fill.Blip.Image);
        Assert.AreEqual(Fill.Group, Read(Tbl("<a:tblPr><a:grpFill/></a:tblPr>" + Grid(1))).Table.Background);
    }

    [TestMethod]
    public void Properties_EffectDag_IsMapped()
    {
        Assert.IsInstanceOfType<EffectDag>(Read(Tbl("<a:tblPr><a:effectDag><a:blur rad=\"5\"/></a:effectDag></a:tblPr>" + Grid(1))).Table.Effects);
    }

    [TestMethod]
    public void Properties_SolidFillWithoutAColor_IsKept()
    {
        Run run = Read(Tbl("<a:tblPr><a:solidFill/></a:tblPr>" + Grid(1)));

        AssertCodes(run, "PS0410");
        Assert.IsNull(run.Table.Background);
        Assert.AreEqual("solidFill", NamesOf(run.Kept.Properties));
    }

    // ---- SR-TBL-006, SR-TBL-007: the grid and the rows ----

    [TestMethod]
    public void ColumnAndRow_Identifiers_AreRead()
    {
        Run run = Read(Tbl(
            "<a:tblGrid><a:gridCol w=\"1\"><a:extLst><a:ext uri=\"{9D8B030D-6E8A-4147-A177-3AD203B41FA5}\"><a16:colId " + A16
            + " val=\"4294967295\"/></a:ext></a:extLst></a:gridCol></a:tblGrid><a:tr h=\"2\">" + Cell
            + "<a:extLst><a:ext uri=\"{0D108BD9-81ED-4DB2-BD59-A6C34878D82A}\"><a16:rowId " + A16 + " val=\"10001\"/></a:ext></a:extLst></a:tr>"));

        AssertCodes(run);
        Assert.AreEqual(uint.MaxValue, run.Table.Columns[0].ColumnId);
        Assert.AreEqual(10001u, run.Table.Rows[0].RowId);
        Assert.IsTrue(run.Kept.ExtensionLists.ContainsKey(run.Table.Columns[0]));
        Assert.IsTrue(run.Kept.ExtensionLists.ContainsKey(run.Table.Rows[0]));
    }

    [TestMethod]
    public void ColumnIdentifier_WithoutAValue_IsReported()
    {
        Run run = Read(Tbl(
            "<a:tblGrid><a:gridCol w=\"1\"><a:extLst><a:ext uri=\"{9D8B030D-6E8A-4147-A177-3AD203B41FA5}\"><a16:colId " + A16 + "/></a:ext></a:extLst></a:gridCol></a:tblGrid>"
            + Row(Cell)));

        AssertCodes(run, "PS0410");
        Assert.IsNull(run.Table.Columns[0].ColumnId);
        Assert.IsNull(run.Table.Rows[0].RowId);
    }

    [TestMethod]
    public void UnknownContent_IsKeptOnTheNodeOfItsElement()
    {
        const string List = "<a:extLst>" + UnknownExtension + "</a:extLst>";
        Run run = Read(Frame(
            "<a:tbl x:t=\"1\"><a:tblGrid x:g=\"1\"><a:gridCol w=\"1\" x:c=\"1\">" + List + "</a:gridCol><x:grid/></a:tblGrid><x:table/>"
            + "<a:tr h=\"1\" x:r=\"1\"><a:tc x:d=\"1\">" + Body + "<a:tcPr/><x:cell/>" + List + "</a:tc><x:row/>" + List + "</a:tr></a:tbl><x:data/>",
            graphicDataAttributes: " x:gd=\"1\""));

        AssertCodes(run);
        Assert.AreEqual(2, run.Kept.GraphicData.Preserved.Count);
        Assert.AreEqual(1, run.Kept.GraphicData.Preserved.Count(static payload => payload.LocalName == "gd"));
        Assert.AreEqual(PreservedAnchor.BeforeChild(1), AnchorOf(run.Kept.GraphicData, "data"));
        Assert.AreEqual(2, run.Kept.TableElement.Preserved.Count);
        Assert.AreEqual(1, run.Kept.TableElement.Preserved.Count(static payload => payload.LocalName == "t"));
        Assert.AreEqual(PreservedAnchor.BeforeChild(1), AnchorOf(run.Kept.TableElement, "table"));
        Assert.AreEqual(2, run.Kept.Grid.Preserved.Count);
        Assert.AreEqual(1, run.Kept.Grid.Preserved.Count(static payload => payload.LocalName == "g"));
        Assert.AreEqual(PreservedAnchor.BeforeChild(1), AnchorOf(run.Kept.Grid, "grid"));
        Assert.AreEqual(2, run.Table.Columns[0].Preserved.Count);
        Assert.AreEqual(3, run.Table.Rows[0].Preserved.Count);
        Assert.AreEqual(PreservedAnchor.BeforeChild(1), AnchorOf(run.Table.Rows[0], "row"));
        Assert.AreEqual(4, run.Table[0, 0].Preserved.Count, "x:d, a:txBody, x:cell and the extension");
    }

    [TestMethod]
    public void Sizes_OutsideTheModel_AreClampedWithDiagnostics()
    {
        Run run = Read(Tbl("<a:tblGrid><a:gridCol w=\"-5\"/><a:gridCol w=\"wide\"/><a:gridCol/></a:tblGrid><a:tr h=\"-7\">" + Cell + Cell + Cell + "</a:tr>"));

        Assert.AreEqual(Length.Zero, run.Table.Columns[0].Width);
        Assert.AreEqual(Length.Zero, run.Table.Columns[1].Width);
        Assert.AreEqual(Length.Zero, run.Table.Columns[2].Width);
        Assert.AreEqual(Length.Zero, run.Table.Rows[0].Height);
        CollectionAssert.Contains(run.Codes, "PS0410");
        CollectionAssert.Contains(run.Codes, "PS0411");
    }

    // ---- SR-TBL-008, FR-TBL-005 to FR-TBL-007: the cells ----

    [TestMethod]
    public void Cell_SpansFlagsAndId_AreRead()
    {
        Run run = Read(Tbl(
            Grid(2) + Row("<a:tc rowSpan=\"2\" gridSpan=\"2\" id=\"c1\">" + Body + "</a:tc>", "<a:tc rowSpan=\"2\" hMerge=\"1\">" + Body + "</a:tc>")
            + Row("<a:tc gridSpan=\"2\" vMerge=\"1\">" + Body + "</a:tc>", "<a:tc hMerge=\"1\" vMerge=\"1\">" + Body + "</a:tc>")));
        Table table = run.Table;

        AssertCodes(run);
        Assert.AreEqual("c1", table[0, 0].CellId);
        Assert.IsNull(table[0, 1].CellId);
        Assert.AreEqual(new CellMergeState(2, 2, false, false), table[0, 0].MergeState);
        Assert.AreEqual(new CellMergeState(2, 1, true, false), table[0, 1].MergeState);
        Assert.AreEqual(new CellMergeState(1, 2, false, true), table[1, 0].MergeState);
        Assert.AreEqual(new CellMergeState(1, 1, true, true), table[1, 1].MergeState);
        Assert.AreSame(table[0, 0], table[1, 1].MergeOrigin);
        Assert.AreEqual(0, MergeMap.Build(table).Issues.Count);
    }

    [TestMethod]
    public void Cell_SpansThatDoNotFit_AreKeptForTheRepair()
    {
        Run run = Read(Tbl(Grid(2) + Row("<a:tc rowSpan=\"2147483647\" gridSpan=\"2147483647\">" + Body + "</a:tc>", Cell)));

        AssertCodes(run);
        Assert.AreEqual(new CellMergeState(int.MaxValue, int.MaxValue, false, false), run.Table[0, 0].MergeState);
        Assert.AreNotEqual(0, MergeMap.Build(run.Table).Issues.Count);
        Assert.AreSame(run.Table[0, 1], run.Table[0, 1].MergeOrigin);
    }

    [TestMethod]
    public void Cell_SpanBelowOne_IsOneWithADiagnostic()
    {
        Run run = Read(Tbl(Grid(1) + Row("<a:tc rowSpan=\"0\" gridSpan=\"-3\">" + Body + "</a:tc>")));

        Assert.AreEqual(new CellMergeState(1, 1, false, false), run.Table[0, 0].MergeState);
        CollectionAssert.Contains(run.Codes, "PS0411");
    }

    [TestMethod]
    public void Cell_Properties_GoToTheFormat()
    {
        Run run = Read(Tbl(
            Grid(2) + Row("<a:tc>" + Body + "<a:tcPr anchor=\"ctr\"><a:lnL w=\"9\"/>" + Red + "</a:tcPr></a:tc>", "<a:tc>" + Body + "</a:tc>")));

        AssertCodes(run);
        CellFormat format = run.Table[0, 0].Format;
        Assert.AreEqual(TextAnchor.Center, format.Anchor);
        Assert.AreEqual(new Length(9), format.BorderLeft!.Width);
        Assert.AreEqual(s_red, format.Fill);
        Assert.IsNull(run.Table[0, 1].FormatOrNull, "A cell without a:tcPr has no format.");
    }

    [TestMethod]
    public void Cell_EmptyProperties_AreRemembered()
    {
        Run run = Read(Tbl(Grid(1) + Row(Cell)));

        Assert.IsTrue(CellPropertiesMapping.TryGetDetails(run.Table[0, 0].Format, out _));
    }

    [TestMethod]
    public void TextBody_WithoutAReader_IsThePreservedPayload()
    {
        Run run = Read(Tbl(Grid(1) + Row(Cell)));

        PreservedPayload body = run.Table[0, 0].PreservedTextBody!;
        Assert.AreEqual(PreservedAnchor.BeforeChild(0), body.Anchor);
        StringAssert.Contains(body.Text, "<a:t>text</a:t>", StringComparison.Ordinal);
    }

    [TestMethod]
    public void TextBody_WithAReader_IsHandedOver()
    {
        var seen = new List<string>();
        Run run = Read(
            Tbl(Grid(1) + Row(Cell) + Row("<a:tc><a:txBody/><a:tcPr marL=\"3\"/></a:tc>")),
            textBodyReader: (_, reader, cell) =>
            {
                seen.Add(reader.LocalName + (cell.PreservedOrNull?.Count ?? 0).ToString(CultureInfo.InvariantCulture));
                return true;
            });

        AssertCodes(run);
        CollectionAssert.AreEqual(new List<string> { "txBody0", "txBody0" }, seen);
        Assert.IsNull(run.Table[0, 0].PreservedTextBody);
        Assert.AreEqual(new Length(3), run.Table[1, 0].Format.MarginLeft);
    }

    [TestMethod]
    public void TextBody_WhenTheReaderDeclines_IsKept()
    {
        Run run = Read(Tbl(Grid(1) + Row(Cell)), textBodyReader: static (_, _, _) => false);

        StringAssert.Contains(run.Table[0, 0].PreservedTextBody!.Text, "<a:t>text</a:t>", StringComparison.Ordinal);
    }

    [TestMethod]
    [DataRow(false, A)]
    [DataRow(true, AStrict)]
    public void TextBody_Missing_IsReplacedWithADiagnosticOnceForTheTable(bool strict, string namespaceUri)
    {
        Run run = Read(
            Tbl(Grid(2) + Row("<a:tc/>", "<a:tc><a:tcPr/></a:tc>") + Row(Cell, Cell)),
            conformance: strict ? ConformanceClass.Strict : ConformanceClass.Transitional);

        AssertCodes(run, "PS1307");
        Assert.AreEqual("<a:txBody xmlns:a=\"" + namespaceUri + "\"><a:bodyPr/><a:lstStyle/><a:p/></a:txBody>", run.Table[0, 0].PreservedTextBody!.Text);
        Assert.IsNotNull(run.Table[0, 1].PreservedTextBody);
    }

    // ---- damaged tables ----

    [TestMethod]
    public void Row_WithTooFewCells_IsFilledUp()
    {
        Run run = Read(Tbl(Grid(3) + Row(Cell) + "<a:tr h=\"1\"/>"));

        AssertCodes(run, "PS1301");
        Assert.AreEqual(3, run.Table.Rows[0].Cells.Count);
        Assert.AreEqual(3, run.Table.Rows[1].Cells.Count);
        Assert.IsNotNull(run.Table[1, 2].PreservedTextBody);
    }

    [TestMethod]
    public void Row_WithTooManyCells_KeepsTheExtraOnesVerbatim()
    {
        Run run = Read(Tbl(Grid(1) + Row(Cell, "<a:tc id=\"extra\">" + Body + "</a:tc>")));

        AssertCodes(run, "PS1301");
        Assert.AreEqual(1, run.Table.Rows[0].Cells.Count);
        PreservedPayload extra = run.Table.Rows[0].Preserved.Single();
        Assert.AreEqual("tc", extra.LocalName);
        Assert.AreEqual(PreservedAnchor.BeforeChild(1), extra.Anchor);
        StringAssert.Contains(extra.Text, "extra", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Grid_BehindTheRows_KeepsEveryCellOutsideTheModel()
    {
        Run run = Read(Tbl(Row(Cell, Cell) + Grid(2)));

        AssertCodes(run, "PS1301");
        Assert.AreEqual(0, run.Table.Columns.Count);
        Assert.AreEqual(1, run.Table.Rows.Count);
        Assert.AreEqual("tc,tc", NamesOf(run.Table.Rows[0]));
        Assert.AreEqual("tblGrid", NamesOf(run.Kept.TableElement));
        Assert.IsFalse(run.Kept.HasGrid);
    }

    [TestMethod]
    public void RepeatedElements_AreKeptVerbatim()
    {
        Run run = Read(Frame(
            "<a:tbl><a:tblPr firstRow=\"1\"/><a:tblPr lastRow=\"1\"/>" + Grid(1) + Grid(2)
            + Row("<a:tc>" + Body + Body + "<a:tcPr marL=\"1\"/><a:tcPr marL=\"2\"/></a:tc>") + "</a:tbl><a:tbl/>"));

        AssertCodes(run);
        Assert.AreEqual(1, run.Table.Columns.Count);
        Assert.IsTrue(run.Table.Options.FirstRow);
        Assert.IsFalse(run.Table.Options.LastRow);
        Assert.AreEqual(new Length(1), run.Table[0, 0].Format.MarginLeft);
        Assert.AreEqual("tblPr,tblGrid", NamesOf(run.Kept.TableElement));
        Assert.AreEqual("tbl", NamesOf(run.Kept.GraphicData));
        Assert.AreEqual("txBody,txBody,tcPr", NamesOf(run.Table[0, 0]));
    }

    // ---- limits ----

    [TestMethod]
    public void Limit_CellsOfTheTable_StopsTheLoad()
    {
        ResourceLimits limits = ResourceLimits.Server with { MaxTableCells = 4 };

        Assert.AreEqual(2, Read(Tbl(Grid(2) + Row(Cell, Cell) + Row(Cell, Cell)), limits).Table.Rows.Count);
        ResourceLimitExceededException error = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => Read(Tbl(Grid(2) + Row(Cell, Cell) + Row(Cell, Cell) + "<a:tr h=\"1\"/>"), limits));
        StringAssert.Contains(error.Message, "MaxTableCells", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Limit_ColumnsAndRowsAlone_AreBoundedToo()
    {
        ResourceLimits limits = ResourceLimits.Server with { MaxTableCells = 4 };

        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() => Read(Tbl(Grid(5)), limits));
        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() => Read(Tbl(string.Concat(Enumerable.Repeat("<a:tr h=\"1\"/>", 5))), limits));
    }

    // ---- registration ----

    [TestMethod]
    public void Register_Twice_Throws()
    {
        var seams = new ShapeTreeSeams();
        var reader = new TableReader(new RelationshipBlipHost(new RelationshipCollection(PartName.Parse(SlidePart)), static _ => null));
        reader.Register(seams);

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => reader.Register(seams));
    }
}
