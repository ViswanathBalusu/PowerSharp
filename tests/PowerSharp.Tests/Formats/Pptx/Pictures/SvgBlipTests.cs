// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Pictures;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Formatting;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Zip;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;
using PowerSharp.Testing.Diagnostics;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;
using OpcBuilder = PowerSharp.Testing.Builders.OpcBuilder;
using OpcTargetMode = PowerSharp.Testing.Builders.OpcTargetMode;

namespace PowerSharp.Tests.Formats.Pptx.Pictures;

/// <summary>
/// Tests of SVG blips, image layers and the extensions of <c>a:blip</c> (T14.01.06, SR-IMG-014 to SR-IMG-019). A slide is read from a package with the picture reader, saved with the picture
/// writer and the image part writer of a save, put into a new package with the independent <see cref="OpcBuilder"/> and read again; no API saves a whole presentation yet. The relationship
/// identifiers of the saved slide are all different from those that were read, so an identifier that was copied would lead nowhere.
/// </summary>
/// <remarks>
/// The markup of the generated packages follows what PowerPoint 16.0 writes (measured on the two corpus files). That build writes an SVG picture without a raster fallback when it is driven
/// without a window, so the fallback of <c>r:embed</c> comes from the generated package. The corpus files are not in git (FR-TST-040): the tests that use them end inconclusive where the
/// store does not have them.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-IMG-014")]
[Requirement("SR-IMG-015")]
[Requirement("SR-IMG-016")]
[Requirement("SR-IMG-017")]
[Requirement("SR-IMG-018")]
[Requirement("SR-IMG-019")]
[Requirement("FR-IMG-047")]
[Requirement("FR-IMG-078")]
[Requirement("FR-IMG-090")]
public sealed class SvgBlipTests
{
    private const string Odr = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
    private const string ImageType = Odr + "image";
    private const string HdPhotoType = "http://schemas.microsoft.com/office/2007/relationships/hdphoto";
    private const string Pml = "application/vnd.openxmlformats-officedocument.presentationml.";
    private const string SlidePart = "/ppt/slides/slide1.xml";
    private const string Media = "/ppt/media/";
    private const string SvgUri = "{96DAC541-7B7A-43D3-8B79-37D633B846F1}";
    private const string ImagePropertiesUri = "{BEBA8EAE-BF5A-486C-A8C5-ECC9F3942E4B}";
    private const string LocalDpiUri = "{28A0092B-C50C-407E-A947-70E740481C1C}";
    private const string UnknownUri = "{11111111-2222-3333-4444-555555555555}";
    private const string Svg = "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"96\" height=\"48\"><rect width=\"96\" height=\"48\" fill=\"#2060C0\"/></svg>";

    private const string Namespaces = " xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\" xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\""
        + " xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"";

    private const string LocalDpi = "<a:ext uri=\"" + LocalDpiUri + "\"><a14:useLocalDpi xmlns:a14=\"http://schemas.microsoft.com/office/drawing/2010/main\" val=\"0\"/></a:ext>";

    private const string SvgExtension = "<a:ext uri=\"" + SvgUri + "\"><asvg:svgBlip xmlns:asvg=\"http://schemas.microsoft.com/office/drawing/2016/SVG/main\" r:embed=\"rId3\"/></a:ext>";

    private const string LayerExtension = "<a:ext uri=\"" + ImagePropertiesUri + "\"><a14:imgProps xmlns:a14=\"http://schemas.microsoft.com/office/drawing/2010/main\">"
        + "<a14:imgLayer r:embed=\"rId4\"><a14:imgEffect><a14:artisticGlowEdges/></a14:imgEffect></a14:imgLayer></a14:imgProps></a:ext>";

    private static readonly XNamespace s_p = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private static readonly XNamespace s_a = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private static readonly XNamespace s_r = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private static readonly XNamespace s_a14 = "http://schemas.microsoft.com/office/drawing/2010/main";
    private static readonly XNamespace s_asvg = "http://schemas.microsoft.com/office/drawing/2016/SVG/main";

    private static readonly byte[] s_png = Png(200, 100);
    private static readonly byte[] s_svg = Encoding.UTF8.GetBytes(Svg);
    private static readonly byte[] s_hdPhoto = JpegXr();

    // ---- SVG pictures (SR-IMG-014, FR-IMG-090) ------------------------------------------------------------------------------------------------

    [TestMethod]
    public void SvgBlip_WithARasterFallback_RoundTrips()
    {
        using var deck = Deck.Build(Blip(LocalDpi + SvgExtension));
        Blip blip = deck.Frames.Single().Fill.Blip;

        AssertImage(deck, blip.Image, ImageFormat.Png, "image/png", s_png);
        AssertImage(deck, blip.SvgImage, ImageFormat.Svg, "image/svg+xml", s_svg);
        Assert.IsFalse(blip.UseLocalDpi);
        AssertSequence(Roles(deck, blip.Image), ImageUsageRole.Image);
        AssertSequence(Roles(deck, blip.SvgImage), ImageUsageRole.Svg);

        Saved saved = deck.Save();

        XElement written = saved.Blips.Single();
        AssertSequence(Uris(written), LocalDpiUri, SvgUri);
        saved.AssertRelationship((string?)written.Attribute(s_r + "embed"), ImageType, Media + "image1.png", "image/png", s_png);
        saved.AssertRelationship((string?)written.Descendants(s_asvg + "svgBlip").Single().Attribute(s_r + "embed"), ImageType, Media + "image2.svg", "image/svg+xml", s_svg);
        deck.Sink.AssertNone();

        using var again = Deck.Open(saved.ToPackage());
        Blip second = again.Frames.Single().Fill.Blip;
        AssertImage(again, second.Image, ImageFormat.Png, "image/png", s_png);
        AssertImage(again, second.SvgImage, ImageFormat.Svg, "image/svg+xml", s_svg);
        Assert.IsFalse(second.UseLocalDpi);
    }

    [TestMethod]
    public void SvgBlip_WithALink_KeepsTheLinkAsLongAsItHasItsImage()
    {
        string linked = SvgExtension.Replace("r:embed=\"rId3\"", "r:embed=\"rId3\" r:link=\"rId5\"", StringComparison.Ordinal);
        using var deck = Deck.Build(Blip(linked));

        Saved saved = deck.Save();

        XElement svg = saved.Blips.Single().Descendants(s_asvg + "svgBlip").Single();
        saved.AssertRelationship((string?)svg.Attribute(s_r + "embed"), ImageType, Media + "image2.svg", "image/svg+xml", s_svg);
        Relationship link = saved.Relationships.GetById((string)svg.Attribute(s_r + "link")!)!;
        Assert.AreEqual(ImageType, link.Type);
        Assert.AreEqual(TargetMode.External, link.TargetMode);
        Assert.AreEqual("https://example.com/mark.svg", link.Target);

        // The link names the source of the image that was replaced, so it goes with it.
        PictureFrame frame = deck.Frames.Single();
        PresentationImage other = deck.Presentation.Images.Add(Encoding.UTF8.GetBytes(Svg.Replace("#2060C0", "#C06020", StringComparison.Ordinal)));
        frame.Fill = frame.Fill with { Blip = frame.Fill.Blip with { SvgImage = other.Reference } };
        XElement replaced = deck.Save().Blips.Single().Descendants(s_asvg + "svgBlip").Single();
        Assert.IsNotNull(replaced.Attribute(s_r + "embed"));
        Assert.IsNull(replaced.Attribute(s_r + "link"));
    }

    [TestMethod]
    public void SvgBlip_WithOnlyALink_IsPreservedWithoutADiagnostic()
    {
        string linked = SvgExtension.Replace("r:embed=\"rId3\"", "r:link=\"rId5\"", StringComparison.Ordinal);
        using var deck = Deck.Build(Blip(linked));

        Assert.IsNull(deck.Frames.Single().Fill.Blip.SvgImage);
        deck.Sink.AssertNone();

        Saved saved = deck.Save();
        XElement svg = saved.Blips.Single().Descendants(s_asvg + "svgBlip").Single();
        Assert.AreEqual("https://example.com/mark.svg", saved.Relationships.GetById((string)svg.Attribute(s_r + "link")!)!.Target);
    }

    // ---- image layers (SR-IMG-016, SR-IMG-019) ------------------------------------------------------------------------------------------------

    [TestMethod]
    public void ImageLayer_CountsAsAUsage_AndRoundTripsWithItsHdPhotoPart()
    {
        using var deck = Deck.Build(Blip(LayerExtension + LocalDpi));
        ImageLayerInfo layer = deck.Frames.Single().Fill.Blip.ImageLayer!;
        AssertImage(deck, layer.Original, ImageFormat.JpegXr, "image/vnd.ms-photo", s_hdPhoto);
        AssertSequence(Roles(deck, layer.Original), ImageUsageRole.LayerOriginal);
        Assert.AreEqual(ArtisticEffectKind.GlowEdges, ((ArtisticEffect)layer.Effects.Single()).Kind);

        Saved saved = deck.Save();

        XElement written = saved.Blips.Single();
        AssertSequence(Uris(written), ImagePropertiesUri, LocalDpiUri);
        XElement writtenLayer = written.Descendants(s_a14 + "imgLayer").Single();
        saved.AssertRelationship((string?)writtenLayer.Attribute(s_r + "embed"), HdPhotoType, Media + "hdphoto1.wdp", "image/vnd.ms-photo", s_hdPhoto);
        Assert.AreEqual("artisticGlowEdges", writtenLayer.Elements(s_a14 + "imgEffect").Single().Elements().Single().Name.LocalName);

        using var again = Deck.Open(saved.ToPackage());
        AssertImage(again, again.Frames.Single().Fill.Blip.ImageLayer!.Original, ImageFormat.JpegXr, "image/vnd.ms-photo", s_hdPhoto);
    }

    [TestMethod]
    public void ImageLayer_OfAClonedFill_IsRemappedToThePartThatIsWritten()
    {
        using var deck = Deck.Build(Blip(LayerExtension + SvgExtension));
        PictureFrame frame = deck.Frames.Single();
        var copy = new PictureFrame { Fill = frame.Fill };
        _ = deck.Slide.Shapes.Shapes.Remove(frame);
        deck.Slide.Shapes.Shapes.Add(copy);

        Saved saved = deck.Save();

        XElement written = saved.Blips.Single();
        saved.AssertRelationship((string?)written.Attribute(s_r + "embed"), ImageType, Media + "image1.png", "image/png", s_png);
        saved.AssertRelationship((string?)written.Descendants(s_a14 + "imgLayer").Single().Attribute(s_r + "embed"), HdPhotoType, Media + "hdphoto1.wdp", "image/vnd.ms-photo", s_hdPhoto);
        saved.AssertRelationship((string?)written.Descendants(s_asvg + "svgBlip").Single().Attribute(s_r + "embed"), ImageType, Media + "image2.svg", "image/svg+xml", s_svg);
    }

    [TestMethod]
    public void ImageLayer_OfAnAddedImage_GetsTheTypesOfItsSniffedFormat()
    {
        using var deck = Deck.Build();
        PresentationImage picture = deck.Presentation.Images.Add(s_png);
        PresentationImage original = deck.Presentation.Images.Add(s_hdPhoto);

        // A handle made from the identity alone names no content type.
        var layer = new ImageLayerInfo(new ImageReference(original.Id), [new ArtisticEffect(ArtisticEffectKind.Blur)]);
        deck.Slide.Shapes.Shapes.Add(new PictureFrame { Fill = new PictureFill(deck.Presentation.Images.CreateBlip(picture) with { ImageLayer = layer }) });

        Saved saved = deck.Save();

        XElement written = saved.Blips.Single();
        AssertSequence(Uris(written), ImagePropertiesUri, LocalDpiUri);
        string id = (string)written.Descendants(s_a14 + "imgLayer").Single().Attribute(s_r + "embed")!;
        Relationship relationship = saved.Relationships.GetById(id)!;
        Assert.AreEqual(HdPhotoType, relationship.Type);
        Assert.AreEqual("image/vnd.ms-photo", saved.Images.Entries.Single(entry => entry.Name == relationship.ResolvedTarget).Part.ContentType);
    }

    [TestMethod]
    [DataRow(true, false)]
    [DataRow(false, true)]
    public void DiscardImageEditingData_DropsTheLayerAndItsImageFromTheFileOnly(bool option, bool setting)
    {
        using var deck = Deck.Build(Blip(LayerExtension + LocalDpi));
        deck.Presentation.ImageSettings = deck.Presentation.ImageSettings with { DiscardEditingData = setting };

        Saved saved = deck.Save(new PptxSaveOptions { DiscardImageEditingData = option });

        AssertSequence(Uris(saved.Blips.Single()), LocalDpiUri);
        AssertSequence(saved.Images.Entries.Select(static entry => entry.Name.Value), Media + "image1.png");
        Assert.IsEmpty(saved.Relationships.GetByType(HdPhotoType));
        Assert.IsNotNull(deck.Frames.Single().Fill.Blip.ImageLayer, "The model keeps the layer.");
        Assert.HasCount(2, deck.Presentation.Images);

        // The next save without the option writes it.
        deck.Presentation.ImageSettings = deck.Presentation.ImageSettings with { DiscardEditingData = false };
        AssertSequence(Uris(deck.Save().Blips.Single()), ImagePropertiesUri, LocalDpiUri);
    }

    [TestMethod]
    public void DiscardImageEditingData_KeepsAnOriginalThatAnotherPictureShows()
    {
        using var deck = Deck.Build(Blip(LayerExtension), "<a:blip r:embed=\"rId4\"/>");

        Saved saved = deck.Save(new PptxSaveOptions { DiscardImageEditingData = true });

        Assert.IsEmpty(saved.Blips[0].Descendants(s_a14 + "imgProps"));
        saved.AssertRelationship((string?)saved.Blips[1].Attribute(s_r + "embed"), ImageType, Media + "hdphoto1.wdp", "image/vnd.ms-photo", s_hdPhoto);
    }

    [TestMethod]
    public void DiscardImageEditingData_AlsoDropsALayerThatIsOnlyPreserved()
    {
        // The second a14:imgProps of a blip maps to no member.
        using var deck = Deck.Build(Blip(LayerExtension + LayerExtension + LocalDpi));

        Assert.HasCount(3, Uris(deck.Save().Blips.Single()));
        AssertSequence(Uris(deck.Save(new PptxSaveOptions { DiscardImageEditingData = true }).Blips.Single()), LocalDpiUri);
    }

    [TestMethod]
    public void ImageLayer_WhoseOriginalIsMissing_DoesNotKeepAnIdentifierOfThePartThatWasRead()
    {
        string missing = LayerExtension.Replace("rId4", "rId77", StringComparison.Ordinal);
        using var deck = Deck.Build(Blip(missing));
        deck.Sink.AssertCodes("PS1401");

        XElement layer = deck.Save().Blips.Single().Descendants(s_a14 + "imgLayer").Single();

        Assert.IsNull(layer.Attribute(s_r + "embed"));
        Assert.HasCount(1, layer.Elements());
    }

    // ---- new blips (SR-IMG-015, SR-IMG-018, FR-IMG-078) ---------------------------------------------------------------------------------------

    [TestMethod]
    public void NewBlip_WritesUseLocalDpiBeforeSvgBlip()
    {
        using var deck = Deck.Build();
        SvgImagePair pair = deck.Presentation.Images.AddSvg(SvgImage.FromText(Svg), new AddSvgOptions(Fallback: s_png));
        Blip blip = deck.Presentation.Images.CreateBlip(pair.Svg);
        Assert.AreEqual(pair.Fallback.Reference, blip.Image);
        Assert.AreEqual(pair.Svg.Reference, blip.SvgImage);
        Assert.IsFalse(blip.UseLocalDpi);
        deck.Slide.Shapes.Shapes.Add(new PictureFrame { Fill = new PictureFill(blip) });

        Saved saved = deck.Save();

        XElement written = saved.Blips.Single();
        AssertSequence(Uris(written), LocalDpiUri, SvgUri);
        Assert.AreEqual("0", (string?)written.Descendants(s_a14 + "useLocalDpi").Single().Attribute("val"));
        saved.AssertRelationship((string?)written.Attribute(s_r + "embed"), ImageType, Media + "image1.png", "image/png", s_png);
        saved.AssertRelationship((string?)written.Descendants(s_asvg + "svgBlip").Single().Attribute(s_r + "embed"), ImageType, Media + "image2.svg", "image/svg+xml", s_svg);
    }

    [TestMethod]
    public void LoadedBlip_KeepsItsExtensionOrder()
    {
        using var deck = Deck.Build(Blip(SvgExtension + LocalDpi + LayerExtension));

        AssertSequence(Uris(deck.Save().Blips.Single()), SvgUri, LocalDpiUri, ImagePropertiesUri);
    }

    // ---- relationships inside preserved content (SR-IMG-017, FR-IMG-047) ----------------------------------------------------------------------

    [TestMethod]
    public void PreservedExtension_KeepsItsRelationships_WithTheIdentifiersOfThePartThatIsWritten()
    {
        const string Unknown = "<a:ext uri=\"" + UnknownUri + "\"><x:data xmlns:x=\"urn:x\" r:embed=\"rId3\" kept=\"1\"><x:part r:link=\"rId5\"/><x:action r:id=\"rId6\"/><x:missing r:id=\"rId7\"/>text</x:data></a:ext>";
        using var deck = Deck.Build(Blip(Unknown));
        PresentationImage image = deck.Presentation.Images.Single(static image => image.Format == ImageFormat.Svg);
        ImageUsage usage = image.Usages.Single();
        Assert.AreEqual(ImageUsageKind.Preserved, usage.Kind);
        Assert.AreSame(deck.Frames.Single(), usage.Node);
        Assert.AreEqual("rId3", usage.RelationshipId);

        Saved saved = deck.Save();

        XNamespace x = "urn:x";
        XElement data = saved.Blips.Single().Descendants(x + "data").Single();
        saved.AssertRelationship((string?)data.Attribute(s_r + "embed"), ImageType, Media + "image2.svg", "image/svg+xml", s_svg);
        Assert.AreEqual("https://example.com/mark.svg", saved.Relationships.GetById((string)data.Element(x + "part")!.Attribute(s_r + "link")!)!.Target);
        Assert.AreEqual("1", (string?)data.Attribute("kept"));
        Assert.AreEqual("text", data.Value);

        // A hyperlink is neither an image nor an image link, but it needs no part either.
        Relationship hyperlink = saved.Relationships.GetById((string)data.Element(x + "action")!.Attribute(s_r + "id")!)!;
        Assert.AreEqual(Odr + "hyperlink", hyperlink.Type);
        Assert.AreEqual("https://example.com/", hyperlink.Target);

        // The slide that is written has another relationship with the identifier of the image whose part is missing, and the attribute must not name that one.
        Assert.IsNull(data.Element(x + "missing")!.Attribute(s_r + "id"));
        deck.Sink.AssertNone();
    }

    [TestMethod]
    public void PreservedChildOfTheBlip_KeepsItsRelationships()
    {
        const string Unknown = "<x:future xmlns:x=\"urn:x\" r:embed=\"rId3\"/>";
        using var deck = Deck.Build("<a:blip r:embed=\"rId2\">" + Unknown + "</a:blip>");

        Saved saved = deck.Save();

        XElement future = saved.Blips.Single().Elements().Single();
        saved.AssertRelationship((string?)future.Attribute(s_r + "embed"), ImageType, Media + "image2.svg", "image/svg+xml", s_svg);
    }

    [TestMethod]
    public void PreservedExtension_FollowsTheReplacementOfItsImage()
    {
        const string Unknown = "<a:ext uri=\"" + UnknownUri + "\"><x:data xmlns:x=\"urn:x\" r:embed=\"rId3\"/></a:ext>";
        using var deck = Deck.Build(Blip(Unknown));
        byte[] bytes = Png(7, 5);
        PresentationImage replacement = deck.Presentation.Images.Add(bytes);

        deck.Presentation.Images.ReplaceEverywhere(deck.Presentation.Images.Single(static image => image.Format == ImageFormat.Svg), replacement);

        Saved saved = deck.Save();
        XElement data = saved.Blips.Single().Descendants(XName.Get("data", "urn:x")).Single();
        Relationship relationship = saved.Relationships.GetById((string)data.Attribute(s_r + "embed")!)!;
        CollectionAssert.AreEqual(bytes, saved.Content(relationship.ResolvedTarget!.Value));
    }

    // ---- files that PowerPoint saved ----------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void PowerPointSvgPicture_RoundTrips()
    {
        using var deck = Deck.Open(ReadCorpus("team-authored/svg-picture", "feature:svg-picture"));
        Blip blip = deck.Frames.Single().Fill.Blip;
        Assert.IsNull(blip.Image, "PowerPoint wrote no raster fallback.");
        Assert.IsNotNull(blip.SvgImage);
        byte[] svg = blip.SvgImage.Value.Resolve(deck.Presentation).ReadAllBytes().ToArray();
        Assert.AreEqual(ImageFormat.Svg, blip.SvgImage.Value.Resolve(deck.Presentation).Format);

        Saved saved = deck.Save();

        AssertSameMarkup(deck.SourceBlips.Single(), saved.Blips.Single());
        saved.AssertRelationship((string?)saved.Blips.Single().Descendants(s_asvg + "svgBlip").Single().Attribute(s_r + "embed"), ImageType, blip.SvgImage.Value.PartName!, "image/svg+xml", svg);
    }

    [TestMethod]
    public void PowerPointSvgPictureWithALink_RoundTrips()
    {
        using var deck = Deck.Open(ReadCorpus("team-authored/svg-picture-link", "feature:svg-picture"));
        Assert.IsFalse(deck.Frames.Single().Fill.Blip.UseLocalDpi);

        Saved saved = deck.Save();

        AssertSameMarkup(deck.SourceBlips.Single(), saved.Blips.Single());
        AssertSequence(Uris(saved.Blips.Single()), LocalDpiUri, SvgUri);
        string link = (string)saved.Blips.Single().Descendants(s_asvg + "svgBlip").Single().Attribute(s_r + "link")!;
        Assert.AreEqual("https://example.com/mark.svg", saved.Relationships.GetById(link)!.Target);
    }

    [TestMethod]
    public void PowerPointArtisticEffectPicture_RoundTripsWithItsHdPhotoLayer()
    {
        using var deck = Deck.Open(ReadCorpus("team-authored/artistic-effect-picture", "feature:artistic-effect-picture"));
        Blip blip = deck.Frames.Single().Fill.Blip;
        Assert.AreEqual(ArtisticEffectKind.GlowEdges, ((ArtisticEffect)blip.ImageLayer!.Effects.Single()).Kind);
        ImageReference original = blip.ImageLayer.Original!.Value;
        byte[] photo = original.Resolve(deck.Presentation).ReadAllBytes().ToArray();
        Assert.AreEqual(ImageFormat.JpegXr, original.Resolve(deck.Presentation).Format);

        Saved saved = deck.Save();

        AssertSameMarkup(deck.SourceBlips.Single(), saved.Blips.Single());
        saved.AssertRelationship((string?)saved.Blips.Single().Descendants(s_a14 + "imgLayer").Single().Attribute(s_r + "embed"), HdPhotoType, original.PartName!, "image/vnd.ms-photo", photo);
        AssertSequence(Uris(deck.Save(new PptxSaveOptions { DiscardImageEditingData = true }).Blips.Single()), LocalDpiUri);
    }

    // ---- helpers ----------------------------------------------------------------------------------------------------------------------------------

    private static string Blip(string extensions)
    {
        return "<a:blip r:embed=\"rId2\"><a:extLst>" + extensions + "</a:extLst></a:blip>";
    }

    private static void AssertSequence<T>(IEnumerable<T> actual, params T[] expected)
    {
        CollectionAssert.AreEqual(expected, actual.ToArray());
    }

    private static string[] Uris(XElement blip)
    {
        return [.. blip.Elements(s_a + "extLst").Elements(s_a + "ext").Select(static ext => (string)ext.Attribute("uri")!)];
    }

    private static ImageUsageRole[] Roles(Deck deck, ImageReference? image)
    {
        return [.. image!.Value.Resolve(deck.Presentation).Usages.Select(static usage => usage.Role)];
    }

    private static void AssertImage(Deck deck, ImageReference? reference, ImageFormat format, string contentType, byte[] content)
    {
        Assert.IsNotNull(reference);
        PresentationImage image = reference.Value.Resolve(deck.Presentation);
        Assert.AreEqual(format, image.Format);
        Assert.AreEqual(contentType, reference.Value.ContentType);
        CollectionAssert.AreEqual(content, image.ReadAllBytes().ToArray());
    }

    // The same elements and attributes in the same order, with the values of relationship attributes and the namespace declarations left out.
    private static void AssertSameMarkup(XElement expected, XElement actual)
    {
        Assert.AreEqual(Describe(expected), Describe(actual));
    }

    private static string Describe(XElement element)
    {
        IEnumerable<string> attributes = element.Attributes()
            .Where(static attribute => !attribute.IsNamespaceDeclaration)
            .Select(static attribute => attribute.Name + (attribute.Name.Namespace == s_r ? string.Empty : "=" + attribute.Value))
            .Order(StringComparer.Ordinal);
        return element.Name + "[" + string.Join(",", attributes) + "](" + string.Concat(element.Elements().Select(Describe)) + ")";
    }

    private static byte[] ReadCorpus(string id, string query)
    {
        CorpusFile? file = CorpusApi.Query(query).FirstOrDefault(file => file.Id == id);
        if (file is null)
        {
            Assert.Inconclusive($"The corpus has no entry '{id}' for the tag query '{query}': a maintainer adds the files that PowerPoint saved to the corpus store. {CorpusApi.FetchCommand}");
        }

        using Stream stream = file.OpenRead();
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    // The signature, an 8-bit RGBA IHDR and IEND; the sniffer does not check the CRCs.
    private static byte[] Png(int width, int height)
    {
        byte[] bytes = new byte[8 + 25 + 12];
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }.CopyTo(bytes, 0);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(8), 13);
        "IHDR"u8.CopyTo(bytes.AsSpan(12));
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(16), width);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(20), height);
        bytes[24] = 8;
        bytes[25] = 6;
        "IEND"u8.CopyTo(bytes.AsSpan(37));
        return bytes;
    }

    // A JPEG XR file (ITU-T T.832 Annex A): "II", 0xBC, version 1, and a directory with the image width and height (tags BC80 and BC81).
    private static byte[] JpegXr()
    {
        byte[] bytes = new byte[8 + 2 + (2 * 12) + 4];
        new byte[] { 0x49, 0x49, 0xBC, 0x01, 8, 0, 0, 0, 2, 0 }.CopyTo(bytes, 0);
        (ushort Tag, int Value)[] entries = [(0xBC80, 64), (0xBC81, 32)];
        for (int i = 0; i < entries.Length; i++)
        {
            Span<byte> entry = bytes.AsSpan(10 + (i * 12), 12);
            BinaryPrimitives.WriteUInt16LittleEndian(entry, entries[i].Tag);
            BinaryPrimitives.WriteUInt16LittleEndian(entry[2..], 4);
            BinaryPrimitives.WriteInt32LittleEndian(entry[4..], 1);
            BinaryPrimitives.WriteInt32LittleEndian(entry[8..], entries[i].Value);
        }

        return bytes;
    }

    /// <summary>The first slide of a package, read as a loader reads it, and the presentation that holds it.</summary>
    private sealed class Deck : IDisposable
    {
        private readonly OpcPackage _package;
        private readonly ZipPackageReader _zip;
        private readonly OperationScope _scope;
        private readonly PicReader _pictures;
        private readonly ShapeReadState _state;

        private Deck(byte[] bytes)
        {
            Sink = new RecordingDiagnosticsSink();
            _scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
            _package = OpcPackage.Open(new MemoryStream(bytes), PackageReadOptions.Default, _scope);
            _zip = ZipPackageReader.Open(new MemoryStream(bytes), _scope);
            var graph = PartGraph.Build(_package, _scope);
            Packaging.Opc.OpcPart slidePart = graph.GetNode(PartName.Parse(SlidePart))!.Part;
            Presentation = new Presentation();
            Slide = new Slide(Presentation);
            Presentation.PageIds.AssignNewId(Slide);
            Presentation.Slides.AttachLast(Slide);
            var registrar = new BinaryPartRegistrar(Presentation.Blobs, _scope, PackagePartRanges.FromZip(_zip, () => new MemoryStream(bytes)));
            _ = registrar.Register(PartDispatcher.DispatchAll(graph, _scope));
            var images = new ImagePartReader(Presentation, registrar, _scope.Diagnostics);
            Sink.Clear();

            using (Stream source = slidePart.OpenRead())
            {
                SourceBlips = [.. XElement.Load(source).Descendants(s_a + "blip")];
            }

            var context = new PptxReadContext(_scope);
            using PptxPartReader reader = context.OpenPart(slidePart);
            ShapeTree tree = Slide.Shapes;
            var recorder = new PreservedXmlRecorder(reader, tree, _scope);
            while (reader.Read() && !(reader.NodeType == XmlNodeType.Element && reader.LocalName == "spTree"))
            {
            }

            var nonVisual = new NonVisualPropertiesReader();
            _pictures = new PicReader(nonVisual, images.CreateHost(slidePart.Relationships));
            var seams = new ShapeTreeSeams();
            nonVisual.Register(seams);
            _pictures.Register(seams);
            _ = new ShapeTreeReader(context, reader, recorder, preserver: null, seams).Read(tree);
            while (reader.Read())
            {
            }

            recorder.Complete();
            _state = new ShapeReadState { NonVisual = nonVisual, Transforms = new ShapeTransformTable() };
        }

        public Presentation Presentation { get; }

        public Slide Slide { get; }

        public RecordingDiagnosticsSink Sink { get; }

        /// <summary>Gets the blips of the slide part as the file has them.</summary>
        public XElement[] SourceBlips { get; }

        public PictureFrame[] Frames => [.. Slide.Shapes.Descendants().OfType<PictureFrame>()];

        public static Deck Open(byte[] bytes)
        {
            return new Deck(bytes);
        }

        /// <summary>
        /// Builds and opens a deck with one picture for each blip. The relationships of the slide are rId2 (a PNG image), rId3 (an SVG image), rId4 (an HD Photo image), rId5 (a linked image),
        /// rId6 (a hyperlink) and rId7 (an image whose part is missing). Without a blip the package has no images.
        /// </summary>
        public static Deck Build(params string[] blips)
        {
            var slide = new StringBuilder("<p:sld" + Namespaces + "><p:cSld><p:spTree><p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>");
            for (int i = 0; i < blips.Length; i++)
            {
                _ = slide.Append(CultureInfo.InvariantCulture, $"<p:pic><p:nvPicPr><p:cNvPr id=\"{i + 2}\" name=\"Picture {i + 1}\"/><p:cNvPicPr/><p:nvPr/></p:nvPicPr><p:blipFill>")
                    .Append(blips[i]).Append("<a:stretch><a:fillRect/></a:stretch></p:blipFill><p:spPr/></p:pic>");
            }

            var part = new BuilderPart(SlidePart, Pml + "slide+xml", slide.Append("</p:spTree></p:cSld></p:sld>").ToString());
            if (blips.Length == 0)
            {
                return new Deck(Pack(part, []));
            }

            part.AddRelationship(ImageType, "../media/image1.png", id: "rId2");
            part.AddRelationship(ImageType, "../media/image2.svg", id: "rId3");
            part.AddRelationship(HdPhotoType, "../media/hdphoto1.wdp", id: "rId4");
            part.AddRelationship(ImageType, "https://example.com/mark.svg", OpcTargetMode.External, "rId5");
            part.AddRelationship(Odr + "hyperlink", "https://example.com/", OpcTargetMode.External, "rId6");
            part.AddRelationship(ImageType, "../media/missing.png", id: "rId7");
            return new Deck(Pack(part, [(Media + "image1.png", "image/png", s_png), (Media + "image2.svg", "image/svg+xml", s_svg), (Media + "hdphoto1.wdp", "image/vnd.ms-photo", s_hdPhoto)]));
        }

        public static byte[] Pack(BuilderPart slide, IEnumerable<(string Name, string ContentType, byte[] Data)> images)
        {
            var builder = new OpcBuilder();
            builder.AddPackageRelationship(Odr + "officeDocument", "ppt/presentation.xml");
            var main = new BuilderPart("/ppt/presentation.xml", Pml + "presentation.main+xml", "<p:presentation/>");
            main.AddRelationship(Odr + "slide", "slides/slide1.xml");
            builder.AddPart(main);
            builder.AddPart(slide);
            foreach ((string name, string contentType, byte[] data) in images)
            {
                builder.AddPart(name, contentType, data);
            }

            return builder.Build();
        }

        /// <summary>Writes the slide as a save does: the scope, the settings and the image writer of the save, then the slide part with relationships that are all new.</summary>
        public Saved Save(PptxSaveOptions? pptx = null)
        {
            var options = new SaveOptions { Pptx = pptx ?? new PptxSaveOptions(), Diagnostics = new DiagnosticsOptions { Sink = Sink } };
            using OperationScope scope = PptxWriter.CreateScope(options);
            var settings = PptxSaveSettings.Create(Presentation, options);
            var images = ImagePartWriter.Create(Presentation, new PartNameAllocator(), settings, scope);
            var relationships = new RelationshipCollection(PartName.Parse(SlidePart));
            for (int i = 1; i < 10; i++)
            {
                // Every identifier of the source part belongs to a relationship of another type here.
                string number = i.ToString(CultureInfo.InvariantCulture);
                _ = relationships.Add(Odr + "tags", "../tags/tag" + number + ".xml", TargetMode.Internal, "rId" + number);
            }

            var pictures = new PicWriter(images.CreateHost(relationships), _pictures);
            var seams = new ShapeTreeWriteSeams();
            pictures.Register(seams);
            var treeWriter = new ShapeTreeWriter(seams, _state);
            using var stream = new MemoryStream();
            using (var writer = new PptxXmlWriter(stream, scope, SlidePart))
            {
                PagePartLayout layout = PagePartLayout.Empty;
                var emitter = new PreservedXmlEmitter(scope, layout.MceContext, SlidePart);
                AlternateContentSave alternate = layout.AlternateContent.PrepareSave(CommonSlideDataMapper.DefaultCanonical, scope, SlidePart);
                var session = new PageWriteSession(writer, emitter, alternate, ExtensionListHandler.Default, layout, treeWriter);
                treeWriter.Plan(session, Slide.Shapes);
                var namespaces = new NamespaceOrder("p", s_p.NamespaceName);
                _ = namespaces.UseKnown("a");
                _ = namespaces.UseKnown("r");
                treeWriter.RegisterNamespaces(namespaces, Slide.Shapes);
                pictures.RegisterNamespaces(namespaces, Slide.Shapes);
                emitter.StartRoot(writer, "sld", namespaces);
                writer.StartElement("p", "cSld");
                session.WriteShapeTree(Slide.Shapes);
                writer.EndElement();
                writer.EndElement();
                writer.Complete();
            }

            return new Saved(Encoding.UTF8.GetString(stream.ToArray()), relationships, images);
        }

        public void Dispose()
        {
            Presentation.Dispose();
            _zip.Dispose();
            _package.Dispose();
            _scope.Dispose();
        }
    }

    /// <summary>What a save wrote for the slide.</summary>
    private sealed class Saved(string slide, RelationshipCollection relationships, ImagePartWriter images)
    {
        public RelationshipCollection Relationships => relationships;

        public ImagePartWriter Images => images;

        public XElement[] Blips { get; } = [.. XElement.Parse(slide).Descendants(s_a + "blip")];

        public byte[] Content(PartName part)
        {
            Assert.IsTrue(images.TryGetContent(part, out IBlobSource? content), part.Value);
            using Stream stream = content.OpenRead();
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            return copy.ToArray();
        }

        public void AssertRelationship(string? id, string type, string part, string contentType, byte[] content)
        {
            Assert.IsNotNull(id, "The attribute is written.");
            Relationship relationship = relationships.GetById(id)!;
            Assert.AreEqual(type, relationship.Type);
            Assert.AreEqual(TargetMode.Internal, relationship.TargetMode);
            Assert.AreEqual(part, relationship.ResolvedTarget!.Value.Value);
            Assert.AreEqual(contentType, images.Entries.Single(entry => entry.Name == relationship.ResolvedTarget).Part.ContentType);
            CollectionAssert.AreEqual(content, Content(relationship.ResolvedTarget.Value));
        }

        public byte[] ToPackage()
        {
            var part = new BuilderPart(SlidePart, Pml + "slide+xml", slide);
            foreach (Relationship relationship in relationships.Where(static relationship => relationship.Type is ImageType or HdPhotoType))
            {
                part.AddRelationship(relationship.Type, relationship.Target, relationship.TargetMode == TargetMode.External ? OpcTargetMode.External : OpcTargetMode.Internal, relationship.Id);
            }

            return Deck.Pack(part, images.Entries.Select(entry => (entry.Name.Value, entry.Part.ContentType, Content(entry.Name))));
        }
    }
}
