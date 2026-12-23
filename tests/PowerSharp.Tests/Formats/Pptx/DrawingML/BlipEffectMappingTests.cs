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
/// Tests of the mapping of the image effects of <c>a:blip</c> (<see cref="BlipEffectMapping"/> through <see cref="BlipReader"/> and <see cref="BlipWriter"/>, T10.03.05). The expected
/// records are worked out from the attribute definitions of ECMA-376 Part 1 section 20.1.8 and the units of spec 10 section 3.2 (1/100,000 for percentages, 1/60,000 degree for
/// angles, EMU for coordinates); the golden XML is written out by hand from the content models of the same section.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-FMT-032")]
[Requirement("SR-FMT-080")]
[Requirement("SR-FMT-081")]
[Requirement("SR-FMT-082")]
[Requirement("SR-FMT-083")]
[Requirement("SR-FMT-084")]
[Requirement("SR-FMT-085")]
[Requirement("SR-FMT-086")]
[Requirement("SR-FMT-087")]
[Requirement("SR-FMT-088")]
[Requirement("SR-FMT-089")]
public sealed class BlipEffectMappingTests
{
    private const string SlidePart = "/ppt/slides/slide1.xml";
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string A14 = "http://schemas.microsoft.com/office/drawing/2010/main";
    private const string Asvg = "http://schemas.microsoft.com/office/drawing/2016/SVG/main";
    private const string ImageType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/image";
    private const string UseLocalDpiUri = "{28A0092B-C50C-407E-A947-70E740481C1C}";

    private const string Red = "<a:srgbClr val=\"FF0000\"/>";
    private const string Blue = "<a:srgbClr val=\"0000FF\"/>";
    private const string Green = "<a:srgbClr val=\"00FF00\"/>";

    private static readonly ColorSpec s_red = ColorSpec.FromSrgb(0xFF, 0x00, 0x00);
    private static readonly ColorSpec s_blue = ColorSpec.FromSrgb(0x00, 0x00, 0xFF);
    private static readonly ImageReference s_png = new(BlobId.Compute(Encoding.UTF8.GetBytes("png bytes")), "image/png", "/ppt/media/image1.png");

    private static readonly char[] s_nameEnd = [' ', '/', '>'];

    // One fixture for each of the 17 image effects, in schema order, with the record that its attributes define.
    private static readonly (string Xml, ImageEffect Expected)[] s_fixtures =
    [
        ("<a:alphaBiLevel thresh=\"40000\"/>", new AlphaBiLevelEffect(new Ratio(40_000))),
        ("<a:alphaCeiling/>", new AlphaCeilingEffect()),
        ("<a:alphaFloor/>", new AlphaFloorEffect()),
        ("<a:alphaInv/>", new AlphaInverseEffect()),
        ("<a:alphaInv>" + Red + "</a:alphaInv>", new AlphaInverseEffect(s_red)),
        ("<a:alphaMod><a:cont/></a:alphaMod>", new AlphaModulateEffect(new EffectContainer())),
        ("<a:alphaMod><a:cont type=\"tree\" name=\"n1\"/></a:alphaMod>", new AlphaModulateEffect(new EffectContainer(EffectContainerType.Tree, "n1"))),
        ("<a:alphaModFix amt=\"35000\"/>", new AlphaModulateFixedEffect(new Ratio(35_000))),
        ("<a:alphaModFix/>", new AlphaModulateFixedEffect(Ratio.One)),
        ("<a:alphaModFix amt=\"250000\"/>", new AlphaModulateFixedEffect(new Ratio(250_000))),
        ("<a:alphaRepl a=\"25000\"/>", new AlphaReplaceEffect(new Ratio(25_000))),
        ("<a:biLevel thresh=\"50000\"/>", new BiLevelEffect(new Ratio(50_000))),
        ("<a:blur rad=\"63500\" grow=\"0\"/>", new BlurImageEffect(new Length(63_500), false)),
        ("<a:blur rad=\"12700\"/>", new BlurImageEffect(new Length(12_700), true)),
        ("<a:blur/>", new BlurImageEffect(Length.Zero, true)),
        ("<a:clrChange><a:clrFrom>" + Red + "</a:clrFrom><a:clrTo>" + Blue + "</a:clrTo></a:clrChange>", new ColorChangeEffect(s_red, s_blue, true)),
        ("<a:clrChange useA=\"0\"><a:clrFrom>" + Red + "</a:clrFrom><a:clrTo>" + Blue + "</a:clrTo></a:clrChange>", new ColorChangeEffect(s_red, s_blue, false)),
        ("<a:clrRepl>" + Blue + "</a:clrRepl>", new ColorReplaceEffect(s_blue)),
        ("<a:duotone>" + Red + Blue + "</a:duotone>", new DuotoneEffect(s_red, s_blue)),
        ("<a:fillOverlay blend=\"over\"><a:solidFill>" + Red + "</a:solidFill></a:fillOverlay>", new FillOverlayImageEffect(Fill.Solid(s_red), BlendMode.Over)),
        ("<a:fillOverlay blend=\"mult\"><a:solidFill>" + Red + "</a:solidFill></a:fillOverlay>", new FillOverlayImageEffect(Fill.Solid(s_red), BlendMode.Multiply)),
        ("<a:fillOverlay blend=\"screen\"><a:noFill/></a:fillOverlay>", new FillOverlayImageEffect(Fill.None, BlendMode.Screen)),
        ("<a:fillOverlay blend=\"darken\"><a:grpFill/></a:fillOverlay>", new FillOverlayImageEffect(Fill.Group, BlendMode.Darken)),
        ("<a:fillOverlay blend=\"lighten\"><a:solidFill>" + Blue + "</a:solidFill></a:fillOverlay>", new FillOverlayImageEffect(Fill.Solid(s_blue), BlendMode.Lighten)),
        ("<a:grayscl/>", new GrayscaleEffect()),
        ("<a:hsl hue=\"5400000\" sat=\"-20000\" lum=\"30000\"/>", new HslEffect(new Angle(5_400_000), new Ratio(-20_000), new Ratio(30_000))),
        ("<a:hsl/>", new HslEffect()),
        ("<a:lum bright=\"70000\" contrast=\"-70000\"/>", new LuminanceEffect(new Ratio(70_000), new Ratio(-70_000))),
        ("<a:lum/>", new LuminanceEffect()),
        ("<a:tint hue=\"10800000\" amt=\"-50000\"/>", new TintEffect(new Angle(10_800_000), new Ratio(-50_000))),
        ("<a:tint/>", new TintEffect()),
    ];

    // ---- helpers ----------------------------------------------------------------------------------------------------------------------

    private static RelationshipCollection ReadRelationships()
    {
        var relationships = new RelationshipCollection(PartName.Parse(SlidePart));
        _ = relationships.Add(ImageType, "../media/image1.png", TargetMode.Internal, "rId1");
        return relationships;
    }

    private static RelationshipBlipHost ReadHost(RelationshipCollection relationships)
    {
        return new RelationshipBlipHost(relationships, part => string.Equals(part.Value, s_png.PartName, StringComparison.Ordinal) ? s_png : null);
    }

    private static RelationshipBlipWriteHost WriteHost(RelationshipCollection relationships)
    {
        return new RelationshipBlipWriteHost(relationships, static image => image.PartName is { } name ? PartName.Parse(name) : null);
    }

    private static string Blip(string content)
    {
        return "<a:blipFill><a:blip r:embed=\"rId1\">" + content + "</a:blip></a:blipFill>";
    }

    private static FillReadResult Read(string xml, out RecordingDiagnosticsSink sink, RelationshipCollection? relationships = null)
    {
        sink = new RecordingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        var context = new PptxReadContext(scope);
        string document = "<p:root xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\" xmlns:r=\"" + R + "\" xmlns:a14=\"" + A14 + "\" xmlns:asvg=\"" + Asvg + "\" xmlns:x=\"urn:example\">"
            + xml + "</p:root>";
        using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(document)), SlidePart, ownsStream: true);
        while (reader.Read())
        {
            if (reader.NodeType == System.Xml.XmlNodeType.Element && reader.LocalName == "blipFill")
            {
                return BlipReader.ReadBlipFill(context, reader, ReadHost(relationships ?? ReadRelationships()));
            }
        }

        Assert.Fail("The fixture has no blipFill.");
        return default;
    }

    private static PictureFill ReadPicture(string content, out FillReadDetails details, out RecordingDiagnosticsSink sink)
    {
        FillReadResult result = Read(Blip(content), out sink);
        details = result.Details;
        Assert.IsInstanceOfType<PictureFill>(result.Fill);
        return (PictureFill)result.Fill;
    }

    private static ImageEffect[] ReadEffects(string content)
    {
        PictureFill fill = ReadPicture(content, out _, out RecordingDiagnosticsSink sink);
        sink.AssertNone();
        return [.. fill.Blip.Effects];
    }

    private static string Write(Fill fill, FillReadDetails? details = null, RelationshipCollection? relationships = null, bool office = false)
    {
        RelationshipBlipWriteHost host = WriteHost(relationships ?? new RelationshipCollection(PartName.Parse(SlidePart)));
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        using var stream = new MemoryStream();
        using (var writer = new PptxXmlWriter(stream, scope, SlidePart))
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
            _ = FillWriter.Write(writer, fill, host, details);
            writer.EndElement();
            writer.Complete();
        }

        string text = Encoding.UTF8.GetString(stream.ToArray());
        int open = text.IndexOf('>', text.IndexOf("<p:root", StringComparison.Ordinal));
        int close = text.LastIndexOf("</p:root>", StringComparison.Ordinal);
        return text.Substring(open + 1, close - open - 1);
    }

    // The writer ends an empty element as <x />; the fixtures write <x/>.
    private static string Normalize(string xml)
    {
        // Raw elements that were kept carry the declaration of the prefix they were read with; the part declares it once, so the declaration is redundant.
        return xml.Replace(" />", "/>", StringComparison.Ordinal).Replace(" xmlns:a=\"" + A + "\"", string.Empty, StringComparison.Ordinal);
    }

    private static PictureFill Picture(params ImageEffect[] effects)
    {
        return new PictureFill(new Blip(s_png, effects: effects));
    }

    private static string Effects(string written)
    {
        const string Start = "<a:blip r:embed=\"rId1\">";
        int start = written.IndexOf(Start, StringComparison.Ordinal);
        Assert.IsTrue(start >= 0, written);
        int end = written.IndexOf("</a:blip>", StringComparison.Ordinal);
        return Normalize(written.Substring(start + Start.Length, end - start - Start.Length));
    }

    // ---- reading ----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Read_MapsEachEffectToItsRecord()
    {
        foreach ((string xml, ImageEffect expected) in s_fixtures)
        {
            CollectionAssert.AreEqual(new[] { expected }, ReadEffects(xml), xml);
        }
    }

    [TestMethod]
    public void Read_AllSeventeenEffects_KeepDocumentOrder()
    {
        // The fixtures have 17 distinct element names; the first of each, in reverse order, proves that the chain follows the file and not the schema.
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var chosen = new List<(string Xml, ImageEffect Expected)>();
        foreach ((string xml, ImageEffect expected) in s_fixtures)
        {
            string name = xml.Substring(3, xml.IndexOfAny(s_nameEnd, 3) - 3);
            if (seen.Add(name))
            {
                chosen.Add((xml, expected));
            }
        }

        Assert.AreEqual(17, chosen.Count);
        chosen.Reverse();
        CollectionAssert.AreEqual(chosen.Select(static c => c.Expected).ToArray(), ReadEffects(string.Concat(chosen.Select(static c => c.Xml))));
    }

    [TestMethod]
    public void Read_RepeatedEffects_AreAllKept()
    {
        CollectionAssert.AreEqual(
            new ImageEffect[] { new GrayscaleEffect(), new TintEffect(), new GrayscaleEffect() },
            ReadEffects("<a:grayscl/><a:tint/><a:grayscl/>"));
    }

    [TestMethod]
    public void Read_EffectAfterTheExtensionList_IsStillMapped()
    {
        PictureFill fill = ReadPicture(
            "<a:extLst><a:ext uri=\"" + UseLocalDpiUri + "\"><a14:useLocalDpi val=\"0\"/></a:ext></a:extLst><a:grayscl/>",
            out FillReadDetails details,
            out RecordingDiagnosticsSink sink);
        sink.AssertNone();
        CollectionAssert.AreEqual(new ImageEffect[] { new GrayscaleEffect() }, fill.Blip.Effects.ToArray());
        Assert.AreEqual(false, fill.Blip.UseLocalDpi);
        Assert.IsTrue(details.Blip!.Children.IsEmpty);
    }

    [TestMethod]
    public void Read_AFullyMappedBlip_NeedsNoDetails()
    {
        _ = ReadPicture("<a:grayscl/><a:blur rad=\"1\"/><a:fillOverlay blend=\"over\"><a:solidFill>" + Red + "</a:solidFill></a:fillOverlay>", out FillReadDetails details, out _);
        Assert.IsTrue(details.IsEmpty);
    }

    [TestMethod]
    public void Read_NoEffects_GivesAnEmptyChain()
    {
        Assert.AreEqual(0, ReadEffects(string.Empty).Length);
    }

    [TestMethod]
    public void Read_MissingRequiredThreshold_IsZeroWithPS0410()
    {
        PictureFill fill = ReadPicture("<a:alphaBiLevel/><a:biLevel/><a:alphaRepl/>", out _, out RecordingDiagnosticsSink sink);
        CollectionAssert.AreEqual(
            new ImageEffect[] { new AlphaBiLevelEffect(Ratio.Zero), new BiLevelEffect(Ratio.Zero), new AlphaReplaceEffect(Ratio.Zero) },
            fill.Blip.Effects.ToArray());
        // A diagnostic is reported once per part and attribute name (FR-DIA-042): "thresh" of alphaBiLevel and biLevel share one, "a" of alphaRepl is the other.
        sink.AssertCount("PS0410", 2);
    }

    [TestMethod]
    public void Read_ValueOutsideItsType_IsClamped()
    {
        // ST_PositiveFixedPercentage ends at 100,000; ST_FixedPercentage ranges from -100,000 to 100,000; ST_PositiveCoordinate has no negative values.
        PictureFill fill = ReadPicture(
            "<a:biLevel thresh=\"150000\"/><a:lum bright=\"-300000\" contrast=\"200000\"/><a:blur rad=\"-5\"/>",
            out _,
            out RecordingDiagnosticsSink sink);
        CollectionAssert.AreEqual(
            new ImageEffect[] { new BiLevelEffect(new Ratio(100_000)), new LuminanceEffect(new Ratio(-100_000), new Ratio(100_000)), new BlurImageEffect(Length.Zero, true) },
            fill.Blip.Effects.ToArray());
        Assert.IsTrue(sink.Codes.Contains("PS0411"), "A clamped value is reported.");
    }

    [TestMethod]
    public void Read_HueOutsideOneTurn_IsNormalized()
    {
        // ST_PositiveFixedAngle is 0 up to 21,600,000 (360 degrees); 25,200,000 is 420 degrees, which is 60 degrees.
        PictureFill fill = ReadPicture("<a:hsl hue=\"25200000\"/><a:tint hue=\"21600000\"/>", out _, out _);
        CollectionAssert.AreEqual(
            new ImageEffect[] { new HslEffect(new Angle(3_600_000)), new TintEffect(Angle.Zero) },
            fill.Blip.Effects.ToArray());
    }

    [TestMethod]
    public void Read_InvalidBoolean_IsTheSchemaDefault()
    {
        PictureFill fill = ReadPicture("<a:blur grow=\"maybe\"/>", out _, out RecordingDiagnosticsSink sink);
        CollectionAssert.AreEqual(new ImageEffect[] { new BlurImageEffect(Length.Zero, true) }, fill.Blip.Effects.ToArray());
        _ = sink.Only("PS0414");
    }

    [TestMethod]
    public void Read_EffectsKeepTheirColorTransforms()
    {
        ImageEffect[] effects = ReadEffects("<a:duotone><a:schemeClr val=\"accent1\"><a:lumMod val=\"75000\"/></a:schemeClr><a:prstClr val=\"black\"/></a:duotone>");
        ColorSpec first = ColorSpec.FromScheme(SchemeColor.Accent1).WithTransforms([ColorTransform.LuminanceModulation(new Ratio(75_000))]);
        CollectionAssert.AreEqual(new ImageEffect[] { new DuotoneEffect(first, ColorSpec.FromPreset(PresetColor.Black)) }, effects);
    }

    [TestMethod]
    public void Read_AlphaInverse_WithTwoColors_KeepsTheSecond()
    {
        PictureFill fill = ReadPicture("<a:alphaInv>" + Red + Blue + "</a:alphaInv>", out FillReadDetails details, out RecordingDiagnosticsSink sink);
        _ = sink.Only("PS0406");
        CollectionAssert.AreEqual(new ImageEffect[] { new AlphaInverseEffect(s_red) }, fill.Blip.Effects.ToArray());
        BlipEffectDetails kept = details.Blip!.EffectDetails.Single();
        Assert.AreSame(fill.Blip.Effects[0], kept.Effect);
        Assert.AreEqual("alphaInv", kept.Preserved.Single().Parent);
        Assert.AreEqual("<a:alphaInv>" + Red + Blue + "</a:alphaInv>", Effects(Write(fill, details)));
    }

    [TestMethod]
    public void Read_ColorChange_MissingChildren_AreReported()
    {
        PictureFill fill = ReadPicture("<a:clrChange><a:clrFrom>" + Red + "</a:clrFrom></a:clrChange>", out _, out RecordingDiagnosticsSink sink);
        _ = sink.Only("PS0410");
        var effect = (ColorChangeEffect)fill.Blip.Effects.Single();
        Assert.AreEqual(s_red, effect.From);
        Assert.AreEqual(ColorKind.Unknown, effect.To.Kind);
        Assert.IsTrue(effect.UseAlpha);
    }

    [TestMethod]
    public void Read_ColorChange_ColorsInAnyOrder_AreTakenByElementName()
    {
        CollectionAssert.AreEqual(
            new ImageEffect[] { new ColorChangeEffect(s_red, s_blue) },
            ReadEffects("<a:clrChange><a:clrTo>" + Blue + "</a:clrTo><a:clrFrom>" + Red + "</a:clrFrom></a:clrChange>"));
    }

    [TestMethod]
    public void Read_Duotone_WithOneColor_ReportsTheMissingOne()
    {
        PictureFill fill = ReadPicture("<a:duotone>" + Red + "</a:duotone>", out _, out RecordingDiagnosticsSink sink);
        _ = sink.Only("PS0410");
        var effect = (DuotoneEffect)fill.Blip.Effects.Single();
        Assert.AreEqual(s_red, effect.Color1);
        Assert.AreEqual(ColorKind.Unknown, effect.Color2.Kind);
    }

    [TestMethod]
    public void Read_Duotone_WithThreeColors_KeepsTheThirdAfterTheOthers()
    {
        PictureFill fill = ReadPicture("<a:duotone>" + Red + Blue + Green + "</a:duotone>", out FillReadDetails details, out RecordingDiagnosticsSink sink);
        _ = sink.Only("PS0406");
        CollectionAssert.AreEqual(new ImageEffect[] { new DuotoneEffect(s_red, s_blue) }, fill.Blip.Effects.ToArray());
        Assert.AreEqual("duotone", details.Blip!.EffectDetails.Single().Preserved.Single().Parent);
        Assert.AreEqual("<a:duotone>" + Red + Blue + Green + "</a:duotone>", Effects(Write(fill, details)));
    }

    [TestMethod]
    public void Read_ElementsInsideAnEffect_AreKeptAtItsEnd()
    {
        PictureFill fill = ReadPicture("<a:grayscl><a:bogus v=\"1\"/></a:grayscl><a:lum bright=\"10000\"><x:thing/></a:lum>", out FillReadDetails details, out _);
        CollectionAssert.AreEqual(new ImageEffect[] { new GrayscaleEffect(), new LuminanceEffect(new Ratio(10_000)) }, fill.Blip.Effects.ToArray());
        Assert.AreEqual(2, details.Blip!.EffectDetails.Length);
        string written = Effects(Write(fill, details));
        Assert.AreEqual(
            "<a:grayscl><a:bogus v=\"1\"/></a:grayscl><a:lum bright=\"10000\"><x:thing xmlns:x=\"urn:example\"/></a:lum>",
            written.Replace("<x:thing/>", "<x:thing xmlns:x=\"urn:example\"/>", StringComparison.Ordinal));
    }

    [TestMethod]
    public void Read_AlphaModulate_MapsTheContainerAndKeepsItsText()
    {
        const string Xml = "<a:alphaMod><a:cont type=\"tree\" name=\"n\"><a:alphaModFix amt=\"50000\"/><a:blur rad=\"12700\"/></a:cont></a:alphaMod>";
        PictureFill fill = ReadPicture(Xml, out FillReadDetails details, out RecordingDiagnosticsSink sink);
        sink.AssertNone();
        var container = new EffectContainer(
            EffectContainerType.Tree,
            "n",
            [new DagImageEffect(new AlphaModulateFixedEffect(new Ratio(50_000))), new DagListEffect(new EffectList(Blur: new Blur(new Length(12_700))))]);
        Assert.AreEqual(new AlphaModulateEffect(container), fill.Blip.Effects.Single());
        StringAssert.Contains(details.Blip!.EffectDetails.Single().Container!.Xml, "<a:alphaModFix");
        Assert.AreEqual(Xml, Effects(Write(fill, details)));

        // Without what was read beside it the container is written from its records.
        Assert.AreEqual(Xml, Effects(Write(fill)));
    }

    [TestMethod]
    public void Write_AlphaModulate_GivesThePicturesOfItsContainerTheRelationshipsOfThePart()
    {
        const string Content = "<a:alphaMod><a:cont><a:fill><a:blipFill><a:blip r:embed=\"{0}\"/></a:blipFill></a:fill></a:cont></a:alphaMod>";
        PictureFill fill = ReadPicture(Content.Replace("{0}", "rId1", StringComparison.Ordinal), out FillReadDetails details, out RecordingDiagnosticsSink sink);
        sink.AssertNone();

        foreach (FillReadDetails? read in new[] { details, null })
        {
            var relationships = new RelationshipCollection(PartName.Parse(SlidePart));
            _ = relationships.Add(ImageType, "../media/other.png", TargetMode.Internal, "rId1");
            string written = Normalize(Write(fill, read, relationships)).Replace(" xmlns:r=\"" + R + "\"", string.Empty, StringComparison.Ordinal);
            string id = relationships.Single(static r => r.Target.EndsWith("image1.png", StringComparison.Ordinal)).Id;
            Assert.AreNotEqual("rId1", id);
            StringAssert.Contains(written, Content.Replace("{0}", id, StringComparison.Ordinal));
        }
    }

    [TestMethod]
    public void Read_AlphaModulate_NestedDeeperThanTheLimit_IsKeptWithPS1011()
    {
        string xml = "<a:alphaMod>" + string.Concat(Enumerable.Repeat("<a:cont>", 33)) + string.Concat(Enumerable.Repeat("</a:cont>", 33)) + "</a:alphaMod>";
        PictureFill fill = ReadPicture(xml, out FillReadDetails details, out RecordingDiagnosticsSink sink);
        _ = sink.Only("PS1011");
        Assert.AreEqual(new AlphaModulateEffect(new EffectContainer()), fill.Blip.Effects.Single());
        Assert.AreEqual(xml, Effects(Write(fill, details)));
    }

    [TestMethod]
    public void Read_AlphaModulate_WithoutContainer_IsAnEmptyContainerWithPS0410()
    {
        PictureFill fill = ReadPicture("<a:alphaMod/>", out _, out RecordingDiagnosticsSink sink);
        _ = sink.Only("PS0410");
        Assert.AreEqual(new AlphaModulateEffect(new EffectContainer()), fill.Blip.Effects.Single());
    }

    [TestMethod]
    public void Read_AlphaModulate_UnknownContainerType_IsSiblingWithPS1002AndKept()
    {
        PictureFill fill = ReadPicture("<a:alphaMod><a:cont type=\"stack\"/></a:alphaMod>", out FillReadDetails details, out RecordingDiagnosticsSink sink);
        _ = sink.Only("PS1002");
        Assert.AreEqual(new AlphaModulateEffect(new EffectContainer()), fill.Blip.Effects.Single());
        Assert.AreEqual("<a:alphaMod><a:cont type=\"stack\"/></a:alphaMod>", Effects(Write(fill, details)));
    }

    [TestMethod]
    public void Read_FillOverlay_MapsAnyFillKind()
    {
        ImageEffect[] effects = ReadEffects(
            "<a:fillOverlay blend=\"screen\"><a:gradFill><a:gsLst><a:gs pos=\"0\">" + Red + "</a:gs></a:gsLst></a:gradFill></a:fillOverlay>"
            + "<a:fillOverlay blend=\"over\"><a:pattFill prst=\"pct5\"/></a:fillOverlay>");
        var gradient = (FillOverlayImageEffect)effects[0];
        Assert.IsInstanceOfType<GradientFill>(gradient.Fill);
        Assert.AreEqual(BlendMode.Screen, gradient.Blend);
        Assert.IsInstanceOfType<PatternFill>(((FillOverlayImageEffect)effects[1]).Fill);
    }

    [TestMethod]
    public void Read_FillOverlay_WithPictureFill_ResolvesItsImage()
    {
        PictureFill fill = ReadPicture(
            "<a:fillOverlay blend=\"mult\"><a:blipFill><a:blip r:embed=\"rId1\"/><a:tile/></a:blipFill></a:fillOverlay>",
            out _,
            out RecordingDiagnosticsSink sink);
        sink.AssertNone();
        var overlay = (FillOverlayImageEffect)fill.Blip.Effects.Single();
        var inner = (PictureFill)overlay.Fill;
        Assert.AreEqual(s_png, inner.Blip.Image);
        Assert.AreEqual(TileMode.Default, inner.Mode);
    }

    [TestMethod]
    public void Read_FillOverlay_UnknownBlendToken_IsOverWithPS1002AndKept()
    {
        PictureFill fill = ReadPicture("<a:fillOverlay blend=\"dissolve\"><a:noFill/></a:fillOverlay>", out FillReadDetails details, out RecordingDiagnosticsSink sink);
        _ = sink.Only("PS1002");
        Assert.AreEqual(new FillOverlayImageEffect(Fill.None, BlendMode.Over), fill.Blip.Effects.Single());
        Assert.AreEqual("<a:fillOverlay blend=\"dissolve\"><a:noFill/></a:fillOverlay>", Effects(Write(fill, details)));

        // A record that no longer holds Over does not write the token.
        PictureFill changed = new(fill.Blip.WithEffects([new FillOverlayImageEffect(Fill.None, BlendMode.Screen)]));
        Assert.AreEqual("<a:fillOverlay blend=\"screen\"><a:noFill/></a:fillOverlay>", Effects(Write(changed, details)));
    }

    [TestMethod]
    public void Read_FillOverlay_MissingBlendOrFill_IsReported()
    {
        PictureFill missingBlend = ReadPicture("<a:fillOverlay><a:noFill/></a:fillOverlay>", out _, out RecordingDiagnosticsSink sink);
        _ = sink.Only("PS0410");
        Assert.AreEqual(new FillOverlayImageEffect(Fill.None, BlendMode.Over), missingBlend.Blip.Effects.Single());

        PictureFill missingFill = ReadPicture("<a:fillOverlay blend=\"darken\"/>", out _, out sink);
        _ = sink.Only("PS0410");
        Assert.AreEqual(new FillOverlayImageEffect(Fill.None, BlendMode.Darken), missingFill.Blip.Effects.Single());
    }

    [TestMethod]
    public void Read_FillOverlay_KeepsWhatItsFillCannotHold()
    {
        PictureFill fill = ReadPicture(
            "<a:fillOverlay blend=\"over\"><a:gradFill flip=\"diagonal\"/></a:fillOverlay>",
            out FillReadDetails details,
            out RecordingDiagnosticsSink sink);
        _ = sink.Only("PS1002");
        Assert.IsNotNull(details.Blip!.EffectDetails.Single().FillDetails);
        Assert.AreEqual("<a:fillOverlay blend=\"over\"><a:gradFill flip=\"diagonal\"/></a:fillOverlay>", Effects(Write(fill, details)));
    }

    // ---- elements that are not effects -----------------------------------------------------------------------------------------------

    [TestMethod]
    public void Read_UnknownChildren_AreKeptWhereTheyStood()
    {
        PictureFill fill = ReadPicture("<a:bogus/><a:grayscl/><x:thing/><a:lum bright=\"1000\"/><a:bogus2/>", out FillReadDetails details, out _);
        CollectionAssert.AreEqual(new ImageEffect[] { new GrayscaleEffect(), new LuminanceEffect(new Ratio(1_000)) }, fill.Blip.Effects.ToArray());
        int[] expectedPositions = [0, 1, 2];
        CollectionAssert.AreEqual(expectedPositions, details.Blip!.Children.Select(static c => c.EffectsBefore).ToArray());
        StringAssert.StartsWith(details.Blip.Children[0].Xml, "<a:bogus");
        StringAssert.StartsWith(details.Blip.Children[1].Xml, "<x:thing");
        StringAssert.StartsWith(details.Blip.Children[2].Xml, "<a:bogus2");

        string written = Effects(Write(fill, details));
        Assert.AreEqual(
            "<a:bogus/><a:grayscl/><x:thing xmlns:x=\"urn:example\"/><a:lum bright=\"1000\"/><a:bogus2/>",
            written.Replace("<x:thing/>", "<x:thing xmlns:x=\"urn:example\"/>", StringComparison.Ordinal));
    }

    [TestMethod]
    public void Read_AnEffectNameInAnotherNamespace_IsNotAnEffect()
    {
        PictureFill fill = ReadPicture("<x:grayscl/>", out FillReadDetails details, out _);
        Assert.AreEqual(0, fill.Blip.Effects.Count);
        Assert.AreEqual(1, details.Blip!.Children.Length);
    }

    // ---- the limit ---------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Read_MoreThanTheLimit_KeepsTheExtraEffectsWithoutMappingThem()
    {
        Assert.AreEqual(64, ResourceLimits.Server.MaxImageEffectsPerBlip);
        string content = string.Concat(Enumerable.Repeat("<a:grayscl/>", 64)) + "<a:lum bright=\"500\"/><a:tint/>";
        PictureFill fill = ReadPicture(content, out FillReadDetails details, out RecordingDiagnosticsSink sink);
        _ = sink.Only("PS1011");
        Assert.AreEqual(64, fill.Blip.Effects.Count);
        Assert.IsTrue(fill.Blip.Effects.All(static e => e is GrayscaleEffect));
        Assert.AreEqual(2, details.Blip!.Children.Length);
        Assert.IsTrue(details.Blip.Children.All(static c => c.EffectsBefore == 64));

        string written = Effects(Write(fill, details));
        Assert.AreEqual(content, written);
    }

    [TestMethod]
    public void Read_ExactlyTheLimit_ReportsNothing()
    {
        PictureFill fill = ReadPicture(string.Concat(Enumerable.Repeat("<a:grayscl/>", 64)), out _, out RecordingDiagnosticsSink sink);
        sink.AssertNone();
        Assert.AreEqual(64, fill.Blip.Effects.Count);
    }

    // ---- writing ----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Write_EachEffect_AsItsElementInSchemaAttributeOrder()
    {
        foreach ((string xml, ImageEffect expected) in s_fixtures)
        {
            // The schema defaults are left out, so the golden text is the fixture where it wrote none.
            string written = Effects(Write(Picture(expected)));
            string reread = string.Concat(ReadEffects(written).Select(static e => e.GetType().Name));
            Assert.AreEqual(expected.GetType().Name, reread, xml);
            CollectionAssert.AreEqual(new[] { expected }, ReadEffects(written), xml);
        }
    }

    [TestMethod]
    public void Write_GoldenText_OfTheRecords()
    {
        Assert.AreEqual("<a:alphaBiLevel thresh=\"40000\"/>", Effects(Write(Picture(new AlphaBiLevelEffect(new Ratio(40_000))))));
        Assert.AreEqual("<a:alphaBiLevel thresh=\"0\"/>", Effects(Write(Picture(new AlphaBiLevelEffect(Ratio.Zero)))));
        Assert.AreEqual("<a:alphaCeiling/>", Effects(Write(Picture(new AlphaCeilingEffect()))));
        Assert.AreEqual("<a:alphaFloor/>", Effects(Write(Picture(new AlphaFloorEffect()))));
        Assert.AreEqual("<a:alphaInv/>", Effects(Write(Picture(new AlphaInverseEffect()))));
        Assert.AreEqual("<a:alphaInv>" + Red + "</a:alphaInv>", Effects(Write(Picture(new AlphaInverseEffect(s_red)))));
        Assert.AreEqual("<a:alphaMod><a:cont/></a:alphaMod>", Effects(Write(Picture(new AlphaModulateEffect(new EffectContainer())))));
        Assert.AreEqual(
            "<a:alphaMod><a:cont type=\"tree\" name=\"n\"/></a:alphaMod>",
            Effects(Write(Picture(new AlphaModulateEffect(new EffectContainer(EffectContainerType.Tree, "n"))))));
        Assert.AreEqual("<a:alphaModFix/>", Effects(Write(Picture(new AlphaModulateFixedEffect()))));
        Assert.AreEqual("<a:alphaModFix amt=\"250000\"/>", Effects(Write(Picture(new AlphaModulateFixedEffect(new Ratio(250_000))))));
        Assert.AreEqual("<a:alphaRepl a=\"100000\"/>", Effects(Write(Picture(new AlphaReplaceEffect(Ratio.One)))));
        Assert.AreEqual("<a:biLevel thresh=\"50000\"/>", Effects(Write(Picture(new BiLevelEffect(new Ratio(50_000))))));
        Assert.AreEqual("<a:blur/>", Effects(Write(Picture(new BlurImageEffect()))));
        Assert.AreEqual("<a:blur rad=\"12700\"/>", Effects(Write(Picture(new BlurImageEffect(new Length(12_700), true)))));
        Assert.AreEqual("<a:blur grow=\"0\"/>", Effects(Write(Picture(new BlurImageEffect(Length.Zero, false)))));
        Assert.AreEqual("<a:blur rad=\"63500\" grow=\"0\"/>", Effects(Write(Picture(new BlurImageEffect(new Length(63_500), false)))));
        Assert.AreEqual(
            "<a:clrChange><a:clrFrom>" + Red + "</a:clrFrom><a:clrTo>" + Blue + "</a:clrTo></a:clrChange>",
            Effects(Write(Picture(new ColorChangeEffect(s_red, s_blue)))));
        Assert.AreEqual(
            "<a:clrChange useA=\"0\"><a:clrFrom>" + Red + "</a:clrFrom><a:clrTo>" + Blue + "</a:clrTo></a:clrChange>",
            Effects(Write(Picture(new ColorChangeEffect(s_red, s_blue, false)))));
        Assert.AreEqual("<a:clrRepl>" + Blue + "</a:clrRepl>", Effects(Write(Picture(new ColorReplaceEffect(s_blue)))));
        Assert.AreEqual("<a:duotone>" + Red + Blue + "</a:duotone>", Effects(Write(Picture(new DuotoneEffect(s_red, s_blue)))));
        Assert.AreEqual(
            "<a:fillOverlay blend=\"lighten\"><a:solidFill>" + Red + "</a:solidFill></a:fillOverlay>",
            Effects(Write(Picture(new FillOverlayImageEffect(Fill.Solid(s_red), BlendMode.Lighten)))));
        Assert.AreEqual("<a:grayscl/>", Effects(Write(Picture(new GrayscaleEffect()))));
        Assert.AreEqual("<a:hsl/>", Effects(Write(Picture(new HslEffect()))));
        Assert.AreEqual("<a:hsl hue=\"5400000\" sat=\"-20000\" lum=\"30000\"/>", Effects(Write(Picture(new HslEffect(new Angle(5_400_000), new Ratio(-20_000), new Ratio(30_000))))));
        Assert.AreEqual("<a:hsl lum=\"-1000\"/>", Effects(Write(Picture(new HslEffect(Angle.Zero, Ratio.Zero, new Ratio(-1_000))))));
        Assert.AreEqual("<a:lum/>", Effects(Write(Picture(new LuminanceEffect()))));
        Assert.AreEqual("<a:lum bright=\"70000\" contrast=\"-70000\"/>", Effects(Write(Picture(new LuminanceEffect(new Ratio(70_000), new Ratio(-70_000))))));
        Assert.AreEqual("<a:tint/>", Effects(Write(Picture(new TintEffect()))));
        Assert.AreEqual("<a:tint hue=\"10800000\" amt=\"-50000\"/>", Effects(Write(Picture(new TintEffect(new Angle(10_800_000), new Ratio(-50_000))))));
    }

    [TestMethod]
    public void Write_FullBlip_PutsEffectsInModelOrderBeforeTheExtensionList()
    {
        PictureFill fill = new(new Blip(s_png, effects: [new TintEffect(), new GrayscaleEffect(), new LuminanceEffect()], useLocalDpi: false));
        string written = Normalize(Write(fill, office: true));
        Assert.AreEqual(
            "<a:blipFill><a:blip r:embed=\"rId1\"><a:tint/><a:grayscl/><a:lum/><a:extLst><a:ext uri=\"" + UseLocalDpiUri + "\"><a14:useLocalDpi val=\"0\"/></a:ext></a:extLst></a:blip></a:blipFill>",
            written);
    }

    [TestMethod]
    public void Write_ChainEdits_AreWrittenInTheOrderOfTheModel()
    {
        PictureFill read = ReadPicture("<a:grayscl/><a:lum bright=\"10000\"/>", out FillReadDetails details, out _);
        var edited = new PictureFill(read.Blip.WithEffect(new TintEffect()).WithoutEffect(new GrayscaleEffect()));
        Assert.AreEqual("<a:lum bright=\"10000\"/><a:tint/>", Effects(Write(edited, details)));

        var reordered = new PictureFill(read.Blip.WithEffects([read.Blip.Effects[1], read.Blip.Effects[0]]));
        Assert.AreEqual("<a:lum bright=\"10000\"/><a:grayscl/>", Effects(Write(reordered, details)));
    }

    [TestMethod]
    public void Write_BlipWithOnlyEffects_StillWritesTheBlipElement()
    {
        string written = Normalize(Write(new PictureFill(new Blip(effects: [new GrayscaleEffect()]))));
        Assert.AreEqual("<a:blipFill><a:blip><a:grayscl/></a:blip></a:blipFill>", written);
    }

    [TestMethod]
    public void Write_PreservedChildren_FollowTheEffectsThatPrecededThem()
    {
        PictureFill read = ReadPicture("<a:grayscl/><a:bogus/><a:lum bright=\"10000\"/>", out FillReadDetails details, out _);

        // Reordered: the element goes in front of the effect at the index where it stood.
        var reordered = new PictureFill(read.Blip.WithEffects([read.Blip.Effects[1], read.Blip.Effects[0]]));
        Assert.AreEqual("<a:lum bright=\"10000\"/><a:bogus/><a:grayscl/>", Effects(Write(reordered, details)));

        // Shortened below the index: the element goes after the last effect.
        var shortened = new PictureFill(read.Blip.WithEffects([read.Blip.Effects[0]]));
        Assert.AreEqual("<a:grayscl/><a:bogus/>", Effects(Write(shortened, details)));

        // Emptied: the element is written alone.
        var emptied = new PictureFill(read.Blip.WithEffects(null));
        Assert.AreEqual("<a:bogus/>", Effects(Write(emptied, details)));
    }

    [TestMethod]
    public void Write_DetailsFollowTheEffectTheyWereReadWith()
    {
        PictureFill read = ReadPicture("<a:alphaMod><a:cont type=\"tree\"><a:grayscl/></a:cont></a:alphaMod><a:duotone>" + Red + Blue + Green + "</a:duotone>", out FillReadDetails details, out _);

        // Moved to the first place, the effects keep what was read with them.
        var moved = new PictureFill(read.Blip.WithEffects([read.Blip.Effects[1], read.Blip.Effects[0]]));
        Assert.AreEqual(
            "<a:duotone>" + Red + Blue + Green + "</a:duotone><a:alphaMod><a:cont type=\"tree\"><a:grayscl/></a:cont></a:alphaMod>",
            Effects(Write(moved, details)));

        // An equal record that the reader did not create has none of it: the container is written from the model.
        var replaced = new PictureFill(read.Blip.WithEffects([new AlphaModulateEffect(new EffectContainer(EffectContainerType.Tree)), new DuotoneEffect(s_red, s_blue)]));
        Assert.AreEqual(
            "<a:alphaMod><a:cont type=\"tree\"/></a:alphaMod><a:duotone>" + Red + Blue + "</a:duotone>",
            Effects(Write(replaced, details)));
    }

    [TestMethod]
    public void Write_FillOverlayWithPictureFill_WritesItsRelationship()
    {
        var relationships = new RelationshipCollection(PartName.Parse(SlidePart));
        var overlay = new FillOverlayImageEffect(new PictureFill(new Blip(s_png)), BlendMode.Multiply);
        string written = Normalize(Write(Picture(overlay), relationships: relationships));
        StringAssert.Contains(written, "<a:fillOverlay blend=\"mult\"><a:blipFill><a:blip r:embed=\"rId1\"/></a:blipFill></a:fillOverlay>");
        Assert.AreEqual(1, relationships.Count);
    }

    // ---- identity -----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Identity_ReadWriteRead_GivesTheSameEffectsAndTheSameText()
    {
        string[] contents =
        [
            .. s_fixtures.Select(static f => f.Xml),
            string.Concat(s_fixtures.Select(static f => f.Xml)),
            "<a:alphaInv>" + Red + Blue + "</a:alphaInv><a:duotone>" + Red + Blue + Green + "</a:duotone>",
            "<a:clrChange><a:clrFrom>" + Red + Blue + "</a:clrFrom><a:clrTo>" + Blue + "</a:clrTo><a:bogus/></a:clrChange>",
            "<a:fillOverlay blend=\"dissolve\"><a:solidFill>" + Red + "</a:solidFill><a:bogus/></a:fillOverlay>",
            "<a:alphaMod><a:cont type=\"tree\" name=\"n\"><a:alphaModFix amt=\"50000\"/></a:cont><a:bogus/></a:alphaMod>",
            "<a:bogus/><a:grayscl><a:bogus/></a:grayscl><a:bogus2/>",
        ];

        foreach (string content in contents)
        {
            RelationshipCollection relationships = ReadRelationships();
            FillReadResult first = Read(Blip(content), out _, relationships);
            string written = Write(first.Fill!, first.Details, relationships);
            FillReadResult second = Read(written, out _, ReadRelationships());
            CollectionAssert.AreEqual(((PictureFill)first.Fill!).Blip.Effects.ToArray(), ((PictureFill)second.Fill!).Blip.Effects.ToArray(), content);
            Assert.AreEqual(
                first.Details.Blip!.Children.Select(static c => c.EffectsBefore).ToArray().Length,
                second.Details.Blip!.Children.Length,
                content);
            Assert.AreEqual(written, Write(second.Fill!, second.Details, ReadRelationships()), content);
        }
    }

    [TestMethod]
    public void Identity_NewChains_ReadBackAsWritten()
    {
        ImageEffect[][] chains =
        [
            [],
            [new GrayscaleEffect()],
            [.. s_fixtures.Select(static f => f.Expected)],
            [new BlurImageEffect(new Length(5), false), new BlurImageEffect(new Length(5), false)],
        ];

        foreach (ImageEffect[] chain in chains)
        {
            string written = Write(Picture(chain));
            FillReadResult back = Read(written, out RecordingDiagnosticsSink sink);
            sink.AssertNone();
            CollectionAssert.AreEqual(chain, ((PictureFill)back.Fill!).Blip.Effects.ToArray(), written);
        }
    }
}
