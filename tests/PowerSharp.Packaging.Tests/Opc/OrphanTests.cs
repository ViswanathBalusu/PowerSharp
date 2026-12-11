// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;
using OpcBuilder = PowerSharp.Testing.Builders.OpcBuilder;
using OpcRelationship = PowerSharp.Testing.Builders.OpcRelationship;
using OpcTargetMode = PowerSharp.Testing.Builders.OpcTargetMode;

namespace PowerSharp.Packaging.Tests.Opc;

/// <summary>
/// Orphan detection (T06.09.05, FR-PKG-184): <c>FindOrphanParts</c> walks the internal relationships from the package relationships and returns
/// the parts that nothing reaches, in package order and without relationships parts. Packages are built byte by byte with the independent
/// <see cref="OpcBuilder"/>, and the expected orphans are written out per test from the structure that the test builds.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-184")]
public sealed class OrphanTests
{
    private const string OfficeDocumentType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument";
    private const string SlideType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/slide";
    private const string ImageType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/image";
    private const string HyperlinkType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/hyperlink";
    private const string OriginType = "http://schemas.openxmlformats.org/package/2006/relationships/digital-signature/origin";
    private const string SignatureType = "http://schemas.openxmlformats.org/package/2006/relationships/digital-signature/signature";
    private const string PresentationContentType = "application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml";
    private const string SlideContentType = "application/vnd.openxmlformats-officedocument.presentationml.slide+xml";
    private const string RelsContentType = "application/vnd.openxmlformats-package.relationships+xml";
    private const string RelsNs = "http://schemas.openxmlformats.org/package/2006/relationships";
    private const string PresentationXml = "<p:presentation xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"/>";
    private const string SlideXml = "<p:sld xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"><p:cSld/></p:sld>";

    // A PNG signature and the start of an IHDR chunk: enough for the media sniffer.
    private static readonly byte[] s_png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0x0D, 0x49, 0x48, 0x44, 0x52, 0, 0, 0, 1, 0, 0, 0, 1, 8, 6, 0, 0, 0, 0x1F, 0x15, 0xC4, 0x89];

    [TestMethod]
    public void FindOrphanParts_EveryPartReachable_IsEmpty()
    {
        OpcBuilder builder = Deck();
        using var run = new Run(builder.Build());
        using OpcPackage package = run.Open();

        Assert.AreEqual(0, package.FindOrphanParts().Count);
        Assert.AreEqual(0, run.Sink.Diagnostics.Count, string.Join(", ", run.Codes));
    }

    [TestMethod]
    public void FindOrphanParts_UnreachableMedia_IsReturned()
    {
        OpcBuilder builder = Deck();
        builder.AddPart("/ppt/media/unused.png", "image/png", s_png);
        using var run = new Run(builder.Build());
        using OpcPackage package = run.Open();

        Assert.AreEqual("/ppt/media/unused.png", Names(package.FindOrphanParts()));
    }

    [TestMethod]
    public void FindOrphanParts_PartReachableOnlyThroughAnOrphan_IsAnOrphanToo()
    {
        OpcBuilder builder = Deck();

        // An orphan slide that is the only user of its own image; its image is reached through nothing but the orphan.
        var lonelySlide = new BuilderPart("/ppt/slides/slide9.xml", SlideContentType, SlideXml);
        lonelySlide.AddRelationship(ImageType, "../media/image9.png");
        builder.AddPart(lonelySlide);
        builder.AddPart("/ppt/media/image9.png", "image/png", s_png);
        using var run = new Run(builder.Build());
        using OpcPackage package = run.Open();

        Assert.AreEqual("/ppt/slides/slide9.xml|/ppt/media/image9.png", Names(package.FindOrphanParts()));
    }

    [TestMethod]
    public void FindOrphanParts_CycleBetweenTwoUnreachableParts_ReturnsBoth()
    {
        OpcBuilder builder = Deck();
        var a = new BuilderPart("/ppt/extra/a.xml", SlideContentType, SlideXml);
        var b = new BuilderPart("/ppt/extra/b.xml", SlideContentType, SlideXml);
        a.AddRelationship(SlideType, "b.xml");
        b.AddRelationship(SlideType, "a.xml");
        builder.AddPart(a);
        builder.AddPart(b);
        using var run = new Run(builder.Build());
        using OpcPackage package = run.Open();

        Assert.AreEqual("/ppt/extra/a.xml|/ppt/extra/b.xml", Names(package.FindOrphanParts()));
    }

    [TestMethod]
    public void FindOrphanParts_CycleReachableFromThePackage_ReturnsNothingAndTerminates()
    {
        // presentation -> slide1 -> presentation, and slide1 -> slide1.
        OpcBuilder builder = Deck();
        Part(builder, "/ppt/slides/slide1.xml").AddRelationship(OfficeDocumentType, "../presentation.xml");
        Part(builder, "/ppt/slides/slide1.xml").AddRelationship(SlideType, "slide1.xml");
        using var run = new Run(builder.Build());
        using OpcPackage package = run.Open();

        Assert.AreEqual(0, package.FindOrphanParts().Count);
    }

    [TestMethod]
    public void FindOrphanParts_DanglingTarget_IsSkippedAndNothingIsReported()
    {
        // The slide points at a part that the package does not have; that is a dangling relationship (FR-PKG-154), not a failure.
        OpcBuilder builder = Deck();
        Part(builder, "/ppt/slides/slide1.xml").AddRelationship(ImageType, "../media/missing.png");
        builder.AddPart("/ppt/media/unused.png", "image/png", s_png);
        using var run = new Run(builder.Build());
        using OpcPackage package = run.Open();

        Assert.AreEqual("/ppt/media/unused.png", Names(package.FindOrphanParts()));
        Assert.IsNull(package.GetPart(PartName.Parse("/ppt/media/missing.png")));
    }

    [TestMethod]
    public void FindOrphanParts_DanglingPackageRelationship_ReachesNothing()
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(OfficeDocumentType, "ppt/gone.xml");
        builder.AddPart("/ppt/presentation.xml", PresentationContentType, PresentationXml);
        using var run = new Run(builder.Build());
        using OpcPackage package = run.Open();

        Assert.AreEqual("/ppt/presentation.xml", Names(package.FindOrphanParts()));
    }

    [TestMethod]
    public void FindOrphanParts_ExternalTarget_NeverReachesAPart()
    {
        // An external target whose text happens to equal the name of an existing part does not make that part reachable.
        OpcBuilder builder = Deck();
        builder.AddPart("/ppt/media/unused.png", "image/png", s_png);
        Part(builder, "/ppt/slides/slide1.xml").AddRelationship(HyperlinkType, "../media/unused.png", OpcTargetMode.External);
        builder.PackageRelationships.Add(new OpcRelationship(HyperlinkType, "/ppt/media/unused.png") { TargetMode = OpcTargetMode.External });
        using var run = new Run(builder.Build());
        using OpcPackage package = run.Open();

        Assert.AreEqual("/ppt/media/unused.png", Names(package.FindOrphanParts()));
    }

    [TestMethod]
    public void FindOrphanParts_TargetWithFragmentAndDifferentCase_ReachesThePart()
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(OfficeDocumentType, "PPT/Presentation.xml");
        var presentation = new BuilderPart("/ppt/presentation.xml", PresentationContentType, PresentationXml);
        presentation.AddRelationship(SlideType, "slides/SLIDE1.xml#section");
        builder.AddPart(presentation);
        builder.AddPart("/ppt/slides/slide1.xml", SlideContentType, SlideXml);
        using var run = new Run(builder.Build());
        using OpcPackage package = run.Open();

        Assert.AreEqual(0, package.FindOrphanParts().Count);
    }

    [TestMethod]
    public void FindOrphanParts_RelationshipsPartWithoutItsSource_IsNotReported()
    {
        // The relationships part of a part that does not exist stays an ordinary part (FR-PKG-157), but it is never reported as an orphan.
        OpcBuilder builder = Deck();
        builder.AddPart("/ppt/slides/_rels/ghost.xml.rels", RelsContentType, "<Relationships xmlns=\"" + RelsNs + "\"/>");
        builder.AddPart("/ppt/media/unused.png", "image/png", s_png);
        using var run = new Run(builder.Build());
        using OpcPackage package = run.Open();

        Assert.IsNotNull(package.GetPart(PartName.Parse("/ppt/slides/_rels/ghost.xml.rels")), "The relationships part is an ordinary part here.");
        Assert.AreEqual("/ppt/media/unused.png", Names(package.FindOrphanParts()));
    }

    [TestMethod]
    public void FindOrphanParts_SignatureOriginAndSignatures_AreReachableThroughTheirRelationships()
    {
        OpcBuilder builder = Deck();
        builder.AddPackageRelationship(OriginType, "_xmlsignatures/origin.sigs");
        var origin = new BuilderPart("/_xmlsignatures/origin.sigs", "application/vnd.openxmlformats-package.digital-signature-origin", Array.Empty<byte>());
        origin.AddRelationship(SignatureType, "sig1.xml");
        builder.AddPart(origin);
        builder.AddPart("/_xmlsignatures/sig1.xml", "application/vnd.openxmlformats-package.digital-signature-xmlsignature+xml", "<Signature/>");
        builder.AddPart("/_xmlsignatures/sig2.xml", "application/vnd.openxmlformats-package.digital-signature-xmlsignature+xml", "<Signature/>");
        using var run = new Run(builder.Build());
        using OpcPackage package = run.Open();

        Assert.AreEqual("/_xmlsignatures/sig2.xml", Names(package.FindOrphanParts()), "Only the signature that the origin does not relate to is unreachable.");
    }

    [TestMethod]
    public void FindOrphanParts_ReturnsOrphansInPackageOrder()
    {
        OpcBuilder builder = Deck();
        builder.AddPart("/z/last.png", "image/png", s_png);
        builder.AddPart("/a/first.png", "image/png", s_png);
        builder.AddPart("/m/middle.png", "image/png", s_png);
        using var run = new Run(builder.Build());
        using OpcPackage package = run.Open();

        Assert.AreEqual("/z/last.png|/a/first.png|/m/middle.png", Names(package.FindOrphanParts()));
        Assert.AreSame(package.GetPart(PartName.Parse("/a/first.png")), package.FindOrphanParts()[1], "The parts are the package's own part objects.");
    }

    [TestMethod]
    public void FindOrphanParts_ReadsRelationshipsOnceAndNoPartContent()
    {
        OpcBuilder builder = Deck();
        builder.AddPart("/ppt/media/unused.png", "image/png", s_png);
        using var run = new Run(builder.Build());
        using OpcPackage package = run.Open();
        OpcPart slide = package.GetPart(PartName.Parse("/ppt/slides/slide1.xml"))!;
        Assert.IsFalse(slide.RelationshipsLoaded, "The relationships are not read at open.");

        _ = package.FindOrphanParts();

        Assert.IsTrue(slide.RelationshipsLoaded, "The walk reads the relationships of a reachable part.");
        Assert.IsFalse(package.GetPart(PartName.Parse("/ppt/media/unused.png"))!.RelationshipsLoaded, "The walk never reaches an orphan.");
    }

    [TestMethod]
    public void FindOrphanParts_PackageWithoutPackageRelationships_ReturnsEveryPart()
    {
        var builder = new OpcBuilder { OmitPackageRelationships = true };
        builder.AddPart("/ppt/presentation.xml", PresentationContentType, PresentationXml);
        builder.AddPart("/ppt/media/image1.png", "image/png", s_png);
        using var run = new Run(builder.Build());
        using OpcPackage package = run.Open();

        Assert.AreEqual("/ppt/presentation.xml|/ppt/media/image1.png", Names(package.FindOrphanParts()));
    }

    [TestMethod]
    public void FindOrphanParts_AfterTheOperationEnded_ThrowsWhenRelationshipsWereNotRead()
    {
        using var run = new Run(Deck().Build());
        using OpcPackage package = run.Open();
        run.Scope.Dispose();

        _ = Assert.ThrowsExactly<ObjectDisposedException>(package.FindOrphanParts);
    }

    private static OpcBuilder Deck()
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(OfficeDocumentType, "ppt/presentation.xml");
        var presentation = new BuilderPart("/ppt/presentation.xml", PresentationContentType, PresentationXml);
        presentation.AddRelationship(SlideType, "slides/slide1.xml");
        var slide = new BuilderPart("/ppt/slides/slide1.xml", SlideContentType, SlideXml);
        slide.AddRelationship(ImageType, "../media/image1.png");
        builder.AddPart(presentation);
        builder.AddPart(slide);
        builder.AddPart("/ppt/media/image1.png", "image/png", s_png);
        return builder;
    }

    private static BuilderPart Part(OpcBuilder builder, string name)
    {
        return builder.Parts.Single(p => p.PartName == name);
    }

    private static string Names(IReadOnlyList<OpcPart> parts)
    {
        return string.Join("|", parts.Select(static p => p.Name.Value));
    }

    private sealed class Run : IDisposable
    {
        private readonly MemoryStream _source;

        public Run(byte[] package)
        {
            _source = new MemoryStream(package, writable: false);
            Sink = new CollectingDiagnosticsSink();
            Scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
        }

        public CollectingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public string[] Codes => [.. Sink.Diagnostics.Select(static d => d.Code.Value)];

        public OpcPackage Open()
        {
            return OpcPackage.Open(_source, PackageReadOptions.Default, Scope);
        }

        public void Dispose()
        {
            Scope.Dispose();
            _source.Dispose();
        }
    }
}
