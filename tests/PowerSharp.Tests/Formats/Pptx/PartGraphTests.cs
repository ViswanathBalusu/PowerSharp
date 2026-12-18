// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Pptx;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;
using OpcBuilder = PowerSharp.Testing.Builders.OpcBuilder;
using OpcContentTypeRegistration = PowerSharp.Testing.Builders.OpcContentTypeRegistration;
using OpcTargetMode = PowerSharp.Testing.Builders.OpcTargetMode;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>
/// Tests of the part graph of spec 21 section 6.1 (<see cref="PartGraph"/> and <see cref="RelationshipResolver"/>, T21.01.02): the
/// breadth-first order, RFC 3986 resolution of relative and absolute targets, dot segments, percent-encoding, targets that leave the
/// package, missing targets, names that differ in case, cycles, external relationships and unreachable parts. Packages are built with the
/// independent <see cref="OpcBuilder"/>; the orders, names and codes are worked out by hand from the relationship lists in each test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPTX-020")]
[Requirement("FR-PPTX-033")]
public sealed class PartGraphTests
{
    private const string Odr = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
    private const string Pml = "application/vnd.openxmlformats-officedocument.presentationml.";
    private const string PresentationType = Pml + "presentation.main+xml";
    private const string Xml = "<x/>";

    // ---- order and edges ------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Build_Package_IsBreadthFirstInRelationshipOrder()
    {
        // presentation -> slide1, slide2, master (in this order); slide1 -> layout1; slide2 -> image1; master -> layout1, theme1; layout1 -> master.
        // Breadth first: presentation, slide1, slide2, master, layout1, image1, theme1. Depth first would put layout1 right after slide1.
        OpcBuilder builder = Package();
        builder.AddPart(Part("/ppt/presentation.xml", PresentationType).Rel("slides/slide1.xml").Rel("slides/slide2.xml").Rel("slideMasters/slideMaster1.xml"));
        builder.AddPart(Part("/ppt/slides/slide1.xml", Pml + "slide+xml").Rel("../slideLayouts/slideLayout1.xml"));
        builder.AddPart(Part("/ppt/slides/slide2.xml", Pml + "slide+xml").Rel("../media/image1.png"));
        builder.AddPart(Part("/ppt/slideMasters/slideMaster1.xml", Pml + "slideMaster+xml").Rel("../slideLayouts/slideLayout1.xml").Rel("../theme/theme1.xml"));
        builder.AddPart(Part("/ppt/slideLayouts/slideLayout1.xml", Pml + "slideLayout+xml").Rel("../slideMasters/slideMaster1.xml"));
        builder.AddPart(new BuilderPart("/ppt/media/image1.png", "image/png", [1, 2, 3]));
        builder.AddPart(Part("/ppt/theme/theme1.xml", "application/vnd.openxmlformats-officedocument.theme+xml"));

        using Run run = new(builder);
        PartGraph graph = run.Build();

        AssertSequence(
            [
                "/ppt/presentation.xml",
                "/ppt/slides/slide1.xml",
                "/ppt/slides/slide2.xml",
                "/ppt/slideMasters/slideMaster1.xml",
                "/ppt/slideLayouts/slideLayout1.xml",
                "/ppt/media/image1.png",
                "/ppt/theme/theme1.xml",
            ],
            graph.Nodes.Select(static n => n.Name.Value));
        AssertSequence([0, 1, 2, 3, 4, 5, 6], graph.Nodes.Select(static n => n.Order));
        Assert.AreEqual(0, graph.UnreachableParts.Count);
        Assert.AreEqual(0, run.Sink.With("PS2113").Count);
    }

    [TestMethod]
    public void Build_PackageRelationshipsInFileOrder_ComeBeforeEverythingElse()
    {
        // The package lists core properties first, then the presentation: the breadth-first order follows the file, not importance.
        var builder = new OpcBuilder();
        builder.AddPackageRelationship("http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties", "docProps/core.xml");
        builder.AddPackageRelationship(Odr + "officeDocument", "ppt/presentation.xml");
        builder.AddPart(Part("/ppt/presentation.xml", PresentationType).Rel("slides/slide1.xml"));
        builder.AddPart(Part("/docProps/core.xml", "application/vnd.openxmlformats-package.core-properties+xml").Rel("../ppt/slides/slide1.xml"));
        builder.AddPart(Part("/ppt/slides/slide1.xml", Pml + "slide+xml"));

        using Run run = new(builder);
        PartGraph graph = run.Build();

        AssertSequence(["/docProps/core.xml", "/ppt/presentation.xml", "/ppt/slides/slide1.xml"], graph.Nodes.Select(static n => n.Name.Value));
        AssertSequence(["/docProps/core.xml", "/ppt/presentation.xml"], graph.PackageEdges.Select(static e => e.Target.Name.Value));
        Assert.IsTrue(graph.PackageEdges.All(static e => e.Source is null));
    }

    [TestMethod]
    public void Build_TargetVisitedBefore_AddsAnEdgeOnly()
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(Odr + "officeDocument", "ppt/presentation.xml");
        builder.AddPart(Part("/ppt/presentation.xml", PresentationType).Rel("slides/slide1.xml", "rId1").Rel("slides/slide2.xml", "rId2"));
        builder.AddPart(Part("/ppt/slides/slide1.xml", Pml + "slide+xml").Rel("slide2.xml", "rId1"));
        builder.AddPart(Part("/ppt/slides/slide2.xml", Pml + "slide+xml"));

        using Run run = new(builder);
        PartGraph graph = run.Build();

        Assert.AreEqual(3, graph.Nodes.Count);
        PartGraphNode slide2 = graph.GetNode(PartName.Parse("/ppt/slides/slide2.xml"))!;
        Assert.AreEqual(2, slide2.Order);

        // Found first through the presentation (rId2), then through slide1 (rId1); the first edge is the one that discovered the part.
        Assert.AreEqual(2, slide2.Incoming.Count);
        Assert.AreEqual("/ppt/presentation.xml", slide2.Incoming[0].Source!.Name.Value);
        Assert.AreEqual("/ppt/slides/slide1.xml", slide2.Incoming[1].Source!.Name.Value);
        Assert.AreSame(slide2, graph.GetNode(PartName.Parse("/ppt/slides/slide1.xml"))!.FindOutgoing("rId1")!.Target);
        Assert.AreEqual(0, run.Sink.With("PS2104").Count);
    }

    [TestMethod]
    public void Build_Cycles_EndWhereTheyClose()
    {
        // master <-> layout, and a part that relates to itself.
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(Odr + "officeDocument", "ppt/presentation.xml");
        builder.AddPart(Part("/ppt/presentation.xml", PresentationType).Rel("slideMasters/slideMaster1.xml").Rel("presentation.xml"));
        builder.AddPart(Part("/ppt/slideMasters/slideMaster1.xml", Pml + "slideMaster+xml").Rel("../slideLayouts/slideLayout1.xml"));
        builder.AddPart(Part("/ppt/slideLayouts/slideLayout1.xml", Pml + "slideLayout+xml").Rel("../slideMasters/slideMaster1.xml").Rel("slideLayout1.xml"));

        using Run run = new(builder);
        PartGraph graph = run.Build();

        AssertSequence(["/ppt/presentation.xml", "/ppt/slideMasters/slideMaster1.xml", "/ppt/slideLayouts/slideLayout1.xml"], graph.Nodes.Select(static n => n.Name.Value));
        PartGraphNode presentation = graph.Nodes[0];
        Assert.AreEqual(2, presentation.Outgoing.Count);
        Assert.AreSame(presentation, presentation.Outgoing[1].Target, "A self-reference is an edge to the part itself.");
        PartGraphNode layout = graph.Nodes[2];
        Assert.AreSame(graph.Nodes[1], layout.Outgoing[0].Target);
        Assert.AreSame(layout, layout.Outgoing[1].Target);
        Assert.AreEqual(0, graph.Links.Count);
        Assert.AreEqual(0, run.Sink.With("PS2104").Count + run.Sink.With("PS2105").Count + run.Sink.With("PS2107").Count);
    }

    // ---- resolution -----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow("/ppt/slides/slide1.xml", "slide2.xml", "/ppt/slides/slide2.xml")]
    [DataRow("/ppt/slides/slide1.xml", "./slide2.xml", "/ppt/slides/slide2.xml")]
    [DataRow("/ppt/slides/slide1.xml", "../media/image1.png", "/ppt/media/image1.png")]
    [DataRow("/ppt/slides/slide1.xml", "/ppt/media/image1.png", "/ppt/media/image1.png")]
    [DataRow("/ppt/slides/slide1.xml", "a/./b/../c.xml", "/ppt/slides/a/c.xml")]
    [DataRow("/ppt/slides/slide1.xml", "../slides/../media/image1.png", "/ppt/media/image1.png")]
    [DataRow("/ppt/slides/slide1.xml", "../../outside.xml", "/outside.xml")]
    [DataRow("/ppt/slides/slide1.xml", "slide2.xml#fragment", "/ppt/slides/slide2.xml")]
    [DataRow("/ppt/slides/slide1.xml", "", "/ppt/slides/slide1.xml")]
    [DataRow("/ppt/presentation.xml", "slides/slide1.xml", "/ppt/slides/slide1.xml")]
    [DataRow("/ppt/slides/slide1.xml", "../media/caf%c3%a9.png", "/ppt/media/caf%C3%A9.png")]
    [DataRow("/ppt/slides/slide1.xml", "../media/caf\u00E9.png", "/ppt/media/caf%C3%A9.png")]
    [DataRow("/ppt/slides/slide1.xml", "../media/my%20image.png", "/ppt/media/my%20image.png")]
    [DataRow(null, "ppt/presentation.xml", "/ppt/presentation.xml")]
    [DataRow(null, "/ppt/presentation.xml", "/ppt/presentation.xml")]
    [DataRow(null, "./ppt/presentation.xml", "/ppt/presentation.xml")]
    [DataRow(null, "ppt/../docProps/core.xml", "/docProps/core.xml")]
    [DataRow(null, "docProps/core.xml#x", "/docProps/core.xml")]
    public void TryResolveTarget_ResolvesLikeRfc3986(string? source, string target, string expected)
    {
        PartName? from = source is null ? null : PartName.Parse(source);

        Assert.IsTrue(RelationshipResolver.TryResolveTarget(from, target, out PartName resolved));
        Assert.AreEqual(expected, resolved.Value);
    }

    [TestMethod]
    [DataRow("/ppt/slides/slide1.xml", "../../../x.xml", DisplayName = "climbs above the root")]
    [DataRow("/ppt/slides/slide1.xml", "/../x.xml", DisplayName = "absolute path that climbs above the root")]
    [DataRow("/ppt/slides/slide1.xml", "http://example.com/a.xml", DisplayName = "absolute URI")]
    [DataRow("/ppt/slides/slide1.xml", "mailto:a@example.com", DisplayName = "scheme without authority")]
    [DataRow("/ppt/slides/slide1.xml", "//host/a.xml", DisplayName = "network-path reference")]
    [DataRow("/ppt/slides/slide1.xml", "slide2.xml?x=1", DisplayName = "query")]
    [DataRow("/ppt/slides/slide1.xml", "folder/", DisplayName = "trailing slash")]
    [DataRow("/ppt/slides/slide1.xml", ".", DisplayName = "dot")]
    [DataRow("/ppt/slides/slide1.xml", "..", DisplayName = "dot dot")]
    [DataRow("/ppt/slides/slide1.xml", "a%2Fb.xml", DisplayName = "percent-encoded slash")]
    [DataRow("/ppt/slides/slide1.xml", "%2e%2e/x.xml", DisplayName = "percent-encoded dot segments")]
    [DataRow("/ppt/slides/slide1.xml", "a%41.xml", DisplayName = "percent-encoded unreserved character")]
    [DataRow("/ppt/slides/slide1.xml", "a%zz.xml", DisplayName = "bad percent-encoding")]
    [DataRow(null, "", DisplayName = "empty package target")]
    [DataRow(null, "#fragment", DisplayName = "fragment-only package target")]
    [DataRow(null, "../x.xml", DisplayName = "package target above the root")]
    [DataRow(null, "https://example.com/x", DisplayName = "package target with a scheme")]
    public void TryResolveTarget_RefusesTargetsThatAreNotPartsOfThePackage(string? source, string target)
    {
        PartName? from = source is null ? null : PartName.Parse(source);

        Assert.IsFalse(RelationshipResolver.TryResolveTarget(from, target, out PartName resolved));
        Assert.AreEqual(default, resolved);
    }

    [TestMethod]
    public void TryResolveTarget_NullTarget_IsRefused()
    {
        Assert.IsFalse(RelationshipResolver.TryResolveTarget(null, null, out _));
    }

    [TestMethod]
    public void Build_TargetsInEveryForm_ReachTheSamePart()
    {
        // Four spellings of one target: relative, dot segments, absolute and with a fragment; and percent-encoding in lower case and raw.
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(Odr + "officeDocument", "ppt/presentation.xml");
        builder.AddPart(Part("/ppt/presentation.xml", PresentationType)
            .Rel("slides/slide1.xml", "a")
            .Rel("./slides/../slides/slide1.xml", "b")
            .Rel("/ppt/slides/slide1.xml", "c")
            .Rel("slides/slide1.xml#top", "d")
            .Rel("media/caf%c3%a9.png", "e")
            .Rel("media/caf\u00E9.png", "f"));
        builder.AddPart(Part("/ppt/slides/slide1.xml", Pml + "slide+xml"));
        builder.AddPart(new BuilderPart("/ppt/media/caf%C3%A9.png", "image/png", [1]));

        using Run run = new(builder);
        PartGraph graph = run.Build();

        Assert.AreEqual(3, graph.Nodes.Count);
        PartGraphNode presentation = graph.Nodes[0];
        AssertSequence([1, 1, 1, 1, 2, 2], presentation.Outgoing.Select(static e => e.Target.Order));
        Assert.AreEqual(0, graph.Links.Count);
        run.Sink.AssertNone("PS2104");
        run.Sink.AssertNone("PS2105");
        run.Sink.AssertNone("PS2107");
    }

    // ---- targets outside the package, missing targets -------------------------------------------------------------------------------------

    [TestMethod]
    public void Build_TargetThatLeavesThePackage_IsDroppedWithPS2107()
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(Odr + "officeDocument", "ppt/presentation.xml");
        builder.AddPackageRelationship(Odr + "extended-properties", "../outside.xml", id: "rIdPkg");
        builder.AddPart(Part("/ppt/presentation.xml", PresentationType)
            .Rel("slides/slide1.xml", "rId1")
            .Rel("../../../escape.xml", "rId2")
            .Rel("http://example.com/slide2.xml", "rId3")
            .Rel("slides/slide1.xml?v=2", "rId4"));
        builder.AddPart(Part("/ppt/slides/slide1.xml", Pml + "slide+xml"));

        using Run run = new(builder);
        PartGraph graph = run.Build();

        Assert.AreEqual(2, graph.Nodes.Count);
        PartGraphNode presentation = graph.Nodes[0];
        Assert.IsNotNull(presentation.FindOutgoing("rId1"));
        Assert.IsNull(presentation.FindOutgoing("rId2"));
        Assert.IsNull(presentation.FindOutgoing("rId3"));
        Assert.IsNull(presentation.FindOutgoing("rId4"));
        AssertSequence(["rIdPkg", "rId2", "rId3", "rId4"], graph.Links.Select(static l => l.Relationship.Id));
        Assert.IsTrue(graph.Links.All(static l => l.Kind == RelationshipResolution.Invalid));
        Assert.IsNull(graph.Links[0].Source, "The first dropped relationship belongs to the package.");

        // One diagnostic per source part (FR-PPTX-240): the three of the presentation are one, the package's own is another.
        IReadOnlyList<Diagnostic> reported = run.Sink.With("PS2107");
        Assert.AreEqual(2, reported.Count, string.Join(", ", run.Sink.Codes));
        Assert.AreEqual(DiagnosticSeverity.Warning, reported[0].Severity);
        Assert.AreEqual(new DiagnosticLocation(PartName: "/_rels/.rels", XmlPath: "/Relationships/Relationship[@Id=\"rIdPkg\"]"), reported[0].Location);
        Assert.AreEqual(new DiagnosticLocation(PartName: "/ppt/presentation.xml", XmlPath: "/Relationships/Relationship[@Id=\"rId2\"]"), reported[1].Location);
    }

    [TestMethod]
    public void Build_MissingTarget_IsDroppedWithPS2104AndTheRestStillLoads()
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(Odr + "officeDocument", "ppt/presentation.xml");
        builder.AddPart(Part("/ppt/presentation.xml", PresentationType)
            .Rel("slides/slide9.xml", "rId1")
            .Rel("slides/slide1.xml", "rId2")
            .Rel("slides/slide8.xml", "rId3"));
        builder.AddPart(Part("/ppt/slides/slide1.xml", Pml + "slide+xml"));

        using Run run = new(builder);
        PartGraph graph = run.Build();

        AssertSequence(["/ppt/presentation.xml", "/ppt/slides/slide1.xml"], graph.Nodes.Select(static n => n.Name.Value));
        PartGraphNode presentation = graph.Nodes[0];
        Assert.IsNull(presentation.FindOutgoing("rId1"));
        Assert.IsNotNull(presentation.FindOutgoing("rId2"));
        Assert.IsNull(presentation.FindOutgoing("rId3"));
        Assert.AreEqual(1, presentation.Outgoing.Count);

        Assert.AreEqual(2, graph.Links.Count);
        Assert.IsTrue(graph.Links.All(static l => l.Kind == RelationshipResolution.Missing));
        Assert.AreEqual("slides/slide9.xml", graph.Links[0].Relationship.Target);
        Assert.AreEqual("/ppt/presentation.xml", graph.Links[0].Source!.Value.Value);

        // Once per source part: the two missing targets of the presentation are one diagnostic.
        run.Sink.AssertCount("PS2104", 1);
        run.Sink.AssertSeverity("PS2104", DiagnosticSeverity.Warning);
        run.Sink.AssertLocation("PS2104", new DiagnosticLocation(PartName: "/ppt/presentation.xml", XmlPath: "/Relationships/Relationship[@Id=\"rId1\"]"));
    }

    [TestMethod]
    public void Build_MissingTargetInTwoParts_IsReportedOncePerPart()
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(Odr + "officeDocument", "ppt/presentation.xml");
        builder.AddPart(Part("/ppt/presentation.xml", PresentationType).Rel("slides/slide1.xml").Rel("slides/gone.xml"));
        builder.AddPart(Part("/ppt/slides/slide1.xml", Pml + "slide+xml").Rel("gone.xml"));

        using Run run = new(builder);
        _ = run.Build();

        run.Sink.AssertCount("PS2104", 2);
        run.Sink.AssertLocations(
            "PS2104",
            new DiagnosticLocation(PartName: "/ppt/presentation.xml", XmlPath: "/Relationships/Relationship[@Id=\"rId2\"]"),
            new DiagnosticLocation(PartName: "/ppt/slides/slide1.xml", XmlPath: "/Relationships/Relationship[@Id=\"rId1\"]"));
    }

    [TestMethod]
    public void Build_MissingPackageTarget_IsLocatedInThePackageRelationships()
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(Odr + "officeDocument", "ppt/presentation.xml");
        builder.AddPackageRelationship(Odr + "extended-properties", "docProps/app.xml", id: "rIdApp");
        builder.AddPart(Part("/ppt/presentation.xml", PresentationType));

        using Run run = new(builder);
        PartGraph graph = run.Build();

        Assert.AreEqual(1, graph.Nodes.Count);
        run.Sink.AssertLocation("PS2104", new DiagnosticLocation(PartName: "/_rels/.rels", XmlPath: "/Relationships/Relationship[@Id=\"rIdApp\"]"));
    }

    // ---- case --------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Build_TargetSpelledInAnotherCase_IsThePartAndReportsPS2105OncePerPart()
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(Odr + "officeDocument", "ppt/presentation.xml");
        builder.AddPart(Part("/ppt/presentation.xml", PresentationType).Rel("Slides/Slide1.XML", "rId1").Rel("SLIDES/slide1.xml", "rId2").Rel("slides/slide1.xml", "rId3"));
        builder.AddPart(Part("/ppt/slides/slide1.xml", Pml + "slide+xml"));

        using Run run = new(builder);
        PartGraph graph = run.Build();

        // One node, under the name of the part; all three relationships are edges to it.
        AssertSequence(["/ppt/presentation.xml", "/ppt/slides/slide1.xml"], graph.Nodes.Select(static n => n.Name.Value));
        Assert.AreEqual(3, graph.Nodes[0].Outgoing.Count);
        PartGraphNode slide = graph.Nodes[1];
        Assert.IsTrue(graph.Nodes[0].Outgoing.All(e => e.Target == slide));
        Assert.AreSame(graph.Nodes[1], graph.GetNode(PartName.Parse("/PPT/Slides/SLIDE1.xml")));

        run.Sink.AssertCount("PS2105", 1);
        run.Sink.AssertSeverity("PS2105", DiagnosticSeverity.Warning);
        run.Sink.AssertPart("PS2105", "/ppt/presentation.xml");
        Assert.AreEqual(0, graph.UnreachableParts.Count);
    }

    [TestMethod]
    public void Build_TwoItemsEqualIgnoringCase_FirstIsUsedAndTargetOfTheSecondSpellingReportsPS2105()
    {
        // The package layer keeps the first item and ignores the second with PS0612; the relationship names the spelling of the ignored one.
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(Odr + "officeDocument", "ppt/presentation.xml");
        builder.AddPart(Part("/ppt/presentation.xml", PresentationType).Rel("Slides/slide1.xml", "rId1"));
        builder.AddPart(Part("/ppt/slides/slide1.xml", Pml + "slide+xml"));
        builder.AddPart(new BuilderPart("/ppt/Slides/slide1.xml", Pml + "slide+xml", Xml) { Registration = OpcContentTypeRegistration.None });

        using Run run = new(builder);
        PartGraph graph = run.Build();

        run.Sink.AssertCount("PS0612", 1);
        AssertSequence(["/ppt/presentation.xml", "/ppt/slides/slide1.xml"], graph.Nodes.Select(static n => n.Name.Value));
        Assert.AreEqual(0, graph.UnreachableParts.Count);
        run.Sink.AssertCount("PS2105", 1);
        run.Sink.AssertPart("PS2105", "/ppt/presentation.xml");
    }

    [TestMethod]
    public void Build_TargetSpelledAsThePart_DoesNotReportPS2105()
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(Odr + "officeDocument", "ppt/presentation.xml");
        builder.AddPart(Part("/ppt/presentation.xml", PresentationType).Rel("Slides/Slide1.xml"));
        builder.AddPart(Part("/ppt/Slides/Slide1.xml", Pml + "slide+xml"));

        using Run run = new(builder);
        PartGraph graph = run.Build();

        Assert.AreEqual("/ppt/Slides/Slide1.xml", graph.Nodes[1].Name.Value);
        run.Sink.AssertNone("PS2105");
    }

    // ---- external relationships --------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Build_ExternalRelationships_AreRecordedAndNeverFollowed()
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(Odr + "officeDocument", "ppt/presentation.xml");
        builder.AddPackageRelationship("http://schemas.openxmlformats.org/package/2006/relationships/hyperlink-pkg", "https://example.com/pkg", OpcTargetMode.External, "rIdExt");
        builder.AddPart(Part("/ppt/presentation.xml", PresentationType).Rel("slides/slide1.xml", "rId1"));
        builder.AddPart(Part("/ppt/slides/slide1.xml", Pml + "slide+xml")
            .Rel("https://example.com/a?b=c#d", "rId1", OpcTargetMode.External)
            .Rel("../slides/slide2.xml", "rId2", OpcTargetMode.External)
            .Rel("file:///C:/data/book.xlsx", "rId3", OpcTargetMode.External));
        builder.AddPart(Part("/ppt/slides/slide2.xml", Pml + "slide+xml"));

        using Run run = new(builder);
        PartGraph graph = run.Build();

        // An external target that looks like a part is still not a part: slide2 is unreachable.
        AssertSequence(["/ppt/presentation.xml", "/ppt/slides/slide1.xml"], graph.Nodes.Select(static n => n.Name.Value));
        AssertSequence(["/ppt/slides/slide2.xml"], graph.UnreachableParts.Select(static p => p.Name.Value));
        Assert.AreEqual(4, graph.Links.Count);
        Assert.IsTrue(graph.Links.All(static l => l.Kind == RelationshipResolution.External));
        AssertSequence(["https://example.com/pkg", "https://example.com/a?b=c#d", "../slides/slide2.xml", "file:///C:/data/book.xlsx"], graph.Links.Select(static l => l.Relationship.Target));
        Assert.IsNull(graph.Links[0].Source);
        Assert.AreEqual("/ppt/slides/slide1.xml", graph.Links[1].Source!.Value.Value);
        run.Sink.AssertNone("PS2104");
        run.Sink.AssertNone("PS2107");
    }

    // ---- unreachable parts -------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Build_UnreachableParts_AreListedInPackageOrderAndReportedAsInformation()
    {
        // orphanA is related only from orphanB, and orphanB from nothing: neither is reachable. The relationships part of an orphan is not a part.
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(Odr + "officeDocument", "ppt/presentation.xml");
        builder.AddPart(Part("/ppt/presentation.xml", PresentationType).Rel("slides/slide1.xml"));
        builder.AddPart(Part("/ppt/orphanB.xml", "application/xml").Rel("orphanA.xml").Rel("slides/slide1.xml"));
        builder.AddPart(Part("/ppt/slides/slide1.xml", Pml + "slide+xml"));
        builder.AddPart(Part("/ppt/orphanA.xml", "application/xml"));
        builder.AddPart(new BuilderPart("/ppt/media/unused.png", "image/png", [1, 2]));

        using Run run = new(builder);
        PartGraph graph = run.Build();

        AssertSequence(["/ppt/presentation.xml", "/ppt/slides/slide1.xml"], graph.Nodes.Select(static n => n.Name.Value));
        string[] expected = ["/ppt/orphanB.xml", "/ppt/orphanA.xml", "/ppt/media/unused.png"];
        AssertSequence(expected, graph.UnreachableParts.Select(static p => p.Name.Value));
        run.Sink.AssertCount("PS2113", 3);
        run.Sink.AssertSeverity("PS2113", DiagnosticSeverity.Info);
        run.Sink.AssertLocations(
            "PS2113",
            [.. expected.Select(static e => new DiagnosticLocation(PartName: e))]);

        // The package layer's own orphan search agrees.
        AssertSequence(
            expected,
            run.Package.FindOrphanParts().Select(static p => p.Name.Value));
    }

    [TestMethod]
    public void Build_PackageWithoutRelationships_HasNoNodesAndAllPartsAreUnreachable()
    {
        var builder = new OpcBuilder { OmitPackageRelationships = true };
        builder.AddPart(Part("/ppt/presentation.xml", PresentationType));
        builder.AddPart(Part("/unused.xml", "application/xml"));

        using Run run = new(builder);
        PartGraph graph = run.Build();

        Assert.AreEqual(0, graph.Nodes.Count);
        Assert.AreEqual(0, graph.PackageEdges.Count);
        Assert.AreEqual(2, graph.UnreachableParts.Count);
        run.Sink.AssertCount("PS2113", 2);
    }

    [TestMethod]
    public void Build_ARelationshipsPartWithoutItsSource_IsNotReportedAsAPart()
    {
        // The relationships part of /ppt/ghost.xml stays an ordinary part of the package because its source is missing; it is still no part to report.
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(Odr + "officeDocument", "ppt/presentation.xml");
        builder.AddPart(Part("/ppt/presentation.xml", PresentationType));
        builder.AddPart(new BuilderPart("/ppt/_rels/ghost.xml.rels", "application/vnd.openxmlformats-package.relationships+xml", "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"/>"));

        using Run run = new(builder);
        PartGraph graph = run.Build();

        Assert.AreEqual(0, graph.UnreachableParts.Count);
        run.Sink.AssertNone("PS2113");
    }

    // ---- shape -------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Build_TwiceOverTheSamePackage_GivesTheSameGraphAndDiagnostics()
    {
        OpcBuilder builder = BuildBrokenDeck();
        using Run first = new(builder);
        using Run second = new(builder);

        PartGraph a = first.Build();
        PartGraph b = second.Build();

        AssertSequence([.. a.Nodes.Select(static n => n.Name.Value)], b.Nodes.Select(static n => n.Name.Value));
        AssertSequence([.. a.Links.Select(static l => l.Relationship.Id + l.Kind)], b.Links.Select(static l => l.Relationship.Id + l.Kind));
        AssertSequence([.. first.Sink.Codes], second.Sink.Codes);
    }

    [TestMethod]
    public void Build_NullArguments_Throw()
    {
        using Run run = new(Package().AddPart(Part("/ppt/presentation.xml", PresentationType)));

        Assert.ThrowsExactly<ArgumentNullException>(() => PartGraph.Build(null!, run.Scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => PartGraph.Build(run.Package, null!));
    }

    [TestMethod]
    public void Build_CancelledOperation_StopsAtACheckpoint()
    {
        // A chain of 800 parts takes more than the 1,024 ticks after which the checkpoint looks at the token; a cancelled token ends the build.
        OpcBuilder builder = Package();
        const int Count = 800;
        builder.AddPart(Part("/ppt/presentation.xml", PresentationType).Rel("p1.xml"));
        for (int i = 1; i <= Count; i++)
        {
            BuilderPart part = Part("/ppt/p" + i.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".xml", "application/xml");
            if (i < Count)
            {
                part.Rel("p" + (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture) + ".xml");
            }

            builder.AddPart(part);
        }

        using var cancellation = new CancellationTokenSource();
        using var source = new MemoryStream(builder.Build());
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()), cancellation: cancellation.Token);
        using var package = OpcPackage.Open(source, PackageReadOptions.Default, scope);

        Assert.AreEqual(Count + 1, PartGraph.Build(package, scope).Nodes.Count, "Without cancellation the whole chain is reached.");

        cancellation.Cancel();
        Assert.ThrowsExactly<OperationCanceledException>(() => PartGraph.Build(package, scope));
    }

    // ---- helpers -----------------------------------------------------------------------------------------------------------------------

    private static void AssertSequence<T>(IReadOnlyList<T> expected, IEnumerable<T> actual, string? message = null)
    {
        T[] items = [.. actual];
        Assert.IsTrue(expected.SequenceEqual(items), (message ?? "Sequence") + ": expected [" + string.Join(", ", expected) + "] but was [" + string.Join(", ", items) + "].");
    }

    private static OpcBuilder Package()
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(Odr + "officeDocument", "ppt/presentation.xml");
        return builder;
    }

    private static OpcBuilder BuildBrokenDeck()
    {
        OpcBuilder builder = Package();
        builder.AddPart(Part("/ppt/presentation.xml", PresentationType).Rel("slides/slide1.xml").Rel("slides/none.xml").Rel("../../../x.xml").Rel("Slides/slide1.xml"));
        builder.AddPart(Part("/ppt/slides/slide1.xml", Pml + "slide+xml").Rel("https://example.com/", "rId1", OpcTargetMode.External));
        builder.AddPart(Part("/unused.xml", "application/xml"));
        return builder;
    }

    private static BuilderPart Part(string name, string contentType)
    {
        return new BuilderPart(name, contentType, Xml);
    }

    private sealed class Run : IDisposable
    {
        private readonly MemoryStream _source;

        public Run(OpcBuilder builder)
        {
            _source = new MemoryStream(builder.Build());
            Sink = new RecordingDiagnosticsSink();
            Scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
            Package = OpcPackage.Open(_source, PackageReadOptions.Default, Scope);
        }

        public RecordingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public OpcPackage Package { get; }

        public PartGraph Build()
        {
            return PartGraph.Build(Package, Scope);
        }

        public void Dispose()
        {
            Package.Dispose();
            Scope.Dispose();
            _source.Dispose();
        }
    }
}

internal static class PartGraphTestExtensions
{
    private const string RelationshipType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/relationship";

    // Adds a relationship so that a deck reads as its relationship graph; the type does not matter to the graph.
    public static BuilderPart Rel(this BuilderPart part, string target, string? id = null, OpcTargetMode mode = OpcTargetMode.Internal)
    {
        return part.AddRelationship(RelationshipType, target, mode, id);
    }
}
