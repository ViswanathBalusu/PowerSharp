// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Preservation;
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
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Tests.Formats.Pptx.Text;

namespace PowerSharp.Tests.Formats.Pptx.Tables;

/// <summary>
/// Tests of the reader and writer of <c>a:tcPr</c> (T13.01.05, SR-TBL-020 to SR-TBL-023). The XML is written by hand from the content models of ECMA-376 Part 1 (<c>CT_TableCellProperties</c> and
/// <c>CT_Cell3D</c>), and the expected values come from its attribute tables: coordinates are EMU, the default margins 91,440 and 45,720.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-TBL-020")]
[Requirement("SR-TBL-021")]
[Requirement("SR-TBL-022")]
[Requirement("SR-TBL-023")]
[Requirement("FR-TBL-010")]
public sealed class CellPropertiesMappingTests
{
    private const string ImageType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/image";
    private const string Red = "<a:solidFill><a:srgbClr val=\"FF0000\"/></a:solidFill>";
    private const string Blue = "<a:solidFill><a:srgbClr val=\"0000FF\"/></a:solidFill>";
    private const string Extension = "<a:extLst><a:ext uri=\"{11111111-2222-3333-4444-555555555555}\"><x:k/></a:ext></a:extLst>";
    private const string OtherExtension = "<a:extLst><a:ext uri=\"{AAAAAAAA-2222-3333-4444-555555555555}\"><x:m/></a:ext></a:extLst>";
    private const string Mc = "xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\"";

    // Reported for the x: content of the fixtures, whose namespace is neither understood nor ignorable; the recorder keeps it.
    private const string PreservedContentCode = "PS0653";
    private const string PreservedExtensionCode = "PS2110";

    private static readonly Fill s_red = Fill.Solid(ColorSpec.FromSrgb(0xFF, 0x00, 0x00));
    private static readonly Fill s_blue = Fill.Solid(ColorSpec.FromSrgb(0x00, 0x00, 0xFF));
    private static readonly ImageReference s_png = new(BlobId.Compute(Encoding.UTF8.GetBytes("png bytes")), "image/png", "/ppt/media/image1.png");

    private static RelationshipCollection Relationships(string imageId = "rId7")
    {
        var relationships = new RelationshipCollection(PartName.Parse(TextReadHarness.PartName));
        _ = relationships.Add(ImageType, "../media/image1.png", TargetMode.Internal, imageId);
        return relationships;
    }

    private static CellFormat Read(string xml, out string[] codes, ConformanceClass conformance = ConformanceClass.Transitional)
    {
        var format = new CellFormat();
        using var harness = new TextReadHarness(xml, conformance);
        var host = new RelationshipBlipHost(Relationships(), static part => string.Equals(part.Value, s_png.PartName, StringComparison.Ordinal) ? s_png : null);
        CellPropertiesMapping.Read(harness.Context, harness.Reader, format, host, harness.Recorder);
        Assert.AreEqual("tcPr", harness.Reader.LocalName, "The reader ends on the element.");
        harness.Finish();
        Assert.AreEqual(0, harness.Root.PreservedOrNull?.Count ?? 0, "Nothing of the element is recorded on its parent.");
        codes = [.. harness.Sink.Diagnostics.Select(static d => d.Code.Value).Where(static code => code is not (PreservedContentCode or PreservedExtensionCode))];
        return format;
    }

    private static CellFormat Read(string xml)
    {
        CellFormat format = Read(xml, out string[] codes);
        Assert.AreEqual(0, codes.Length, "Diagnostics: " + string.Join(", ", codes));
        return format;
    }

    private static string Write(CellFormat? format, out string[] codes, RelationshipCollection? relationships = null)
    {
        var sink = new RecordingDiagnosticsSink();
        var host = new RelationshipBlipWriteHost(relationships ?? Relationships(), static image => image.PartName is { } name ? PartName.Parse(name) : null);
        bool written;
        string part;
        using (var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink)))
        using (var stream = new MemoryStream())
        {
            var emitter = new PreservedXmlEmitter(scope, null, TextReadHarness.PartName);
            using (var writer = new PptxXmlWriter(stream, scope, TextReadHarness.PartName))
            {
                if (format is not null)
                {
                    _ = emitter.Plan(format);
                }

                var namespaces = new NamespaceOrder("a", TextReadHarness.A);
                CellPropertiesMapping.RegisterNamespaces(namespaces, format);
                emitter.StartRoot(writer, "tc", namespaces);
                written = CellPropertiesMapping.Write(writer, format, host, emitter);
                writer.EndElement();
                writer.Complete();
            }

            part = Encoding.UTF8.GetString(stream.ToArray());
        }

        int start = part.IndexOf("<a:tcPr", StringComparison.Ordinal);
        string xml = start < 0 ? string.Empty : part[start..part.LastIndexOf("</a:tc>", StringComparison.Ordinal)];
        Assert.AreEqual(xml.Length != 0, written, "The result tells whether the element was written.");
        codes = [.. sink.Diagnostics.Select(static d => d.Code.Value)];
        return TextPropertiesWriteHarness.WithoutDeclarations(xml).Replace(" />", "/>", StringComparison.Ordinal);
    }

    private static string Write(CellFormat? format)
    {
        string xml = Write(format, out string[] codes);
        Assert.AreEqual(0, codes.Length, "Diagnostics: " + string.Join(", ", codes));
        return xml;
    }

    private static void AssertCodes(string[] actual, params string[] expected)
    {
        CollectionAssert.AreEqual(expected, actual);
    }

    private static void AssertRoundTrip(string xml)
    {
        Assert.AreEqual(TextPropertiesWriteHarness.WithoutDeclarations(xml), Write(Read(xml)));
    }

    // ---- SR-TBL-020: the attributes ----

    [TestMethod]
    public void Read_AllAttributes_DeclaresEachValue()
    {
        CellFormat format = Read("<a:tcPr marL=\"1\" marR=\"2\" marT=\"3\" marB=\"4\" vert=\"vert270\" anchor=\"ctr\" anchorCtr=\"1\" horzOverflow=\"overflow\"/>");

        Assert.AreEqual(new Length(1), format.MarginLeft);
        Assert.AreEqual(new Length(2), format.MarginRight);
        Assert.AreEqual(new Length(3), format.MarginTop);
        Assert.AreEqual(new Length(4), format.MarginBottom);
        Assert.AreEqual(VerticalTextKind.Vertical270, format.Vertical);
        Assert.AreEqual(TextAnchor.Center, format.Anchor);
        Assert.AreEqual(true, format.AnchorCenter);
        Assert.AreEqual(TextHorizontalOverflow.Overflow, format.HorizontalOverflow);
    }

    [TestMethod]
    public void Read_NoAttributes_DeclaresNothing()
    {
        CellFormat format = Read("<a:tcPr/>");

        Assert.IsTrue(format.IsEmpty);
        Assert.IsNull(format.MarginLeft);
        Assert.IsNull(format.Anchor);
        Assert.IsNull(format.AnchorCenter);
        Assert.IsNull(format.Vertical);
        Assert.IsNull(format.HorizontalOverflow);
    }

    [TestMethod]
    [DataRow("t", TextAnchor.Top)]
    [DataRow("ctr", TextAnchor.Center)]
    [DataRow("b", TextAnchor.Bottom)]
    [DataRow("just", TextAnchor.Justified)]
    [DataRow("dist", TextAnchor.Distributed)]
    public void Anchor_EachToken_RoundTrips(string token, TextAnchor expected)
    {
        string xml = "<a:tcPr anchor=\"" + token + "\"/>";
        Assert.AreEqual(expected, Read(xml).Anchor);
        AssertRoundTrip(xml);
    }

    [TestMethod]
    [DataRow("horz")]
    [DataRow("vert")]
    [DataRow("vert270")]
    [DataRow("wordArtVert")]
    [DataRow("eaVert")]
    [DataRow("mongolianVert")]
    [DataRow("wordArtVertRtl")]
    public void Vertical_EachToken_RoundTrips(string token)
    {
        string xml = "<a:tcPr vert=\"" + token + "\"/>";
        Assert.IsNotNull(Read(xml).Vertical);
        AssertRoundTrip(xml);
    }

    [TestMethod]
    public void Margin_Negative_RoundTrips()
    {
        const string Xml = "<a:tcPr marL=\"-5\" marT=\"0\"/>";
        Assert.AreEqual(new Length(-5), Read(Xml).MarginLeft);
        AssertRoundTrip(Xml);
    }

    [TestMethod]
    public void Tokens_NotInTheSchema_AreReportedAndWrittenBack()
    {
        const string Xml = "<a:tcPr vert=\"diagonal\" anchor=\"middle\" horzOverflow=\"wrap\"/>";
        CellFormat format = Read(Xml, out string[] codes);

        AssertCodes(codes, "PS1103", "PS1103", "PS1103");
        Assert.AreEqual(Xml, Write(format));
    }

    [TestMethod]
    public void Margin_NotACoordinate_IsUndeclaredWithADiagnostic()
    {
        CellFormat format = Read("<a:tcPr marL=\"wide\" marR=\"7\"/>", out string[] codes);

        Assert.IsNull(format.MarginLeft);
        Assert.AreEqual(new Length(7), format.MarginRight);
        AssertCodes(codes, "PS0410");
    }

    // ---- SR-TBL-023: defaults and the empty element ----

    [TestMethod]
    public void Write_DefaultsThatWereRead_AreKept()
    {
        AssertRoundTrip("<a:tcPr marL=\"91440\" marR=\"91440\" marT=\"45720\" marB=\"45720\" vert=\"horz\" anchor=\"t\" anchorCtr=\"0\" horzOverflow=\"clip\"/>");
    }

    [TestMethod]
    public void Write_DefaultsThatWereNotRead_AreLeftOut()
    {
        var format = new CellFormat
        {
            MarginLeft = new Length(91_440),
            MarginRight = new Length(91_440),
            MarginTop = new Length(45_720),
            MarginBottom = new Length(45_721),
            Vertical = VerticalTextKind.Horizontal,
            Anchor = TextAnchor.Top,
            AnchorCenter = false,
            HorizontalOverflow = TextHorizontalOverflow.Clip,
        };

        Assert.AreEqual("<a:tcPr marB=\"45721\"/>", Write(format));
    }

    [TestMethod]
    public void Write_EmptyElementThatWasRead_IsWrittenAgain()
    {
        AssertRoundTrip("<a:tcPr/>");
    }

    [TestMethod]
    public void Write_NothingDeclaredAndNothingRead_WritesNothing()
    {
        Assert.AreEqual(string.Empty, Write(new CellFormat()));
        Assert.AreEqual(string.Empty, Write(null));
    }

    // ---- SR-TBL-021: the borders and the fill ----

    [TestMethod]
    public void Read_SixBorders_GoToTheirSides()
    {
        CellFormat format = Read("<a:tcPr><a:lnL w=\"1\"/><a:lnR w=\"2\"/><a:lnT w=\"3\"/><a:lnB w=\"4\"/><a:lnTlToBr w=\"5\"/><a:lnBlToTr w=\"6\"/></a:tcPr>");

        Assert.AreEqual(new Length(1), format.BorderLeft!.Width);
        Assert.AreEqual(new Length(2), format.BorderRight!.Width);
        Assert.AreEqual(new Length(3), format.BorderTop!.Width);
        Assert.AreEqual(new Length(4), format.BorderBottom!.Width);
        Assert.AreEqual(new Length(5), format.BorderDiagonalDown!.Width);
        Assert.AreEqual(new Length(6), format.BorderDiagonalUp!.Width);
    }

    [TestMethod]
    public void Write_AllChildren_AreInSchemaOrder()
    {
        AssertRoundTrip(
            "<a:tcPr marL=\"0\"><a:lnL w=\"12700\" cap=\"flat\" cmpd=\"sng\" algn=\"ctr\">" + Red + "<a:prstDash val=\"solid\"/></a:lnL><a:lnR w=\"2\"><a:noFill/></a:lnR><a:lnT w=\"3\"/><a:lnB/>"
            + "<a:lnTlToBr w=\"5\"/><a:lnBlToTr w=\"6\"/><a:cell3D prstMaterial=\"metal\"><a:bevel w=\"50800\" h=\"38100\" prst=\"circle\"/><a:lightRig rig=\"threePt\" dir=\"t\"/></a:cell3D>"
            + Blue + Extension + "</a:tcPr>");
    }

    [TestMethod]
    public void Read_ChildrenOutOfOrder_AreWrittenInSchemaOrder()
    {
        CellFormat format = Read("<a:tcPr>" + Blue + "<a:lnB w=\"4\"/><a:lnL w=\"1\"/></a:tcPr>");

        Assert.AreEqual(s_blue, format.Fill);
        Assert.AreEqual("<a:tcPr><a:lnL w=\"1\"/><a:lnB w=\"4\"/>" + Blue + "</a:tcPr>", Write(format));
    }

    [TestMethod]
    [DataRow("<a:noFill/>")]
    [DataRow(Red)]
    [DataRow("<a:gradFill rotWithShape=\"1\"><a:gsLst><a:gs pos=\"0\"><a:srgbClr val=\"FF0000\"/></a:gs><a:gs pos=\"100000\"><a:srgbClr val=\"0000FF\"/></a:gs></a:gsLst><a:lin ang=\"5400000\" scaled=\"0\"/></a:gradFill>")]
    [DataRow("<a:pattFill prst=\"pct5\"><a:fgClr><a:srgbClr val=\"FF0000\"/></a:fgClr><a:bgClr><a:srgbClr val=\"0000FF\"/></a:bgClr></a:pattFill>")]
    [DataRow("<a:blipFill><a:blip r:embed=\"rId7\"/><a:stretch><a:fillRect/></a:stretch></a:blipFill>")]
    public void Fill_EachChoice_RoundTrips(string fill)
    {
        Assert.IsNotNull(Read("<a:tcPr>" + fill + "</a:tcPr>").Fill);
        AssertRoundTrip("<a:tcPr>" + fill + "</a:tcPr>");
    }

    [TestMethod]
    public void PictureFill_WrittenToAnotherPart_GetsTheRelationshipOfThatPart()
    {
        CellFormat format = Read("<a:tcPr><a:blipFill><a:blip r:embed=\"rId7\"/><a:stretch/></a:blipFill></a:tcPr>");
        RelationshipCollection existing = Relationships("rId42");
        var empty = new RelationshipCollection(PartName.Parse("/ppt/slides/slide2.xml"));

        StringAssert.Contains(Write(format, out _, existing), "r:embed=\"rId42\"");
        string xml = Write(format, out string[] codes, empty);

        Assert.AreEqual(0, codes.Length);
        Relationship relationship = empty.Single();
        StringAssert.Contains(xml, "r:embed=\"" + relationship.Id + "\"");
        Assert.AreEqual("/ppt/media/image1.png", relationship.ResolvedTarget!.Value.Value);
    }

    [TestMethod]
    [Requirement("FR-TBL-045")]
    public void GroupFill_IsKeptVerbatimWithADiagnostic()
    {
        const string Xml = "<a:tcPr><a:lnL w=\"1\"/><a:grpFill/></a:tcPr>";
        CellFormat format = Read(Xml, out string[] codes);

        Assert.IsNull(format.Fill);
        AssertCodes(codes, "PS0410");
        Assert.AreEqual(Xml, Write(format));
    }

    [TestMethod]
    public void GroupFill_AfterAFillWasSet_IsReplaced()
    {
        CellFormat format = Read("<a:tcPr><a:grpFill/></a:tcPr>", out _);
        format.Fill = s_red;

        Assert.AreEqual("<a:tcPr>" + Red + "</a:tcPr>", Write(format));
    }

    [TestMethod]
    public void SolidFill_WithoutAColor_IsKeptVerbatimWithADiagnostic()
    {
        const string Xml = "<a:tcPr><a:solidFill/></a:tcPr>";
        CellFormat format = Read(Xml, out string[] codes);

        Assert.IsNull(format.Fill);
        AssertCodes(codes, "PS0410");
        Assert.AreEqual(Xml, Write(format));
    }

    [TestMethod]
    public void RepeatedChildren_TheFirstCounts_AndTheRestIsKeptUntilTheValueChanges()
    {
        const string Xml = "<a:tcPr><a:lnL w=\"1\"/><a:lnL w=\"2\"/>" + Red + Blue + "</a:tcPr>";
        CellFormat format = Read(Xml);

        Assert.AreEqual(new Length(1), format.BorderLeft!.Width);
        Assert.AreEqual(s_red, format.Fill);
        Assert.AreEqual(Xml, Write(format));

        format.Fill = Fill.None;
        format.BorderLeft = null;
        Assert.AreEqual("<a:tcPr><a:noFill/></a:tcPr>", Write(format));
    }

    [TestMethod]
    public void UnknownContent_IsWrittenBackInPlace()
    {
        AssertRoundTrip("<a:tcPr marL=\"5\" x:flag=\"on\"><a:lnL w=\"1\"/><x:between/>" + Red + "<a:headers><a:header>c1</a:header></a:headers>" + Extension + "</a:tcPr>");
    }

    [TestMethod]
    public void AlternateContent_ThatWasRead_IsNotWrittenTwice()
    {
        CellFormat format = Read(
            "<a:tcPr><mc:AlternateContent " + Mc + "><mc:Choice Requires=\"x\">" + Red + "</mc:Choice><mc:Fallback>" + Blue + "</mc:Fallback></mc:AlternateContent></a:tcPr>",
            out _);
        Assert.AreEqual(s_blue, format.Fill);

        string xml = Write(format, out string[] codes);

        Assert.AreEqual("<a:tcPr>" + Blue + "</a:tcPr>", xml);
        AssertCodes(codes, "PS2112");
    }

    // ---- SR-TBL-022: a:cell3D ----

    [TestMethod]
    public void Cell3D_AllContent_MapsAndRoundTrips()
    {
        const string Xml = "<a:tcPr><a:cell3D prstMaterial=\"dkEdge\"><a:bevel w=\"1\" h=\"2\" prst=\"slope\"/><a:lightRig rig=\"flood\" dir=\"tl\"><a:rot lat=\"60000\" lon=\"120000\" rev=\"180000\"/></a:lightRig>"
            + Extension + "</a:cell3D></a:tcPr>";
        Cell3D cell3D = Read(Xml).Cell3D!;

        Assert.AreEqual(new Bevel3D(new Length(1), new Length(2), BevelPreset.Slope), cell3D.Bevel);
        Assert.AreEqual(LightRigType.Flood, cell3D.LightRig!.Rig);
        Assert.AreEqual(LightRigDirection.TopLeft, cell3D.LightRig.Direction);
        Assert.AreEqual(PresetMaterial.DarkEdge, cell3D.Material);
        AssertRoundTrip(Xml);
    }

    [TestMethod]
    public void Cell3D_OwnPreservedContent_StaysApartFromThatOfTheCell()
    {
        AssertRoundTrip(
            "<a:tcPr x:a=\"1\"><a:lnL w=\"1\"/><a:cell3D x:b=\"2\"><a:bevel/><x:inner/><a:lightRig rig=\"threePt\" dir=\"t\"/>" + Extension + "</a:cell3D>" + Red + "<x:outer/>" + OtherExtension + "</a:tcPr>");
    }

    [TestMethod]
    public void Cell3D_Removed_TakesItsPreservedContentAlong()
    {
        CellFormat format = Read("<a:tcPr><a:cell3D x:b=\"2\"><a:bevel/><x:inner/>" + Extension + "</a:cell3D>" + OtherExtension + "</a:tcPr>");
        format.Cell3D = null;

        Assert.AreEqual("<a:tcPr>" + OtherExtension + "</a:tcPr>", Write(format));
    }

    [TestMethod]
    public void Cell3D_WithoutABevel_GetsOneUnlessTheFileLeftItOut()
    {
        AssertRoundTrip("<a:tcPr><a:cell3D><a:lightRig rig=\"threePt\" dir=\"t\"/></a:cell3D></a:tcPr>");
        var format = new CellFormat { Cell3D = new Cell3D(null, null, PresetMaterial.Metal) };

        Assert.AreEqual("<a:tcPr><a:cell3D prstMaterial=\"metal\"><a:bevel/></a:cell3D></a:tcPr>", Write(format));
    }

    [TestMethod]
    public void Cell3D_UnknownMaterial_IsReportedAndWrittenBack()
    {
        const string Xml = "<a:tcPr><a:cell3D prstMaterial=\"velvet\"><a:bevel/></a:cell3D></a:tcPr>";
        CellFormat format = Read(Xml, out string[] codes);

        Assert.AreEqual(PresetMaterial.Unknown, format.Cell3D!.Material);
        AssertCodes(codes, "PS1002");
        Assert.AreEqual(Xml, Write(format));
    }

    // ---- the rest ----

    [TestMethod]
    public void Read_WithoutARecorder_DropsWhatNoMapperReads()
    {
        var format = new CellFormat();
        using var harness = new TextReadHarness("<a:tcPr x:a=\"1\"><x:k/><a:cell3D><a:bevel/><x:m/>" + Extension + "</a:cell3D>" + Red + Extension + "</a:tcPr>");
        CellPropertiesMapping.Read(harness.Context, harness.Reader, format, new RelationshipBlipHost(Relationships(), static _ => null));

        Assert.IsNull(format.PreservedOrNull);
        Assert.AreEqual("<a:tcPr><a:cell3D><a:bevel/></a:cell3D>" + Red + "</a:tcPr>", Write(format));
    }

    [TestMethod]
    public void StrictPart_ReadsAndWritesBack()
    {
        CellFormat format = Read("<a:tcPr anchor=\"b\"><a:lnL w=\"1\"/><a:lnL w=\"2\"/>" + Red + "</a:tcPr>", out string[] codes, ConformanceClass.Strict);

        Assert.AreEqual(0, codes.Length);
        Assert.AreEqual(s_red, format.Fill);
        StringAssert.StartsWith(Write(format), "<a:tcPr anchor=\"b\"><a:lnL w=\"1\"/><a:lnL w=\"2\"/>", StringComparison.Ordinal);
    }

    [TestMethod]
    public void RegisterNamespaces_AcceptsACellWithoutAFormat()
    {
        var namespaces = new NamespaceOrder("a", TextReadHarness.A);
        CellPropertiesMapping.RegisterNamespaces(namespaces, null);
        CellPropertiesMapping.RegisterNamespaces(namespaces, Read("<a:tcPr><a:lnL w=\"1\">" + Red + "</a:lnL>" + Blue + "</a:tcPr>"));
    }
}
