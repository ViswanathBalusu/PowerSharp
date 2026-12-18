// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formatting;
using PowerSharp.Packaging.Mce;
using PowerSharp.Packaging.Opc;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;

namespace PowerSharp.Tests.Formats.Pptx.DrawingML;

/// <summary>
/// Tests of the fill reader (<see cref="FillReader"/>, <see cref="BlipReader"/>, T10.01.05) over hand-written fixtures of spec 10 sections 5.1 to 5.4. The expected
/// values are worked out from the attribute definitions of ECMA-376 Part 1 section 20.1.8 and the units of spec 10 section 3.2 (1/100,000 for percentages,
/// 1/60,000 degree for angles, EMU for coordinates), not taken from the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-FMT-001")]
[Requirement("SR-FMT-002")]
[Requirement("SR-FMT-003")]
[Requirement("SR-FMT-010")]
[Requirement("SR-FMT-011")]
[Requirement("SR-FMT-012")]
[Requirement("SR-FMT-013")]
[Requirement("SR-FMT-014")]
[Requirement("SR-FMT-020")]
[Requirement("SR-FMT-021")]
[Requirement("SR-FMT-030")]
[Requirement("SR-FMT-031")]
[Requirement("SR-FMT-033")]
[Requirement("SR-FMT-034")]
[Requirement("SR-FMT-035")]
[Requirement("SR-FMT-036")]
[Requirement("SR-FMT-037")]
public sealed class FillReaderTests
{
    private const string SlidePart = "/ppt/slides/slide1.xml";
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string PStrict = "http://purl.oclc.org/ooxml/presentationml/main";
    private const string AStrict = "http://purl.oclc.org/ooxml/drawingml/main";
    private const string RStrict = "http://purl.oclc.org/ooxml/officeDocument/relationships";
    private const string C = "http://schemas.openxmlformats.org/drawingml/2006/chart";
    private const string A14 = "http://schemas.microsoft.com/office/drawing/2010/main";
    private const string Asvg = "http://schemas.microsoft.com/office/drawing/2016/SVG/main";
    private const string ImageType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/image";
    private const string HdPhotoType = "http://schemas.microsoft.com/office/2007/relationships/hdphoto";

    private const string Red = "<a:srgbClr val=\"FF0000\"/>";
    private const string Blue = "<a:srgbClr val=\"0000FF\"/>";
    private const string UseLocalDpiUri = "{28A0092B-C50C-407E-A947-70E740481C1C}";
    private const string ImagePropertiesUri = "{BEBA8EAE-BF5A-486C-A8C5-ECC9F3942E4B}";
    private const string SvgUri = "{96DAC541-7B7A-43D3-8B79-37D633B846F1}";

    private static readonly ColorSpec s_red = ColorSpec.FromSrgb(0xFF, 0x00, 0x00);
    private static readonly ColorSpec s_blue = ColorSpec.FromSrgb(0x00, 0x00, 0xFF);
    private static readonly ImageReference s_png = Image("/ppt/media/image1.png", "image/png", "png bytes");
    private static readonly ImageReference s_svg = Image("/ppt/media/image2.svg", "image/svg+xml", "svg bytes");
    private static readonly ImageReference s_hdPhoto = Image("/ppt/media/hdphoto1.wdp", "image/vnd.ms-photo", "hd photo bytes");

    // The 54 ST_PresetPatternVal tokens of ECMA-376 Part 1, 20.1.10.51, in schema order.
    private static readonly string[] s_patternTokens =
    [
        "pct5", "pct10", "pct20", "pct25", "pct30", "pct40", "pct50", "pct60", "pct70", "pct75", "pct80", "pct90", "horz", "vert", "ltHorz", "ltVert",
        "dkHorz", "dkVert", "narHorz", "narVert", "dashHorz", "dashVert", "cross", "dnDiag", "upDiag", "ltDnDiag", "ltUpDiag", "dkDnDiag", "dkUpDiag",
        "wdDnDiag", "wdUpDiag", "dashDnDiag", "dashUpDiag", "diagCross", "smCheck", "lgCheck", "smGrid", "lgGrid", "dotGrid", "smConfetti", "lgConfetti",
        "horzBrick", "diagBrick", "solidDmnd", "openDmnd", "dotDmnd", "plaid", "sphere", "weave", "divot", "shingle", "wave", "trellis", "zigZag",
    ];

    // ---- helpers ----------------------------------------------------------------------------------------------------------------------

    private static ImageReference Image(string partName, string contentType, string content)
    {
        return new ImageReference(BlobId.Compute(Encoding.UTF8.GetBytes(content)), contentType, partName);
    }

    private static RelationshipBlipHost CreateHost()
    {
        var relationships = new RelationshipCollection(PartName.Parse(SlidePart));
        _ = relationships.Add(ImageType, "../media/image1.png", TargetMode.Internal, "rId1");
        _ = relationships.Add(ImageType, "../media/image2.svg", TargetMode.Internal, "rId2");
        _ = relationships.Add(HdPhotoType, "../media/hdphoto1.wdp", TargetMode.Internal, "rId3");
        _ = relationships.Add(ImageType, "https://example.com/linked.png", TargetMode.External, "rId4");
        _ = relationships.Add(ImageType, "../media/missing.png", TargetMode.Internal, "rId5");
        var images = new Dictionary<string, ImageReference>(StringComparer.Ordinal)
        {
            [s_png.PartName!] = s_png,
            [s_svg.PartName!] = s_svg,
            [s_hdPhoto.PartName!] = s_hdPhoto,
        };

        return new RelationshipBlipHost(relationships, part => images.TryGetValue(part.Value, out ImageReference image) ? image : null);
    }

    // A part <p:root ...>INNER</p:root> whose root declares the namespaces of the fixtures; the reader is moved to the first element that the test reads.
    private sealed class Harness : IDisposable
    {
        private readonly OperationScope _scope;
        private readonly PptxReadContext _context;

        public Harness(string inner, ConformanceClass conformance = ConformanceClass.Transitional, ResourceLimits? limits = null)
        {
            Sink = new RecordingDiagnosticsSink();
            _scope = new OperationScope(limits ?? ResourceLimits.Server, new DiagnosticsReporter(Sink));
            _context = new PptxReadContext(_scope, conformance: conformance);
            bool strict = conformance == ConformanceClass.Strict;
            string xml = "<p:root xmlns:p=\"" + (strict ? PStrict : P) + "\" xmlns:a=\"" + (strict ? AStrict : A) + "\" xmlns:r=\"" + (strict ? RStrict : R)
                + "\" xmlns:c=\"" + C + "\" xmlns:a14=\"" + A14 + "\" xmlns:asvg=\"" + Asvg + "\">" + inner + "</p:root>";
            Reader = _context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), SlidePart, ownsStream: true);
        }

        public RecordingDiagnosticsSink Sink { get; }

        public PptxPartReader Reader { get; }

        public RelationshipBlipHost Host { get; } = CreateHost();

        // Moves to the first fill element of the processed view and reads it.
        public FillReadResult ReadFill()
        {
            MoveTo(FillReader.IsFillChoice);
            return FillReader.Read(_context, Reader, Host);
        }

        // Moves to the first element with the local name blipFill, in any namespace, and reads it with the picture reader.
        public FillReadResult ReadBlipFill()
        {
            MoveTo(static reader => reader.NodeType == XmlNodeType.Element && reader.LocalName == "blipFill");
            return BlipReader.ReadBlipFill(_context, Reader, Host);
        }

        // Reads the first fill choice among the children of the first element of the root, as a container reader does; null when it has none.
        public Fill? ReadContainerFill()
        {
            MoveTo(static reader => reader.NodeType == XmlNodeType.Element && reader.Depth == 1);
            int depth = Reader.Depth;
            Fill? fill = null;
            while (Reader.Read() && !(Reader.NodeType == XmlNodeType.EndElement && Reader.Depth == depth))
            {
                if (fill is null && Reader.Depth == depth + 1 && FillReader.IsFillChoice(Reader))
                {
                    fill = FillReader.Read(_context, Reader, Host).Fill;
                }
            }

            return fill;
        }

        public void MoveTo(Func<PptxPartReader, bool> predicate)
        {
            while (Reader.Read())
            {
                if (predicate(Reader))
                {
                    return;
                }
            }

            Assert.Fail("The fixture has no element to read.");
        }

        public string Position()
        {
            return Reader.NodeType + ":" + Reader.LocalName;
        }

        public string NextElement()
        {
            while (Reader.Read())
            {
                if (Reader.NodeType == XmlNodeType.Element)
                {
                    return Reader.LocalName;
                }
            }

            return "(end)";
        }

        public void Dispose()
        {
            Reader.Dispose();
            _scope.Dispose();
        }
    }

    private static T ReadFill<T>(string xml, out FillReadDetails details, out RecordingDiagnosticsSink sink)
        where T : Fill
    {
        using var h = new Harness(xml);
        FillReadResult result = h.ReadFill();
        details = result.Details;
        sink = h.Sink;
        Assert.IsInstanceOfType<T>(result.Fill);
        return (T)result.Fill;
    }

    private static T ReadFill<T>(string xml)
        where T : Fill
    {
        T fill = ReadFill<T>(xml, out _, out RecordingDiagnosticsSink sink);
        sink.AssertNone();
        return fill;
    }

    private static RelativeRect Rect(int left, int top, int right, int bottom)
    {
        return new RelativeRect(new Ratio(left), new Ratio(top), new Ratio(right), new Ratio(bottom));
    }

    private static string Blip(string attributes = "r:embed=\"rId1\"", string content = "")
    {
        return "<a:blipFill><a:blip " + attributes + (content.Length == 0 ? "/>" : ">" + content + "</a:blip>") + "</a:blipFill>";
    }

    private static string Extension(string uri, string content)
    {
        return "<a:ext uri=\"" + uri + "\">" + content + "</a:ext>";
    }

    // ---- 5.1 fill choice ----------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow("<a:noFill/>", typeof(NoFill))]
    [DataRow("<a:grpFill/>", typeof(GroupFill))]
    [DataRow("<a:solidFill>" + Red + "</a:solidFill>", typeof(SolidFill))]
    [DataRow("<a:gradFill/>", typeof(GradientFill))]
    [DataRow("<a:blipFill/>", typeof(PictureFill))]
    [DataRow("<a:pattFill/>", typeof(PatternFill))]
    public void Choice_MapsEachElementToItsRecord(string xml, Type expected)
    {
        using var h = new Harness(xml);
        FillReadResult result = h.ReadFill();
        Assert.IsNotNull(result.Fill);
        Assert.AreEqual(expected, result.Fill.GetType());
        h.Sink.AssertNone();
    }

    [TestMethod]
    public void Choice_NoFillAndGroupFillAreTheSharedValues()
    {
        Assert.AreSame(Fill.None, ReadFill<NoFill>("<a:noFill/>"));
        Assert.AreSame(Fill.Group, ReadFill<GroupFill>("<a:grpFill/>"));
    }

    [TestMethod]
    [DataRow("noFill", true)]
    [DataRow("solidFill", true)]
    [DataRow("gradFill", true)]
    [DataRow("blipFill", true)]
    [DataRow("pattFill", true)]
    [DataRow("grpFill", true)]
    [DataRow("ln", false)]
    [DataRow("effectLst", false)]
    [DataRow("srgbClr", false)]
    public void IsFillChoice_RecognizesTheSixElementsOfTheDrawingMlNamespace(string localName, bool expected)
    {
        using var h = new Harness("<a:" + localName + "/>");
        h.MoveTo(static reader => reader.NodeType == XmlNodeType.Element && reader.Depth == 1);
        Assert.AreEqual(expected, FillReader.IsFillChoice(h.Reader));
    }

    [TestMethod]
    public void IsFillChoice_RejectsAPresentationMlElementOfTheSameName()
    {
        using var h = new Harness("<p:blipFill/>");
        h.MoveTo(static reader => reader.NodeType == XmlNodeType.Element && reader.Depth == 1);
        Assert.IsFalse(FillReader.IsFillChoice(h.Reader));
    }

    [TestMethod]
    public void Read_OnAnElementThatIsNotAFill_Throws()
    {
        using var h = new Harness("<a:ln/>");
        h.MoveTo(static reader => reader.NodeType == XmlNodeType.Element && reader.Depth == 1);
        _ = Assert.ThrowsExactly<ArgumentException>(() => FillReader.Read(new PptxReadContext(new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()))), h.Reader, h.Host));
    }

    [TestMethod]
    [DataRow("<p:spPr><a:prstGeom prst=\"rect\"/>{0}<a:ln/></p:spPr>")]
    [DataRow("<p:grpSpPr>{0}</p:grpSpPr>")]
    [DataRow("<p:bgPr>{0}<a:effectLst/></p:bgPr>")]
    [DataRow("<a:tcPr><a:lnL/>{0}</a:tcPr>")]
    [DataRow("<a:rPr lang=\"en-US\"><a:ln/>{0}<a:latin typeface=\"Arial\"/></a:rPr>")]
    [DataRow("<a:ln w=\"12700\">{0}<a:prstDash val=\"dash\"/></a:ln>")]
    [DataRow("<c:spPr>{0}</c:spPr>")]
    [DataRow("<a:fillOverlay blend=\"mult\">{0}</a:fillOverlay>")]
    [DataRow("<a14:hiddenFill>{0}</a14:hiddenFill>")]
    public void Container_EveryOwnerReadsTheSameRecord(string container)
    {
        string xml = string.Format(System.Globalization.CultureInfo.InvariantCulture, container, "<a:solidFill>" + Red + "</a:solidFill>");
        using var h = new Harness(xml);
        Fill? fill = h.ReadContainerFill();
        Assert.AreEqual(new SolidFill(s_red), fill);
        // The chart and a14 containers are not understood in a slide part, so the part reader reports PS0653 for the container itself; the fill reports nothing.
        Assert.AreEqual(string.Empty, string.Join(",", h.Sink.Codes.Where(static code => code != "PS0653")));
    }

    [TestMethod]
    public void Container_WithoutAFillChoice_DeclaresNone()
    {
        using var h = new Harness("<p:spPr><a:prstGeom prst=\"rect\"/><a:ln><a:noFill/></a:ln></p:spPr>");
        Assert.IsNull(h.ReadContainerFill());
    }

    [TestMethod]
    public void Read_LeavesTheReaderOnTheEndTag_AndTheNextReadMovesToTheSibling()
    {
        using var h = new Harness("<p:spPr><a:gradFill><a:gsLst><a:gs pos=\"0\">" + Red + "</a:gs></a:gsLst></a:gradFill><a:ln/></p:spPr>");
        _ = h.ReadFill();
        Assert.AreEqual("EndElement:gradFill", h.Position());
        Assert.AreEqual("ln", h.NextElement());
    }

    [TestMethod]
    public void Read_OfAnEmptyElement_LeavesTheReaderOnItsStartTag()
    {
        using var h = new Harness("<p:spPr><a:noFill/><a:ln/></p:spPr>");
        _ = h.ReadFill();
        Assert.AreEqual("Element:noFill", h.Position());
        Assert.AreEqual("ln", h.NextElement());
    }

    [TestMethod]
    public void Solid_ReadsTheColorChoiceWithItsTransforms()
    {
        SolidFill fill = ReadFill<SolidFill>("<a:solidFill><a:schemeClr val=\"accent1\"><a:lumMod val=\"75000\"/></a:schemeClr></a:solidFill>");
        Assert.AreEqual(ColorKind.Scheme, fill.Color.Kind);
        Assert.AreEqual(SchemeColor.Accent1, fill.Color.Scheme);
        Assert.AreEqual(1, fill.Color.Transforms.Count);
    }

    [TestMethod]
    [DataRow("<a:scrgbClr r=\"100000\" g=\"0\" b=\"0\"/>", ColorKind.ScRgb)]
    [DataRow("<a:hslClr hue=\"0\" sat=\"100000\" lum=\"50000\"/>", ColorKind.Hsl)]
    [DataRow("<a:sysClr val=\"windowText\" lastClr=\"000000\"/>", ColorKind.System)]
    [DataRow("<a:prstClr val=\"red\"/>", ColorKind.Preset)]
    [DataRow("<a:srgbClr val=\"FF0000\"/>", ColorKind.Srgb)]
    [DataRow("<a:schemeClr val=\"tx1\"/>", ColorKind.Scheme)]
    public void Solid_ReadsEveryColorModel(string color, ColorKind expected)
    {
        Assert.AreEqual(expected, ReadFill<SolidFill>("<a:solidFill>" + color + "</a:solidFill>").Color.Kind);
    }

    [TestMethod]
    public void Solid_WithoutAColor_DeclaresNothingWithPS0410()
    {
        using var h = new Harness("<a:solidFill/>");
        FillReadResult result = h.ReadFill();
        Assert.IsNull(result.Fill);
        _ = h.Sink.Only("PS0410");
    }

    [TestMethod]
    public void Solid_ASecondColorChoiceIsKeptBesideTheRecord()
    {
        SolidFill fill = ReadFill<SolidFill>("<a:solidFill>" + Red + Blue + "</a:solidFill>", out FillReadDetails details, out RecordingDiagnosticsSink sink);
        Assert.AreEqual(s_red, fill.Color);
        _ = sink.Only("PS0406");
        Assert.AreEqual(1, details.PreservedElements.Length);
        Assert.AreEqual("solidFill", details.PreservedElements[0].Parent);
        StringAssert.Contains(details.PreservedElements[0].Xml, "0000FF");
    }

    [TestMethod]
    public void Records_AreSharedValues_TwoReadsAreEqual()
    {
        const string Xml = "<a:gradFill><a:gsLst><a:gs pos=\"0\">" + Red + "</a:gs><a:gs pos=\"100000\">" + Blue + "</a:gs></a:gsLst><a:lin ang=\"0\"/></a:gradFill>";
        Assert.AreEqual(ReadFill<GradientFill>(Xml), ReadFill<GradientFill>(Xml));
    }

    // ---- 5.2 gradient fill -----------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Gradient_Empty_HasEveryMemberUndeclared()
    {
        GradientFill fill = ReadFill<GradientFill>("<a:gradFill/>", out FillReadDetails details, out _);
        Assert.AreEqual(0, fill.Stops.Count);
        Assert.IsNull(fill.Shading);
        Assert.IsNull(fill.TileRect);
        Assert.AreEqual(TileFlip.None, fill.Flip);
        Assert.IsNull(fill.RotateWithShape);
        Assert.IsTrue(details.IsEmpty);
    }

    [TestMethod]
    [DataRow("none", TileFlip.None)]
    [DataRow("x", TileFlip.X)]
    [DataRow("y", TileFlip.Y)]
    [DataRow("xy", TileFlip.XY)]
    public void Gradient_Flip_MapsEachToken_AndIsRecordedAsDeclared(string token, TileFlip expected)
    {
        GradientFill fill = ReadFill<GradientFill>("<a:gradFill flip=\"" + token + "\"/>", out FillReadDetails details, out RecordingDiagnosticsSink sink);
        Assert.AreEqual(expected, fill.Flip);
        Assert.IsTrue(details.IsDeclared("gradFill@flip"));
        sink.AssertNone();
    }

    [TestMethod]
    public void Gradient_UnknownFlip_ReadsAsNoneWithPS1002_AndKeepsTheToken()
    {
        GradientFill fill = ReadFill<GradientFill>("<a:gradFill flip=\"diagonal\"/>", out FillReadDetails details, out RecordingDiagnosticsSink sink);
        Assert.AreEqual(TileFlip.None, fill.Flip);
        Assert.AreEqual("diagonal", details.GetUnknownToken("gradFill@flip"));
        Assert.AreEqual("p:root/a:gradFill/@flip", sink.Only("PS1002").Location!.XmlPath);
    }

    [TestMethod]
    [DataRow("rotWithShape=\"1\"", true)]
    [DataRow("rotWithShape=\"true\"", true)]
    [DataRow("rotWithShape=\"0\"", false)]
    [DataRow("rotWithShape=\"false\"", false)]
    [DataRow("", null)]
    public void Gradient_RotateWithShape_AbsentStaysNull(string attribute, bool? expected)
    {
        Assert.AreEqual(expected, ReadFill<GradientFill>("<a:gradFill " + attribute + "/>").RotateWithShape);
    }

    [TestMethod]
    public void Gradient_Stops_KeepDocumentOrderAndDeclaredPositions()
    {
        GradientFill fill = ReadFill<GradientFill>(
            "<a:gradFill><a:gsLst><a:gs pos=\"100000\">" + Red + "</a:gs><a:gs pos=\"0\">" + Blue + "</a:gs><a:gs pos=\"35000\">" + Red + "</a:gs></a:gsLst></a:gradFill>");
        GradientStop[] expected =
        [
            new(new Ratio(100_000), s_red),
            new(Ratio.Zero, s_blue),
            new(new Ratio(35_000), s_red),
        ];
        CollectionAssert.AreEqual(expected, fill.Stops.ToArray());
    }

    [TestMethod]
    public void Gradient_StopPosition_ReadsThePercentForm()
    {
        GradientFill fill = ReadFill<GradientFill>("<a:gradFill><a:gsLst><a:gs pos=\"50%\">" + Red + "</a:gs></a:gsLst></a:gradFill>");
        Assert.AreEqual(new Ratio(50_000), fill.Stops[0].Position);
    }

    [TestMethod]
    [DataRow("150000", 100_000)]
    [DataRow("-5000", 0)]
    public void Gradient_StopPositionOutOfRange_IsClampedWithPS1007(string pos, int expected)
    {
        GradientFill fill = ReadFill<GradientFill>(
            "<a:gradFill><a:gsLst><a:gs pos=\"" + pos + "\">" + Red + "</a:gs></a:gsLst></a:gradFill>", out _, out RecordingDiagnosticsSink sink);
        Assert.AreEqual(new Ratio(expected), fill.Stops[0].Position);
        Diagnostic diagnostic = sink.Only("PS1007");
        Assert.AreEqual("p:root/a:gradFill/a:gsLst/a:gs/@pos", diagnostic.Location!.XmlPath);
    }

    [TestMethod]
    public void Gradient_StopWithoutPosition_IsAtZeroWithPS0410()
    {
        GradientFill fill = ReadFill<GradientFill>("<a:gradFill><a:gsLst><a:gs>" + Red + "</a:gs></a:gsLst></a:gradFill>", out _, out RecordingDiagnosticsSink sink);
        Assert.AreEqual(Ratio.Zero, fill.Stops[0].Position);
        _ = sink.Only("PS0410");
    }

    [TestMethod]
    public void Gradient_StopWithoutColor_IsDroppedWithPS0410()
    {
        GradientFill fill = ReadFill<GradientFill>(
            "<a:gradFill><a:gsLst><a:gs pos=\"0\"/><a:gs pos=\"100000\">" + Blue + "</a:gs></a:gsLst></a:gradFill>", out _, out RecordingDiagnosticsSink sink);
        Assert.AreEqual(1, fill.Stops.Count);
        Assert.AreEqual(new GradientStop(Ratio.One, s_blue), fill.Stops[0]);
        _ = sink.Only("PS0410");
    }

    [TestMethod]
    public void Gradient_ExtraColorOfAStop_IsKeptWithTheIndexOfTheStop()
    {
        _ = ReadFill<GradientFill>(
            "<a:gradFill><a:gsLst><a:gs pos=\"0\">" + Red + "</a:gs><a:gs pos=\"100000\">" + Blue + Red + "</a:gs></a:gsLst></a:gradFill>", out FillReadDetails details, out _);
        Assert.AreEqual(1, details.PreservedElements.Length);
        Assert.AreEqual("gs[1]", details.PreservedElements[0].Parent);
    }

    [TestMethod]
    [DataRow("5400000", 5_400_000)]
    [DataRow("0", 0)]
    [DataRow("21599999", 21_599_999)]
    [DataRow("21600000", 0)]
    [DataRow("27000000", 5_400_000)]
    public void Gradient_LinearAngle_IsAPositiveFixedAngle(string angle, int expectedUnits)
    {
        GradientFill fill = ReadFill<GradientFill>("<a:gradFill><a:lin ang=\"" + angle + "\" scaled=\"0\"/></a:gradFill>", out FillReadDetails details, out _);
        Assert.AreEqual(new LinearShading(new Angle(expectedUnits), false), fill.Shading);
        Assert.IsTrue(details.IsDeclared("lin@ang"));
    }

    [TestMethod]
    [DataRow("scaled=\"1\"", true)]
    [DataRow("scaled=\"0\"", false)]
    [DataRow("", null)]
    public void Gradient_LinearScaled_AbsentStaysNull(string attribute, bool? expected)
    {
        GradientFill fill = ReadFill<GradientFill>("<a:gradFill><a:lin ang=\"2700000\" " + attribute + "/></a:gradFill>");
        Assert.AreEqual(new LinearShading(new Angle(2_700_000), expected), fill.Shading);
    }

    [TestMethod]
    public void Gradient_LinearWithoutAngle_IsZeroAndNotDeclared()
    {
        GradientFill fill = ReadFill<GradientFill>("<a:gradFill><a:lin/></a:gradFill>", out FillReadDetails details, out _);
        Assert.AreEqual(new LinearShading(Angle.Zero, null), fill.Shading);
        Assert.IsFalse(details.IsDeclared("lin@ang"));
    }

    [TestMethod]
    [DataRow("circle", PathShadeKind.Circle)]
    [DataRow("rect", PathShadeKind.Rectangle)]
    [DataRow("shape", PathShadeKind.Shape)]
    public void Gradient_Path_MapsEachKindAndTheFocusRectangle(string token, PathShadeKind expected)
    {
        GradientFill fill = ReadFill<GradientFill>(
            "<a:gradFill><a:path path=\"" + token + "\"><a:fillToRect l=\"50000\" t=\"40000\" r=\"30000\" b=\"20000\"/></a:path></a:gradFill>",
            out FillReadDetails details,
            out RecordingDiagnosticsSink sink);
        Assert.AreEqual(new PathShading(expected, Rect(50_000, 40_000, 30_000, 20_000)), fill.Shading);
        Assert.IsTrue(details.IsDeclared("path@path"));
        sink.AssertNone();
    }

    [TestMethod]
    public void Gradient_PathFocusRectangle_DefaultsAreZeroAndAbsentIsNull()
    {
        Assert.AreEqual(new PathShading(PathShadeKind.Circle, RelativeRect.None), ReadFill<GradientFill>("<a:gradFill><a:path path=\"circle\"><a:fillToRect/></a:path></a:gradFill>").Shading);
        Assert.AreEqual(new PathShading(PathShadeKind.Circle, Rect(0, 50_000, 0, 0)), ReadFill<GradientFill>("<a:gradFill><a:path path=\"circle\"><a:fillToRect t=\"50000\"/></a:path></a:gradFill>").Shading);
        Assert.AreEqual(new PathShading(PathShadeKind.Rectangle, null), ReadFill<GradientFill>("<a:gradFill><a:path path=\"rect\"/></a:gradFill>").Shading);
    }

    [TestMethod]
    public void Gradient_UnknownPathKind_IsUnknownWithPS1002_AndKeepsTheToken()
    {
        GradientFill fill = ReadFill<GradientFill>("<a:gradFill><a:path path=\"oval\"/></a:gradFill>", out FillReadDetails details, out RecordingDiagnosticsSink sink);
        Assert.AreEqual(new PathShading(PathShadeKind.Unknown, null), fill.Shading);
        Assert.AreEqual("oval", details.GetUnknownToken("path@path"));
        _ = sink.Only("PS1002");
    }

    [TestMethod]
    public void Gradient_PathWithoutKind_IsUnknownWithoutDiagnostic()
    {
        GradientFill fill = ReadFill<GradientFill>("<a:gradFill><a:path/></a:gradFill>", out FillReadDetails details, out RecordingDiagnosticsSink sink);
        Assert.AreEqual(new PathShading(PathShadeKind.Unknown, null), fill.Shading);
        Assert.IsNull(details.GetUnknownToken("path@path"));
        Assert.IsFalse(details.IsDeclared("path@path"));
        sink.AssertNone();
    }

    [TestMethod]
    public void Gradient_TileRect_KeepsNegativeValues_DefaultsZero_AbsentNull()
    {
        Assert.AreEqual(Rect(-100_000, 0, 0, -100_000), ReadFill<GradientFill>("<a:gradFill><a:tileRect l=\"-100000\" b=\"-100000\"/></a:gradFill>").TileRect);
        Assert.AreEqual(RelativeRect.None, ReadFill<GradientFill>("<a:gradFill><a:tileRect/></a:gradFill>").TileRect);
        Assert.IsNull(ReadFill<GradientFill>("<a:gradFill><a:lin ang=\"0\"/></a:gradFill>").TileRect);
    }

    [TestMethod]
    public void Gradient_FullFixture_MapsEveryMember()
    {
        // A corner preset as producers write it: the focus at the top-left corner and the tile extended by 100 percent to the right and bottom.
        GradientFill fill = ReadFill<GradientFill>(
            "<a:gradFill flip=\"x\" rotWithShape=\"1\"><a:gsLst><a:gs pos=\"0\">" + Red + "</a:gs><a:gs pos=\"100000\">" + Blue + "</a:gs></a:gsLst>"
            + "<a:path path=\"rect\"><a:fillToRect r=\"100000\" b=\"100000\"/></a:path><a:tileRect r=\"-100000\" b=\"-100000\"/></a:gradFill>");
        var expected = new GradientFill(
            [new GradientStop(Ratio.Zero, s_red), new GradientStop(Ratio.One, s_blue)],
            new PathShading(PathShadeKind.Rectangle, Rect(0, 0, 100_000, 100_000)),
            Rect(0, 0, -100_000, -100_000),
            TileFlip.X,
            true);
        Assert.AreEqual(expected, fill);
    }

    [TestMethod]
    public void Gradient_UnexpectedAndRepeatedChildren_AreKept()
    {
        GradientFill fill = ReadFill<GradientFill>(
            "<a:gradFill><a:lin ang=\"0\"/><a:path path=\"circle\"/><a:tileRect/><a:tileRect l=\"1\"/><a:bogus/></a:gradFill>", out FillReadDetails details, out _);
        Assert.AreEqual(new LinearShading(Angle.Zero, null), fill.Shading);
        Assert.AreEqual(RelativeRect.None, fill.TileRect);
        string[] parents = [.. details.PreservedElements.Select(static e => e.Parent)];
        string[] expected = ["gradFill", "gradFill", "gradFill"];
        CollectionAssert.AreEqual(expected, parents);
        StringAssert.StartsWith(details.PreservedElements[0].Xml, "<a:path");
        StringAssert.StartsWith(details.PreservedElements[2].Xml, "<a:bogus");
    }

    // ---- 5.3 pattern fill ---------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Pattern_MapsAllFiftyFourTokens()
    {
        Assert.AreEqual(54, s_patternTokens.Length);
        var seen = new HashSet<PresetPattern>();
        foreach (string token in s_patternTokens)
        {
            PatternFill fill = ReadFill<PatternFill>("<a:pattFill prst=\"" + token + "\"/>");
            Assert.IsNotNull(fill.Pattern, token);
            Assert.AreNotEqual(PresetPattern.Unknown, fill.Pattern.Value, token);
            Assert.AreEqual(token, PresetPatternTokens.GetToken(fill.Pattern.Value), token);
            Assert.IsNull(fill.RawToken, token);
            Assert.IsTrue(seen.Add(fill.Pattern.Value), token);
        }
    }

    [TestMethod]
    public void Pattern_UnknownToken_IsKeptWithPS1002()
    {
        PatternFill fill = ReadFill<PatternFill>("<a:pattFill prst=\"pct55\"/>", out _, out RecordingDiagnosticsSink sink);
        Assert.AreEqual(new PatternFill(PresetPattern.Unknown, null, null, "pct55"), fill);
        Assert.AreEqual("p:root/a:pattFill/@prst", sink.Only("PS1002").Location!.XmlPath);
    }

    [TestMethod]
    public void Pattern_WithoutPreset_IsNull()
    {
        Assert.AreEqual(new PatternFill(null, null, null), ReadFill<PatternFill>("<a:pattFill/>"));
    }

    [TestMethod]
    public void Pattern_MapsForegroundAndBackground()
    {
        PatternFill fill = ReadFill<PatternFill>("<a:pattFill prst=\"dkDnDiag\"><a:fgClr>" + Red + "</a:fgClr><a:bgClr>" + Blue + "</a:bgClr></a:pattFill>");
        Assert.AreEqual(s_red, fill.Foreground);
        Assert.AreEqual(s_blue, fill.Background);
    }

    [TestMethod]
    public void Pattern_AbsentOrEmptyColors_AreNull()
    {
        PatternFill fill = ReadFill<PatternFill>("<a:pattFill prst=\"cross\"><a:fgClr/></a:pattFill>");
        Assert.IsNull(fill.Foreground);
        Assert.IsNull(fill.Background);
    }

    [TestMethod]
    public void Pattern_ColorsInEitherOrder_AreMapped()
    {
        PatternFill fill = ReadFill<PatternFill>("<a:pattFill prst=\"cross\"><a:bgClr>" + Blue + "</a:bgClr><a:fgClr>" + Red + "</a:fgClr></a:pattFill>");
        Assert.AreEqual(s_red, fill.Foreground);
        Assert.AreEqual(s_blue, fill.Background);
    }

    // ---- 5.4 picture fill ---------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Picture_Empty_HasAnEmptyBlipAndEveryMemberUndeclared()
    {
        PictureFill fill = ReadFill<PictureFill>("<a:blipFill/>");
        Assert.AreEqual(new PictureFill(new Blip()), fill);
        Assert.IsNull(fill.Mode);
    }

    [TestMethod]
    [DataRow("dpi=\"96\"", 96)]
    [DataRow("dpi=\"0\"", 0)]
    [DataRow("", null)]
    public void Picture_Dpi_AbsentStaysNull(string attribute, int? expected)
    {
        Assert.AreEqual(expected, ReadFill<PictureFill>("<a:blipFill " + attribute + "/>").Dpi);
    }

    [TestMethod]
    public void Picture_DpiAboveTheModelRange_IsClampedWithPS1007()
    {
        PictureFill fill = ReadFill<PictureFill>("<a:blipFill dpi=\"4294967295\"/>", out _, out RecordingDiagnosticsSink sink);
        Assert.AreEqual(int.MaxValue, fill.Dpi);
        _ = sink.Only("PS1007");
    }

    [TestMethod]
    [DataRow("rotWithShape=\"1\"", true)]
    [DataRow("rotWithShape=\"0\"", false)]
    [DataRow("", null)]
    public void Picture_RotateWithShape_AbsentStaysNull(string attribute, bool? expected)
    {
        Assert.AreEqual(expected, ReadFill<PictureFill>("<a:blipFill " + attribute + "/>").RotateWithShape);
    }

    [TestMethod]
    public void Picture_EmbedResolvesToTheImageHandle()
    {
        PictureFill fill = ReadFill<PictureFill>(Blip(), out FillReadDetails details, out RecordingDiagnosticsSink sink);
        Assert.AreEqual(s_png, fill.Blip.Image);
        Assert.AreEqual("/ppt/media/image1.png", fill.Blip.Image!.Value.PartName);
        Assert.AreEqual("image/png", fill.Blip.Image!.Value.ContentType);
        Assert.IsNull(fill.Blip.Link);
        Assert.IsTrue(details.Blip!.IsEmpty);
        sink.AssertNone();
    }

    [TestMethod]
    public void Picture_LinkIsTheTargetOfTheExternalRelationship()
    {
        PictureFill fill = ReadFill<PictureFill>(Blip("r:link=\"rId4\""));
        Assert.IsNull(fill.Blip.Image);
        Assert.AreEqual(new Uri("https://example.com/linked.png"), fill.Blip.Link);
    }

    [TestMethod]
    public void Picture_EmbedAndLinkAreBothKept()
    {
        PictureFill fill = ReadFill<PictureFill>(Blip("r:embed=\"rId1\" r:link=\"rId4\""));
        Assert.AreEqual(s_png, fill.Blip.Image);
        Assert.AreEqual(new Uri("https://example.com/linked.png"), fill.Blip.Link);
    }

    [TestMethod]
    [DataRow("r:embed=\"rId99\"", "rId99", null)]
    [DataRow("r:embed=\"rId5\"", "rId5", null)]
    [DataRow("r:embed=\"rId4\"", "rId4", null)]
    [DataRow("r:embed=\"\"", "", null)]
    [DataRow("r:link=\"rId99\"", null, "rId99")]
    public void Picture_RelationshipThatLeadsNowhere_IsPS1003_AndTheIdentifierIsKept(string attributes, string? embed, string? link)
    {
        PictureFill fill = ReadFill<PictureFill>(Blip(attributes), out FillReadDetails details, out RecordingDiagnosticsSink sink);
        Assert.IsNull(fill.Blip.Image);
        Assert.IsNull(fill.Blip.Link);
        Assert.AreEqual(embed, details.Blip!.DanglingEmbedId);
        Assert.AreEqual(link, details.Blip!.DanglingLinkId);
        Assert.AreEqual("p:root/a:blipFill/a:blip", sink.Only("PS1003").Location!.XmlPath);
    }

    [TestMethod]
    [DataRow("none", BlipCompression.None)]
    [DataRow("email", BlipCompression.Email)]
    [DataRow("screen", BlipCompression.Screen)]
    [DataRow("print", BlipCompression.Print)]
    [DataRow("hqprint", BlipCompression.HighQualityPrint)]
    public void Picture_CompressionState_MapsEachToken(string token, BlipCompression expected)
    {
        Assert.AreEqual(expected, ReadFill<PictureFill>(Blip("r:embed=\"rId1\" cstate=\"" + token + "\"")).Blip.Compression);
    }

    [TestMethod]
    public void Picture_CompressionState_AbsentIsNull_UnknownIsKeptWithPS1002()
    {
        Assert.IsNull(ReadFill<PictureFill>(Blip()).Blip.Compression);
        PictureFill fill = ReadFill<PictureFill>(Blip("r:embed=\"rId1\" cstate=\"best\""), out FillReadDetails details, out RecordingDiagnosticsSink sink);
        Assert.IsNull(fill.Blip.Compression);
        Assert.AreEqual("best", details.GetUnknownToken("blip@cstate"));
        _ = sink.Only("PS1002");
    }

    [TestMethod]
    public void Picture_SourceRect_MapsEachSideWithNegativeValues_AbsentIsNull()
    {
        Assert.AreEqual(Rect(10_000, -5_000, 20_000, 0), ReadFill<PictureFill>("<a:blipFill><a:srcRect l=\"10000\" t=\"-5000\" r=\"20000\"/></a:blipFill>").SourceRect);
        Assert.AreEqual(RelativeRect.None, ReadFill<PictureFill>("<a:blipFill><a:srcRect/></a:blipFill>").SourceRect);
        Assert.IsNull(ReadFill<PictureFill>(Blip()).SourceRect);
    }

    [TestMethod]
    public void Picture_Stretch_WithAndWithoutFillRect()
    {
        Assert.AreEqual(new StretchMode(RelativeRect.None), ReadFill<PictureFill>("<a:blipFill><a:stretch><a:fillRect/></a:stretch></a:blipFill>").Mode);
        Assert.AreEqual(new StretchMode(null), ReadFill<PictureFill>("<a:blipFill><a:stretch/></a:blipFill>").Mode);
        Assert.AreEqual(
            new StretchMode(Rect(-10_000, 5_000, 0, 25_000)),
            ReadFill<PictureFill>("<a:blipFill><a:stretch><a:fillRect l=\"-10000\" t=\"5000\" b=\"25000\"/></a:stretch></a:blipFill>").Mode);
    }

    [TestMethod]
    public void Picture_Tile_MapsEveryAttribute()
    {
        PictureFill fill = ReadFill<PictureFill>(
            "<a:blipFill><a:tile tx=\"12700\" ty=\"-25400\" sx=\"50000\" sy=\"200000\" flip=\"xy\" algn=\"ctr\"/></a:blipFill>",
            out FillReadDetails details,
            out _);
        Assert.AreEqual(new TileMode(new Length(12_700), new Length(-25_400), new Ratio(50_000), new Ratio(200_000), TileFlip.XY, RectAlignment.Center), fill.Mode);
        string[] expected = ["tile@tx", "tile@ty", "tile@sx", "tile@sy", "tile@flip", "tile@algn"];
        CollectionAssert.AreEquivalent(expected, details.DeclaredAttributes.ToArray());
    }

    [TestMethod]
    public void Picture_Tile_DefaultsAreZeroOffsetFullScaleNoFlipTopLeft()
    {
        PictureFill fill = ReadFill<PictureFill>("<a:blipFill><a:tile/></a:blipFill>", out FillReadDetails details, out _);
        Assert.AreEqual(new TileMode(Length.Zero, Length.Zero, new Ratio(100_000), new Ratio(100_000), TileFlip.None, RectAlignment.TopLeft), fill.Mode);
        Assert.IsTrue(details.IsEmpty);
    }

    [TestMethod]
    public void Picture_Tile_ReadsUniversalMeasureOffsets()
    {
        // 1 inch is 914,400 EMU.
        PictureFill fill = ReadFill<PictureFill>("<a:blipFill><a:tile tx=\"1in\"/></a:blipFill>");
        Assert.AreEqual(new Length(914_400), ((TileMode)fill.Mode!).OffsetX);
    }

    [TestMethod]
    [DataRow("tl", RectAlignment.TopLeft)]
    [DataRow("t", RectAlignment.Top)]
    [DataRow("tr", RectAlignment.TopRight)]
    [DataRow("l", RectAlignment.Left)]
    [DataRow("ctr", RectAlignment.Center)]
    [DataRow("r", RectAlignment.Right)]
    [DataRow("bl", RectAlignment.BottomLeft)]
    [DataRow("b", RectAlignment.Bottom)]
    [DataRow("br", RectAlignment.BottomRight)]
    public void Picture_TileAlignment_MapsEachToken(string token, RectAlignment expected)
    {
        Assert.AreEqual(expected, ((TileMode)ReadFill<PictureFill>("<a:blipFill><a:tile algn=\"" + token + "\"/></a:blipFill>").Mode!).Alignment);
    }

    [TestMethod]
    public void Picture_TileUnknownTokens_ReadAsDefaultsWithPS1002_AndAreKept()
    {
        PictureFill fill = ReadFill<PictureFill>("<a:blipFill><a:tile flip=\"z\" algn=\"middle\"/></a:blipFill>", out FillReadDetails details, out RecordingDiagnosticsSink sink);
        Assert.AreEqual(TileMode.Default, fill.Mode);
        Assert.AreEqual("z", details.GetUnknownToken("tile@flip"));
        Assert.AreEqual("middle", details.GetUnknownToken("tile@algn"));
        sink.AssertCount("PS1002", 2);
    }

    [TestMethod]
    public void Picture_NeitherTileNorStretch_KeepsModeNull()
    {
        PictureFill fill = ReadFill<PictureFill>("<a:blipFill><a:blip r:embed=\"rId1\"/><a:srcRect/></a:blipFill>");
        Assert.IsNull(fill.Mode);
    }

    [TestMethod]
    public void Picture_SecondFillMode_IsKept()
    {
        PictureFill fill = ReadFill<PictureFill>("<a:blipFill><a:tile/><a:stretch/></a:blipFill>", out FillReadDetails details, out _);
        Assert.AreEqual(TileMode.Default, fill.Mode);
        Assert.AreEqual(new FillPreservedElement("blipFill", details.PreservedElements[0].Xml), details.PreservedElements[0]);
        StringAssert.StartsWith(details.PreservedElements[0].Xml, "<a:stretch");
    }

    [TestMethod]
    public void Picture_FullFixture_MapsEveryMember()
    {
        PictureFill fill = ReadFill<PictureFill>(
            "<a:blipFill dpi=\"150\" rotWithShape=\"1\"><a:blip r:embed=\"rId1\" cstate=\"print\"/><a:srcRect l=\"1000\" t=\"2000\" r=\"3000\" b=\"4000\"/>"
            + "<a:stretch><a:fillRect/></a:stretch></a:blipFill>");
        var expected = new PictureFill(
            new Blip(s_png, compression: BlipCompression.Print),
            Rect(1_000, 2_000, 3_000, 4_000),
            new StretchMode(RelativeRect.None),
            150,
            true);
        Assert.AreEqual(expected, fill);
    }

    [TestMethod]
    public void Picture_ImageEffects_AreMappedInOrder()
    {
        PictureFill fill = ReadFill<PictureFill>(Blip(content: "<a:grayscl/><a:lum bright=\"10000\" contrast=\"-5000\"/>"), out FillReadDetails details, out _);
        CollectionAssert.AreEqual(
            new ImageEffect[] { new GrayscaleEffect(), new LuminanceEffect(new Ratio(10_000), new Ratio(-5_000)) },
            fill.Blip.Effects.ToArray());
        Assert.IsTrue(details.Blip!.IsEmpty);
    }

    [TestMethod]
    [DataRow("<a14:useLocalDpi val=\"0\"/>", false)]
    [DataRow("<a14:useLocalDpi val=\"1\"/>", true)]
    [DataRow("<a14:useLocalDpi/>", true)]
    public void Extension_UseLocalDpi_MapsVal_AbsentIsTrue(string element, bool expected)
    {
        PictureFill fill = ReadFill<PictureFill>(Blip(content: "<a:extLst>" + Extension(UseLocalDpiUri, element) + "</a:extLst>"), out FillReadDetails details, out _);
        Assert.AreEqual(expected, fill.Blip.UseLocalDpi);
        Assert.AreEqual(BlipExtensionKind.UseLocalDpi, details.Blip!.Extensions[0].Kind);
    }

    [TestMethod]
    public void Extension_UseLocalDpiWithoutTheExtension_IsNull()
    {
        Assert.IsNull(ReadFill<PictureFill>(Blip()).Blip.UseLocalDpi);
    }

    [TestMethod]
    public void Extension_Svg_MapsToTheSvgImage_RasterRemainsTheFallback()
    {
        PictureFill fill = ReadFill<PictureFill>(
            Blip(content: "<a:extLst>" + Extension(SvgUri, "<asvg:svgBlip r:embed=\"rId2\"/>") + "</a:extLst>"), out FillReadDetails details, out RecordingDiagnosticsSink sink);
        Assert.AreEqual(s_svg, fill.Blip.SvgImage);
        Assert.AreEqual(s_png, fill.Blip.Image);
        Assert.AreEqual(BlipExtensionKind.SvgBlip, details.Blip!.Extensions[0].Kind);
        sink.AssertNone();
    }

    [TestMethod]
    public void Extension_ImageLayer_MapsTheOriginalImage_AndKeepsTheRawXml()
    {
        const string Layer = "<a14:imgProps><a14:imgLayer r:embed=\"rId3\"><a14:imgEffect><a14:saturation sat=\"200000\"/></a14:imgEffect></a14:imgLayer></a14:imgProps>";
        PictureFill fill = ReadFill<PictureFill>(Blip(content: "<a:extLst>" + Extension(ImagePropertiesUri, Layer) + "</a:extLst>"), out FillReadDetails details, out _);
        Assert.AreEqual(new ImageLayerInfo(s_hdPhoto, [new SaturationCorrection(new Ratio(200_000))]), fill.Blip.ImageLayer);
        BlipExtension extension = details.Blip!.Extensions[0];
        Assert.AreEqual(BlipExtensionKind.ImageLayer, extension.Kind);
        StringAssert.Contains(extension.RawXml, "saturation");
        StringAssert.Contains(extension.RawXml, "rId3");
    }

    [TestMethod]
    public void Extension_ImageLayerWithBrokenRelationship_KeepsTheLayerWithPS1003()
    {
        PictureFill fill = ReadFill<PictureFill>(
            Blip(content: "<a:extLst>" + Extension(ImagePropertiesUri, "<a14:imgProps><a14:imgLayer r:embed=\"rId98\"/></a14:imgProps>") + "</a:extLst>"),
            out FillReadDetails details,
            out RecordingDiagnosticsSink sink);
        Assert.AreEqual(new ImageLayerInfo(null), fill.Blip.ImageLayer);
        Assert.AreEqual(BlipExtensionKind.ImageLayer, details.Blip!.Extensions[0].Kind);
        _ = sink.Only("PS1003");
    }

    [TestMethod]
    public void Extension_SvgWithBrokenRelationship_IsPreservedWithPS1003()
    {
        PictureFill fill = ReadFill<PictureFill>(
            Blip(content: "<a:extLst>" + Extension(SvgUri, "<asvg:svgBlip r:embed=\"rId97\"/>") + "</a:extLst>"), out FillReadDetails details, out RecordingDiagnosticsSink sink);
        Assert.IsNull(fill.Blip.SvgImage);
        Assert.AreEqual(BlipExtensionKind.Preserved, details.Blip!.Extensions[0].Kind);
        _ = sink.Only("PS1003");
    }

    [TestMethod]
    public void Extension_UnknownExtensions_ArePreservedInFileOrderWithTheKnownOnes()
    {
        const string Unknown1 = "<a:ext uri=\"{11111111-2222-3333-4444-555555555555}\"><x:thing xmlns:x=\"urn:example\" v=\"1\"/></a:ext>";
        const string Unknown2 = "<a:ext uri=\"{66666666-2222-3333-4444-555555555555}\"/>";
        PictureFill fill = ReadFill<PictureFill>(
            Blip(content: "<a:extLst>" + Unknown1 + Extension(UseLocalDpiUri, "<a14:useLocalDpi val=\"0\"/>") + Unknown2 + Extension(SvgUri, "<asvg:svgBlip r:embed=\"rId2\"/>") + "</a:extLst>"),
            out FillReadDetails details,
            out _);
        Assert.IsFalse(fill.Blip.UseLocalDpi);
        Assert.AreEqual(s_svg, fill.Blip.SvgImage);
        BlipExtensionKind[] kinds = [.. details.Blip!.Extensions.Select(static e => e.Kind)];
        CollectionAssert.AreEqual(new[] { BlipExtensionKind.Preserved, BlipExtensionKind.UseLocalDpi, BlipExtensionKind.Preserved, BlipExtensionKind.SvgBlip }, kinds);
        Assert.AreEqual("{11111111-2222-3333-4444-555555555555}", details.Blip.Extensions[0].Uri);
        StringAssert.Contains(details.Blip.Extensions[0].RawXml, "urn:example");
        Assert.AreEqual("{66666666-2222-3333-4444-555555555555}", details.Blip.Extensions[2].Uri);
    }

    [TestMethod]
    public void Extension_UriIsMatchedIgnoringCaseAndBraces()
    {
        PictureFill fill = ReadFill<PictureFill>(Blip(content: "<a:extLst>" + Extension("28a0092b-c50c-407e-a947-70e740481c1c", "<a14:useLocalDpi val=\"0\"/>") + "</a:extLst>"));
        Assert.IsFalse(fill.Blip.UseLocalDpi);
    }

    [TestMethod]
    public void Extension_RepeatedKind_IsPreserved()
    {
        PictureFill fill = ReadFill<PictureFill>(
            Blip(content: "<a:extLst>" + Extension(UseLocalDpiUri, "<a14:useLocalDpi val=\"0\"/>") + Extension(UseLocalDpiUri, "<a14:useLocalDpi val=\"1\"/>") + "</a:extLst>"),
            out FillReadDetails details,
            out _);
        Assert.IsFalse(fill.Blip.UseLocalDpi);
        Assert.AreEqual(BlipExtensionKind.Preserved, details.Blip!.Extensions[1].Kind);
    }

    [TestMethod]
    public void Extension_NamespaceDeclaredOnAnAncestor_IsMapped()
    {
        // The root of the harness declares a14 and asvg; the extensions here declare nothing themselves.
        PictureFill fill = ReadFill<PictureFill>(
            "<p:spPr>" + Blip(content: "<a:extLst>" + Extension(UseLocalDpiUri, "<a14:useLocalDpi val=\"0\"/>") + Extension(SvgUri, "<asvg:svgBlip r:embed=\"rId2\"/>") + "</a:extLst>") + "</p:spPr>",
            out _,
            out RecordingDiagnosticsSink sink);
        Assert.IsFalse(fill.Blip.UseLocalDpi);
        Assert.AreEqual(s_svg, fill.Blip.SvgImage);
        sink.AssertNone();
    }

    [TestMethod]
    public void Extension_MoreThanTheLimit_AreDropped()
    {
        string list = "<a:extLst>" + Extension("{11111111-2222-3333-4444-555555555555}", string.Empty) + Extension(UseLocalDpiUri, "<a14:useLocalDpi val=\"0\"/>") + "</a:extLst>";
        using var h = new Harness(Blip(content: list), limits: ResourceLimits.Server with { MaxExtensionsPerList = 1 });
        FillReadResult result = h.ReadFill();
        Assert.IsNull(((PictureFill)result.Fill!).Blip.UseLocalDpi);
        Assert.AreEqual(1, result.Details.Blip!.Extensions.Length);
    }

    [TestMethod]
    public void PresentationBlipFill_IsReadAsTheSamePictureFill()
    {
        using var h = new Harness("<p:pic><p:blipFill rotWithShape=\"1\"><a:blip r:embed=\"rId1\"/><a:stretch><a:fillRect/></a:stretch></p:blipFill></p:pic>");
        FillReadResult result = h.ReadBlipFill();
        Assert.AreEqual(new PictureFill(new Blip(s_png), mode: new StretchMode(RelativeRect.None), rotateWithShape: true), result.Fill);
        Assert.AreEqual("EndElement:blipFill", h.Position());
    }

    [TestMethod]
    public void Strict_ReadsTheSameRecords()
    {
        using var h = new Harness(
            "<a:blipFill><a:blip r:embed=\"rId1\"/><a:tile sx=\"50%\" sy=\"50%\"/></a:blipFill>",
            ConformanceClass.Strict);
        FillReadResult result = h.ReadFill();
        var fill = (PictureFill)result.Fill!;
        Assert.AreEqual(s_png, fill.Blip.Image);
        Assert.AreEqual(new TileMode(Length.Zero, Length.Zero, new Ratio(50_000), new Ratio(50_000), TileFlip.None, RectAlignment.TopLeft), fill.Mode);
    }

    [TestMethod]
    public void Details_OfAFillThatTheRecordsHoldCompletely_AreTheEmptyInstance()
    {
        using var h = new Harness("<a:solidFill>" + Red + "</a:solidFill>");
        Assert.AreSame(FillReadDetails.Empty, h.ReadFill().Details);
    }
}
