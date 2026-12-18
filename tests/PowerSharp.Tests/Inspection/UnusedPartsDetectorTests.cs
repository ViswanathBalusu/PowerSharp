// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.AgentInterface;
using PowerSharp.Formats.Pptx;
using PowerSharp.Inspection;
using PowerSharp.Inspection.Detectors;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Tests.Agent.Refs;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;
using OpcBuilder = PowerSharp.Testing.Builders.OpcBuilder;
using OpcTargetMode = PowerSharp.Testing.Builders.OpcTargetMode;

namespace PowerSharp.Tests.Inspection;

/// <summary>
/// The unused masters, layouts and media of the document inspection (T40.12.06, FR-ENH-080). The decks are built by hand, so the expected findings
/// are worked out from which slide uses which layout; media sizes are the lengths of the byte arrays written into the package.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-080")]
public sealed class UnusedPartsDetectorTests
{
    private const string Odr = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
    private const string Pml = "application/vnd.openxmlformats-officedocument.presentationml.";
    private const string MainPart = "/ppt/presentation.xml";

    private const int ImageLength = 70_000;
    private const int Image2Length = 71_000;
    private const int Image3Length = 72_000;
    private const int VideoLength = 73_000;
    private const int BlobLength = 74_000;
    private const int AudioLength = 75_000;
    private const int ThumbnailLength = 76_000;

    private static readonly byte[] s_image = Payload(ImageLength, 1);
    private static readonly byte[] s_image2 = Payload(Image2Length, 2);
    private static readonly byte[] s_image3 = Payload(Image3Length, 3);
    private static readonly byte[] s_video = Payload(VideoLength, 4);
    private static readonly byte[] s_blob = Payload(BlobLength, 5);
    private static readonly byte[] s_audio = Payload(AudioLength, 6);
    private static readonly byte[] s_thumbnail = Payload(ThumbnailLength, 7);

    // ---- masters and layouts --------------------------------------------------------------------------------------------------------------

    // M1 {L11, L12}   S1 -> L12, S2 -> L12
    // M2 {L21, L22}   S3 -> L21
    // M3 {L31}
    // L11 is the first layout of the default master and is never reported; L22 and L31 are used by no slide; M3 has no used layout.
    [TestMethod]
    public void AnUnusedMasterAndTheLayoutsNoSlideUse_AreReported()
    {
        using var presentation = Presentation.Create();
        Deck deck = BuildDeck(presentation);

        IReadOnlyList<InspectionFinding> findings = UnusedPartsDetector.Detect(presentation, InspectionOptions.Default, deck.LayoutOf, null, null);

        Assert.HasCount(3, findings);
        Assert.AreEqual(
            new InspectionFinding(InspectionCategory.UnusedMasters, 1, refs: [ElementRef.Of(deck.M3)], detail: "Layouts: 1"),
            findings[0]);
        Assert.AreEqual(new InspectionFinding(InspectionCategory.UnusedLayouts, 1, refs: [ElementRef.Of(deck.L22)]), findings[1]);
        Assert.AreEqual(new InspectionFinding(InspectionCategory.UnusedLayouts, 1, refs: [ElementRef.Of(deck.L31)]), findings[2]);
        Assert.AreEqual(SanitizeOf(InspectionCategory.UnusedMasters), findings[0].SanitizeCategory);
    }

    [TestMethod]
    public void TheDefaultMasterAndItsFirstLayout_AreNeverReportedEvenWhenNoSlideUsesThem()
    {
        using var presentation = Presentation.Create();
        (SlideMaster m1, SlideLayout l11) = AddMasterWithLayout(presentation);
        SlideLayout l12 = AddLayout(presentation, m1);
        (SlideMaster m2, SlideLayout l21) = AddMasterWithLayout(presentation);
        _ = RefFixtures.AddSlide(presentation);

        IReadOnlyList<InspectionFinding> findings = UnusedPartsDetector.Detect(presentation, InspectionOptions.Default, static _ => null, null, null);

        Assert.AreEqual(
            new[]
            {
                new InspectionFinding(InspectionCategory.UnusedMasters, 1, refs: [ElementRef.Of(m2)], detail: "Layouts: 1"),
                new InspectionFinding(InspectionCategory.UnusedLayouts, 1, refs: [ElementRef.Of(l12)]),
                new InspectionFinding(InspectionCategory.UnusedLayouts, 1, refs: [ElementRef.Of(l21)]),
            }.Length,
            findings.Count);
        CollectionAssert.AreEqual(
            new[]
            {
                new InspectionFinding(InspectionCategory.UnusedMasters, 1, refs: [ElementRef.Of(m2)], detail: "Layouts: 1"),
                new InspectionFinding(InspectionCategory.UnusedLayouts, 1, refs: [ElementRef.Of(l12)]),
                new InspectionFinding(InspectionCategory.UnusedLayouts, 1, refs: [ElementRef.Of(l21)]),
            },
            findings.ToArray());
        Assert.IsFalse(findings.Any(f => f.Refs.Contains(ElementRef.Of(m1)) || f.Refs.Contains(ElementRef.Of(l11))));
    }

    [TestMethod]
    public void WithoutASlideToLayoutBinding_NoMasterAndNoLayoutIsReported()
    {
        using var presentation = Presentation.Create();
        _ = BuildDeck(presentation);

        Assert.IsEmpty(UnusedPartsDetector.Detect(presentation, InspectionOptions.Default));
    }

    [TestMethod]
    public void ThePartAndSizeOfAMasterOrLayout_ComeFromTheLocator()
    {
        using var presentation = Presentation.Create();
        Deck deck = BuildDeck(presentation);
        var locations = new Dictionary<SlideBase, PartLocation>
        {
            [deck.M3] = new("/ppt/slideMasters/slideMaster3.xml", 1200),
            [deck.L22] = new("/ppt/slideLayouts/slideLayout4.xml", 800),
            [deck.L31] = new("/ppt/slideLayouts/slideLayout5.xml", null),
        };

        IReadOnlyList<InspectionFinding> findings = UnusedPartsDetector.Detect(
            presentation,
            InspectionOptions.Default,
            deck.LayoutOf,
            page => locations.TryGetValue(page, out PartLocation location) ? location : null,
            null);

        Assert.AreEqual(
            new InspectionFinding(InspectionCategory.UnusedMasters, 1, refs: [ElementRef.Of(deck.M3)], partNames: ["/ppt/slideMasters/slideMaster3.xml"], bytes: 1200, detail: "Layouts: 1"),
            findings[0]);
        Assert.AreEqual(
            new InspectionFinding(InspectionCategory.UnusedLayouts, 1, refs: [ElementRef.Of(deck.L22)], partNames: ["/ppt/slideLayouts/slideLayout4.xml"], bytes: 800),
            findings[1]);
        Assert.AreEqual(
            new InspectionFinding(InspectionCategory.UnusedLayouts, 1, refs: [ElementRef.Of(deck.L31)], partNames: ["/ppt/slideLayouts/slideLayout5.xml"]),
            findings[2]);
    }

    [TestMethod]
    public void OnlyTheSelectedCategories_AreInspected()
    {
        using var presentation = Presentation.Create();
        Deck deck = BuildDeck(presentation);

        IReadOnlyList<InspectionFinding> layouts = UnusedPartsDetector.Detect(
            presentation,
            new InspectionOptions { Categories = [InspectionCategory.UnusedLayouts] },
            deck.LayoutOf,
            null,
            null);
        IReadOnlyList<InspectionFinding> masters = UnusedPartsDetector.Detect(
            presentation,
            new InspectionOptions { Categories = [InspectionCategory.UnusedMasters] },
            deck.LayoutOf,
            null,
            null);
        IReadOnlyList<InspectionFinding> none = UnusedPartsDetector.Detect(
            presentation,
            new InspectionOptions { Categories = [InspectionCategory.Comments] },
            deck.LayoutOf,
            null,
            null);

        Assert.AreEqual(2, layouts.Count);
        Assert.IsTrue(layouts.All(static f => f.Category == InspectionCategory.UnusedLayouts));
        Assert.AreEqual(InspectionCategory.UnusedMasters, masters.Single().Category);
        Assert.IsEmpty(none);
    }

    // ---- media ----------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void MediaThatNoRelationshipLeadsTo_AreOneFindingWithTheirSizes()
    {
        using var source = new MemoryStream(MediaPackage().Build());
        using OperationScope scope = NewScope();
        using var package = OpcPackage.Open(source, PackageReadOptions.Default, scope);
        using var presentation = Presentation.Create();

        IReadOnlyList<InspectionFinding> findings = UnusedPartsDetector.Detect(presentation, InspectionOptions.Default, null, null, package);

        // image1 (slide), the audio (Microsoft media relationship), the thumbnail (package relationship) and image3 (an unreachable part's relationship)
        // are referenced; image2, the video and the blob under /ppt/media are not.
        Assert.AreEqual(
            new InspectionFinding(
                InspectionCategory.UnusedMedia,
                3,
                partNames: ["/ppt/media/blob.bin", "/ppt/media/image2.png", "/ppt/media/media1.mp4"],
                bytes: BlobLength + Image2Length + VideoLength,
                detail: "Image x1, Media file (Microsoft media relationship) x1, Video x1"),
            findings.Single());
    }

    [TestMethod]
    public void TheMediaDirectory_IsReadWithoutReadingAnyPayload()
    {
        using var source = new CountingStream(MediaPackage().Build());
        using OperationScope scope = NewScope();
        using var package = OpcPackage.Open(source, PackageReadOptions.Default, scope);
        using var presentation = Presentation.Create();
        long afterOpen = source.BytesRead;

        _ = UnusedPartsDetector.Detect(presentation, InspectionOptions.Default, null, null, package).Single();

        // Seven payloads of 70,000 to 76,000 bytes that do not compress; the detector reads the relationships parts, a few kilobytes, and nothing else.
        Assert.IsGreaterThan(0, source.BytesRead - afterOpen);
        Assert.IsLessThan(ImageLength / 4, source.BytesRead - afterOpen);
    }

    [TestMethod]
    public void WithoutAPackage_NoMediaIsReported()
    {
        using var presentation = Presentation.Create();

        Assert.IsEmpty(UnusedPartsDetector.Detect(presentation, InspectionOptions.Default, null, null, null));
    }

    [TestMethod]
    public void AMediaCategoryThatIsNotSelected_IsNotInspected()
    {
        using var source = new MemoryStream(MediaPackage().Build());
        using OperationScope scope = NewScope();
        using var package = OpcPackage.Open(source, PackageReadOptions.Default, scope);
        using var presentation = Presentation.Create();

        Assert.IsEmpty(UnusedPartsDetector.Detect(
            presentation,
            new InspectionOptions { Categories = [InspectionCategory.UnusedLayouts] },
            null,
            null,
            package));
    }

    // ---- the locator ----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void TheLocatorOfALoad_GivesTheSourcePartAndItsDirectorySize()
    {
        const string LayoutPart = "/ppt/slideLayouts/slideLayout1.xml";
        const string LayoutXml = "<p:sldLayout/>";
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(Odr + "officeDocument", "ppt/presentation.xml");
        builder.AddPart(new BuilderPart(MainPart, Pml + "presentation.main+xml", "<p:presentation/>")
            .AddRelationship(Odr + "slideLayout", "slideLayouts/slideLayout1.xml", OpcTargetMode.Internal, "rId1"));
        builder.AddPart(new BuilderPart(LayoutPart, Pml + "slideLayout+xml", LayoutXml));
        using var source = new MemoryStream(builder.Build());
        using OperationScope scope = NewScope();
        using var package = OpcPackage.Open(source, PackageReadOptions.Default, scope);
        var graph = PartGraph.Build(package, scope);
        using var tracker = SourcePartTracker.RegisterGraph(graph);
        using var presentation = Presentation.Create();
        (SlideMaster master, SlideLayout layout) = AddMasterWithLayout(presentation);
        tracker.Register(layout, PartName.Parse(LayoutPart));

        PartLocator locate = UnusedPartsDetector.CreateLocator(tracker, package);

        Assert.AreEqual(new PartLocation(LayoutPart, Encoding.UTF8.GetByteCount(LayoutXml)), locate(layout));
        Assert.IsNull(locate(master));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => UnusedPartsDetector.CreateLocator(null!, package));
    }

    [TestMethod]
    public void TheCategories_AreTheThreeUnusedOnes()
    {
        CollectionAssert.AreEqual(
            new[] { InspectionCategory.UnusedMasters, InspectionCategory.UnusedLayouts, InspectionCategory.UnusedMedia },
            UnusedPartsDetector.Categories.ToArray());
    }

    [TestMethod]
    public void InvalidArguments_AreRejected()
    {
        using var presentation = Presentation.Create();

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => UnusedPartsDetector.Detect(null!, InspectionOptions.Default));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => UnusedPartsDetector.Detect(presentation, null!));
    }

    // ---- helpers --------------------------------------------------------------------------------------------------------------------------

    private static Sanitization.SanitizeCategory SanitizeOf(InspectionCategory category)
    {
        return category.GetSanitizeCategory();
    }

    private static Deck BuildDeck(Presentation presentation)
    {
        (SlideMaster m1, SlideLayout l11) = AddMasterWithLayout(presentation);
        SlideLayout l12 = AddLayout(presentation, m1);
        (SlideMaster m2, SlideLayout l21) = AddMasterWithLayout(presentation);
        SlideLayout l22 = AddLayout(presentation, m2);
        (SlideMaster m3, SlideLayout l31) = AddMasterWithLayout(presentation);
        Slide s1 = RefFixtures.AddSlide(presentation);
        Slide s2 = RefFixtures.AddSlide(presentation);
        Slide s3 = RefFixtures.AddSlide(presentation);
        var map = new Dictionary<Slide, SlideLayout> { [s1] = l12, [s2] = l12, [s3] = l21 };
        return new Deck(m1, l11, m2, l22, m3, l31, slide => map.GetValueOrDefault(slide));
    }

    private static (SlideMaster Master, SlideLayout Layout) AddMasterWithLayout(Presentation presentation)
    {
        return RefFixtures.AddMasterAndLayout(presentation);
    }

    private static SlideLayout AddLayout(Presentation presentation, SlideMaster master)
    {
        var layout = new SlideLayout(presentation);
        presentation.PageIds.AssignNewId(layout);
        master.Layouts.AttachLast(layout);
        return layout;
    }

    private static OperationScope NewScope()
    {
        return new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
    }

    private static byte[] Payload(int length, int seed)
    {
        byte[] bytes = new byte[length];
        new Random(seed).NextBytes(bytes);
        return bytes;
    }

    // package         officeDocument -> presentation; thumbnail -> docProps/thumbnail.jpeg
    // presentation    image -> media/image1.png; media (Microsoft) -> media/audio1.mp3
    // orphan.xml      image -> media/image3.png (nothing leads to orphan.xml itself)
    // image2.png, media1.mp4 and blob.bin (under /ppt/media, content type of no media kind) have no relationship.
    private static OpcBuilder MediaPackage()
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(Odr + "officeDocument", "ppt/presentation.xml");
        builder.AddPackageRelationship("http://schemas.openxmlformats.org/package/2006/relationships/metadata/thumbnail", "docProps/thumbnail.jpeg");
        builder.AddPart(new BuilderPart(MainPart, Pml + "presentation.main+xml", "<p:presentation/>")
            .AddRelationship(Odr + "image", "media/image1.png", OpcTargetMode.Internal, "rId1")
            .AddRelationship("http://schemas.microsoft.com/office/2007/relationships/media", "media/audio1.mp3", OpcTargetMode.Internal, "rId2"));
        builder.AddPart(new BuilderPart("/ppt/orphan.xml", "application/xml", "<o/>")
            .AddRelationship(Odr + "image", "media/image3.png", OpcTargetMode.Internal, "rId1"));
        builder.AddPart(new BuilderPart("/ppt/media/image1.png", "image/png", s_image));
        builder.AddPart(new BuilderPart("/ppt/media/image2.png", "image/png", s_image2));
        builder.AddPart(new BuilderPart("/ppt/media/image3.png", "image/png", s_image3));
        builder.AddPart(new BuilderPart("/ppt/media/media1.mp4", "video/mp4", s_video));
        builder.AddPart(new BuilderPart("/ppt/media/blob.bin", "application/octet-stream", s_blob));
        builder.AddPart(new BuilderPart("/ppt/media/audio1.mp3", "audio/mpeg", s_audio));
        builder.AddPart(new BuilderPart("/docProps/thumbnail.jpeg", "image/jpeg", s_thumbnail));
        return builder;
    }

    private sealed record Deck(
        SlideMaster M1,
        SlideLayout L11,
        SlideMaster M2,
        SlideLayout L22,
        SlideMaster M3,
        SlideLayout L31,
        SlideLayoutResolver LayoutOf);

    // A stream that counts the bytes that were read from it.
    private sealed class CountingStream(byte[] data) : MemoryStream(data, writable: false)
    {
        public long BytesRead { get; private set; }

        public override int Read(byte[] buffer, int offset, int count)
        {
            int read = base.Read(buffer, offset, count);
            BytesRead += read;
            return read;
        }

        public override int Read(Span<byte> buffer)
        {
            int read = base.Read(buffer);
            BytesRead += read;
            return read;
        }

        public override int ReadByte()
        {
            int value = base.ReadByte();
            if (value >= 0)
            {
                BytesRead++;
            }

            return value;
        }
    }
}
