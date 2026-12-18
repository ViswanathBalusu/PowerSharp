// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Pictures;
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
using PowerSharp.Testing.Diagnostics;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;
using OpcBuilder = PowerSharp.Testing.Builders.OpcBuilder;
using OpcTargetMode = PowerSharp.Testing.Builders.OpcTargetMode;
using ZipEntrySpec = PowerSharp.Testing.Builders.ZipEntrySpec;
using ZipLayout = PowerSharp.Testing.Builders.ZipLayout;

namespace PowerSharp.Tests.Formats.Pptx.Pictures;

/// <summary>
/// Tests of the image parts of a PPTX package (T14.01.05): <see cref="ImagePartReader"/>, <see cref="ImagePartWriter"/> and the images of <see cref="Presentation.Images"/> that nobody has
/// read yet. The packages are built with the independent <see cref="OpcBuilder"/> and read over a stream that records every byte range that was read, so that "not read" is checked on the
/// file itself and not only on the counters of the blob store. Identities are SHA-256 digests that the tests compute from the bytes they wrote.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-IMG-010")]
[Requirement("SR-IMG-011")]
[Requirement("SR-IMG-012")]
[Requirement("SR-IMG-013")]
[Requirement("SR-IMG-020")]
[Requirement("SR-IMG-021")]
[Requirement("SR-IMG-022")]
[Requirement("SR-IMG-023")]
[Requirement("SR-IMG-024")]
[Requirement("SR-IMG-025")]
[Requirement("SR-IMG-026")]
[Requirement("SR-IMG-027")]
[Requirement("FR-IMG-051")]
[Requirement("FR-IMG-070")]
[Requirement("FR-IMG-071")]
[Requirement("FR-IMG-072")]
[Requirement("FR-IMG-076")]
[Requirement("NFR-IMG-013")]
public sealed class ImagePartTests
{
    private const string Odr = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
    private const string StrictOdr = "http://purl.oclc.org/ooxml/officeDocument/relationships/";
    private const string Pml = "application/vnd.openxmlformats-officedocument.presentationml.";
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string Asvg = "http://schemas.microsoft.com/office/drawing/2016/SVG/main";
    private const string SvgUri = "{96DAC541-7B7A-43D3-8B79-37D633B846F1}";
    private const string SlidePart = "/ppt/slides/slide1.xml";
    private const string Media = "/ppt/media/";

    private static readonly string[] s_declaredTypes = ["image/jpeg", "image/x-png", "image/png"];

    // FR-PKG-138: every package has the defaults of rels and xml.
    private static readonly string[] s_defaults =
    [
        "png=image/png",
        "gif=image/gif",
        "bin=application/octet-stream",
        "rels=application/vnd.openxmlformats-package.relationships+xml",
        "xml=application/xml",
    ];

    private static readonly string[] s_svgTargets = ["../media/image1.png", "../media/image2.svg"];

    // ---- r:embed (SR-IMG-010, SR-IMG-011, FR-IMG-070) ---------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow(Odr + "image")]
    [DataRow(StrictOdr + "image")]
    public void Embed_OfAnImageRelationship_IsTheHandleOfThePart(string relationshipType)
    {
        byte[] png = Png(200, 100);
        using var load = new Load(slide => slide.AddRelationship(relationshipType, "../media/image1.png", id: "rId2"), ("image1.png", "image/png", png));

        Blip blip = load.ReadBlips("<a:blip r:embed=\"rId2\"/>").Single();

        ImageReference image = blip.Image!.Value;
        Assert.AreEqual(Media + "image1.png", image.PartName);
        Assert.AreEqual("image/png", image.ContentType);
        Assert.IsFalse(image.IsDefault);
        PresentationImage member = load.Presentation.Images.Single();
        Assert.AreSame(member, image.Resolve(load.Presentation));
        Assert.AreEqual(new BlobId(SHA256.HashData(png)), image.Id);
        Assert.AreEqual(image.Id, member.Id);
        CollectionAssert.AreEqual(png, member.ReadAllBytes().ToArray());
        load.Sink.AssertNone();
    }

    [TestMethod]
    [DataRow("rId7", "no relationship")]
    [DataRow("rId8", "missing part")]
    [DataRow("rId9", "empty part")]
    [DataRow("rId5", "not an image")]
    public void Embed_ThatLeadsNowhere_KeepsTheAttributeAndReportsPs1401(string id, string why)
    {
        using var load = new Load(
            slide =>
            {
                slide.AddRelationship(Odr + "image", "../media/gone.png", id: "rId8");
                slide.AddRelationship(Odr + "image", "../media/empty.png", id: "rId9");
                slide.AddRelationship(Odr + "slide", "../presentation.xml", id: "rId5");
            },
            ("empty.png", "image/png", []));

        FillReadResult fill = load.ReadFills("<a:blip r:embed=\"" + id + "\"/>").Single();

        Assert.IsNull(((PictureFill)fill.Fill!).Blip.Image, why);
        Assert.AreEqual(id, fill.Details.Blip!.DanglingEmbedId, why);
        load.Sink.AssertCodes("PS1401");
        load.Sink.AssertPart("PS1401", SlidePart);
        Assert.IsEmpty(load.Presentation.Images);

        // The attribute is written back while the part that is written keeps the relationship.
        ImagePartWriter writer = load.NewWriter();
        writer.KeepEmptyParts(load.Images.EmptyParts);
        string xml = Write(fill, writer.CreateHost(load.SlideRelationships));
        Assert.AreEqual(id != "rId7", xml.Contains("r:embed=\"" + id + "\"", StringComparison.Ordinal), xml);

        // An empty part stays a part of the save, so that the relationship keeps its target.
        Assert.HasCount(id == "rId9" ? 1 : 0, writer.Entries);
        if (id == "rId9")
        {
            AssertEntries(writer, (Media + "empty.png", Media + "empty.png"));
            Assert.IsEmpty(Content(writer, Media + "empty.png"));
        }
    }

    // ---- r:link (SR-IMG-012, SR-IMG-027, FR-IMG-071, FR-IMG-072, FR-IMG-076) -------------------------------------------------------------------

    [TestMethod]
    [DataRow("../pictures/a%20b.png")]
    [DataRow("file:///C:/Pictures/logo%20new.png")]
    [DataRow("https://example.com/a/../b.png?x=1&y=%2F#f")]
    public void Link_IsKeptAsWritten_AndWrittenAsAnExternalRelationship(string target)
    {
        using var load = new Load(
            slide =>
            {
                slide.AddRelationship(Odr + "image", "../media/image1.png", id: "rId2");
                slide.AddRelationship(Odr + "image", target, OpcTargetMode.External, "rId3");
            },
            ("image1.png", "image/png", Png(20, 10)));

        Blip blip = load.ReadBlips("<a:blip r:embed=\"rId2\" r:link=\"rId3\"/>").Single();

        Assert.AreEqual(target, blip.Link!.OriginalString);
        Assert.IsNotNull(blip.Image, "A blip keeps both the embedded image and the link.");
        load.Sink.AssertNone();

        var relationships = new RelationshipCollection(PartName.Parse(SlidePart));
        RelationshipBlipWriteHost host = load.NewWriter().CreateHost(relationships);
        string first = host.AddLinkRelationship(blip.Link);
        string second = host.AddLinkRelationship(new Uri(target, UriKind.RelativeOrAbsolute));
        Assert.AreEqual(first, second, "One relationship for each target of a part.");
        Relationship written = relationships.Single();
        Assert.AreEqual(TargetMode.External, written.TargetMode);
        Assert.AreEqual(target, written.Target);
        Assert.AreEqual(Odr + "image", written.Type);
    }

    // ---- lazy payloads (FR-IMG-051, NFR-IMG-013, section 6.2.1) ------------------------------------------------------------------------------

    [TestMethod]
    public void Load_200Pictures_ReadsOnlyTheTwoOfOneSize()
    {
        // 199 images of 1,000 to 1,198 bytes and one that has the size of the 58th (1,057 bytes) but other bytes.
        var parts = new (string Name, string ContentType, byte[] Data)[200];
        for (int i = 0; i < parts.Length; i++)
        {
            int size = i == 199 ? 1057 : 1000 + i;
            parts[i] = (string.Create(CultureInfo.InvariantCulture, $"image{i + 1}.png"), "image/png", Png(i + 1, 10, size));
        }

        using var load = new Load(slide => AddImages(slide, parts.Length), parts);
        _ = load.ReadBlips([.. Enumerable.Range(1, 200).Select(static n => string.Create(CultureInfo.InvariantCulture, $"<a:blip r:embed=\"rId{n}\"/>"))]);

        long pair = load.BytesRead("image58.png") + load.BytesRead("image200.png");
        Assert.IsGreaterThan(0L, pair, "Only the bytes tell whether two images of one size are the same.");
        Assert.AreEqual(pair, load.BytesReadOfAllImages(), "No byte of another payload was read.");
        Assert.AreEqual(2, load.Presentation.Blobs.Count);

        // Counting, enumerating, the usages and the size read nothing either.
        long stored = load.Presentation.Blobs.Metrics.TotalBytesRead;
        Assert.HasCount(200, load.Presentation.Images);
        PresentationImage image = load.Presentation.Images[6];
        Assert.AreEqual(1006L, image.ByteLength);
        Assert.HasCount(1, image.Usages);
        Assert.AreSame(image, image.Reference.Resolve(load.Presentation));
        Assert.AreEqual(pair, load.BytesReadOfAllImages());
        Assert.AreEqual(stored, load.Presentation.Blobs.Metrics.TotalBytesRead);

        // The header comes from the part itself, without putting the image in the store, and a save that keeps the parts does not read them.
        Assert.AreEqual(7, image.Info.PixelWidth);
        Assert.AreEqual(ImageFormat.Png, image.Format);
        Assert.AreEqual(2, load.Presentation.Blobs.Count);
        Assert.HasCount(200, load.NewWriter().Entries);
        Assert.AreEqual(0L, load.BytesRead("image6.png"));
        Assert.AreEqual(2, load.Presentation.Blobs.Count);

        // The identity is made when somebody asks for it.
        Assert.AreEqual(new BlobId(SHA256.HashData(parts[6].Data)), image.Id);
        Assert.AreEqual(3, load.Presentation.Blobs.Count);
        load.Sink.AssertNone();
    }

    [TestMethod]
    public void Find_ByIdentity_FindsAnImageThatNobodyHasRead()
    {
        byte[] wanted = Png(30, 30, 900);
        using var load = new Load(static slide => AddImages(slide, 2), ("image1.png", "image/png", Png(10, 10, 800)), ("image2.png", "image/png", wanted));
        _ = load.ReadBlips("<a:blip r:embed=\"rId1\"/>", "<a:blip r:embed=\"rId2\"/>");
        Assert.AreEqual(0, load.Presentation.Blobs.Count);

        var id = new BlobId(SHA256.HashData(wanted));
        PresentationImage? found = load.Presentation.Images.Find(id);

        Assert.AreEqual(Media + "image2.png", found!.SourcePartNames.Single());
        Assert.AreSame(found, load.Presentation.Images.Find("image:" + Convert.ToHexStringLower(SHA256.HashData(wanted))[..8]));
        Assert.IsNull(load.Presentation.Images.Find(new BlobId(SHA256.HashData([1, 2, 3]))));
    }

    [TestMethod]
    public void Add_OfTheBytesOfAnUnreadImage_GivesTheLoadedImage()
    {
        byte[] logo = Png(64, 64, 700);
        using var load = new Load(static slide => AddImages(slide, 1), ("image1.png", "image/png", logo));
        Blip blip = load.ReadBlips("<a:blip r:embed=\"rId1\"/>").Single();

        PresentationImage added = load.Presentation.Images.Add(logo);

        ImageReference image = blip.Image!.Value;
        Assert.AreSame(image.Resolve(load.Presentation), added);
        Assert.AreEqual(image, added.Reference);
        Assert.AreEqual(new ImageReference(new BlobId(SHA256.HashData(logo))), image);
        Assert.AreEqual(new ImageReference(new BlobId(SHA256.HashData(logo))).GetHashCode(), image.GetHashCode());
        Assert.HasCount(1, load.Presentation.Images);
        Assert.AreNotSame(added, load.Presentation.Images.Add(Png(63, 64, 700)), "The same size, other bytes.");
    }

    [TestMethod]
    public void Info_OfAHeaderAtTheEndOfAnUnreadImage_IsTheInfoOfTheBytes()
    {
        // A TIFF whose only directory follows 1.5 MB of samples: the header cannot be read from the start of the part.
        byte[] tiff = TiffWithDirectoryAtTheEnd(1200, 800, 1_500_000);
        Assert.IsTrue(ImageSniffer.TryIdentify(tiff, out ImageInfo? expected));
        Assert.AreEqual(1200, expected.PixelWidth);
        using var load = new Load(static slide => slide.AddRelationship(Odr + "image", "../media/image1.tiff", id: "rId1"), ("image1.tiff", "image/tiff", tiff));
        _ = load.ReadBlips("<a:blip r:embed=\"rId1\"/>");

        Assert.AreEqual(expected, load.Presentation.Images[0].Info);
    }

    [TestMethod]
    public void DamagedImages_AreImagesOfTheirOwn_AndDoNotFailTheLoad()
    {
        // Two parts of one size, so that the load reads both; the deflated data of the first is no deflate stream.
        byte[] png = Png(10, 10, 600);
        using var load = new Load(
            static slide => AddImages(slide, 2),
            static spec =>
            {
                if (Encoding.UTF8.GetString(spec.NameBytes) == "ppt/media/image1.png")
                {
                    spec.Method = ZipEntrySpec.MethodDeflate;
                    spec.CompressedData = [0xFF, 0xFF, 0xFF, 0xFF];
                }
            },
            ("image1.png", "image/png", png),
            ("image2.png", "image/png", png));

        Blip[] blips = load.ReadBlips("<a:blip r:embed=\"rId1\"/>", "<a:blip r:embed=\"rId2\"/>");

        Assert.HasCount(2, load.Presentation.Images);
        PresentationImage damaged = blips[0].Image!.Value.Resolve(load.Presentation);
        Assert.IsNull(damaged.NaturalSize);
        Assert.AreEqual(ImageFormat.Unknown, damaged.Format);
        Assert.AreEqual(600L, damaged.ByteLength);
        Assert.ThrowsExactly<CorruptDocumentException>(() => damaged.Id);
        Assert.AreNotEqual(blips[0].Image, blips[1].Image);
        Assert.AreEqual(new BlobId(SHA256.HashData(png)), blips[1].Image!.Value.Id);
        Assert.AreEqual("image:" + Convert.ToHexStringLower(SHA256.HashData(png))[..8], blips[1].Image!.Value.Resolve(load.Presentation).Ref);
        load.Sink.AssertNone("PS1401");
    }

    // ---- duplicates (SR-IMG-023) -------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void DuplicateParts_AreOneImage_AndPreservePartsWritesEachReferenceToItsPart()
    {
        byte[] logo = Png(40, 40, 500);
        using Load load = Duplicates(logo);
        Blip[] blips = load.ReadBlips("<a:blip r:embed=\"rId1\"/>", "<a:blip r:embed=\"rId2\"/>", "<a:blip r:embed=\"rId3\"/>");

        Assert.HasCount(2, load.Presentation.Images);
        Assert.AreEqual(blips[0].Image, blips[2].Image);
        Assert.AreSame(blips[0].Image!.Value.Resolve(load.Presentation), blips[2].Image!.Value.Resolve(load.Presentation));
        Assert.AreEqual(Media + "image1.png", blips[0].Image!.Value.PartName);
        Assert.AreEqual(Media + "image3.png", blips[2].Image!.Value.PartName);
        Assert.HasCount(2, load.Presentation.Images[0].Usages);

        ImagePartWriter writer = load.NewWriter(ImageDeduplication.PreserveParts);

        AssertEntries(writer, (Media + "image1.png", Media + "image1.png"), (Media + "image2.png", Media + "image2.png"), (Media + "image3.png", Media + "image3.png"));
        Assert.AreEqual(Media + "image3.png", writer.GetPart(blips[2].Image!.Value)!.Value.Value);
        CollectionAssert.AreEqual(logo, Content(writer, Media + "image3.png"));

        // Another reference to the image that was made in the session shares the first part.
        Assert.AreEqual(Media + "image1.png", writer.GetPart(load.Presentation.Images.Add(logo).Reference)!.Value.Value);
        Assert.HasCount(3, writer.Entries);
        load.Sink.AssertNone();
    }

    [TestMethod]
    public void DuplicateParts_Full_AreWrittenOnce_AndEachMergeIsReported()
    {
        using Load load = Duplicates(Png(40, 40, 500));
        Blip[] blips = load.ReadBlips("<a:blip r:embed=\"rId3\"/>", "<a:blip r:embed=\"rId2\"/>", "<a:blip r:embed=\"rId1\"/>", "<a:blip r:embed=\"rId1\"/>");

        ImagePartWriter writer = load.NewWriter(ImageDeduplication.Full);

        // The document uses image3 first, so that is the part that stays.
        AssertEntries(writer, (Media + "image3.png", Media + "image3.png"), (Media + "image2.png", Media + "image2.png"));
        load.Sink.AssertCodes("PS1419");
        load.Sink.AssertPart("PS1419", Media + "image1.png");
        var relationships = new RelationshipCollection(PartName.Parse(SlidePart));
        RelationshipBlipWriteHost host = writer.CreateHost(relationships);
        Assert.AreEqual(host.AddImageRelationship(blips[0].Image!.Value, BlipImageRole.Image), host.AddImageRelationship(blips[2].Image!.Value, BlipImageRole.Image));
        Assert.AreEqual(PartName.Parse(Media + "image3.png"), relationships.Single().ResolvedTarget);
        Assert.AreEqual(Media + "image3.png", writer.GetWrittenPart(PartName.Parse(Media + "image1.png"))!.Value.Value, "Preserved content names the loaded part.");
        Assert.IsNull(writer.GetWrittenPart(PartName.Parse(Media + "image9.png")));
    }

    // ---- content types (SR-IMG-021, SR-IMG-022) ------------------------------------------------------------------------------------------------

    [TestMethod]
    public void PngStoredAsJpeg_IsAPng_ReportsPs1414_AndKeepsItsBytesAndDeclaration()
    {
        byte[] png = Png(40, 40, 500);
        using var load = new Load(static slide => slide.AddRelationship(Odr + "image", "../media/image1.jpeg", id: "rId1"), ("image1.jpeg", "image/jpeg", png));
        Blip blip = load.ReadBlips("<a:blip r:embed=\"rId1\"/>").Single();
        PresentationImage image = blip.Image!.Value.Resolve(load.Presentation);
        load.Sink.AssertNone("PS1414");

        // The load reads no payload, so the contradiction is found by the first look at the bytes, and reported once.
        Assert.AreEqual(ImageFormat.Png, image.Format);
        Assert.AreEqual(ImageFormat.Png, image.Info.Format);
        load.Sink.AssertCount("PS1414", 1);
        load.Sink.AssertPart("PS1414", Media + "image1.jpeg");

        ImagePartWriter writer = load.NewWriter();
        Assert.AreEqual("image/jpeg", writer.Entries.Single().Part.ContentType);
        AssertEntries(writer, (Media + "image1.jpeg", Media + "image1.jpeg"));
        CollectionAssert.AreEqual(png, Content(writer, Media + "image1.jpeg"));
    }

    [TestMethod]
    public void ContentTypes_OfPartsOfOneSize_AreComparedDuringTheLoad_AndOtherNamesOfATypeAgree()
    {
        byte[] png = Png(40, 40, 500);
        using var load = new Load(
            static slide => AddImages(slide, 3),
            ("image1.png", "image/jpeg", png),
            ("image2.png", "image/x-png", png),
            ("image3.png", "image/png", Png(41, 40, 500)));

        _ = load.ReadBlips("<a:blip r:embed=\"rId1\"/>", "<a:blip r:embed=\"rId2\"/>", "<a:blip r:embed=\"rId3\"/>");

        load.Sink.AssertCount("PS1414", 1);
        load.Sink.AssertPart("PS1414", Media + "image1.png");
        CollectionAssert.AreEqual(s_declaredTypes, load.NewWriter().Entries.Select(static entry => entry.Part.ContentType).ToArray());
    }

    // ---- new parts (SR-IMG-020, SR-IMG-021, SR-IMG-024 to SR-IMG-026) ----------------------------------------------------------------------------

    [TestMethod]
    public void NewImages_TakeFreeNames_WithTheExtensionAndDefaultOfTheirFormat_AndUnusedOnesAreNotWritten()
    {
        using var load = new Load(static slide => AddImages(slide, 2), ("image1.png", "image/png", Png(1, 1, 101)), ("image2.png", "image/png", Png(2, 2, 102)));
        _ = load.ReadBlips("<a:blip r:embed=\"rId2\"/>");
        ImageCollection images = load.Presentation.Images;
        PresentationImage gif = images.Add(new byte[] { 0x47, 0x49, 0x46, 0x38, 0x39, 0x61, 1, 0, 1, 0, 0, 0, 0, 0x3B });
        PresentationImage unknown = images.Add(new byte[] { 1, 2, 3, 4 }, new AddImageOptions { ValidateHeader = false });
        PresentationImage png = images.Add(Png(3, 3, 103));
        _ = images.Add(Png(4, 4, 104));
        load.AddFrame(png);
        load.AddFrame(gif);
        load.AddFrame(unknown);
        load.AddFrame(png);

        ImagePartWriter writer = load.NewWriter();

        // image2 is taken by the loaded part, and image1 by the caller, which reserves the names of all loaded parts.
        AssertEntries(
            writer,
            (Media + "image2.png", Media + "image2.png"),
            (Media + "image3.png", null),
            (Media + "image4.gif", null),
            (Media + "image5.bin", null));
        var types = new ContentTypesBuilder();
        foreach (PartPlanEntry entry in writer.Entries)
        {
            Assert.AreEqual(PartKind.Image, entry.Kind);
            types.Add(entry.Name, entry.Part.ContentType);
        }

        Assert.IsEmpty(types.GetOverrides());
        CollectionAssert.AreEquivalent(s_defaults, types.GetDefaults().Select(static pair => pair.Key + "=" + pair.Value).ToArray());
        Assert.IsNull(writer.GetPart(new ImageReference(new BlobId(SHA256.HashData([9])))), "A stale handle has no part.");
    }

    [TestMethod]
    public void ImageOfAnOwnerOutsideTheDocumentWalk_IsPlannedWhenItIsAskedFor_WithTheSharedNumbers()
    {
        using var load = new Load(static slide => AddImages(slide, 1), ("image1.png", "image/png", Png(1, 1, 101)));
        _ = load.ReadBlips("<a:blip r:embed=\"rId1\"/>");
        PresentationImage bullet = load.Presentation.Images.Add(Png(3, 3, 103));
        var names = new PartNameAllocator();
        var writer = new ImagePartWriter(load.Presentation, names, ImageDeduplication.PreserveParts, load.Scope.Diagnostics);
        Assert.HasCount(1, writer.Entries);

        Assert.AreEqual(Media + "image2.emf", names.Allocate(PartKind.Image, "emf").Value, "A chart takes a number of the same family.");
        Assert.AreEqual(Media + "image3.png", writer.GetPart(bullet.Reference)!.Value.Value);
        Assert.AreEqual(Media + "image3.png", writer.GetPart(bullet.Reference)!.Value.Value);
        Assert.HasCount(2, writer.Entries);
    }

    [TestMethod]
    public void SvgAndItsFallback_AreTwoPartsWithTheirOwnRelationships_OfThePartThatHoldsTheBlip()
    {
        byte[] svg = "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"10\" height=\"10\"/>"u8.ToArray();
        using var load = new Load(
            static slide =>
            {
                slide.AddRelationship(Odr + "image", "../media/image1.png", id: "rId1");
                slide.AddRelationship(Odr + "image", "../media/image2.svg", id: "rId2");
            },
            ("image1.png", "image/png", Png(10, 10, 300)),
            ("image2.svg", "image/svg+xml", svg));
        FillReadResult fill = load.ReadFills(
            "<a:blip r:embed=\"rId1\"><a:extLst><a:ext uri=\"" + SvgUri + "\"><asvg:svgBlip xmlns:asvg=\"" + Asvg + "\" r:embed=\"rId2\"/></a:ext></a:extLst></a:blip>").Single();
        Assert.HasCount(2, load.Presentation.Images);
        Assert.AreEqual(ImageUsageRole.Svg, load.Presentation.Images[1].Usages.Single().Role);

        ImagePartWriter writer = load.NewWriter();
        var relationships = new RelationshipCollection(PartName.Parse("/ppt/slideMasters/slideMaster1.xml"));
        RelationshipBlipWriteHost host = writer.CreateHost(relationships);
        string first = Write(fill, host);
        string second = Write(fill, host);

        Assert.AreEqual(first, second, "Blips of one part share the relationships.");
        CollectionAssert.AreEqual(s_svgTargets, relationships.Select(static relationship => relationship.Target).ToArray());
    }

    // ---- replacing and preserved content --------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void ReplaceEverywhere_OfALoadedImage_WritesTheNewPartOnly()
    {
        using var load = new Load(static slide => AddImages(slide, 2), ("image1.png", "image/png", Png(1, 1, 101)), ("image2.png", "image/png", Png(2, 2, 102)));
        _ = load.ReadBlips("<a:blip r:embed=\"rId1\"/>", "<a:blip r:embed=\"rId2\"/>", "<a:blip r:embed=\"rId1\"/>");
        ImageCollection images = load.Presentation.Images;
        PresentationImage old = images[0];
        var note = new AutoShape();
        load.Slide.Shapes.Shapes.Add(note);
        images.AddPreservedUsage(old.Reference, note, "rId1");
        PresentationImage replacement = images.Add(Png(3, 3, 103));

        images.ReplaceEverywhere(old, replacement);

        Assert.IsEmpty(old.Usages);
        Assert.HasCount(3, replacement.Usages);
        AssertEntries(load.NewWriter(), (Media + "image3.png", null), (Media + "image2.png", Media + "image2.png"));
    }

    [TestMethod]
    public void PreserveParts_IsTheDefaultSaveOption_AndAnUnknownModeIsRejected()
    {
        Assert.AreEqual(ImageDeduplication.PreserveParts, new PptxSaveOptions().ImageDeduplication);
        new PptxSaveOptions { ImageDeduplication = ImageDeduplication.Full }.Validate();
        ArgumentException error = Assert.ThrowsExactly<ArgumentException>(static () => new PptxSaveOptions { ImageDeduplication = (ImageDeduplication)2 }.Validate());
        Assert.AreEqual("ImageDeduplication", error.ParamName);
    }

    // ---- fixtures ---------------------------------------------------------------------------------------------------------------------------------

    // image1 and image3 hold the same bytes.
    private static Load Duplicates(byte[] logo)
    {
        return new Load(static slide => AddImages(slide, 3), ("image1.png", "image/png", logo), ("image2.png", "image/png", Png(5, 5, 400)), ("image3.png", "image/png", logo));
    }

    // rId1 to rIdN lead to image1.png to imageN.png.
    private static void AddImages(BuilderPart slide, int count)
    {
        for (int i = 1; i <= count; i++)
        {
            string number = i.ToString(CultureInfo.InvariantCulture);
            slide.AddRelationship(Odr + "image", "../media/image" + number + ".png", id: "rId" + number);
        }
    }

    // The signature, an 8-bit RGBA IHDR and IEND (the sniffer checks no CRC), then filler that depends on the width up to the length.
    private static byte[] Png(int width, int height, int length = 45)
    {
        byte[] bytes = new byte[length];
        byte[] signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        signature.CopyTo(bytes, 0);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(8), 13);
        "IHDR"u8.CopyTo(bytes.AsSpan(12));
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(16), width);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(20), height);
        bytes[24] = 8;
        bytes[25] = 6;
        "IEND"u8.CopyTo(bytes.AsSpan(37));
        for (int i = 45; i < length; i++)
        {
            bytes[i] = (byte)((i * 31) + width);
        }

        return bytes;
    }

    // A little-endian TIFF: the header points to a directory behind the samples with the width, height, bits, compression, photometric, strip offset, samples, rows and strip size.
    private static byte[] TiffWithDirectoryAtTheEnd(int width, int height, int samples)
    {
        (ushort Tag, int Value)[] entries = [(256, width), (257, height), (258, 8), (259, 1), (262, 1), (273, 8), (277, 1), (278, height), (279, samples)];
        byte[] bytes = new byte[8 + samples + 2 + (entries.Length * 12) + 4];
        "II*\0"u8.CopyTo(bytes);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(4), 8 + samples);
        Span<byte> directory = bytes.AsSpan(8 + samples);
        BinaryPrimitives.WriteUInt16LittleEndian(directory, (ushort)entries.Length);
        for (int i = 0; i < entries.Length; i++)
        {
            Span<byte> entry = directory.Slice(2 + (i * 12), 12);
            BinaryPrimitives.WriteUInt16LittleEndian(entry, entries[i].Tag);
            BinaryPrimitives.WriteUInt16LittleEndian(entry[2..], 4);
            BinaryPrimitives.WriteInt32LittleEndian(entry[4..], 1);
            BinaryPrimitives.WriteInt32LittleEndian(entry[8..], entries[i].Value);
        }

        return bytes;
    }

    private static void AssertEntries(ImagePartWriter writer, params (string Name, string? Source)[] expected)
    {
        (string, string?)[] actual = [.. writer.Entries.Select(static entry => (entry.Name.Value, entry.Part.Source?.Value))];
        CollectionAssert.AreEqual(expected, actual, string.Join(" ", actual));
    }

    private static byte[] Content(ImagePartWriter writer, string part)
    {
        Assert.IsTrue(writer.TryGetContent(PartName.Parse(part), out IBlobSource? content));
        using Stream stream = content.OpenRead();
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        Assert.AreEqual(copy.Length, content.Length);
        return copy.ToArray();
    }

    private static string Write(FillReadResult fill, IBlipWriteHost host)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        using var output = new MemoryStream();
        using (var writer = new PptxXmlWriter(output, scope, SlidePart))
        {
            var namespaces = new NamespaceOrder("p", P);
            BlipWriter.RegisterNamespaces(namespaces, (PictureFill)fill.Fill!, fill.Details);
            writer.StartRoot("root", namespaces);
            BlipWriter.WriteBlipFill(writer, (PictureFill)fill.Fill!, host, fill.Details);
            writer.EndElement();
            writer.Complete();
        }

        return Encoding.UTF8.GetString(output.ToArray());
    }

    /// <summary>A package with one slide and its media, opened as a loader opens it, and a presentation whose only slide takes the pictures that are read.</summary>
    private sealed class Load : IDisposable
    {
        private readonly byte[] _bytes;
        private readonly List<(long Start, long End)> _reads = [];
        private readonly Dictionary<string, (long Start, long End)> _payloads = [];
        private readonly OpcPackage _package;
        private readonly ZipPackageReader _zip;
        private readonly string[] _partNames;

        public Load(Action<BuilderPart> configureSlide, params (string Name, string ContentType, byte[] Data)[] images)
            : this(configureSlide, null, images)
        {
        }

        public Load(Action<BuilderPart> configureSlide, Action<ZipEntrySpec>? configureEntry, params (string Name, string ContentType, byte[] Data)[] images)
        {
            var builder = new OpcBuilder { ConfigureEntry = configureEntry };
            builder.AddPackageRelationship(Odr + "officeDocument", "ppt/presentation.xml");
            var main = new BuilderPart("/ppt/presentation.xml", Pml + "presentation.main+xml", "<p:presentation/>");
            main.AddRelationship(Odr + "slide", "slides/slide1.xml");
            var slide = new BuilderPart(SlidePart, Pml + "slide+xml", "<p:sld/>");
            configureSlide(slide);
            builder.AddPart(main);
            builder.AddPart(slide);
            foreach ((string name, string contentType, byte[] data) in images)
            {
                builder.AddPart(Media + name, contentType, data);
            }

            // The search for the end of the central directory reads the last 64 KiB, which must not reach a payload.
            builder.AddPart("/ppt/padding/padding.bin", "application/octet-stream", new byte[80_000]);
            var zip = builder.ToZipBuilder();
            ZipLayout layout = zip.BuildLayout();
            _bytes = layout.ToArray();
            for (int i = 0; i < zip.Entries.Count; i++)
            {
                string name = Encoding.UTF8.GetString(zip.Entries[i].NameBytes);
                if (name.StartsWith("ppt/media/", StringComparison.Ordinal))
                {
                    _payloads.Add(name["ppt/media/".Length..], (layout.Entries[i].DataOffset, layout.Entries[i].DataOffset + layout.Entries[i].DataLength));
                }
            }

            Sink = new RecordingDiagnosticsSink();
            Scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
            _package = OpcPackage.Open(new LogStream(_bytes, _reads), PackageReadOptions.Default, Scope);
            _zip = ZipPackageReader.Open(new LogStream(_bytes, _reads), Scope);
            var graph = PartGraph.Build(_package, Scope);
            SlideRelationships = graph.GetNode(PartName.Parse(SlidePart))!.Part.Relationships;
            Presentation = new Presentation();
            Slide = new Slide(Presentation);
            Presentation.PageIds.AssignNewId(Slide);
            Presentation.Slides.AttachLast(Slide);
            var registrar = new BinaryPartRegistrar(Presentation.Blobs, Scope, PackagePartRanges.FromZip(_zip, () => new LogStream(_bytes, _reads)));
            _ = registrar.Register(PartDispatcher.DispatchAll(graph, Scope));
            Images = new ImagePartReader(Presentation, registrar, Scope.Diagnostics);
            _partNames = [.. images.Select(static image => Media + image.Name)];

            // What the package layer reports about the fixtures (the padding part, a missing target) is not under test.
            Sink.Clear();
        }

        public Presentation Presentation { get; }

        public Slide Slide { get; }

        public OperationScope Scope { get; }

        public RecordingDiagnosticsSink Sink { get; }

        public ImagePartReader Images { get; }

        public RelationshipCollection SlideRelationships { get; }

        // Reads each a:blip in a picture fill of its own and puts a picture frame with the fill on the slide.
        public FillReadResult[] ReadFills(params string[] blips)
        {
            var context = new PptxReadContext(Scope);
            string xml = "<p:sld xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\" xmlns:r=\"" + R + "\">"
                + string.Concat(blips.Select(static blip => "<p:blipFill>" + blip + "</p:blipFill>")) + "</p:sld>";
            using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), SlidePart, ownsStream: true);
            RelationshipBlipHost host = Images.CreateHost(SlideRelationships);
            var fills = new List<FillReadResult>();
            while (reader.Read())
            {
                if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "blipFill")
                {
                    FillReadResult fill = BlipReader.ReadBlipFill(context, reader, host);
                    fills.Add(fill);
                    Slide.Shapes.Shapes.Add(new PictureFrame { Fill = (PictureFill)fill.Fill! });
                }
            }

            return [.. fills];
        }

        public Blip[] ReadBlips(params string[] blips)
        {
            return [.. ReadFills(blips).Select(static fill => ((PictureFill)fill.Fill!).Blip)];
        }

        public void AddFrame(PresentationImage image)
        {
            Slide.Shapes.Shapes.Add(new PictureFrame { Fill = new PictureFill(new Blip(image.Reference)) });
        }

        // A writer as a save has it: the names of all loaded parts are reserved.
        public ImagePartWriter NewWriter(ImageDeduplication mode = ImageDeduplication.PreserveParts)
        {
            var names = new PartNameAllocator();
            foreach (string name in _partNames)
            {
                _ = names.Reserve(PartName.Parse(name));
            }

            return new ImagePartWriter(Presentation, names, mode, Scope.Diagnostics);
        }

        public long BytesRead(string image)
        {
            (long start, long end) = _payloads[image];
            return _reads.Sum(read => Math.Max(0, Math.Min(read.End, end) - Math.Max(read.Start, start)));
        }

        public long BytesReadOfAllImages()
        {
            return _payloads.Keys.Sum(BytesRead);
        }

        public void Dispose()
        {
            Presentation.Dispose();
            _zip.Dispose();
            _package.Dispose();
            Scope.Dispose();
        }
    }

    // A read-only stream over the package bytes that records every range that was read from it.
    private sealed class LogStream(byte[] bytes, List<(long Start, long End)> reads) : MemoryStream(bytes, writable: false)
    {
        public override int Read(byte[] buffer, int offset, int count)
        {
            long start = Position;
            int read = base.Read(buffer, offset, count);
            reads.Add((start, start + read));
            return read;
        }

        public override int Read(Span<byte> buffer)
        {
            byte[] copy = new byte[buffer.Length];
            int read = Read(copy, 0, copy.Length);
            copy.AsSpan(0, read).CopyTo(buffer);
            return read;
        }
    }
}
