// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Repairs;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;
using OpcBuilder = PowerSharp.Testing.Builders.OpcBuilder;
using OpcContentTypeRegistration = PowerSharp.Testing.Builders.OpcContentTypeRegistration;

namespace PowerSharp.Tests.Formats.Pptx.Repairs;

/// <summary>
/// Tests of the package-level repairs of spec 21 section 6.10 (<see cref="PackageRepairs"/> and <see cref="PackageRepairObserver"/>, T21.11.01): one crafted
/// package per code (PS2101, PS2102, PS2104 to PS2109, PS2113) that a load repairs as the catalog says, with the code in the load report once per (code, part),
/// and that a load with <see cref="RepairPolicy.Strict"/> refuses where the row is marked "strict fails". Every package is built by hand with the independent
/// <see cref="OpcBuilder"/>; the expected kinds, part names, codes and counts are worked out from the parts and relationships written in each test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPTX-022")]
[Requirement("FR-PPTX-033")]
[Requirement("FR-PPTX-240")]
[Requirement("FR-PPTX-241")]
public sealed class PackageRepairsTests
{
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string Odr = R + "/";
    private const string Pml = "application/vnd.openxmlformats-officedocument.presentationml.";
    private const string MainType = Pml + "presentation.main+xml";
    private const string SlideType = Pml + "slide+xml";
    private const string ThemeType = "application/vnd.openxmlformats-officedocument.theme+xml";
    private const string Main = "/ppt/presentation.xml";
    private const string Slide1 = "/ppt/slides/slide1.xml";
    private const string Slide2 = "/ppt/slides/slide2.xml";
    private const string PresentationXml = "<p:presentation xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\" xmlns:r=\"" + R + "\"/>";
    private const string SlideXml = "<p:sld xmlns:p=\"" + P + "\"/>";

    // ---- PS2101: part without content type ----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Ps2101_XmlPartWithoutContentType_IsASlideByItsRelationshipTypeWithPS2101()
    {
        // The slide has no Override and .xml no Default: the package layer infers application/xml (PS0623), which is still a part without content type.
        (OpcBuilder builder, BuilderPart main) = Deck();
        builder.AddPart(new BuilderPart(Slide1, SlideType, SlideXml) { Registration = OpcContentTypeRegistration.None });
        main.AddRelationship(Odr + "slide", "slides/slide1.xml", id: "rId1");

        using var load = Load.Open(builder);
        PackageRepairResult result = load.Run();

        Assert.IsTrue(result.TryGetPart(PartName.Parse(Slide1), out DispatchedPart? slide));
        Assert.AreEqual(PartKind.Slide, slide.Kind);
        Assert.AreEqual(PartDispatchBasis.RelationshipType, slide.Basis);
        load.AssertRepairs(("PS2101", Slide1, 1));
        load.Sink.AssertNone("PS2102");
    }

    [TestMethod]
    public void Ps2101_ImageWithoutContentType_IsAnImageByRelationshipTypeAndExtension()
    {
        // image/png is inferred from the extension and the image relationship agrees with it; the part still had no content type.
        (OpcBuilder builder, BuilderPart main) = Deck();
        builder.AddPart(new BuilderPart("/ppt/media/image1.png", "image/png", [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]) { Registration = OpcContentTypeRegistration.None });
        main.AddRelationship(Odr + "image", "media/image1.png", id: "rId1");

        using var load = Load.Open(builder);
        PackageRepairResult result = load.Run();

        Assert.IsTrue(result.TryGetPart(PartName.Parse("/ppt/media/image1.png"), out DispatchedPart? image));
        Assert.AreEqual(PartKind.Image, image.Kind);
        load.AssertRepairs(("PS2101", "/ppt/media/image1.png", 1));
    }

    [TestMethod]
    public void Ps2101_Strict_FailsWithPS2101()
    {
        (OpcBuilder builder, BuilderPart main) = Deck();
        builder.AddPart(new BuilderPart(Slide1, SlideType, SlideXml) { Registration = OpcContentTypeRegistration.None });
        main.AddRelationship(Odr + "slide", "slides/slide1.xml", id: "rId1");

        AssertStrictFails(builder, "PS2101");
    }

    // ---- PS2102: content type does not match ----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Ps2102_ThemeContentTypeUnderTheSlideRelationship_IsDispatchedAsASlide()
    {
        (OpcBuilder builder, BuilderPart main) = Deck();
        builder.AddPart(new BuilderPart(Slide1, ThemeType, SlideXml));
        main.AddRelationship(Odr + "slide", "slides/slide1.xml", id: "rId1");

        using var load = Load.Open(builder);
        PackageRepairResult result = load.Run();

        Assert.IsTrue(result.TryGetPart(PartName.Parse(Slide1), out DispatchedPart? slide));
        Assert.AreEqual(PartKind.Slide, slide.Kind);
        Assert.AreEqual(PartDispatchBasis.RelationshipType, slide.Basis);
        load.AssertRepairs(("PS2102", Slide1, 1));
    }

    [TestMethod]
    public void Ps2102_Strict_FailsWithPS2102()
    {
        (OpcBuilder builder, BuilderPart main) = Deck();
        builder.AddPart(new BuilderPart(Slide1, ThemeType, SlideXml));
        main.AddRelationship(Odr + "slide", "slides/slide1.xml", id: "rId1");

        AssertStrictFails(builder, "PS2102");
    }

    // ---- PS2104: internal relationship target missing ---------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Ps2104_MissingTargets_AreDroppedAndReportedOncePerPart()
    {
        // Two relationships of the main part name slides that are not in the package; slide1 is.
        (OpcBuilder builder, BuilderPart main) = Deck();
        builder.AddPart(new BuilderPart(Slide1, SlideType, SlideXml));
        main.AddRelationship(Odr + "slide", "slides/slide1.xml", id: "rId1");
        main.AddRelationship(Odr + "slide", "slides/slide8.xml", id: "rId2");
        main.AddRelationship(Odr + "slide", "slides/slide9.xml", id: "rId3");

        using var load = Load.Open(builder);
        PackageRepairResult result = load.Run();

        PartGraphNode node = result.Graph.GetNode(PartName.Parse(Main))!;
        AssertSequence(node.Outgoing.Select(static e => e.Relationship.Id), "rId1");
        AssertSequence(result.Graph.Links.Where(static l => l.Kind == RelationshipResolution.Missing).Select(static l => l.Relationship.Id), "rId2", "rId3");
        Assert.IsNull(result.Graph.GetNode(PartName.Parse("/ppt/slides/slide8.xml")));
        load.AssertRepairs(("PS2104", Main, 2));
        load.Sink.AssertCount("PS2104", 1);
        Assert.AreEqual("/Relationships/Relationship[@Id=\"rId2\"]", load.Sink.Only("PS2104").Location!.XmlPath);
    }

    [TestMethod]
    public void Ps2104_Strict_FailsWithPS2104()
    {
        (OpcBuilder builder, BuilderPart main) = Deck();
        main.AddRelationship(Odr + "slide", "slides/slide9.xml", id: "rId1");

        AssertStrictFails(builder, "PS2104");
    }

    // ---- PS2105: part names equal ignoring case ---------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Ps2105_TwoItemsEqualIgnoringCase_KeepTheFirstAndReportTheKeptPart()
    {
        // slide1.xml comes first in the archive; Slide1.xml, the later one, is ignored by the package layer (PS0612).
        (OpcBuilder builder, BuilderPart main) = Deck();
        builder.AddPart(new BuilderPart(Slide1, SlideType, SlideXml));
        builder.AddPart(new BuilderPart("/ppt/slides/Slide1.xml", SlideType, "<p:sldLayout xmlns:p=\"" + P + "\"/>") { Registration = OpcContentTypeRegistration.None });
        main.AddRelationship(Odr + "slide", "slides/slide1.xml", id: "rId1");

        using var load = Load.Open(builder);
        PackageRepairResult result = load.Run();

        Assert.AreEqual(2, result.Parts.Count);
        Assert.IsTrue(result.TryGetPart(PartName.Parse(Slide1), out DispatchedPart? slide));
        Assert.AreEqual(Slide1, slide.Node.Name.Value);
        using (var reader = new StreamReader(slide.Node.Part.OpenRead()))
        {
            Assert.AreEqual(SlideXml, reader.ReadToEnd(), "The first item is the part.");
        }

        load.AssertRepairs(("PS2105", Slide1, 1));
    }

    [TestMethod]
    public void Ps2105_TargetSpelledInAnotherCase_LeadsToTheKeptPartWithPS2105()
    {
        (OpcBuilder builder, BuilderPart main) = Deck();
        builder.AddPart(new BuilderPart(Slide1, SlideType, SlideXml));
        main.AddRelationship(Odr + "slide", "Slides/Slide1.xml", id: "rId1");

        using var load = Load.Open(builder);
        PackageRepairResult result = load.Run();

        Assert.AreEqual(Slide1, result.Graph.GetNode(PartName.Parse(Main))!.FindOutgoing("rId1")!.Target.Name.Value);
        load.AssertRepairs(("PS2105", Main, 1));
    }

    [TestMethod]
    public void Ps2105_Strict_FailsWithPS2105()
    {
        (OpcBuilder builder, BuilderPart main) = Deck();
        builder.AddPart(new BuilderPart(Slide1, SlideType, SlideXml));
        builder.AddPart(new BuilderPart("/ppt/slides/SLIDE1.xml", SlideType, SlideXml) { Registration = OpcContentTypeRegistration.None });
        main.AddRelationship(Odr + "slide", "slides/slide1.xml", id: "rId1");

        AssertStrictFails(builder, "PS2105");
    }

    // ---- PS2106: duplicate relationship ID --------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Ps2106_DuplicateRelationshipId_KeepsTheFirstRelationship()
    {
        // rId1 names slide1 and then slide2: the first is kept, so slide2 is reached by nothing and is left out (PS2113).
        (OpcBuilder builder, BuilderPart main) = Deck();
        builder.AddPart(new BuilderPart(Slide1, SlideType, SlideXml));
        builder.AddPart(new BuilderPart(Slide2, SlideType, SlideXml));
        main.AddRelationship(Odr + "slide", "slides/slide1.xml", id: "rId1");
        main.AddRelationship(Odr + "slide", "slides/slide2.xml", id: "rId1");

        using var load = Load.Open(builder);
        PackageRepairResult result = load.Run();

        PartGraphNode node = result.Graph.GetNode(PartName.Parse(Main))!;
        Assert.AreEqual(1, node.Outgoing.Count);
        Assert.AreEqual(Slide1, node.FindOutgoing("rId1")!.Target.Name.Value);
        AssertSequence(result.Graph.UnreachableParts.Select(static p => p.Name.Value), Slide2);
        load.AssertRepairs(("PS2113", Slide2, 1), ("PS2106", Main, 1));
        Assert.IsNotNull(load.Sink.Only("PS2106").Location!.Line, "The line of the duplicate is kept.");
    }

    [TestMethod]
    public void Ps2106_DuplicateIdInThePackageRelationships_NamesThePackageRelationshipsPart()
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(Odr + "officeDocument", "ppt/presentation.xml", id: "rId1");
        builder.AddPackageRelationship("http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties", "docProps/core.xml", id: "rId1");
        builder.AddPart(new BuilderPart(Main, MainType, PresentationXml));

        using var load = Load.Open(builder);
        PackageRepairResult result = load.Run();

        AssertSequence(result.Graph.PackageEdges.Select(static e => e.Target.Name.Value), Main);
        load.AssertRepairs(("PS2106", "/_rels/.rels", 1));
    }

    [TestMethod]
    public void Ps2106_Strict_FailsWithPS2106()
    {
        (OpcBuilder builder, BuilderPart main) = Deck();
        builder.AddPart(new BuilderPart(Slide1, SlideType, SlideXml));
        main.AddRelationship(Odr + "slide", "slides/slide1.xml", id: "rId1");
        main.AddRelationship(Odr + "slide", "slides/slide1.xml", id: "rId1");

        AssertStrictFails(builder, "PS2106");
    }

    // ---- PS2107: relationship target malformed or outside the package ------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Ps2107_TargetOutsideThePackageOrWithAScheme_IsDropped()
    {
        (OpcBuilder builder, BuilderPart main) = Deck();
        builder.AddPart(new BuilderPart(Slide1, SlideType, SlideXml));
        main.AddRelationship(Odr + "slide", "../../../slide1.xml", id: "rId1");
        main.AddRelationship(Odr + "slide", "http://example.com/slide1.xml", id: "rId2");

        using var load = Load.Open(builder);
        PackageRepairResult result = load.Run();

        Assert.AreEqual(0, result.Graph.GetNode(PartName.Parse(Main))!.Outgoing.Count);
        AssertSequence(result.Graph.Links.Select(static l => l.Kind), RelationshipResolution.Invalid, RelationshipResolution.Invalid);
        load.AssertRepairs(("PS2107", Main, 2), ("PS2113", Slide1, 1));
    }

    [TestMethod]
    public void Ps2107_Strict_FailsWithPS2107()
    {
        (OpcBuilder builder, BuilderPart main) = Deck();
        main.AddRelationship(Odr + "slide", "../../../slide1.xml", id: "rId1");

        AssertStrictFails(builder, "PS2107");
    }

    // ---- PS2108: unexpected root element --------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Ps2108_SlideWhoseRootIsALayout_IsKeptAsAnUnknownPart()
    {
        (OpcBuilder builder, BuilderPart main) = Deck();
        builder.AddPart(new BuilderPart(Slide1, SlideType, "<p:sldLayout xmlns:p=\"" + P + "\"/>"));
        main.AddRelationship(Odr + "slide", "slides/slide1.xml", id: "rId1");

        using var load = Load.Open(builder);
        PackageRepairResult result = load.Run();
        Assert.IsTrue(result.TryGetPart(PartName.Parse(Slide1), out DispatchedPart? slide));
        Assert.AreEqual(PartKind.Slide, slide.Kind);

        var context = new PptxReadContext(load.Scope);
        DispatchedPart checkedPart;
        using (PptxPartReader reader = context.OpenPart(slide.Node.Part))
        {
            checkedPart = PackageRepairs.CheckRoot(slide, reader, load.Scope, load.Report);
        }

        Assert.AreEqual(PartKind.Unknown, checkedPart.Kind);
        Assert.IsTrue(checkedPart.IsPreserved);
        Assert.AreSame(slide.Node, checkedPart.Node);
        load.AssertRepairs(("PS2108", Slide1, 1));
        Assert.IsNotNull(load.Sink.Only("PS2108").Location!.Line, "The location of the root element is kept.");
    }

    [TestMethod]
    public void Ps2108_ExpectedRoots_AreAcceptedAndKindsWithoutAFixedRootAcceptAnything()
    {
        Assert.IsTrue(PackageRepairs.IsExpectedRoot(PartKind.Slide, P, "sld"));
        Assert.IsTrue(PackageRepairs.IsExpectedRoot(PartKind.SlideMaster, P, "sldMaster"));
        Assert.IsTrue(PackageRepairs.IsExpectedRoot(PartKind.Theme, A, "theme"));
        Assert.IsTrue(PackageRepairs.IsExpectedRoot(PartKind.TableStyles, A, "tblStyleLst"));
        Assert.IsTrue(PackageRepairs.IsExpectedRoot(PartKind.ModernComments, "http://schemas.microsoft.com/office/powerpoint/2018/8/main", "cmLst"));
        Assert.IsFalse(PackageRepairs.IsExpectedRoot(PartKind.Slide, A, "sld"), "The namespace counts.");
        Assert.IsFalse(PackageRepairs.IsExpectedRoot(PartKind.LegacyComments, "http://schemas.microsoft.com/office/powerpoint/2018/8/main", "cmLst"));
        Assert.IsFalse(PackageRepairs.IsExpectedRoot(PartKind.NotesSlide, null, null), "A part without a root element is not a notes slide.");
        Assert.IsTrue(PackageRepairs.IsExpectedRoot(PartKind.CustomXmlItem, "urn:any", "anything"));
        Assert.IsTrue(PackageRepairs.IsExpectedRoot(PartKind.Unknown, null, null));
    }

    [TestMethod]
    public void Ps2108_MainPartThatIsNotAPresentation_IsFatal()
    {
        (OpcBuilder builder, _) = Deck("<p:sld xmlns:p=\"" + P + "\"/>");

        using var load = Load.Open(builder);
        PackageRepairResult result = load.Run();
        Assert.IsTrue(result.TryGetPart(PartName.Parse(Main), out DispatchedPart? main));

        CorruptDocumentException thrown = Assert.ThrowsExactly<CorruptDocumentException>(() => PackageRepairs.CheckRoot(main, P, "sld", load.Scope, load.Report));
        Assert.AreEqual("PS2108", thrown.Code.Value);
        Assert.AreEqual(0, load.Report!.Build().Repairs.Count, "The failure is not a repair.");
    }

    [TestMethod]
    public void Ps2108_Strict_FailsWithPS2108()
    {
        (OpcBuilder builder, BuilderPart main) = Deck();
        builder.AddPart(new BuilderPart(Slide1, SlideType, SlideXml));
        main.AddRelationship(Odr + "slide", "slides/slide1.xml", id: "rId1");

        CorruptDocumentException thrown = RunStrict(builder, static (load, result) =>
        {
            Assert.IsTrue(result.TryGetPart(PartName.Parse(Slide1), out DispatchedPart? slide));
            _ = PackageRepairs.CheckRoot(slide, A, "theme", load.Scope, load.Report);
        });

        Assert.AreEqual("PS2108", thrown.Code.Value);
    }

    // ---- PS2109: ID list entry repeats a target ---------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Ps2109_SlideListEntryRepeatingATarget_KeepsTheFirstEntry()
    {
        // rId1 and rId2 both lead to slide1; the entry with id 257 repeats it and is dropped; slide2 (rId3) stays.
        (OpcBuilder builder, BuilderPart main) = Deck(
            "<p:presentation xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\" xmlns:r=\"" + R + "\"><p:sldIdLst>"
            + "<p:sldId id=\"256\" r:id=\"rId1\"/><p:sldId id=\"257\" r:id=\"rId2\"/><p:sldId id=\"258\" r:id=\"rId3\"/></p:sldIdLst></p:presentation>");
        builder.AddPart(new BuilderPart(Slide1, SlideType, SlideXml));
        builder.AddPart(new BuilderPart(Slide2, SlideType, SlideXml));
        main.AddRelationship(Odr + "slide", "slides/slide1.xml", id: "rId1");
        main.AddRelationship(Odr + "slide", "slides/slide1.xml", id: "rId2");
        main.AddRelationship(Odr + "slide", "slides/slide2.xml", id: "rId3");

        using var load = Load.Open(builder);
        PackageRepairResult result = load.Run();
        PresentationPartReadResult read = ReadPresentation(load, result);

        AssertSequence(read.Slides.Select(static s => s.Part.Name.Value), Slide1, Slide2);
        load.AssertRepairs(("PS2109", Main, 1));
    }

    [TestMethod]
    public void Ps2109_Strict_FailsWithPS2109()
    {
        (OpcBuilder builder, BuilderPart main) = Deck(
            "<p:presentation xmlns:p=\"" + P + "\" xmlns:r=\"" + R + "\"><p:sldIdLst><p:sldId id=\"256\" r:id=\"rId1\"/><p:sldId id=\"257\" r:id=\"rId1\"/></p:sldIdLst></p:presentation>");
        builder.AddPart(new BuilderPart(Slide1, SlideType, SlideXml));
        main.AddRelationship(Odr + "slide", "slides/slide1.xml", id: "rId1");

        CorruptDocumentException thrown = RunStrict(builder, static (load, result) => ReadPresentation(load, result));

        Assert.AreEqual("PS2109", thrown.Code.Value);
    }

    // ---- PS2113: unreachable part ---------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Ps2113_UnreachablePart_IsNotDispatchedAndIsReportedAsInformation()
    {
        (OpcBuilder builder, _) = Deck();
        builder.AddPart(new BuilderPart("/ppt/orphan.xml", "application/xml", "<x/>"));

        using var load = Load.Open(builder);
        PackageRepairResult result = load.Run();

        AssertSequence(result.Parts.Select(static p => p.Node.Name.Value), Main);
        Assert.IsFalse(result.TryGetPart(PartName.Parse("/ppt/orphan.xml"), out _));
        AssertSequence(result.Graph.UnreachableParts.Select(static p => p.Name.Value), "/ppt/orphan.xml");
        load.AssertRepairs(("PS2113", "/ppt/orphan.xml", 1));
        load.Sink.AssertSeverity("PS2113", DiagnosticSeverity.Info);
        Assert.IsFalse(load.Report!.Build().Repairs[0].StrictFails);
    }

    [TestMethod]
    public void Ps2113_Strict_IsReportedAndTheLoadGoesOn()
    {
        (OpcBuilder builder, _) = Deck();
        builder.AddPart(new BuilderPart("/ppt/orphan.xml", "application/xml", "<x/>"));

        using var load = Load.Open(builder, RepairPolicy.Strict);
        PackageRepairResult result = load.Guard.Run(load.Run);

        Assert.AreEqual(1, result.Parts.Count);
        load.AssertRepairs(("PS2113", "/ppt/orphan.xml", 1));
    }

    // ---- the observer and the report ------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Report_StagesGraphAndDispatchAreTimed()
    {
        (OpcBuilder builder, _) = Deck();

        using var load = Load.Open(builder);
        _ = load.Run();

        AssertSequence(load.Report!.Build().Timings.Select(static t => t.Stage), "graph", "dispatch");
    }

    [TestMethod]
    public void WithoutAReport_RepairsGoToTheReporterOncePerPart()
    {
        (OpcBuilder builder, BuilderPart main) = Deck();
        builder.AddPart(new BuilderPart(Slide1, SlideType, SlideXml));
        builder.AddPart(new BuilderPart("/ppt/slides/sLide1.xml", SlideType, SlideXml) { Registration = OpcContentTypeRegistration.None });
        builder.AddPart(new BuilderPart("/ppt/slides/SLIDE1.xml", SlideType, SlideXml) { Registration = OpcContentTypeRegistration.None });
        main.AddRelationship(Odr + "slide", "slides/slide1.xml", id: "rId1");

        using var load = Load.Open(builder, withReport: false);
        _ = load.Run();

        load.Sink.AssertCount("PS2105", 1);
        load.Sink.AssertPart("PS2105", Slide1);
    }

    [TestMethod]
    public void Observer_CallersSuppressionAndMinimumSeverity_StillHideThePackageCodesButNotTheRepairs()
    {
        // The caller suppresses PS0630 and asks for warnings and above; the observer still sees PS0630, and PS2106 (a warning) reaches the caller.
        (OpcBuilder builder, BuilderPart main) = Deck();
        builder.AddPart(new BuilderPart(Slide1, SlideType, SlideXml));
        main.AddRelationship(Odr + "slide", "slides/slide1.xml", id: "rId1");
        main.AddRelationship(Odr + "slide", "slides/slide1.xml", id: "rId1");
        builder.AddPart(new BuilderPart("/ppt/orphan.xml", "application/xml", "<x/>"));

        using var load = Load.Open(
            builder,
            diagnostics: sink => DiagnosticsOptions.Default with
            {
                Sink = sink,
                MinimumSeverity = DiagnosticSeverity.Warning,
                Suppressed = new HashSet<DiagnosticCode> { PackageRepairObserver.DuplicateRelationshipIdCode },
            });
        _ = load.Run();

        load.Sink.AssertNone("PS0630");
        load.Sink.AssertCount("PS2106", 1);
        load.Sink.AssertNone("PS2113");
        load.AssertRepairs(("PS2113", "/ppt/orphan.xml", 1), ("PS2106", Main, 1));
    }

    [TestMethod]
    public void Observer_CallersSeverityOverride_IsAppliedToWhatItPassesOn()
    {
        (OpcBuilder builder, BuilderPart main) = Deck();
        builder.AddPart(new BuilderPart(Slide1, SlideType, SlideXml));
        main.AddRelationship(Odr + "slide", "slides/slide1.xml", id: "rId1");
        main.AddRelationship(Odr + "slide", "slides/slide1.xml", id: "rId1");

        using var load = Load.Open(
            builder,
            diagnostics: sink => DiagnosticsOptions.Default with
            {
                Sink = sink,
                SeverityOverrides = new Dictionary<DiagnosticCode, DiagnosticSeverity> { [PackageRepairObserver.DuplicateRelationshipIdCode] = DiagnosticSeverity.Info },
            });
        _ = load.Run();

        load.Sink.AssertSeverity("PS0630", DiagnosticSeverity.Info);
        load.AssertRepairs(("PS2106", Main, 1));
    }

    [TestMethod]
    public void Observer_WithANullSink_StillSeesThePackageRepairs()
    {
        (OpcBuilder builder, BuilderPart main) = Deck();
        builder.AddPart(new BuilderPart(Slide1, SlideType, SlideXml));
        main.AddRelationship(Odr + "slide", "slides/slide1.xml", id: "rId1");
        main.AddRelationship(Odr + "slide", "slides/slide1.xml", id: "rId1");

        using var load = Load.Open(builder, diagnostics: static _ => DiagnosticsOptions.Default);
        _ = load.Run();

        load.AssertRepairs(("PS2106", Main, 1));
    }

    [TestMethod]
    public void Arguments_Null_Throw()
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        Assert.ThrowsExactly<ArgumentNullException>(() => PackageRepairs.Run(null!, scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => PackageRepairObserver.Observe(null!, out _));
        Assert.ThrowsExactly<ArgumentNullException>(() => PackageRepairs.CheckRoot(null!, P, "sld", scope));
    }

    // ---- helpers ------------------------------------------------------------------------------------------------------------------------------------------------

    private static (OpcBuilder Builder, BuilderPart Main) Deck(string presentationXml = PresentationXml)
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(Odr + "officeDocument", "ppt/presentation.xml");
        var main = new BuilderPart(Main, MainType, presentationXml);
        builder.AddPart(main);
        return (builder, main);
    }

    private static PresentationPartReadResult ReadPresentation(Load load, PackageRepairResult result)
    {
        var context = new PptxReadContext(load.Scope);
        Assert.IsTrue(result.TryGetPart(PartName.Parse(Main), out DispatchedPart? main));
        using PptxPartReader reader = context.OpenPart(main.Node.Part);
        return new PresentationPartReader(context, new Presentation(), main.Node, load.Report).Read(reader);
    }

    private static void AssertStrictFails(OpcBuilder builder, string code)
    {
        CorruptDocumentException thrown = RunStrict(builder, static (_, _) => { });
        Assert.AreEqual(code, thrown.Code.Value);
    }

    // Opens and repairs the package under the strict policy, then runs the rest of a load; the policy must fail the load.
    private static CorruptDocumentException RunStrict(OpcBuilder builder, Action<Load, PackageRepairResult> rest)
    {
        using var source = new MemoryStream(builder.Build());
        DiagnosticsOptions options = PackageRepairObserver.Observe(DiagnosticsOptions.Default with { Sink = new RecordingDiagnosticsSink() }, out PackageRepairObserver observer);
        var guard = RepairingDiagnosticsSink.Create(new LoadOptions { Repair = RepairPolicy.Strict, Diagnostics = options });
        using var scope = new OperationScope(ResourceLimits.Server, guard.Reporter);
        var report = new LoadReportBuilder(new RepairLog(scope.Diagnostics));
        return Assert.ThrowsExactly<CorruptDocumentException>(() => guard.Run(() =>
        {
            using var package = OpcPackage.Open(source, PackageReadOptions.Default, scope);
            using var load = new Load(scope, package, report, observer, guard, new RecordingDiagnosticsSink(), owned: false);
            rest(load, load.Run());
            return 0;
        }));
    }

    private static void AssertSequence<T>(IEnumerable<T> actual, params T[] expected)
    {
        T[] items = [.. actual];
        CollectionAssert.AreEqual(expected, items, "Expected [" + string.Join(", ", expected) + "] but was [" + string.Join(", ", items) + "].");
    }

    // One load of a crafted package: the observer in front of the caller's sink, the repairing sink of the policy, the scope, the package and the report.
    private sealed class Load : IDisposable
    {
        private readonly bool _owned;
        private readonly PackageRepairObserver _observer;

        public Load(OperationScope scope, OpcPackage package, LoadReportBuilder? report, PackageRepairObserver observer, RepairingDiagnosticsSink guard, RecordingDiagnosticsSink sink, bool owned)
        {
            Scope = scope;
            Package = package;
            Report = report;
            _observer = observer;
            Guard = guard;
            Sink = sink;
            _owned = owned;
        }

        public OperationScope Scope { get; }

        public OpcPackage Package { get; }

        public LoadReportBuilder? Report { get; }

        public RepairingDiagnosticsSink Guard { get; }

        public RecordingDiagnosticsSink Sink { get; }

        public static Load Open(
            OpcBuilder builder,
            RepairPolicy policy = RepairPolicy.Repair,
            bool withReport = true,
            Func<IDiagnosticsSink, DiagnosticsOptions>? diagnostics = null)
        {
            var sink = new RecordingDiagnosticsSink();
            DiagnosticsOptions callers = diagnostics is null ? DiagnosticsOptions.Default with { Sink = sink } : diagnostics(sink);
            DiagnosticsOptions options = PackageRepairObserver.Observe(callers, out PackageRepairObserver observer);
            var guard = RepairingDiagnosticsSink.Create(new LoadOptions { Repair = policy, Diagnostics = options });
            var scope = new OperationScope(ResourceLimits.Server, guard.Reporter);
            var source = new MemoryStream(builder.Build());
            var package = OpcPackage.Open(source, PackageReadOptions.Default, scope);
            scope.Register(source);
            LoadReportBuilder? report = withReport ? new LoadReportBuilder(new RepairLog(scope.Diagnostics)) : null;
            return new Load(scope, package, report, observer, guard, sink, owned: true);
        }

        public PackageRepairResult Run()
        {
            return PackageRepairs.Run(Package, Scope, Report, _observer);
        }

        // The repairs of the report, in order: code, part and occurrences.
        public void AssertRepairs(params (string Code, string Part, int Occurrences)[] expected)
        {
            LoadRepair[] repairs = [.. Report!.Build().Repairs];
            AssertSequence(repairs.Select(static r => (r.Code.Value, r.PartName, r.Occurrences)), expected);
        }

        public void Dispose()
        {
            if (_owned)
            {
                Package.Dispose();
                Scope.Dispose();
            }
        }
    }
}
