// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formatting;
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
/// Tests of the fill writer (<see cref="FillWriter"/>, <see cref="BlipWriter"/>, T10.01.06). The golden XML is written out by hand from the content models of ECMA-376 Part 1
/// section 20.1.8 (child order, attribute order and schema defaults) and the units of spec 10 section 3.2; the identity tests read every fixture of the reader tests, write
/// it, read the output again and compare the records and the details, and check that a second write gives the same text.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-FMT-001")]
[Requirement("SR-FMT-003")]
[Requirement("SR-FMT-015")]
[Requirement("SR-FMT-038")]
[Requirement("SR-FMT-114")]
public sealed class FillWriterTests
{
    private const string SlidePart = "/ppt/slides/slide1.xml";
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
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

    private static readonly string[] s_officePrefixes = ["p", "a", "r", "a14", "asvg"];
    private static readonly string[] s_drawingPrefixes = ["p", "a"];

    // The fixtures of FillReaderTests that read to a fill (the reader tests of sections 5.1 to 5.4, one entry per distinct XML).
    private static readonly string[] s_fixtures =
    [
        "<a:noFill/>",
        "<a:grpFill/>",
        "<a:solidFill>" + Red + "</a:solidFill>",
        "<a:solidFill><a:schemeClr val=\"accent1\"><a:lumMod val=\"75000\"/></a:schemeClr></a:solidFill>",
        "<a:solidFill><a:scrgbClr r=\"100000\" g=\"0\" b=\"0\"/></a:solidFill>",
        "<a:solidFill><a:hslClr hue=\"0\" sat=\"100000\" lum=\"50000\"/></a:solidFill>",
        "<a:solidFill><a:sysClr val=\"windowText\" lastClr=\"000000\"/></a:solidFill>",
        "<a:solidFill><a:prstClr val=\"red\"/></a:solidFill>",
        "<a:solidFill><a:schemeClr val=\"tx1\"/></a:solidFill>",
        "<a:solidFill>" + Red + Blue + "</a:solidFill>",
        "<a:gradFill/>",
        "<a:gradFill flip=\"none\"/>",
        "<a:gradFill flip=\"x\"/>",
        "<a:gradFill flip=\"y\"/>",
        "<a:gradFill flip=\"xy\"/>",
        "<a:gradFill flip=\"diagonal\"/>",
        "<a:gradFill rotWithShape=\"1\"/>",
        "<a:gradFill rotWithShape=\"0\"/>",
        "<a:gradFill><a:gsLst><a:gs pos=\"100000\">" + Red + "</a:gs><a:gs pos=\"0\">" + Blue + "</a:gs><a:gs pos=\"35000\">" + Red + "</a:gs></a:gsLst></a:gradFill>",
        "<a:gradFill><a:gsLst><a:gs pos=\"50%\">" + Red + "</a:gs></a:gsLst></a:gradFill>",
        "<a:gradFill><a:gsLst><a:gs pos=\"0\">" + Red + "</a:gs><a:gs pos=\"100000\">" + Blue + Red + "</a:gs></a:gsLst></a:gradFill>",
        "<a:gradFill><a:lin ang=\"5400000\" scaled=\"0\"/></a:gradFill>",
        "<a:gradFill><a:lin ang=\"0\" scaled=\"1\"/></a:gradFill>",
        "<a:gradFill><a:lin ang=\"21599999\"/></a:gradFill>",
        "<a:gradFill><a:lin/></a:gradFill>",
        "<a:gradFill><a:path path=\"circle\"><a:fillToRect l=\"50000\" t=\"40000\" r=\"30000\" b=\"20000\"/></a:path></a:gradFill>",
        "<a:gradFill><a:path path=\"rect\"><a:fillToRect/></a:path></a:gradFill>",
        "<a:gradFill><a:path path=\"shape\"/></a:gradFill>",
        "<a:gradFill><a:path path=\"oval\"/></a:gradFill>",
        "<a:gradFill><a:path/></a:gradFill>",
        "<a:gradFill><a:tileRect l=\"-100000\" b=\"-100000\"/></a:gradFill>",
        "<a:gradFill><a:tileRect/></a:gradFill>",
        "<a:gradFill flip=\"x\" rotWithShape=\"1\"><a:gsLst><a:gs pos=\"0\">" + Red + "</a:gs><a:gs pos=\"100000\">" + Blue + "</a:gs></a:gsLst>"
            + "<a:path path=\"rect\"><a:fillToRect r=\"100000\" b=\"100000\"/></a:path><a:tileRect r=\"-100000\" b=\"-100000\"/></a:gradFill>",
        "<a:gradFill><a:lin ang=\"0\"/><a:path path=\"circle\"/><a:tileRect/><a:tileRect l=\"1\"/><a:bogus/></a:gradFill>",
        "<a:pattFill prst=\"pct5\"/>",
        "<a:pattFill prst=\"zigZag\"/>",
        "<a:pattFill prst=\"pct55\"/>",
        "<a:pattFill/>",
        "<a:pattFill prst=\"dkDnDiag\"><a:fgClr>" + Red + "</a:fgClr><a:bgClr>" + Blue + "</a:bgClr></a:pattFill>",
        "<a:pattFill prst=\"cross\"><a:bgClr>" + Blue + "</a:bgClr><a:fgClr>" + Red + "</a:fgClr></a:pattFill>",
        "<a:blipFill/>",
        "<a:blipFill dpi=\"96\"/>",
        "<a:blipFill dpi=\"0\"/>",
        "<a:blipFill rotWithShape=\"1\"/>",
        "<a:blipFill rotWithShape=\"0\"/>",
        "<a:blipFill><a:blip r:embed=\"rId1\"/></a:blipFill>",
        "<a:blipFill><a:blip r:link=\"rId4\"/></a:blipFill>",
        "<a:blipFill><a:blip r:embed=\"rId1\" r:link=\"rId4\"/></a:blipFill>",
        "<a:blipFill><a:blip r:embed=\"\"/></a:blipFill>",
        "<a:blipFill><a:blip r:embed=\"rId1\" cstate=\"none\"/></a:blipFill>",
        "<a:blipFill><a:blip r:embed=\"rId1\" cstate=\"email\"/></a:blipFill>",
        "<a:blipFill><a:blip r:embed=\"rId1\" cstate=\"screen\"/></a:blipFill>",
        "<a:blipFill><a:blip r:embed=\"rId1\" cstate=\"print\"/></a:blipFill>",
        "<a:blipFill><a:blip r:embed=\"rId1\" cstate=\"hqprint\"/></a:blipFill>",
        "<a:blipFill><a:blip r:embed=\"rId1\" cstate=\"best\"/></a:blipFill>",
        "<a:blipFill><a:srcRect l=\"10000\" t=\"-5000\" r=\"20000\"/></a:blipFill>",
        "<a:blipFill><a:srcRect/></a:blipFill>",
        "<a:blipFill><a:stretch><a:fillRect/></a:stretch></a:blipFill>",
        "<a:blipFill><a:stretch/></a:blipFill>",
        "<a:blipFill><a:stretch><a:fillRect l=\"-10000\" t=\"5000\" b=\"25000\"/></a:stretch></a:blipFill>",
        "<a:blipFill><a:tile tx=\"12700\" ty=\"-25400\" sx=\"50000\" sy=\"200000\" flip=\"xy\" algn=\"ctr\"/></a:blipFill>",
        "<a:blipFill><a:tile tx=\"0\" ty=\"0\" sx=\"100000\" sy=\"100000\" flip=\"none\" algn=\"tl\"/></a:blipFill>",
        "<a:blipFill><a:tile/></a:blipFill>",
        "<a:blipFill><a:tile tx=\"1in\"/></a:blipFill>",
        "<a:blipFill><a:tile algn=\"br\"/></a:blipFill>",
        "<a:blipFill><a:tile flip=\"z\" algn=\"middle\"/></a:blipFill>",
        "<a:blipFill><a:blip r:embed=\"rId1\"/><a:srcRect/></a:blipFill>",
        "<a:blipFill><a:tile/><a:stretch/></a:blipFill>",
        "<a:blipFill dpi=\"150\" rotWithShape=\"1\"><a:blip r:embed=\"rId1\" cstate=\"print\"/><a:srcRect l=\"1000\" t=\"2000\" r=\"3000\" b=\"4000\"/><a:stretch><a:fillRect/></a:stretch></a:blipFill>",
        "<a:blipFill><a:blip r:embed=\"rId1\"><a:grayscl/><a:lum bright=\"10000\" contrast=\"-5000\"/></a:blip></a:blipFill>",
        "<a:blipFill><a:blip r:embed=\"rId1\"><a:extLst><a:ext uri=\"" + UseLocalDpiUri + "\"><a14:useLocalDpi val=\"0\"/></a:ext></a:extLst></a:blip></a:blipFill>",
        "<a:blipFill><a:blip r:embed=\"rId1\"><a:extLst><a:ext uri=\"" + UseLocalDpiUri + "\"><a14:useLocalDpi/></a:ext></a:extLst></a:blip></a:blipFill>",
        "<a:blipFill><a:blip r:embed=\"rId1\"><a:extLst><a:ext uri=\"" + SvgUri + "\"><asvg:svgBlip r:embed=\"rId2\"/></a:ext></a:extLst></a:blip></a:blipFill>",
        "<a:blipFill><a:blip r:embed=\"rId1\"><a:extLst><a:ext uri=\"" + ImagePropertiesUri + "\"><a14:imgProps><a14:imgLayer r:embed=\"rId3\"><a14:imgEffect>"
            + "<a14:saturation sat=\"200000\"/></a14:imgEffect></a14:imgLayer></a14:imgProps></a:ext></a:extLst></a:blip></a:blipFill>",
        "<a:blipFill><a:blip r:embed=\"rId1\"><a:extLst><a:ext uri=\"" + SvgUri + "\"><asvg:svgBlip r:embed=\"rId97\"/></a:ext></a:extLst></a:blip></a:blipFill>",
        "<a:blipFill><a:blip r:embed=\"rId1\"><a:extLst><a:ext uri=\"{11111111-2222-3333-4444-555555555555}\"><x:thing xmlns:x=\"urn:example\" v=\"1\"/></a:ext>"
            + "<a:ext uri=\"" + UseLocalDpiUri + "\"><a14:useLocalDpi val=\"0\"/></a:ext><a:ext uri=\"{66666666-2222-3333-4444-555555555555}\"/>"
            + "<a:ext uri=\"" + SvgUri + "\"><asvg:svgBlip r:embed=\"rId2\"/></a:ext></a:extLst></a:blip></a:blipFill>",
        "<a:blipFill><a:blip r:embed=\"rId1\"><a:extLst><a:ext uri=\"28a0092b-c50c-407e-a947-70e740481c1c\"><a14:useLocalDpi val=\"0\"/></a:ext></a:extLst></a:blip></a:blipFill>",
        "<a:blipFill><a:blip r:embed=\"rId1\"><a:extLst><a:ext uri=\"" + UseLocalDpiUri + "\"><a14:useLocalDpi val=\"0\"/></a:ext>"
            + "<a:ext uri=\"" + UseLocalDpiUri + "\"><a14:useLocalDpi val=\"1\"/></a:ext></a:extLst></a:blip></a:blipFill>",
    ];

    // ---- helpers ----------------------------------------------------------------------------------------------------------------------

    private static ImageReference Image(string partName, string contentType, string content)
    {
        return new ImageReference(BlobId.Compute(Encoding.UTF8.GetBytes(content)), contentType, partName);
    }

    private static RelativeRect Rect(int left, int top, int right, int bottom)
    {
        return new RelativeRect(new Ratio(left), new Ratio(top), new Ratio(right), new Ratio(bottom));
    }

    // The relationships of the part that the reader fixtures are read from (as in FillReaderTests).
    private static RelationshipCollection ReadRelationships()
    {
        var relationships = new RelationshipCollection(PartName.Parse(SlidePart));
        _ = relationships.Add(ImageType, "../media/image1.png", TargetMode.Internal, "rId1");
        _ = relationships.Add(ImageType, "../media/image2.svg", TargetMode.Internal, "rId2");
        _ = relationships.Add(HdPhotoType, "../media/hdphoto1.wdp", TargetMode.Internal, "rId3");
        _ = relationships.Add(ImageType, "https://example.com/linked.png", TargetMode.External, "rId4");
        _ = relationships.Add(ImageType, "../media/missing.png", TargetMode.Internal, "rId5");
        return relationships;
    }

    private static RelationshipBlipHost ReadHost(RelationshipCollection relationships)
    {
        var images = new Dictionary<string, ImageReference>(StringComparer.Ordinal)
        {
            [s_png.PartName!] = s_png,
            [s_svg.PartName!] = s_svg,
            [s_hdPhoto.PartName!] = s_hdPhoto,
        };

        return new RelationshipBlipHost(relationships, part => images.TryGetValue(part.Value, out ImageReference image) ? image : null);
    }

    // The write host of a new part: each image goes to the part name its handle carries.
    private static RelationshipBlipWriteHost WriteHost(RelationshipCollection relationships)
    {
        return new RelationshipBlipWriteHost(relationships, static image => image.PartName is { } name ? PartName.Parse(name) : null);
    }

    // Reads the first fill choice (or, with picture set, the first blipFill element in any namespace) of <p:root ...>INNER</p:root>.
    private static FillReadResult Read(string inner, IBlipReadHost host, bool picture = false)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        var context = new PptxReadContext(scope);
        string xml = "<p:root xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\" xmlns:r=\"" + R + "\" xmlns:c=\"" + C + "\" xmlns:a14=\"" + A14 + "\" xmlns:asvg=\"" + Asvg + "\">"
            + inner + "</p:root>";
        using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), SlidePart, ownsStream: true);
        while (reader.Read())
        {
            if (picture ? reader.NodeType == System.Xml.XmlNodeType.Element && reader.LocalName == "blipFill" : FillReader.IsFillChoice(reader))
            {
                return picture ? BlipReader.ReadBlipFill(context, reader, host) : FillReader.Read(context, reader, host);
            }
        }

        Assert.Fail("The fixture has no fill.");
        return default;
    }

    // Writes <p:root ...>BODY</p:root> and returns what is inside the root. The root declares p, a and r, and a14 and asvg when office is set.
    private static string Write(
        Action<PptxXmlWriter> body,
        bool office = false,
        OoxmlConformance conformance = OoxmlConformance.Transitional,
        RecordingDiagnosticsSink? sink = null)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink ?? new RecordingDiagnosticsSink()));
        using var stream = new MemoryStream();
        using (var writer = new PptxXmlWriter(stream, scope, SlidePart, conformance))
        {
            var namespaces = new NamespaceOrder("p", P);
            _ = namespaces.UseKnown("a");
            _ = namespaces.UseKnown("r");
            if (office)
            {
                _ = namespaces.UseKnown("a14");
                _ = namespaces.UseKnown("asvg");
            }

            writer.StartRoot("root", namespaces);
            body(writer);
            writer.EndElement();
            writer.Complete();
        }

        string text = Encoding.UTF8.GetString(stream.ToArray());
        int start = text.IndexOf("<p:root", StringComparison.Ordinal);
        int open = text.IndexOf('>', start);
        if (text[open - 1] == '/')
        {
            return string.Empty;
        }

        int close = text.LastIndexOf("</p:root>", StringComparison.Ordinal);
        return text.Substring(open + 1, close - open - 1);
    }

    private static string WriteFill(Fill? fill, RelationshipCollection? relationships = null, FillReadDetails? details = null, bool office = false)
    {
        RelationshipBlipWriteHost host = WriteHost(relationships ?? new RelationshipCollection(PartName.Parse(SlidePart)));
        return Write(writer => FillWriter.Write(writer, fill, host, details), office);
    }

    private static GradientStop Stop(int position, ColorSpec color)
    {
        return new GradientStop(new Ratio(position), color);
    }

    // ---- 5.1 fill choice ----------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Null_WritesNothing_AndReturnsFalse()
    {
        bool written = true;
        string xml = Write(writer => written = FillWriter.Write(writer, null, WriteHost(new RelationshipCollection())));
        Assert.IsFalse(written);
        Assert.AreEqual(string.Empty, xml);
    }

    [TestMethod]
    public void Choice_WritesEachRecordAsItsElement()
    {
        Assert.AreEqual("<a:noFill />", WriteFill(Fill.None));
        Assert.AreEqual("<a:grpFill />", WriteFill(Fill.Group));
        Assert.AreEqual("<a:solidFill><a:srgbClr val=\"FF0000\" /></a:solidFill>", WriteFill(Fill.Solid(s_red)));
        Assert.AreEqual("<a:gradFill />", WriteFill(new GradientFill([], null, null, TileFlip.None, null)));
        Assert.AreEqual("<a:pattFill />", WriteFill(new PatternFill(null, null, null)));
        Assert.AreEqual("<a:blipFill />", WriteFill(new PictureFill(new Blip())));
    }

    [TestMethod]
    [DataRow(typeof(NoFill), "noFill")]
    [DataRow(typeof(GroupFill), "grpFill")]
    [DataRow(typeof(SolidFill), "solidFill")]
    [DataRow(typeof(GradientFill), "gradFill")]
    [DataRow(typeof(PatternFill), "pattFill")]
    [DataRow(typeof(PictureFill), "blipFill")]
    public void GetElementName_NamesTheElementOfEachRecord(Type type, string expected)
    {
        Fill fill = type.Name switch
        {
            nameof(NoFill) => Fill.None,
            nameof(GroupFill) => Fill.Group,
            nameof(SolidFill) => Fill.Solid(s_red),
            nameof(GradientFill) => new GradientFill([], null, null, TileFlip.None, null),
            nameof(PatternFill) => new PatternFill(null, null, null),
            _ => new PictureFill(new Blip()),
        };
        Assert.AreEqual(expected, FillWriter.GetElementName(fill));
    }

    [TestMethod]
    public void Solid_WritesTheColorWithItsTransforms()
    {
        ColorSpec color = ColorSpec.FromScheme(SchemeColor.Accent1).WithTransforms([ColorTransform.LuminanceModulation(new Ratio(75_000))]);
        Assert.AreEqual(
            "<a:solidFill><a:schemeClr val=\"accent1\"><a:lumMod val=\"75000\" /></a:schemeClr></a:solidFill>",
            WriteFill(Fill.Solid(color)));
    }

    [TestMethod]
    public void Container_TheFillGoesWhereTheContainerWritesIt()
    {
        // p:spPr: xfrm and geometry come before the fill, a:ln after it (ECMA-376 Part 1, CT_ShapeProperties).
        RelationshipBlipWriteHost host = WriteHost(new RelationshipCollection());
        string xml = Write(writer =>
        {
            writer.StartElement("p", "spPr");
            writer.StartElement("a", "prstGeom");
            writer.WriteAttribute("prst", "rect");
            writer.EndElement();
            _ = FillWriter.Write(writer, Fill.Solid(s_red), host);
            writer.StartElement("a", "ln");
            _ = FillWriter.Write(writer, Fill.None, host);
            writer.EndElement();
            writer.EndElement();
        });
        Assert.AreEqual(
            "<p:spPr><a:prstGeom prst=\"rect\" /><a:solidFill><a:srgbClr val=\"FF0000\" /></a:solidFill><a:ln><a:noFill /></a:ln></p:spPr>",
            xml);
    }

    [TestMethod]
    public void Prefix_IsTheOneTheCallerGives()
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        using var stream = new MemoryStream();
        using (var writer = new PptxXmlWriter(stream, scope, SlidePart))
        {
            writer.StartRoot("root", new NamespaceOrder("d", A));
            _ = FillWriter.Write(writer, Fill.Solid(s_red), WriteHost(new RelationshipCollection()), prefix: "d");
            writer.EndElement();
            writer.Complete();
        }

        StringAssert.Contains(Encoding.UTF8.GetString(stream.ToArray()), "<d:solidFill><d:srgbClr val=\"FF0000\" /></d:solidFill>");
    }

    // ---- 5.2 gradient fill --------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Gradient_Linear_WritesStopsThenShading()
    {
        GradientFill fill = Fill.LinearGradient(new Angle(5_400_000), Stop(0, s_red), Stop(100_000, s_blue));
        Assert.AreEqual(
            "<a:gradFill><a:gsLst><a:gs pos=\"0\"><a:srgbClr val=\"FF0000\" /></a:gs><a:gs pos=\"100000\"><a:srgbClr val=\"0000FF\" /></a:gs></a:gsLst>"
            + "<a:lin ang=\"5400000\" /></a:gradFill>",
            WriteFill(fill));
    }

    [TestMethod]
    public void Gradient_NewLinearAtZeroDegrees_WritesTheAngle()
    {
        // lin@ang has no schema default; a fill that was not read writes it, as Office does.
        GradientFill fill = Fill.LinearGradient(Angle.Zero, Stop(0, s_red), Stop(100_000, s_blue));
        StringAssert.Contains(WriteFill(fill), "<a:lin ang=\"0\" />");
    }

    [TestMethod]
    public void Gradient_ReadLinearWithoutAngle_StaysWithoutAngle_AndOneWithAngleKeepsIt()
    {
        RelationshipBlipHost host = ReadHost(ReadRelationships());
        FillReadResult without = Read("<a:gradFill><a:lin/></a:gradFill>", host);
        Assert.AreEqual("<a:gradFill><a:lin /></a:gradFill>", WriteFill(without.Fill, details: without.Details));
        FillReadResult with = Read("<a:gradFill><a:lin ang=\"0\"/></a:gradFill>", host);
        Assert.AreEqual("<a:gradFill><a:lin ang=\"0\" /></a:gradFill>", WriteFill(with.Fill, details: with.Details));
    }

    [TestMethod]
    public void Gradient_FullPath_WritesAttributesAndChildrenInSchemaOrder()
    {
        var fill = new GradientFill(
            [Stop(0, s_red), Stop(100_000, s_blue)],
            new PathShading(PathShadeKind.Rectangle, Rect(0, 0, 100_000, 100_000)),
            Rect(0, 0, -100_000, -100_000),
            TileFlip.X,
            true);
        Assert.AreEqual(
            "<a:gradFill flip=\"x\" rotWithShape=\"1\"><a:gsLst><a:gs pos=\"0\"><a:srgbClr val=\"FF0000\" /></a:gs><a:gs pos=\"100000\"><a:srgbClr val=\"0000FF\" /></a:gs></a:gsLst>"
            + "<a:path path=\"rect\"><a:fillToRect r=\"100000\" b=\"100000\" /></a:path><a:tileRect r=\"-100000\" b=\"-100000\" /></a:gradFill>",
            WriteFill(fill));
    }

    [TestMethod]
    [DataRow(PathShadeKind.Circle, "circle")]
    [DataRow(PathShadeKind.Rectangle, "rect")]
    [DataRow(PathShadeKind.Shape, "shape")]
    public void Gradient_PathKind_WritesItsToken(PathShadeKind kind, string token)
    {
        var fill = new GradientFill([], new PathShading(kind, null), null, TileFlip.None, null);
        Assert.AreEqual("<a:gradFill><a:path path=\"" + token + "\" /></a:gradFill>", WriteFill(fill));
    }

    [TestMethod]
    [DataRow(TileFlip.None, "<a:gradFill />")]
    [DataRow(TileFlip.X, "<a:gradFill flip=\"x\" />")]
    [DataRow(TileFlip.Y, "<a:gradFill flip=\"y\" />")]
    [DataRow(TileFlip.XY, "<a:gradFill flip=\"xy\" />")]
    public void Gradient_Flip_IsLeftOutAtItsDefault(TileFlip flip, string expected)
    {
        Assert.AreEqual(expected, WriteFill(new GradientFill([], null, null, flip, null)));
    }

    [TestMethod]
    public void Gradient_DeclaredDefaultFlipAndUnknownToken_AreWrittenBack()
    {
        RelationshipBlipHost host = ReadHost(ReadRelationships());
        FillReadResult none = Read("<a:gradFill flip=\"none\"/>", host);
        Assert.AreEqual("<a:gradFill flip=\"none\" />", WriteFill(none.Fill, details: none.Details));
        FillReadResult unknown = Read("<a:gradFill flip=\"diagonal\"/>", host);
        Assert.AreEqual("<a:gradFill flip=\"diagonal\" />", WriteFill(unknown.Fill, details: unknown.Details));

        // Once the record holds a flip, the token that it was read from is stale.
        Assert.AreEqual("<a:gradFill flip=\"y\" />", WriteFill(((GradientFill)unknown.Fill!) with { Flip = TileFlip.Y }, details: unknown.Details));
    }

    [TestMethod]
    public void Gradient_StopPositions_AreWrittenInTheFormOfTheConformanceClass()
    {
        GradientFill fill = Fill.LinearGradient(new Angle(2_700_000), Stop(25_000, s_red), Stop(100_000, s_blue));
        string xml = Write(writer => FillWriter.Write(writer, fill, WriteHost(new RelationshipCollection())), conformance: OoxmlConformance.Strict);
        StringAssert.Contains(xml, "<a:gs pos=\"25%\">");
        StringAssert.Contains(xml, "<a:gs pos=\"100%\">");
        StringAssert.Contains(xml, "<a:lin ang=\"2700000\" />");
    }

    [TestMethod]
    public void Gradient_PreservedElements_GoBackIntoTheirElements()
    {
        RelationshipBlipHost host = ReadHost(ReadRelationships());
        FillReadResult result = Read("<a:gradFill><a:gsLst><a:gs pos=\"0\">" + Red + "</a:gs><a:gs pos=\"100000\">" + Blue + Red + "</a:gs></a:gsLst><a:bogus/></a:gradFill>", host);
        string xml = WriteFill(result.Fill, details: result.Details);
        StringAssert.Contains(xml, "<a:gs pos=\"100000\"><a:srgbClr val=\"0000FF\" /><a:srgbClr val=\"FF0000\"");
        StringAssert.EndsWith(xml, "</a:gsLst><a:bogus xmlns:a=\"" + A + "\" /></a:gradFill>");
    }

    [TestMethod]
    public void Gradient_StaleDetailsOfAnotherStop_AreLeftOut()
    {
        RelationshipBlipHost host = ReadHost(ReadRelationships());
        FillReadResult result = Read("<a:gradFill><a:gsLst><a:gs pos=\"0\">" + Red + "</a:gs><a:gs pos=\"100000\">" + Blue + Red + "</a:gs></a:gsLst></a:gradFill>", host);
        GradientFill oneStop = (GradientFill)result.Fill! with { Stops = [Stop(0, s_red)] };
        Assert.AreEqual(
            "<a:gradFill><a:gsLst><a:gs pos=\"0\"><a:srgbClr val=\"FF0000\" /></a:gs></a:gsLst></a:gradFill>",
            WriteFill(oneStop, details: result.Details));
    }

    // ---- 5.3 pattern fill ---------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Pattern_WritesPresetThenForegroundThenBackground()
    {
        Assert.AreEqual(
            "<a:pattFill prst=\"dkDnDiag\"><a:fgClr><a:srgbClr val=\"FF0000\" /></a:fgClr><a:bgClr><a:srgbClr val=\"0000FF\" /></a:bgClr></a:pattFill>",
            WriteFill(Fill.Pattern(PresetPattern.DarkDownwardDiagonal, s_red, s_blue)));
    }

    [TestMethod]
    public void Pattern_UnknownPreset_WritesTheRawToken()
    {
        Assert.AreEqual("<a:pattFill prst=\"pct55\" />", WriteFill(new PatternFill(PresetPattern.Unknown, null, null, "pct55")));
        Assert.AreEqual("<a:pattFill />", WriteFill(new PatternFill(PresetPattern.Unknown, null, null)));
    }

    [TestMethod]
    public void Pattern_OnlyBackground_WritesOnlyBgClr()
    {
        Assert.AreEqual("<a:pattFill prst=\"cross\"><a:bgClr><a:srgbClr val=\"0000FF\" /></a:bgClr></a:pattFill>", WriteFill(new PatternFill(PresetPattern.Cross, null, s_blue)));
    }

    // ---- 5.4 picture fill ---------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Picture_NewImage_UsesEmbedAndCreatesTheRelationship()
    {
        var relationships = new RelationshipCollection(PartName.Parse(SlidePart));
        string xml = WriteFill(Fill.Picture(s_png, new StretchMode(RelativeRect.None)), relationships);
        Assert.AreEqual("<a:blipFill><a:blip r:embed=\"rId1\" /><a:stretch><a:fillRect /></a:stretch></a:blipFill>", xml);
        Relationship relationship = relationships.GetById("rId1")!;
        Assert.AreEqual(ImageType, relationship.Type);
        Assert.AreEqual(TargetMode.Internal, relationship.TargetMode);
        Assert.AreEqual("../media/image1.png", relationship.Target);
    }

    [TestMethod]
    public void Picture_LinkedOnly_KeepsLinkWithoutEmbed()
    {
        var relationships = new RelationshipCollection(PartName.Parse(SlidePart));
        string xml = WriteFill(new PictureFill(new Blip(link: new Uri("https://example.com/linked.png"))), relationships);
        Assert.AreEqual("<a:blipFill><a:blip r:link=\"rId1\" /></a:blipFill>", xml);
        Relationship relationship = relationships.GetById("rId1")!;
        Assert.AreEqual(ImageType, relationship.Type);
        Assert.AreEqual(TargetMode.External, relationship.TargetMode);
        Assert.AreEqual("https://example.com/linked.png", relationship.Target);
    }

    [TestMethod]
    public void Picture_EmbedAndLink_WritesBothInSchemaOrder()
    {
        string xml = WriteFill(new PictureFill(new Blip(s_png, new Uri("../linked.png", UriKind.Relative), BlipCompression.Print)));
        Assert.AreEqual("<a:blipFill><a:blip r:embed=\"rId1\" r:link=\"rId2\" cstate=\"print\" /></a:blipFill>", xml);
    }

    [TestMethod]
    public void Picture_TheSameImageTwice_SharesOneRelationship()
    {
        var relationships = new RelationshipCollection(PartName.Parse(SlidePart));
        RelationshipBlipWriteHost host = WriteHost(relationships);

        // A handle to the same bytes under another name is the same image (content-hash identity).
        ImageReference copy = s_png with { PartName = "/ppt/media/image1.png" };
        string xml = Write(writer =>
        {
            _ = FillWriter.Write(writer, Fill.Picture(s_png), host);
            _ = FillWriter.Write(writer, Fill.Picture(copy), host);
            _ = FillWriter.Write(writer, new PictureFill(new Blip(link: new Uri("https://example.com/a.png"))), host);
            _ = FillWriter.Write(writer, new PictureFill(new Blip(link: new Uri("https://example.com/a.png"))), host);
        });
        Assert.AreEqual(
            "<a:blipFill><a:blip r:embed=\"rId1\" /></a:blipFill><a:blipFill><a:blip r:embed=\"rId1\" /></a:blipFill>"
            + "<a:blipFill><a:blip r:link=\"rId2\" /></a:blipFill><a:blipFill><a:blip r:link=\"rId2\" /></a:blipFill>",
            xml);
        Assert.AreEqual(2, relationships.Count);
    }

    [TestMethod]
    public void Picture_ImageTheSaveDoesNotWrite_LeavesEmbedOut()
    {
        var host = new RelationshipBlipWriteHost(new RelationshipCollection(), static _ => null);
        string xml = Write(writer => FillWriter.Write(writer, Fill.Picture(s_png), host));
        Assert.AreEqual("<a:blipFill><a:blip /></a:blipFill>", xml);
    }

    [TestMethod]
    public void Picture_AttributesAndChildren_AreInSchemaOrder()
    {
        var fill = new PictureFill(
            new Blip(s_png, compression: BlipCompression.HighQualityPrint),
            Rect(1_000, 2_000, 3_000, 4_000),
            new StretchMode(Rect(-10_000, 0, 0, 25_000)),
            150,
            false);
        Assert.AreEqual(
            "<a:blipFill dpi=\"150\" rotWithShape=\"0\"><a:blip r:embed=\"rId1\" cstate=\"hqprint\" /><a:srcRect l=\"1000\" t=\"2000\" r=\"3000\" b=\"4000\" />"
            + "<a:stretch><a:fillRect l=\"-10000\" b=\"25000\" /></a:stretch></a:blipFill>",
            WriteFill(fill));
    }

    [TestMethod]
    public void Picture_TileAtTheDefaults_IsAnEmptyElement()
    {
        Assert.AreEqual("<a:blipFill><a:tile /></a:blipFill>", WriteFill(new PictureFill(new Blip(), mode: TileMode.Default)));
    }

    [TestMethod]
    public void Picture_Tile_WritesEveryAttributeThatIsNotItsDefault()
    {
        var tile = new TileMode(new Length(12_700), new Length(-25_400), new Ratio(50_000), new Ratio(200_000), TileFlip.XY, RectAlignment.Center);
        Assert.AreEqual(
            "<a:blipFill><a:tile tx=\"12700\" ty=\"-25400\" sx=\"50000\" sy=\"200000\" flip=\"xy\" algn=\"ctr\" /></a:blipFill>",
            WriteFill(new PictureFill(new Blip(), mode: tile)));
    }

    [TestMethod]
    [DataRow(RectAlignment.Top, "t")]
    [DataRow(RectAlignment.TopRight, "tr")]
    [DataRow(RectAlignment.Left, "l")]
    [DataRow(RectAlignment.Center, "ctr")]
    [DataRow(RectAlignment.Right, "r")]
    [DataRow(RectAlignment.BottomLeft, "bl")]
    [DataRow(RectAlignment.Bottom, "b")]
    [DataRow(RectAlignment.BottomRight, "br")]
    public void Picture_TileAlignment_WritesEachToken(RectAlignment alignment, string token)
    {
        Assert.AreEqual(
            "<a:blipFill><a:tile algn=\"" + token + "\" /></a:blipFill>",
            WriteFill(new PictureFill(new Blip(), mode: TileMode.Default with { Alignment = alignment })));
    }

    [TestMethod]
    public void Picture_TileDeclaredDefaultsAndUnknownTokens_AreWrittenBack()
    {
        RelationshipBlipHost host = ReadHost(ReadRelationships());
        FillReadResult declared = Read("<a:blipFill><a:tile tx=\"0\" ty=\"0\" sx=\"100000\" sy=\"100000\" flip=\"none\" algn=\"tl\"/></a:blipFill>", host);
        Assert.AreEqual(
            "<a:blipFill><a:tile tx=\"0\" ty=\"0\" sx=\"100000\" sy=\"100000\" flip=\"none\" algn=\"tl\" /></a:blipFill>",
            WriteFill(declared.Fill, details: declared.Details));
        FillReadResult unknown = Read("<a:blipFill><a:tile flip=\"z\" algn=\"middle\"/></a:blipFill>", host);
        Assert.AreEqual("<a:blipFill><a:tile flip=\"z\" algn=\"middle\" /></a:blipFill>", WriteFill(unknown.Fill, details: unknown.Details));
        PictureFill changed = (PictureFill)unknown.Fill! with { Mode = TileMode.Default with { Alignment = RectAlignment.Bottom } };
        Assert.AreEqual("<a:blipFill><a:tile flip=\"z\" algn=\"b\" /></a:blipFill>", WriteFill(changed, details: unknown.Details));
    }

    [TestMethod]
    public void Picture_PresentationBlipFill_IsWrittenWithItsPrefix()
    {
        RelationshipBlipWriteHost host = WriteHost(new RelationshipCollection(PartName.Parse(SlidePart)));
        var fill = new PictureFill(new Blip(s_png), mode: new StretchMode(RelativeRect.None), rotateWithShape: true);
        string xml = Write(writer => BlipWriter.WriteBlipFill(writer, fill, host, elementPrefix: "p"));
        Assert.AreEqual("<p:blipFill rotWithShape=\"1\"><a:blip r:embed=\"rId1\" /><a:stretch><a:fillRect /></a:stretch></p:blipFill>", xml);
        FillReadResult back = Read(xml, ReadHost(ReadRelationships()), picture: true);
        Assert.AreEqual(fill, back.Fill);
    }

    [TestMethod]
    public void Picture_NewExtensions_AreWrittenInOfficeOrder_DeclaredLocallyWithoutTheRoot()
    {
        var relationships = new RelationshipCollection(PartName.Parse(SlidePart));
        var blip = new Blip(s_png, svgImage: s_svg, imageLayer: new ImageLayerInfo(s_hdPhoto), useLocalDpi: false);
        string xml = WriteFill(new PictureFill(blip), relationships);
        Assert.AreEqual(
            "<a:blipFill><a:blip r:embed=\"rId1\"><a:extLst>"
            + "<a:ext uri=\"" + ImagePropertiesUri + "\"><a14:imgProps xmlns:a14=\"" + A14 + "\"><a14:imgLayer r:embed=\"rId2\" /></a14:imgProps></a:ext>"
            + "<a:ext uri=\"" + UseLocalDpiUri + "\"><a14:useLocalDpi val=\"0\" xmlns:a14=\"" + A14 + "\" /></a:ext>"
            + "<a:ext uri=\"" + SvgUri + "\"><asvg:svgBlip r:embed=\"rId3\" xmlns:asvg=\"" + Asvg + "\" /></a:ext>"
            + "</a:extLst></a:blip></a:blipFill>",
            xml);
        Assert.AreEqual(HdPhotoType, relationships.GetById("rId2")!.Type);
        Assert.AreEqual(ImageType, relationships.GetById("rId3")!.Type);
    }

    [TestMethod]
    public void Picture_NewExtensions_UseTheRootDeclarations_WhenRegistered()
    {
        var fill = new PictureFill(new Blip(s_png, svgImage: s_svg, useLocalDpi: true));
        var namespaces = new NamespaceOrder("p", P);
        FillWriter.RegisterNamespaces(namespaces, fill);
        string[] prefixes = [.. namespaces.GetOrdered().Select(static pair => pair.Key)];
        CollectionAssert.AreEqual(s_officePrefixes, prefixes);

        string xml = WriteFill(fill, office: true);
        StringAssert.Contains(xml, "<a14:useLocalDpi val=\"1\" />");
        StringAssert.Contains(xml, "<asvg:svgBlip r:embed=\"rId2\" />");
    }

    [TestMethod]
    public void RegisterNamespaces_OfAFillWithoutImages_UsesOnlyDrawingMl()
    {
        var namespaces = new NamespaceOrder("p", P);
        FillWriter.RegisterNamespaces(namespaces, Fill.Solid(s_red));
        FillWriter.RegisterNamespaces(namespaces, null);
        FillWriter.RegisterNamespaces(namespaces, new PictureFill(new Blip()));
        string[] prefixes = [.. namespaces.GetOrdered().Select(static pair => pair.Key)];
        CollectionAssert.AreEqual(s_drawingPrefixes, prefixes);
    }

    [TestMethod]
    public void Picture_KeptImageLayer_GetsTheRelationshipOfThePartThatIsWritten()
    {
        const string Layer = "<a14:imgProps><a14:imgLayer r:embed=\"rId3\"><a14:imgEffect><a14:saturation sat=\"200000\"/></a14:imgEffect></a14:imgLayer></a14:imgProps>";
        FillReadResult read = Read(
            "<a:blipFill><a:blip r:embed=\"rId1\"><a:extLst><a:ext uri=\"" + ImagePropertiesUri + "\">" + Layer + "</a:ext></a:extLst></a:blip></a:blipFill>",
            ReadHost(ReadRelationships()));
        var relationships = new RelationshipCollection(PartName.Parse(SlidePart));
        string xml = WriteFill(read.Fill, relationships, read.Details);

        // The blip takes rId1 and the original image of the layer rId2, an HD Photo relationship; the identifier of the part that was read is gone.
        StringAssert.Contains(xml, "<a14:imgLayer r:embed=\"rId2\"");
        StringAssert.Contains(xml, "<a14:saturation sat=\"200000\" />");
        Assert.IsFalse(xml.Contains("rId3", StringComparison.Ordinal), xml);
        Relationship layer = relationships.GetById("rId2")!;
        Assert.AreEqual(HdPhotoType, layer.Type);
        Assert.AreEqual("../media/hdphoto1.wdp", layer.Target);
    }

    [TestMethod]
    public void Picture_ImageLayerThatTheModelDropped_IsLeftOut()
    {
        FillReadResult read = Read(
            "<a:blipFill><a:blip r:embed=\"rId1\"><a:extLst><a:ext uri=\"" + ImagePropertiesUri + "\"><a14:imgProps><a14:imgLayer r:embed=\"rId3\"/></a14:imgProps></a:ext>"
            + "<a:ext uri=\"" + UseLocalDpiUri + "\"><a14:useLocalDpi val=\"0\"/></a:ext></a:extLst></a:blip></a:blipFill>",
            ReadHost(ReadRelationships()));
        var picture = (PictureFill)read.Fill!;
        PictureFill discarded = picture with { Blip = picture.Blip with { ImageLayer = null } };
        string xml = WriteFill(discarded, details: read.Details);
        Assert.IsFalse(xml.Contains("imgProps", StringComparison.Ordinal), xml);
        StringAssert.Contains(xml, "useLocalDpi");
    }

    [TestMethod]
    public void Picture_LayerRewrite_OfXmlThatCannotStandAlone_GivesNull()
    {
        Assert.IsNull(BlipWriter.RewriteLayerEmbed("<a14:imgProps><a14:imgLayer r:embed=\"rId3\"/></a14:imgProps>", "rId1"));
        string? rewritten = BlipWriter.RewriteLayerEmbed(
            "<a14:imgProps xmlns:a14=\"" + A14 + "\"><a14:imgLayer xmlns:r=\"" + R + "\" r:embed=\"rId3\"/></a14:imgProps>", null);
        Assert.AreEqual("<a14:imgProps xmlns:a14=\"" + A14 + "\"><a14:imgLayer xmlns:r=\"" + R + "\" /></a14:imgProps>", rewritten);
    }

    [TestMethod]
    public void Picture_DanglingIdentifier_IsKeptOnlyWhenNoNewRelationshipCanTakeIt()
    {
        RelationshipBlipHost readHost = ReadHost(ReadRelationships());
        FillReadResult dangling = Read("<a:blipFill><a:blip r:embed=\"rId99\"/></a:blipFill>", readHost);

        // A new part has no rId99, which a later relationship could take: the attribute is left out.
        Assert.AreEqual("<a:blipFill><a:blip /></a:blipFill>", WriteFill(dangling.Fill, details: dangling.Details));

        // A part that keeps the relationship (with a missing target) writes the identifier back.
        var kept = new RelationshipCollection(PartName.Parse(SlidePart));
        _ = kept.Add(ImageType, "../media/gone.png", TargetMode.Internal, "rId99");
        Assert.AreEqual("<a:blipFill><a:blip r:embed=\"rId99\" /></a:blipFill>", WriteFill(dangling.Fill, kept, dangling.Details));

        // An empty identifier cannot be taken and is written back.
        FillReadResult empty = Read("<a:blipFill><a:blip r:embed=\"\"/></a:blipFill>", readHost);
        Assert.AreEqual("<a:blipFill><a:blip r:embed=\"\" /></a:blipFill>", WriteFill(empty.Fill, details: empty.Details));

        // Once the blip has an image, the identifier that led nowhere is stale.
        var picture = (PictureFill)dangling.Fill!;
        Assert.AreEqual("<a:blipFill><a:blip r:embed=\"rId1\" /></a:blipFill>", WriteFill(picture with { Blip = new Blip(s_png) }, details: dangling.Details));
    }

    [TestMethod]
    public void Picture_KeptChildrenAndUnknownExtensions_AreWrittenInFileOrder()
    {
        const string Unknown = "<a:ext uri=\"{11111111-2222-3333-4444-555555555555}\"><x:thing xmlns:x=\"urn:example\" v=\"1\"/></a:ext>";
        FillReadResult read = Read(
            "<a:blipFill><a:blip r:embed=\"rId1\" cstate=\"best\"><a:grayscl/><a:extLst>" + Unknown + "<a:ext uri=\"" + UseLocalDpiUri + "\"><a14:useLocalDpi val=\"0\"/></a:ext>"
            + "</a:extLst></a:blip></a:blipFill>",
            ReadHost(ReadRelationships()));
        string xml = WriteFill(read.Fill, details: read.Details);
        int effect = xml.IndexOf("grayscl", StringComparison.Ordinal);
        int unknown = xml.IndexOf("urn:example", StringComparison.Ordinal);
        int localDpi = xml.IndexOf("useLocalDpi", StringComparison.Ordinal);
        Assert.IsTrue(effect > 0 && effect < unknown && unknown < localDpi, xml);
        StringAssert.StartsWith(xml, "<a:blipFill><a:blip r:embed=\"rId1\" cstate=\"best\">");
    }

    [TestMethod]
    public void Strict_WritesPercentStrings()
    {
        var fill = new PictureFill(new Blip(), Rect(10_000, 0, 0, 0), TileMode.Default with { ScaleX = new Ratio(50_000) });
        string xml = Write(writer => FillWriter.Write(writer, fill, WriteHost(new RelationshipCollection())), conformance: OoxmlConformance.Strict);
        Assert.AreEqual("<a:blipFill><a:srcRect l=\"10%\" /><a:tile sx=\"50%\" /></a:blipFill>", xml);
    }

    [TestMethod]
    public void Write_ReportsNothing()
    {
        var sink = new RecordingDiagnosticsSink();
        RelationshipBlipWriteHost host = WriteHost(new RelationshipCollection(PartName.Parse(SlidePart)));
        _ = Write(
            writer =>
            {
                _ = FillWriter.Write(writer, Fill.LinearGradient(new Angle(5_400_000), Stop(0, s_red), Stop(100_000, s_blue)), host);
                _ = FillWriter.Write(writer, new PictureFill(new Blip(s_png, svgImage: s_svg), mode: TileMode.Default), host);
            },
            sink: sink);
        sink.AssertNone();
    }

    // ---- read-write-read identity ---------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Identity_EveryReaderFixture_ReadsBackAsTheSameRecordAndDetails()
    {
        foreach (string fixture in s_fixtures)
        {
            FillReadResult first = Read(fixture, ReadHost(ReadRelationships()));
            Assert.IsNotNull(first.Fill, fixture);

            // A new part: every relationship is created there.
            var relationships = new RelationshipCollection(PartName.Parse(SlidePart));
            string written = WriteFill(first.Fill, relationships, first.Details);
            FillReadResult second = Read(written, ReadHost(relationships));

            Assert.AreEqual(first.Fill, second.Fill, fixture + " -> " + written);
            AssertSameDetails(first.Details, second.Details, fixture + " -> " + written);

            // Writing what was read back gives the same text again.
            var again = new RelationshipCollection(PartName.Parse(SlidePart));
            Assert.AreEqual(written, WriteFill(second.Fill, again, second.Details), fixture);
        }
    }

    [TestMethod]
    public void Identity_InTheReadPart_KeepsTheIdentifiersAsRead()
    {
        // A part saved with its own relationships: the writer finds the relationships that the blip used and writes the same identifiers.
        const string Fixture = "<a:blipFill><a:blip r:embed=\"rId1\" r:link=\"rId4\"><a:extLst><a:ext uri=\"" + SvgUri + "\"><asvg:svgBlip r:embed=\"rId2\"/></a:ext></a:extLst></a:blip></a:blipFill>";
        RelationshipCollection relationships = ReadRelationships();
        FillReadResult read = Read(Fixture, ReadHost(relationships));
        string xml = WriteFill(read.Fill, relationships, read.Details);
        StringAssert.StartsWith(xml, "<a:blipFill><a:blip r:embed=\"rId1\" r:link=\"rId4\">");
        StringAssert.Contains(xml, "<asvg:svgBlip r:embed=\"rId2\"");
        Assert.AreEqual(5, relationships.Count);
    }

    [TestMethod]
    public void Identity_NewFills_ReadBackAsWritten()
    {
        Fill[] fills =
        [
            Fill.None,
            Fill.Group,
            Fill.Solid(ColorSpec.FromScheme(SchemeColor.Accent2)),
            Fill.LinearGradient(new Angle(10_800_000), Stop(0, s_red), Stop(50_000, s_blue), Stop(100_000, s_red)),
            Fill.LinearGradient(Angle.Zero, Stop(0, s_red), Stop(100_000, s_blue)),
            Fill.PathGradient(PathShadeKind.Circle, GradientFocus.Center, Stop(0, s_red), Stop(100_000, s_blue)),
            new GradientFill([Stop(0, s_red)], new LinearShading(new Angle(60_000), true), Rect(-1, -2, -3, -4), TileFlip.XY, false),
            Fill.Pattern(PresetPattern.Percent50, s_red, s_blue),
            new PatternFill(PresetPattern.Unknown, s_red, null, "pct55"),
            Fill.Picture(s_png),
            new PictureFill(new Blip(s_png, new Uri("https://example.com/x.png"), BlipCompression.Email, svgImage: s_svg, imageLayer: new ImageLayerInfo(s_hdPhoto), useLocalDpi: false), Rect(1, 2, 3, 4), new StretchMode(null), 0, true),
            new PictureFill(new Blip(link: new Uri("file:///C:/images/a.png")), mode: new TileMode(new Length(-1), new Length(2), new Ratio(3), new Ratio(-4), TileFlip.Y, RectAlignment.BottomRight)),
        ];

        foreach (Fill fill in fills)
        {
            var relationships = new RelationshipCollection(PartName.Parse(SlidePart));
            string xml = WriteFill(fill, relationships);
            FillReadResult back = Read(xml, ReadHost(relationships));
            Assert.AreEqual(fill, back.Fill, xml);
        }
    }

    private static void AssertSameDetails(FillReadDetails expected, FillReadDetails actual, string message)
    {
        CollectionAssert.AreEqual(expected.UnknownTokens.ToArray(), actual.UnknownTokens.ToArray(), "tokens: " + message);
        CollectionAssert.AreEquivalent(expected.DeclaredAttributes.ToArray(), actual.DeclaredAttributes.ToArray(), "declared: " + message);
        CollectionAssert.AreEqual(expected.PreservedElements.ToArray(), actual.PreservedElements.ToArray(), "preserved: " + message);
        Assert.AreEqual(expected.Blip is null, actual.Blip is null, "blip: " + message);
        if (expected.Blip is { } blip)
        {
            BlipReadDetails other = actual.Blip!;
            CollectionAssert.AreEqual(blip.Children.ToArray(), other.Children.ToArray(), "children: " + message);
            Assert.AreEqual(blip.DanglingLinkId, other.DanglingLinkId, "link: " + message);

            // A dangling r:embed is left out in a new part unless it is empty (KeepUnresolvedRelationship).
            Assert.AreEqual(blip.DanglingEmbedId is { Length: 0 } ? string.Empty : null, other.DanglingEmbedId, "embed: " + message);
            Assert.AreEqual(blip.Extensions.Length, other.Extensions.Length, "extensions: " + message);
            for (int i = 0; i < blip.Extensions.Length; i++)
            {
                Assert.AreEqual(blip.Extensions[i].Kind, other.Extensions[i].Kind, message);
                Assert.AreEqual(blip.Extensions[i].Uri, other.Extensions[i].Uri, message);
                if (blip.Extensions[i].Kind == BlipExtensionKind.Preserved && !blip.Extensions[i].RawXml.Contains("r:embed", StringComparison.Ordinal))
                {
                    Assert.AreEqual(blip.Extensions[i].RawXml, other.Extensions[i].RawXml, message);
                }
            }
        }
    }
}
