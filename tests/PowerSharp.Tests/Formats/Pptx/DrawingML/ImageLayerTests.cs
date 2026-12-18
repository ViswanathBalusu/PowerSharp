// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formatting;
using PowerSharp.Packaging.Opc;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;

namespace PowerSharp.Tests.Formats.Pptx.DrawingML;

/// <summary>
/// Tests of the Office image layer (<see cref="ImageLayerInfo"/>, <see cref="ImageLayerMapping"/>, T10.03.06, FR-FMT-054, SR-FMT-033) over hand-written fixtures of the
/// <c>a14:imgProps</c> content model of [MS-ODRAWXML] 2.3.3 (<c>CT_Photo</c>, <c>CT_PictureLayer</c>, <c>CT_PictureEffect</c> and its 27 children). Each of the 22 artistic
/// effects and the five corrections is read from XML that is written out here and compared with records whose values are plain numbers of the attribute ranges and
/// defaults of the schema, not taken from the code under test. The fixtures are hand-made in the shape that Microsoft 365 writes; no file of PowerPoint is bundled.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-FMT-054")]
[Requirement("SR-FMT-033")]
public sealed class ImageLayerTests
{
    private const string SlidePart = "/ppt/slides/slide1.xml";
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string PStrict = "http://purl.oclc.org/ooxml/presentationml/main";
    private const string AStrict = "http://purl.oclc.org/ooxml/drawingml/main";
    private const string RStrict = "http://purl.oclc.org/ooxml/officeDocument/relationships";
    private const string A14 = "http://schemas.microsoft.com/office/drawing/2010/main";
    private const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string ImageType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/image";
    private const string HdPhotoType = "http://schemas.microsoft.com/office/2007/relationships/hdphoto";
    private const string ImagePropertiesUri = "{BEBA8EAE-BF5A-486C-A8C5-ECC9F3942E4B}";

    private static readonly ImageReference s_png = Image("/ppt/media/image1.png", "image/png", "png bytes");
    private static readonly ImageReference s_hdPhoto = Image("/ppt/media/hdphoto1.wdp", "image/vnd.ms-photo", "hd photo bytes");

    // One entry for each of the 27 children of a14:imgEffect: the XML as Office writes it (attributes in schema order) and the record that it means. The numbers are 1/100,000 for
    // percentages; the parameters are inside the ranges ST_ArtisticEffectParam4, 6, 10 and 100 of [MS-ODRAWXML] 2.3.3.
    private static readonly (string Xml, ImageLayerEffect Effect)[] s_matrix =
    [
        ("<a14:artisticBlur radius=\"50\"/>", new ArtisticEffect(ArtisticEffectKind.Blur, null, 50)),
        ("<a14:artisticCement trans=\"25000\" crackSpacing=\"60\"/>", new ArtisticEffect(ArtisticEffectKind.Cement, new Ratio(25_000), 60)),
        ("<a14:artisticChalkSketch trans=\"10000\" pressure=\"3\"/>", new ArtisticEffect(ArtisticEffectKind.ChalkSketch, new Ratio(10_000), 3)),
        ("<a14:artisticCrisscrossEtching trans=\"40000\" pressure=\"45\"/>", new ArtisticEffect(ArtisticEffectKind.CrisscrossEtching, new Ratio(40_000), 45)),
        ("<a14:artisticCutout trans=\"5000\" numberOfShades=\"4\"/>", new ArtisticEffect(ArtisticEffectKind.Cutout, new Ratio(5_000), 4)),
        ("<a14:artisticFilmGrain trans=\"20000\" grainSize=\"70\"/>", new ArtisticEffect(ArtisticEffectKind.FilmGrain, new Ratio(20_000), 70)),
        ("<a14:artisticGlass trans=\"30000\" scaling=\"80\"/>", new ArtisticEffect(ArtisticEffectKind.Glass, new Ratio(30_000), 80)),
        ("<a14:artisticGlowDiffused trans=\"50000\" intensity=\"7\"/>", new ArtisticEffect(ArtisticEffectKind.GlowDiffused, new Ratio(50_000), 7)),
        ("<a14:artisticGlowEdges trans=\"60000\" smoothness=\"9\"/>", new ArtisticEffect(ArtisticEffectKind.GlowEdges, new Ratio(60_000), 9)),
        ("<a14:artisticLightScreen trans=\"70000\" gridSize=\"2\"/>", new ArtisticEffect(ArtisticEffectKind.LightScreen, new Ratio(70_000), 2)),
        ("<a14:artisticLineDrawing trans=\"80000\" pencilSize=\"33\"/>", new ArtisticEffect(ArtisticEffectKind.LineDrawing, new Ratio(80_000), 33)),
        ("<a14:artisticMarker trans=\"90000\" size=\"12\"/>", new ArtisticEffect(ArtisticEffectKind.Marker, new Ratio(90_000), 12)),
        ("<a14:artisticMosiaicBubbles trans=\"15000\" pressure=\"88\"/>", new ArtisticEffect(ArtisticEffectKind.MosaicBubbles, new Ratio(15_000), 88)),
        ("<a14:artisticPaintStrokes trans=\"35000\" intensity=\"1\"/>", new ArtisticEffect(ArtisticEffectKind.PaintStrokes, new Ratio(35_000), 1)),
        ("<a14:artisticPaintBrush trans=\"45000\" brushSize=\"8\"/>", new ArtisticEffect(ArtisticEffectKind.PaintBrush, new Ratio(45_000), 8)),
        ("<a14:artisticPastelsSmooth trans=\"55000\" scaling=\"16\"/>", new ArtisticEffect(ArtisticEffectKind.PastelsSmooth, new Ratio(55_000), 16)),
        ("<a14:artisticPencilGrayscale trans=\"65000\" pencilSize=\"64\"/>", new ArtisticEffect(ArtisticEffectKind.PencilGrayscale, new Ratio(65_000), 64)),
        ("<a14:artisticPencilSketch trans=\"75000\" pressure=\"99\"/>", new ArtisticEffect(ArtisticEffectKind.PencilSketch, new Ratio(75_000), 99)),
        ("<a14:artisticPhotocopy trans=\"85000\" detail=\"6\"/>", new ArtisticEffect(ArtisticEffectKind.Photocopy, new Ratio(85_000), 6)),
        ("<a14:artisticPlasticWrap trans=\"95000\" smoothness=\"2\"/>", new ArtisticEffect(ArtisticEffectKind.PlasticWrap, new Ratio(95_000), 2)),
        ("<a14:artisticTexturizer trans=\"100000\" scaling=\"5\"/>", new ArtisticEffect(ArtisticEffectKind.Texturizer, new Ratio(100_000), 5)),
        ("<a14:artisticWatercolorSponge trans=\"0\" brushSize=\"10\"/>", new ArtisticEffect(ArtisticEffectKind.WatercolorSponge, new Ratio(0), 10)),
        ("<a14:brightnessContrast bright=\"20000\" contrast=\"-40000\"/>", new BrightnessContrastCorrection(new Ratio(20_000), new Ratio(-40_000))),
        ("<a14:saturation sat=\"250000\"/>", new SaturationCorrection(new Ratio(250_000))),
        ("<a14:colorTemperature colorTemp=\"4500\"/>", new ColorTemperatureCorrection(4_500)),
        ("<a14:sharpenSoften amount=\"-30000\"/>", new SharpenSoftenCorrection(new Ratio(-30_000))),
        (
            "<a14:backgroundRemoval t=\"10000\" b=\"90000\" l=\"5000\" r=\"95000\"><a14:foregroundMark x1=\"1000\" y1=\"2000\" x2=\"3000\" y2=\"4000\"/>"
            + "<a14:backgroundMark x1=\"50000\" y1=\"60000\" x2=\"70000\" y2=\"80000\"/><a14:backgroundMark x1=\"0\" y1=\"100000\" x2=\"100000\" y2=\"0\"/></a14:backgroundRemoval>",
            new BackgroundRemoval(
                new Ratio(10_000),
                new Ratio(90_000),
                new Ratio(5_000),
                new Ratio(95_000),
                [new BackgroundRemovalMark(new Ratio(1_000), new Ratio(2_000), new Ratio(3_000), new Ratio(4_000))],
                [
                    new BackgroundRemovalMark(new Ratio(50_000), new Ratio(60_000), new Ratio(70_000), new Ratio(80_000)),
                    new BackgroundRemovalMark(new Ratio(0), new Ratio(100_000), new Ratio(100_000), new Ratio(0)),
                ])),
    ];

    // The schema defaults of the artistic effects ([MS-ODRAWXML] 2.3.3.2 to 2.3.3.23): the element, the kind, the default transparency in 1/100,000 (-1 for none) and the default parameter.
    // A default percentage of the schema is read as a percent: 75 is 75 percent.
    private static readonly (string Element, ArtisticEffectKind Kind, int Transparency, int Level)[] s_defaults =
    [
        ("artisticBlur", ArtisticEffectKind.Blur, -1, 10),
        ("artisticCement", ArtisticEffectKind.Cement, 0, 24),
        ("artisticChalkSketch", ArtisticEffectKind.ChalkSketch, 0, 0),
        ("artisticCrisscrossEtching", ArtisticEffectKind.CrisscrossEtching, 75_000, 30),
        ("artisticCutout", ArtisticEffectKind.Cutout, 0, 2),
        ("artisticFilmGrain", ArtisticEffectKind.FilmGrain, 0, 40),
        ("artisticGlass", ArtisticEffectKind.Glass, 0, 34),
        ("artisticGlowDiffused", ArtisticEffectKind.GlowDiffused, 0, 5),
        ("artisticGlowEdges", ArtisticEffectKind.GlowEdges, 15_000, 3),
        ("artisticLightScreen", ArtisticEffectKind.LightScreen, 0, 4),
        ("artisticLineDrawing", ArtisticEffectKind.LineDrawing, 25_000, 0),
        ("artisticMarker", ArtisticEffectKind.Marker, 0, 97),
        ("artisticMosiaicBubbles", ArtisticEffectKind.MosaicBubbles, 0, 14),
        ("artisticPaintStrokes", ArtisticEffectKind.PaintStrokes, 0, 5),
        ("artisticPaintBrush", ArtisticEffectKind.PaintBrush, 0, 2),
        ("artisticPastelsSmooth", ArtisticEffectKind.PastelsSmooth, 0, 34),
        ("artisticPencilGrayscale", ArtisticEffectKind.PencilGrayscale, 0, 27),
        ("artisticPencilSketch", ArtisticEffectKind.PencilSketch, 0, 22),
        ("artisticPhotocopy", ArtisticEffectKind.Photocopy, 30_000, 3),
        ("artisticPlasticWrap", ArtisticEffectKind.PlasticWrap, 0, 5),
        ("artisticTexturizer", ArtisticEffectKind.Texturizer, 0, 34),
        ("artisticWatercolorSponge", ArtisticEffectKind.WatercolorSponge, 0, 2),
    ];

    private static readonly bool[] s_visibleFlags = [false, true, true];

    private static readonly string[] s_derivedNames =
    [
        "ArtisticEffect",
        "BackgroundRemoval",
        "BrightnessContrastCorrection",
        "ColorTemperatureCorrection",
        "SaturationCorrection",
        "SharpenSoftenCorrection",
    ];

    // ---- helpers ----------------------------------------------------------------------------------------------------------------------

    private static ImageReference Image(string partName, string contentType, string content)
    {
        return new ImageReference(BlobId.Compute(Encoding.UTF8.GetBytes(content)), contentType, partName);
    }

    private static RelationshipCollection ReadRelationships()
    {
        var relationships = new RelationshipCollection(PartName.Parse(SlidePart));
        _ = relationships.Add(ImageType, "../media/image1.png", TargetMode.Internal, "rId1");
        _ = relationships.Add(HdPhotoType, "../media/hdphoto1.wdp", TargetMode.Internal, "rId3");
        _ = relationships.Add(ImageType, "../media/missing.png", TargetMode.Internal, "rId5");
        return relationships;
    }

    private static RelationshipBlipHost ReadHost()
    {
        var images = new Dictionary<string, ImageReference>(StringComparer.Ordinal)
        {
            [s_png.PartName!] = s_png,
            [s_hdPhoto.PartName!] = s_hdPhoto,
        };

        return new RelationshipBlipHost(ReadRelationships(), part => images.TryGetValue(part.Value, out ImageReference image) ? image : null);
    }

    private static string Layer(params string[] effects)
    {
        return "<a14:imgProps><a14:imgLayer r:embed=\"rId3\">" + string.Concat(effects.Select(static e => "<a14:imgEffect>" + e + "</a14:imgEffect>")) + "</a14:imgLayer></a14:imgProps>";
    }

    private static string BlipFill(string imgProps, string uri = ImagePropertiesUri)
    {
        return "<a:blipFill><a:blip r:embed=\"rId1\"><a:extLst><a:ext uri=\"" + uri + "\">" + imgProps + "</a:ext></a:extLst></a:blip></a:blipFill>";
    }

    // Reads the blipFill of <p:root ...>INNER</p:root>.
    private static FillReadResult Read(string inner, out RecordingDiagnosticsSink sink, ConformanceClass conformance = ConformanceClass.Transitional, string rootAttributes = "")
    {
        sink = new RecordingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        var context = new PptxReadContext(scope, conformance: conformance);
        bool strict = conformance == ConformanceClass.Strict;
        string xml = "<p:root xmlns:p=\"" + (strict ? PStrict : P) + "\" xmlns:a=\"" + (strict ? AStrict : A) + "\" xmlns:r=\"" + (strict ? RStrict : R) + "\" xmlns:a14=\"" + A14
            + "\" xmlns:mc=\"" + Mc + "\"" + rootAttributes + ">" + inner + "</p:root>";
        using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), SlidePart, ownsStream: true);
        while (reader.Read())
        {
            if (reader.NodeType == System.Xml.XmlNodeType.Element && reader.LocalName == "blipFill")
            {
                return BlipReader.ReadBlipFill(context, reader, ReadHost());
            }
        }

        Assert.Fail("The fixture has no blipFill.");
        return default;
    }

    private static ImageLayerInfo ReadLayer(string imgProps, out RecordingDiagnosticsSink sink)
    {
        FillReadResult result = Read(BlipFill(imgProps), out sink);
        ImageLayerInfo? layer = ((PictureFill)result.Fill!).Blip.ImageLayer;
        Assert.IsNotNull(layer);
        return layer;
    }

    private static ImageLayerInfo ReadLayer(string imgProps)
    {
        ImageLayerInfo layer = ReadLayer(imgProps, out RecordingDiagnosticsSink sink);
        sink.AssertNone();
        return layer;
    }

    private static string Write(
        PictureFill fill,
        FillReadDetails? details = null,
        RelationshipCollection? relationships = null,
        bool office = false,
        OoxmlConformance conformance = OoxmlConformance.Transitional)
    {
        relationships ??= new RelationshipCollection(PartName.Parse(SlidePart));
        var host = new RelationshipBlipWriteHost(relationships, static image => image.PartName is { } name ? PartName.Parse(name) : null);
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        using var stream = new MemoryStream();
        using (var writer = new PptxXmlWriter(stream, scope, SlidePart, conformance))
        {
            var namespaces = new NamespaceOrder("p", P);
            _ = namespaces.UseKnown("a");
            _ = namespaces.UseKnown("r");
            if (office)
            {
                BlipWriter.RegisterNamespaces(namespaces, fill, details);
            }

            writer.StartRoot("root", namespaces);
            BlipWriter.WriteBlipFill(writer, fill, host, details);
            writer.EndElement();
            writer.Complete();
        }

        string text = Encoding.UTF8.GetString(stream.ToArray());
        int open = text.IndexOf('>', text.IndexOf("<p:root", StringComparison.Ordinal));
        int close = text.LastIndexOf("</p:root>", StringComparison.Ordinal);
        return text.Substring(open + 1, close - open - 1);
    }

    // The framework writer puts a space before the slash of an empty element.
    private static string Spaced(string xml)
    {
        return xml.Replace("/>", " />", StringComparison.Ordinal);
    }

    private static PictureFill Picture(ImageLayerInfo layer)
    {
        return new PictureFill(new Blip(s_png, imageLayer: layer));
    }

    // ---- the 27 effects ---------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Matrix_CoversTheTwentyTwoArtisticEffectsAndTheFiveCorrectionsOnce()
    {
        Assert.AreEqual(27, s_matrix.Length);
        Assert.AreEqual(22, s_matrix.Count(static e => e.Effect is ArtisticEffect));
        Assert.AreEqual(22, s_matrix.Select(static e => ((e.Effect as ArtisticEffect)?.Kind)).Where(static k => k is not null).Distinct().Count());
        Assert.AreEqual(1, s_matrix.Count(static e => e.Effect is BrightnessContrastCorrection));
        Assert.AreEqual(1, s_matrix.Count(static e => e.Effect is SaturationCorrection));
        Assert.AreEqual(1, s_matrix.Count(static e => e.Effect is ColorTemperatureCorrection));
        Assert.AreEqual(1, s_matrix.Count(static e => e.Effect is SharpenSoftenCorrection));
        Assert.AreEqual(1, s_matrix.Count(static e => e.Effect is BackgroundRemoval));
    }

    [TestMethod]
    public void Read_EachEffect_MapsToItsRecordWithItsParameters()
    {
        foreach ((string xml, ImageLayerEffect expected) in s_matrix)
        {
            ImageLayerInfo layer = ReadLayer(Layer(xml));
            Assert.AreEqual(1, layer.Effects.Count, xml);
            Assert.AreEqual(expected, layer.Effects[0], xml);
            Assert.IsTrue(layer.Effects[0].Visible, xml);
        }
    }

    [TestMethod]
    public void Read_AllEffectsInOneLayer_KeepDocumentOrderAndTheOriginalImage()
    {
        ImageLayerInfo layer = ReadLayer(Layer([.. s_matrix.Select(static e => e.Xml)]));
        CollectionAssert.AreEqual(s_matrix.Select(static e => e.Effect).ToArray(), layer.Effects.ToArray());
        Assert.AreEqual(s_hdPhoto, layer.Original);
    }

    [TestMethod]
    public void Write_EachEffect_IsWrittenInSchemaAttributeOrder_AndReadsBackEqual()
    {
        foreach ((string xml, ImageLayerEffect effect) in s_matrix)
        {
            var layer = new ImageLayerInfo(s_hdPhoto, [effect]);
            string written = Write(Picture(layer));
            string expected = Spaced("<a14:imgEffect>" + xml + "</a14:imgEffect>");
            StringAssert.Contains(written, expected, xml);

            ImageLayerInfo back = ReadLayer(ExtractImgProps(written));
            Assert.AreEqual(layer, back, xml);
        }
    }

    [TestMethod]
    public void Write_ALayerWithoutThePayload_IsTheExtensionOfOffice()
    {
        var relationships = new RelationshipCollection(PartName.Parse(SlidePart));
        var layer = new ImageLayerInfo(s_hdPhoto, [new BrightnessContrastCorrection(new Ratio(20_000), new Ratio(-40_000)), new ArtisticEffect(ArtisticEffectKind.Blur, null, 50) { Visible = false }]);
        string xml = Write(Picture(layer), relationships: relationships);
        Assert.AreEqual(
            "<a:blipFill><a:blip r:embed=\"rId1\"><a:extLst><a:ext uri=\"" + ImagePropertiesUri + "\"><a14:imgProps xmlns:a14=\"" + A14 + "\"><a14:imgLayer r:embed=\"rId2\">"
            + "<a14:imgEffect><a14:brightnessContrast bright=\"20000\" contrast=\"-40000\" /></a14:imgEffect>"
            + "<a14:imgEffect visible=\"0\"><a14:artisticBlur radius=\"50\" /></a14:imgEffect>"
            + "</a14:imgLayer></a14:imgProps></a:ext></a:extLst></a:blip></a:blipFill>",
            xml);
        Assert.AreEqual(HdPhotoType, relationships.GetById("rId2")!.Type);
    }

    [TestMethod]
    public void Write_ValuesOutsideTheirTypes_AreClamped()
    {
        var layer = new ImageLayerInfo(
            s_hdPhoto,
            [
                new ArtisticEffect(ArtisticEffectKind.ChalkSketch, new Ratio(250_000), 9),
                new SaturationCorrection(new Ratio(900_000)),
                new ColorTemperatureCorrection(20_000),
                new SharpenSoftenCorrection(new Ratio(-500_000)),
            ]);
        string xml = Write(Picture(layer));
        StringAssert.Contains(xml, "<a14:artisticChalkSketch trans=\"100000\" pressure=\"4\" />");
        StringAssert.Contains(xml, "<a14:saturation sat=\"400000\" />");
        StringAssert.Contains(xml, "<a14:colorTemperature colorTemp=\"11500\" />");
        StringAssert.Contains(xml, "<a14:sharpenSoften amount=\"-100000\" />");
    }

    [TestMethod]
    public void Write_ALayerWhoseOriginalIsNotWritten_WritesNothing_AndNoEmptyExtensionList()
    {
        string xml = Write(Picture(new ImageLayerInfo(null, [new SaturationCorrection(Ratio.One)])));
        Assert.AreEqual("<a:blipFill><a:blip r:embed=\"rId1\" /></a:blipFill>", xml);
    }

    // ---- defaults, ranges, damaged values -----------------------------------------------------------------------------------------------

    [TestMethod]
    public void Read_AnArtisticEffectWithoutAttributes_HasTheDefaultsOfTheSchema()
    {
        Assert.AreEqual(22, s_defaults.Length);
        foreach ((string element, ArtisticEffectKind kind, int transparency, int level) in s_defaults)
        {
            ImageLayerInfo layer = ReadLayer(Layer("<a14:" + element + "/>"));
            var effect = (ArtisticEffect)layer.Effects[0];
            Assert.AreEqual(kind, effect.Kind, element);
            Assert.AreEqual(transparency < 0 ? null : new Ratio(transparency), effect.Transparency, element);
            Assert.AreEqual(level, effect.Level, element);
            Assert.AreEqual(effect, new ArtisticEffect(kind), element);
            Assert.AreEqual(level, effect.DefaultLevel, element);
        }
    }

    [TestMethod]
    public void Read_ACorrectionWithoutAttributes_HasTheDefaultsOfTheSchema()
    {
        ImageLayerInfo layer = ReadLayer(Layer("<a14:brightnessContrast/>", "<a14:saturation/>", "<a14:colorTemperature/>", "<a14:sharpenSoften/>"));
        CollectionAssert.AreEqual(
            new ImageLayerEffect[]
            {
                new BrightnessContrastCorrection(new Ratio(0), new Ratio(0)),
                new SaturationCorrection(new Ratio(100_000)),
                new ColorTemperatureCorrection(6_500),
                new SharpenSoftenCorrection(new Ratio(0)),
            },
            layer.Effects.ToArray());
    }

    [TestMethod]
    [DataRow("<a14:artisticBlur radius=\"250\"/>", 100)]
    [DataRow("<a14:artisticBlur radius=\"-3\"/>", 0)]
    [DataRow("<a14:artisticChalkSketch pressure=\"5\"/>", 4)]
    [DataRow("<a14:artisticCutout numberOfShades=\"7\"/>", 6)]
    [DataRow("<a14:artisticGlowEdges smoothness=\"11\"/>", 10)]
    public void Read_ParameterOutsideItsType_IsClampedWithPS0411(string effect, int expected)
    {
        ImageLayerInfo layer = ReadLayer(Layer(effect), out RecordingDiagnosticsSink sink);
        Assert.AreEqual(expected, ((ArtisticEffect)layer.Effects[0]).Level);
        _ = sink.Only("PS0411");
    }

    [TestMethod]
    public void Read_CorrectionsOutsideTheirTypes_AreClamped()
    {
        ImageLayerInfo layer = ReadLayer(
            Layer("<a14:saturation sat=\"500000\"/>", "<a14:colorTemperature colorTemp=\"99999\"/>", "<a14:colorTemperature colorTemp=\"100\"/>", "<a14:sharpenSoften amount=\"250000\"/>"),
            out RecordingDiagnosticsSink sink);
        CollectionAssert.AreEqual(
            new ImageLayerEffect[]
            {
                new SaturationCorrection(new Ratio(400_000)),
                new ColorTemperatureCorrection(11_500),
                new ColorTemperatureCorrection(1_500),
                new SharpenSoftenCorrection(new Ratio(100_000)),
            },
            layer.Effects.ToArray());
        // One report for each part and attribute name (FR-DIA-042): sat, colorTemp and amount.
        Assert.AreEqual(3, sink.With("PS0411").Count);
    }

    [TestMethod]
    public void Read_ValueThatIsNotOfItsType_ReadsAsTheDefaultWithPS0410()
    {
        ImageLayerInfo layer = ReadLayer(Layer("<a14:saturation sat=\"much\"/>", "<a14:artisticGlass scaling=\"big\"/>"), out RecordingDiagnosticsSink sink);
        Assert.AreEqual(new SaturationCorrection(Ratio.One), layer.Effects[0]);
        Assert.AreEqual(34, ((ArtisticEffect)layer.Effects[1]).Level);
        Assert.IsTrue(sink.With("PS0410").Count >= 2);
    }

    [TestMethod]
    public void Read_BackgroundRemovalWithoutItsRequiredAttributes_ReadsZeroWithPS0410()
    {
        ImageLayerInfo layer = ReadLayer(Layer("<a14:backgroundRemoval t=\"10000\"><a14:foregroundMark x1=\"1\" y1=\"2\" x2=\"3\"/></a14:backgroundRemoval>"), out RecordingDiagnosticsSink sink);
        var removal = (BackgroundRemoval)layer.Effects[0];
        Assert.AreEqual(new Ratio(10_000), removal.Top);
        Assert.AreEqual(Ratio.Zero, removal.Bottom);
        Assert.AreEqual(new BackgroundRemovalMark(new Ratio(1), new Ratio(2), new Ratio(3), Ratio.Zero), removal.ForegroundMarks[0]);
        Assert.IsTrue(sink.With("PS0410").Count >= 4);
    }

    [TestMethod]
    public void Read_VisibleAttribute_MapsToTheVisibleFlag()
    {
        ImageLayerInfo layer = ReadLayer(
            "<a14:imgProps><a14:imgLayer r:embed=\"rId3\"><a14:imgEffect visible=\"0\"><a14:saturation sat=\"50000\"/></a14:imgEffect>"
            + "<a14:imgEffect visible=\"true\"><a14:saturation sat=\"60000\"/></a14:imgEffect><a14:imgEffect><a14:saturation sat=\"70000\"/></a14:imgEffect></a14:imgLayer></a14:imgProps>");
        CollectionAssert.AreEqual(s_visibleFlags, layer.Effects.Select(static e => e.Visible).ToArray());
        Assert.AreEqual(new SaturationCorrection(new Ratio(50_000)) { Visible = false }, layer.Effects[0]);
        Assert.AreNotEqual(new SaturationCorrection(new Ratio(50_000)), layer.Effects[0]);
    }

    [TestMethod]
    public void Read_Strict_AcceptsPercentStrings_AndWritesThem()
    {
        FillReadResult result = Read(
            "<a:blipFill><a:blip r:embed=\"rId1\"><a:extLst><a:ext uri=\"" + ImagePropertiesUri + "\">"
            + "<a14:imgProps><a14:imgLayer r:embed=\"rId3\"><a14:imgEffect><a14:artisticCement trans=\"25%\" crackSpacing=\"60\"/></a14:imgEffect>"
            + "<a14:imgEffect><a14:saturation sat=\"250%\"/></a14:imgEffect></a14:imgLayer></a14:imgProps></a:ext></a:extLst></a:blip></a:blipFill>",
            out RecordingDiagnosticsSink sink,
            ConformanceClass.Strict);
        ImageLayerInfo layer = ((PictureFill)result.Fill!).Blip.ImageLayer!;
        sink.AssertNone();
        Assert.AreEqual(s_hdPhoto, layer.Original);
        CollectionAssert.AreEqual(
            new ImageLayerEffect[] { new ArtisticEffect(ArtisticEffectKind.Cement, new Ratio(25_000), 60), new SaturationCorrection(new Ratio(250_000)) },
            layer.Effects.ToArray());

        // A layer that is written from its records takes the form of the conformance class.
        string xml = Write(Picture(layer with { Payload = null }), conformance: OoxmlConformance.Strict);
        StringAssert.Contains(xml, "<a14:artisticCement trans=\"25%\" crackSpacing=\"60\" />");
        StringAssert.Contains(xml, "<a14:saturation sat=\"250%\" />");
    }

    // ---- the original image, unknown content --------------------------------------------------------------------------------------------

    [TestMethod]
    public void Read_TheOriginalImage_ComesFromTheEmbedOfTheLayer()
    {
        Assert.AreEqual(s_hdPhoto, ReadLayer(Layer()).Original);
        Assert.AreEqual(0, ReadLayer(Layer()).Effects.Count);

        ImageLayerInfo withoutLayer = ReadLayer("<a14:imgProps/>", out RecordingDiagnosticsSink sink);
        sink.AssertNone();
        Assert.IsNull(withoutLayer.Original);
        Assert.AreEqual(0, withoutLayer.Effects.Count);

        ImageLayerInfo broken = ReadLayer("<a14:imgProps><a14:imgLayer r:embed=\"rId98\"><a14:imgEffect><a14:saturation sat=\"1\"/></a14:imgEffect></a14:imgLayer></a14:imgProps>", out sink);
        _ = sink.Only("PS1003");
        Assert.IsNull(broken.Original);
        Assert.AreEqual(1, broken.Effects.Count);
    }

    [TestMethod]
    public void Read_AnEffectElementWithoutAKnownChild_IsNotMapped_ButKept()
    {
        const string Vendor = "<a14:imgEffect><x:vendor xmlns:x=\"urn:example\" v=\"1\"/></a14:imgEffect>";
        const string Empty = "<a14:imgEffect/>";
        string props = "<a14:imgProps><a14:imgLayer r:embed=\"rId3\">" + Vendor + "<a14:imgEffect><a14:saturation sat=\"10000\"/></a14:imgEffect>" + Empty
            + "<a14:other/></a14:imgLayer><a14:other2/></a14:imgProps>";
        FillReadResult result = Read(BlipFill(props), out RecordingDiagnosticsSink sink);
        sink.AssertNone();
        var fill = (PictureFill)result.Fill!;
        CollectionAssert.AreEqual(new ImageLayerEffect[] { new SaturationCorrection(new Ratio(10_000)) }, fill.Blip.ImageLayer!.Effects.ToArray());

        string xml = Write(fill, result.Details);
        StringAssert.Contains(xml, "x:vendor");
        StringAssert.Contains(xml, "<a14:other />");
        StringAssert.Contains(xml, "<a14:other2 />");
    }

    [TestMethod]
    public void Read_MoreEffectsThanTheLimit_AreNotMapped_WithPS1011_ButKept()
    {
        string many = string.Concat(Enumerable.Repeat("<a14:imgEffect><a14:saturation sat=\"1000\"/></a14:imgEffect>", ImageLayerMapping.MaxEffects + 1));
        FillReadResult result = Read(BlipFill("<a14:imgProps><a14:imgLayer r:embed=\"rId3\">" + many + "</a14:imgLayer></a14:imgProps>"), out RecordingDiagnosticsSink sink);
        var fill = (PictureFill)result.Fill!;
        Assert.AreEqual(ImageLayerMapping.MaxEffects, fill.Blip.ImageLayer!.Effects.Count);
        _ = sink.Only("PS1011");
        Assert.AreEqual(ImageLayerMapping.MaxEffects + 1, CountOf(Write(fill, result.Details), "<a14:saturation "));
    }

    [TestMethod]
    public void Read_MoreMarksThanTheLimit_AreNotMapped_WithPS1011()
    {
        string marks = string.Concat(Enumerable.Repeat("<a14:foregroundMark x1=\"1\" y1=\"2\" x2=\"3\" y2=\"4\"/>", ImageLayerMapping.MaxMarks + 1));
        ImageLayerInfo layer = ReadLayer(Layer("<a14:backgroundRemoval t=\"0\" b=\"0\" l=\"0\" r=\"0\">" + marks + "</a14:backgroundRemoval>"), out RecordingDiagnosticsSink sink);
        Assert.AreEqual(ImageLayerMapping.MaxMarks, ((BackgroundRemoval)layer.Effects[0]).ForegroundMarks.Count);
        _ = sink.Only("PS1011");
    }

    // ---- verbatim preservation -----------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Preserve_TheExtension_IsWrittenVerbatim_WithTheRelationshipOfThePartThatIsWritten()
    {
        string props = "<a14:imgProps><a14:imgLayer r:embed=\"rId3\"><a14:imgEffect visible=\"0\"><a14:artisticBlur radius=\"5\"/></a14:imgEffect>"
            + "<a14:imgEffect><x:vendor xmlns:x=\"urn:example\"/></a14:imgEffect></a14:imgLayer></a14:imgProps>";
        FillReadResult result = Read(BlipFill(props), out _);
        var relationships = new RelationshipCollection(PartName.Parse(SlidePart));
        string xml = Write((PictureFill)result.Fill!, result.Details, relationships);

        StringAssert.Contains(xml, "<a14:imgLayer r:embed=\"rId2\"");
        StringAssert.Contains(xml, "<a14:imgEffect visible=\"0\"><a14:artisticBlur radius=\"5\" /></a14:imgEffect>");
        StringAssert.Contains(xml, "<x:vendor xmlns:x=\"urn:example\" />");
        Assert.IsFalse(xml.Contains("rId3", StringComparison.Ordinal), xml);
        Relationship original = relationships.GetById("rId2")!;
        Assert.AreEqual(HdPhotoType, original.Type);
        Assert.AreEqual("../media/hdphoto1.wdp", original.Target);
    }

    [TestMethod]
    public void Preserve_TheExtension_TravelsWithTheLayer_WhenTheBlipIsWrittenWithoutTheDetailsOfTheRead()
    {
        // A picture that moved to another slide or deck has no read details: the layer still gives back what the file wrote.
        string props = "<a14:imgProps><a14:imgLayer r:embed=\"rId3\"><a14:imgEffect><a14:saturation sat=\"200000\"/></a14:imgEffect>"
            + "<a14:imgEffect><x:vendor xmlns:x=\"urn:example\"/></a14:imgEffect></a14:imgLayer></a14:imgProps>";
        var fill = (PictureFill)Read(BlipFill(props), out _).Fill!;
        string xml = Write(fill);
        StringAssert.Contains(xml, "<a14:saturation sat=\"200000\" />");
        StringAssert.Contains(xml, "<x:vendor xmlns:x=\"urn:example\" />");
        StringAssert.Contains(xml, "<a14:imgLayer r:embed=\"rId2\"");
    }

    [TestMethod]
    public void Preserve_AnEditedLayer_IsWrittenFromItsRecords_AndTheVerbatimExtensionIsGone()
    {
        string props = "<a14:imgProps><a14:imgLayer r:embed=\"rId3\"><a14:imgEffect><a14:saturation sat=\"200000\"/></a14:imgEffect>"
            + "<a14:imgEffect><x:vendor xmlns:x=\"urn:example\"/></a14:imgEffect></a14:imgLayer></a14:imgProps>";
        FillReadResult result = Read(BlipFill(props), out _);
        var fill = (PictureFill)result.Fill!;
        ImageLayerInfo layer = fill.Blip.ImageLayer!;
        Assert.IsNotNull(layer.GetVerbatimXml());

        // Another original image keeps the verbatim effects; other effects replace them.
        Assert.IsNotNull((layer with { Original = s_png }).GetVerbatimXml());
        ImageLayerInfo edited = layer with { Effects = [new SaturationCorrection(new Ratio(300_000))] };
        Assert.IsNull(edited.GetVerbatimXml());

        string xml = Write(fill with { Blip = fill.Blip with { ImageLayer = edited } }, result.Details);
        StringAssert.Contains(xml, "<a14:saturation sat=\"300000\" />");
        Assert.IsFalse(xml.Contains("vendor", StringComparison.Ordinal), xml);
        Assert.IsFalse(xml.Contains("200000", StringComparison.Ordinal), xml);
    }

    [TestMethod]
    public void Preserve_TheExtensionKeepsItsPlaceAmongTheOthers_AndItsUriAsRead()
    {
        const string Lower = "{beba8eae-bf5a-486c-a8c5-ecc9f3942e4b}";
        string inner = "<a:blipFill><a:blip r:embed=\"rId1\"><a:extLst><a:ext uri=\"{11111111-2222-3333-4444-555555555555}\"><x:thing xmlns:x=\"urn:example\"/></a:ext>"
            + "<a:ext uri=\"" + Lower + "\">" + Layer("<a14:saturation sat=\"1000\"/>") + "</a:ext></a:extLst></a:blip></a:blipFill>";
        FillReadResult result = Read(inner, out _);
        var fill = (PictureFill)result.Fill!;
        string kept = Write(fill, result.Details);
        Assert.IsTrue(kept.IndexOf("x:thing", StringComparison.Ordinal) < kept.IndexOf("imgProps", StringComparison.Ordinal), kept);

        // A layer that is rewritten from its records takes the uri that the file used.
        string rewritten = Write(fill with { Blip = fill.Blip with { ImageLayer = fill.Blip.ImageLayer! with { Effects = [new SaturationCorrection(new Ratio(5))] } } }, result.Details);
        StringAssert.Contains(rewritten, "<a:ext uri=\"" + Lower + "\">");
        Assert.IsTrue(rewritten.IndexOf("x:thing", StringComparison.Ordinal) < rewritten.IndexOf("imgProps", StringComparison.Ordinal), rewritten);
    }

    [TestMethod]
    public void RoundTrip_EveryEffect_IsStableAcrossReadAndWrite()
    {
        string props = Layer([.. s_matrix.Select(static e => e.Xml)]);
        FillReadResult first = Read(BlipFill(props), out _);
        string once = Write((PictureFill)first.Fill!, first.Details);
        FillReadResult second = Read(once.Replace("r:embed=\"rId2\"", "r:embed=\"rId3\"", StringComparison.Ordinal), out RecordingDiagnosticsSink sink);
        sink.AssertNone();
        Assert.AreEqual(first.Fill, second.Fill);
        Assert.AreEqual(once, Write((PictureFill)second.Fill!, second.Details));
    }

    // ---- how the reader sees a14 inside an extension list ---------------------------------------------------------------------------------

    [TestMethod]
    public void Read_WithA14DeclaredIgnorableByTheRoot_StillMapsTheLayer_BecauseTheExtensionIsReadAsRawXml()
    {
        // a14 is not among the understood namespaces yet (eng/data/understood-namespaces.json), so markup compatibility would drop a14 elements that the root declares ignorable.
        // The ext element of a:extLst is read as the raw XML of the file, which the processed view does not filter.
        string inner = BlipFill(Layer("<a14:saturation sat=\"120000\"/>"));
        FillReadResult result = Read(inner, out RecordingDiagnosticsSink sink, rootAttributes: " mc:Ignorable=\"a14\"");
        ImageLayerInfo? layer = ((PictureFill)result.Fill!).Blip.ImageLayer;
        Assert.IsNotNull(layer);
        Assert.AreEqual(new SaturationCorrection(new Ratio(120_000)), layer.Effects[0]);
        Assert.AreEqual(s_hdPhoto, layer.Original);
        sink.AssertNone();
    }

    [TestMethod]
    public void Read_RawXmlThatCannotStandAlone_IsNotALayer()
    {
        // The raw XML of a layer whose prefixes cannot be resolved is not a layer; the extension stays as it is.
        Assert.IsNull(ImageLayerMappingProbe.Read("<a:ext uri=\"x\"><b14:imgProps/></a:ext>"));
    }

    // ---- the records --------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Hierarchy_HasExactlySixSealedRecordsDerivedFromImageLayerEffect()
    {
        string[] names = [.. typeof(ImageLayerEffect).Assembly.GetExportedTypes().Where(static t => t.IsSubclassOf(typeof(ImageLayerEffect))).Select(static t => t.Name).Order(StringComparer.Ordinal)];
        CollectionAssert.AreEqual(s_derivedNames, names);
        Assert.IsTrue(typeof(ImageLayerEffect).Assembly.GetExportedTypes().Where(static t => t.IsSubclassOf(typeof(ImageLayerEffect))).All(static t => t.IsSealed));
    }

    [TestMethod]
    public void ArtisticEffect_TakesTheDefaultsOfItsKind_AndNamesItsParameter()
    {
        var glass = new ArtisticEffect(ArtisticEffectKind.Glass);
        Assert.AreEqual(new Ratio(0), glass.Transparency);
        Assert.AreEqual(34, glass.Level);
        Assert.AreEqual("scaling", glass.ParameterName);
        Assert.AreEqual(100, glass.MaxLevel);
        Assert.IsTrue(glass.Visible);

        var cutout = new ArtisticEffect(ArtisticEffectKind.Cutout, new Ratio(1_000), 5);
        Assert.AreEqual("numberOfShades", cutout.ParameterName);
        Assert.AreEqual(6, cutout.MaxLevel);

        var blur = new ArtisticEffect(ArtisticEffectKind.Blur, new Ratio(50_000));
        Assert.IsNull(blur.Transparency);
        Assert.AreEqual(10, blur.Level);
        Assert.AreEqual("radius", blur.ParameterName);

        Assert.AreEqual(new Ratio(75_000), new ArtisticEffect(ArtisticEffectKind.CrisscrossEtching).Transparency);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ArtisticEffect((ArtisticEffectKind)99));
    }

    [TestMethod]
    public void BackgroundRemoval_ComparesMarksByValue_AndCopiesTheLists()
    {
        var marks = new List<BackgroundRemovalMark> { new(new Ratio(1), new Ratio(2), new Ratio(3), new Ratio(4)) };
        var first = new BackgroundRemoval(new Ratio(1), new Ratio(2), new Ratio(3), new Ratio(4), marks, null);
        marks.Add(new BackgroundRemovalMark(Ratio.Zero, Ratio.Zero, Ratio.Zero, Ratio.Zero));
        var second = new BackgroundRemoval(new Ratio(1), new Ratio(2), new Ratio(3), new Ratio(4), [new BackgroundRemovalMark(new Ratio(1), new Ratio(2), new Ratio(3), new Ratio(4))]);
        Assert.AreEqual(1, first.ForegroundMarks.Count);
        Assert.AreEqual(first, second);
        Assert.AreEqual(first.GetHashCode(), second.GetHashCode());
        Assert.AreNotEqual(first, second with { Left = new Ratio(9) });
        Assert.AreNotEqual(first, second with { BackgroundMarks = [new BackgroundRemovalMark(Ratio.Zero, Ratio.Zero, Ratio.Zero, Ratio.Zero)] });
        Assert.AreNotEqual(first, second with { Visible = false });
    }

    [TestMethod]
    public void ImageLayerInfo_ComparesTheOriginalAndTheEffects_NotTheVerbatimExtension()
    {
        ImageLayerInfo read = ReadLayer(Layer("<a14:saturation sat=\"200000\"/>", "<a14:colorTemperature colorTemp=\"4500\"/>"));
        var made = new ImageLayerInfo(s_hdPhoto, [new SaturationCorrection(new Ratio(200_000)), new ColorTemperatureCorrection(4_500)]);
        Assert.AreEqual(made, read);
        Assert.AreEqual(made.GetHashCode(), read.GetHashCode());
        Assert.IsNotNull(read.GetVerbatimXml());
        Assert.IsNull(made.GetVerbatimXml());
    }

    // ---- helpers of the assertions --------------------------------------------------------------------------------------------------------

    // The a14:imgProps element of written XML, as a fixture for a read.
    private static string ExtractImgProps(string written)
    {
        int start = written.IndexOf("<a14:imgProps", StringComparison.Ordinal);
        int end = written.IndexOf("</a14:imgProps>", StringComparison.Ordinal) + "</a14:imgProps>".Length;
        string element = written.Substring(start, end - start);

        // The declaration of the prefix is on the element when the root does not have it; the fixture root has it.
        return element.Replace(" xmlns:a14=\"" + A14 + "\"", string.Empty, StringComparison.Ordinal).Replace("r:embed=\"rId2\"", "r:embed=\"rId3\"", StringComparison.Ordinal);
    }

    private static int CountOf(string text, string needle)
    {
        int count = 0;
        int index = 0;
        while ((index = text.IndexOf(needle, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += needle.Length;
        }

        return count;
    }

    // Calls the mapping on raw XML whose prefixes are not declared in it.
    private static class ImageLayerMappingProbe
    {
        public static ImageLayerInfo? Read(string extensionXml)
        {
            var sink = new RecordingDiagnosticsSink();
            using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
            var context = new PptxReadContext(scope);
            using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes("<p:root xmlns:p=\"" + P + "\"/>")), SlidePart, ownsStream: true);
            _ = reader.Read();
            return ImageLayerMapping.Read(reader, new PptxValueReader(context, reader), extensionXml, static _ => null);
        }
    }
}
