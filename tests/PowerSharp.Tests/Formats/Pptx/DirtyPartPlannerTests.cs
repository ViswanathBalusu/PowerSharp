// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using PowerSharp.Formats.Pptx;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Tests.Model;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;
using OpcBuilder = PowerSharp.Testing.Builders.OpcBuilder;
using OpcContentTypeRegistration = PowerSharp.Testing.Builders.OpcContentTypeRegistration;
using OpcTargetMode = PowerSharp.Testing.Builders.OpcTargetMode;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>
/// Tests of the dirty-part planner, the source part tracker and the verbatim copier (T21.02.06; spec 21 section 6.6, FR-PPTX-067, FR-PPTX-068). The source
/// packages are built with the independent <see cref="OpcBuilder"/> and read through the part graph; the expected decisions are worked out by hand from the
/// conditions of section 6.6 for each edit.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPTX-067")]
[Requirement("FR-PPTX-068")]
public sealed class DirtyPartPlannerTests
{
    private const string Odr = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
    private const string Pml = "application/vnd.openxmlformats-officedocument.presentationml.";
    private const string Main = "/ppt/presentation.xml";
    private const string Master = "/ppt/slideMasters/slideMaster1.xml";
    private const string Layout = "/ppt/slideLayouts/slideLayout1.xml";
    private const string Slide1 = "/ppt/slides/slide1.xml";
    private const string Slide2 = "/ppt/slides/slide2.xml";
    private const string Image = "/ppt/media/image1.png";
    private const string Theme = "/ppt/theme/theme1.xml";
    private const string Core = "/docProps/core.xml";
    private const string Xml = "<x/>";

    // ---- unchanged ------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Plan_UnchangedDeck_CopiesEveryEntryFromItsSourceItem()
    {
        using Run run = new(Deck());
        DirtyPartPlan plan = run.PlanUnchanged();

        Assert.AreEqual(EntryDecision.Verbatim("[Content_Types].xml"), plan.ContentTypes);
        Assert.AreEqual(EntryDecision.Verbatim("_rels/.rels"), plan.PackageRelationships);
        Assert.AreEqual(8, plan.Parts.Length);
        foreach (PartDecision decision in plan.Parts)
        {
            Assert.AreEqual(decision.Part.Name.Value[1..], decision.Content.SourceItemName, decision.Part.Name.Value);
            Assert.IsTrue(decision.Content.IsVerbatim, decision.Part.Name.Value);
        }

        // Parts with relationships copy their relationships part; the image, the theme and core properties have none.
        Assert.AreEqual(EntryDecision.Verbatim("ppt/slides/_rels/slide2.xml.rels"), Decision(plan, Slide2).Relationships);
        Assert.AreEqual(EntryDecision.Verbatim("ppt/_rels/presentation.xml.rels"), Decision(plan, Main).Relationships);
        Assert.IsNull(Decision(plan, Image).Relationships);
        Assert.IsNull(Decision(plan, Theme).Relationships);
    }

    // ---- single-slide edits -----------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Plan_PropertyOfOneSlideChanged_RewritesThatSlideOnly()
    {
        using Run run = new(Deck());
        (_, _, TestNode slide2) = run.AttachModel();

        slide2.Value = 5;
        DirtyPartPlan plan = run.PlanUnchanged();

        Assert.AreEqual(RewriteReason.ModelChanged, Decision(plan, Slide2).Content.Reason);
        Assert.AreEqual(RewriteReason.PartRewritten, Decision(plan, Slide2).Relationships!.Value.Reason);
        Assert.IsTrue(Decision(plan, Slide1).Content.IsVerbatim);
        Assert.IsTrue(Decision(plan, Main).Content.IsVerbatim, "A property of a slide is not presentation-level content.");
        Assert.IsTrue(plan.ContentTypes.IsVerbatim);
        Assert.IsTrue(plan.PackageRelationships.IsVerbatim);
        CollectionAssert.AreEqual(new[] { PartName.Parse(Slide2) }, run.Tracker.DirtyParts.ToArray());
    }

    [TestMethod]
    public void Plan_NodeUnderASlideChanged_RewritesTheSlideOfItsNearestRegisteredAncestor()
    {
        using Run run = new(Deck());
        var shape = new TestNode("shape");
        _ = run.AttachModel((slide1, _) => slide1.Children.Add(shape));

        shape.Value = 3;

        CollectionAssert.AreEqual(new[] { PartName.Parse(Slide1) }, run.Tracker.DirtyParts.ToArray());
        Assert.IsTrue(run.Tracker.TryGetSourcePart(shape, out PartName part));
        Assert.AreEqual(PartName.Parse(Slide1), part);
    }

    [TestMethod]
    public void Plan_NodeMovedToAnotherSlide_BelongsToTheNewSlide()
    {
        using Run run = new(Deck());
        var shape = new TestNode("shape");
        (_, TestNode slide1, TestNode slide2) = run.AttachModel((first, _) => first.Children.Add(shape));

        slide1.Children.Remove(shape);
        slide2.Children.Add(shape);

        Assert.IsTrue(run.Tracker.TryGetSourcePart(shape, out PartName part));
        Assert.AreEqual(PartName.Parse(Slide2), part);
        CollectionAssert.AreEqual(new[] { PartName.Parse(Slide1), PartName.Parse(Slide2) }, run.Tracker.DirtyParts.ToArray());
    }

    [TestMethod]
    public void Plan_PresentationLevelPropertyChanged_RewritesTheMainPartOnly()
    {
        using Run run = new(Deck());
        (Presentation presentation, _, _) = run.AttachModel();

        presentation.FirstSlideNumber = 7;
        DirtyPartPlan plan = run.PlanUnchanged();

        Assert.AreEqual(RewriteReason.ModelChanged, Decision(plan, Main).Content.Reason);
        Assert.AreEqual(RewriteReason.PartRewritten, Decision(plan, Main).Relationships!.Value.Reason);
        Assert.AreEqual(1, plan.Parts.Count(static d => !d.Content.IsVerbatim));
        Assert.IsTrue(plan.ContentTypes.IsVerbatim);
    }

    [TestMethod]
    public void Plan_SubtreeEditedWhileDetachedThenInsertedAgain_RewritesItsPart()
    {
        // Edits of a detached subtree are not reported, so the removal itself marks the parts registered inside it.
        using Run run = new(Deck());
        var group = new TestNode("group");
        (_, TestNode slide1, _) = run.AttachModel((first, _) =>
        {
            first.Children.Add(group);
            run.Tracker.Register(group, PartName.Parse(Image));
        });

        slide1.Children.Remove(group);
        group.Value = 9;
        slide1.Children.Add(group);

        CollectionAssert.AreEqual(new[] { PartName.Parse(Image), PartName.Parse(Slide1) }, run.Tracker.DirtyParts.ToArray());
    }

    [TestMethod]
    public void Attach_ThenDispose_StopsMarkingParts()
    {
        using Run run = new(Deck());
        (_, _, TestNode slide2) = run.AttachModel();
        run.Tracker.Dispose();

        slide2.Value = 1;

        Assert.AreEqual(0, run.Tracker.DirtyParts.Length);
    }

    [TestMethod]
    public void Change_BeforeTheMainPartIsRegistered_MakesEveryPartDirty()
    {
        var tracker = new SourcePartTracker();
        tracker.RegisterPart(new SourcePart(PartName.Parse(Slide1), Pml + "slide+xml", []) { CanCopy = true });
        var presentation = new Presentation();
        var pages = new TestNodeCollection(presentation);
        tracker.Attach(presentation);

        pages.Add(new TestNode("page"));

        Assert.IsTrue(tracker.IsEverythingDirty);
        Assert.IsTrue(tracker.IsDirty(PartName.Parse(Slide1)));
        tracker.Dispose();
    }

    [TestMethod]
    public void MarkDirty_UnregisteredPart_IsIgnored()
    {
        using Run run = new(Deck());

        run.Tracker.MarkDirty(PartName.Parse("/ppt/slides/slide9.xml"));
        run.Tracker.MarkDirty(PartName.Parse(Theme));

        CollectionAssert.AreEqual(new[] { PartName.Parse(Theme) }, run.Tracker.DirtyParts.ToArray());
        Assert.AreEqual(RewriteReason.ModelChanged, Decision(run.PlanUnchanged(), Theme).Content.Reason);
    }

    // ---- slide-list changes --------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Plan_SlideRemovedFromTheList_RewritesMainPartAndContentTypesButNotTheOtherSlides()
    {
        using Run run = new(Deck());
        (_, _, TestNode slide2) = run.AttachModel();

        run.Slides.Remove(slide2);
        List<PlannedPart> parts = run.UnchangedParts();
        parts.RemoveAll(static p => p.Name == PartName.Parse(Slide2));
        Replace(parts, Main, static p => p with { Relationships = [.. p.Relationships.Where(static r => r.Id != "rId3")] });
        DirtyPartPlan plan = run.Plan(parts);

        Assert.AreEqual(RewriteReason.ModelChanged, Decision(plan, Main).Content.Reason);
        Assert.AreEqual(RewriteReason.DependsOnRenamedPart, plan.ContentTypes.Reason, "The set of parts changed.");
        Assert.IsTrue(plan.PackageRelationships.IsVerbatim, "No package-level part changed.");
        Assert.IsTrue(Decision(plan, Slide1).Content.IsVerbatim);
        Assert.IsTrue(Decision(plan, Image).Content.IsVerbatim);
        Assert.IsFalse(plan.TryGetPart(PartName.Parse(Slide2), out _));
    }

    [TestMethod]
    public void Plan_SlidesReordered_RewritesTheMainPartOnly()
    {
        using Run run = new(Deck());
        _ = run.AttachModel();

        run.Slides.Move(0, 1);
        DirtyPartPlan plan = run.PlanUnchanged();

        Assert.AreEqual(RewriteReason.ModelChanged, Decision(plan, Main).Content.Reason);
        Assert.AreEqual(1, plan.Parts.Count(static d => !d.Content.IsVerbatim));
    }

    [TestMethod]
    public void Plan_RelationshipDroppedWithoutAModelChange_RewritesThePartAndItsRelationships()
    {
        using Run run = new(Deck());
        List<PlannedPart> parts = run.UnchangedParts();
        Replace(parts, Slide2, static p => p with { Relationships = [p.Relationships[0]] });

        DirtyPartPlan plan = run.Plan(parts);

        Assert.AreEqual(RewriteReason.RelationshipsChanged, Decision(plan, Slide2).Content.Reason);
        Assert.AreEqual(RewriteReason.PartRewritten, Decision(plan, Slide2).Relationships!.Value.Reason);
    }

    [TestMethod]
    public void Plan_RelationshipAdded_RewritesThePart()
    {
        using Run run = new(Deck());
        List<PlannedPart> parts = run.UnchangedParts();
        Replace(parts, Slide1, static p => p with { Relationships = p.Relationships.Add(new Relationship("rId3", Odr + "image", "../media/image1.png", TargetMode.Internal) { ResolvedTarget = PartName.Parse(Image) }) });

        Assert.AreEqual(RewriteReason.RelationshipsChanged, Decision(run.Plan(parts), Slide1).Content.Reason);
    }

    [TestMethod]
    public void Plan_ExternalTargetChanged_RewritesThePart()
    {
        using Run run = new(Deck());
        List<PlannedPart> parts = run.UnchangedParts();
        Replace(parts, Slide2, static p => p with { Relationships = [p.Relationships[0], p.Relationships[1] with { Target = "https://example.org/other" }] });

        Assert.AreEqual(RewriteReason.RelationshipsChanged, Decision(run.Plan(parts), Slide2).Content.Reason);
    }

    // ---- renamed targets ----------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Plan_SlideRenamed_CopiesItUnderItsNewNameAndRewritesWhatNamesIt()
    {
        // Normalize-style rename of slide2 to slide5: the slide itself and its relationships part are unchanged and stay in their folder, so both are
        // copied from their old items; the presentation's relationship now names another part; the content types list the new name.
        using Run run = new(Deck());
        var renamed = PartName.Parse("/ppt/slides/slide5.xml");
        List<PlannedPart> parts = run.UnchangedParts();
        Replace(parts, Slide2, p => p with { Name = renamed });
        Replace(parts, Main, p => p with { Relationships = [.. p.Relationships.Select(r => r.Id == "rId3" ? r with { ResolvedTarget = renamed } : r)] });

        DirtyPartPlan plan = run.Plan(parts);

        Assert.IsTrue(plan.TryGetPart(renamed, out PartDecision? slide));
        Assert.AreEqual(EntryDecision.Verbatim("ppt/slides/slide2.xml"), slide!.Content);
        Assert.AreEqual(EntryDecision.Verbatim("ppt/slides/_rels/slide2.xml.rels"), slide.Relationships);
        Assert.AreEqual(RewriteReason.RelationshipTargetRenamed, Decision(plan, Main).Content.Reason);
        Assert.AreEqual(RewriteReason.DependsOnRenamedPart, plan.ContentTypes.Reason);
        Assert.IsTrue(plan.PackageRelationships.IsVerbatim);
    }

    [TestMethod]
    public void Plan_PartMovedToAnotherFolder_CopiesThePartButRewritesItsRelationships()
    {
        using Run run = new(Deck());
        var moved = PartName.Parse("/ppt/extra/slide2.xml");
        List<PlannedPart> parts = run.UnchangedParts();
        Replace(parts, Slide2, p => p with { Name = moved });

        DirtyPartPlan plan = run.Plan(parts);

        Assert.IsTrue(plan.TryGetPart(moved, out PartDecision? slide));
        Assert.IsTrue(slide!.Content.IsVerbatim);
        Assert.AreEqual(RewriteReason.FolderChanged, slide.Relationships!.Value.Reason);
    }

    [TestMethod]
    public void Plan_ContentNamesARenamedPart_RewritesIt()
    {
        using Run run = new(Deck());
        var renamed = PartName.Parse("/ppt/media/image7.png");
        List<PlannedPart> parts = run.UnchangedParts();
        Replace(parts, Image, p => p with { Name = renamed });
        Replace(parts, Slide1, p => p with { Relationships = [.. p.Relationships.Select(r => r.ResolvedTarget == PartName.Parse(Image) ? r with { ResolvedTarget = renamed } : r)] });
        Replace(parts, Theme, static p => p with { NameDependencies = [PartName.Parse(Image)] });
        Replace(parts, Core, static p => p with { NameDependencies = [PartName.Parse(Slide1)] });

        DirtyPartPlan plan = run.Plan(parts);

        Assert.AreEqual(RewriteReason.DependsOnRenamedPart, Decision(plan, Theme).Content.Reason);
        Assert.IsTrue(Decision(plan, Core).Content.IsVerbatim, "Its dependency kept its name.");
        Assert.AreEqual(RewriteReason.RelationshipTargetRenamed, Decision(plan, Slide1).Content.Reason);
    }

    [TestMethod]
    public void Plan_PackageLevelPartRenamed_RewritesThePackageRelationships()
    {
        using Run run = new(Deck());
        var renamed = PartName.Parse("/docProps/core2.xml");
        List<PlannedPart> parts = run.UnchangedParts();
        Replace(parts, Core, p => p with { Name = renamed });
        ImmutableArray<Relationship> package = [.. run.Tracker.PackageRelationships.Select(r => r.ResolvedTarget == PartName.Parse(Core) ? r with { ResolvedTarget = renamed } : r)];

        DirtyPartPlan plan = DirtyPartPlanner.Plan(run.Tracker, parts, package);

        Assert.AreEqual(RewriteReason.RelationshipTargetRenamed, plan.PackageRelationships.Reason);
    }

    // ---- conformance and variant changes ----------------------------------------------------------------------------------------------

    [TestMethod]
    public void Plan_SavedAsStrict_RewritesXmlPartsAndRelationshipsButCopiesBinaryParts()
    {
        using Run run = new(Deck());
        DirtyPartPlan plan = run.Plan(run.UnchangedParts(), new DirtyPartPlanOptions(OoxmlConformance.Strict));

        foreach (PartDecision decision in plan.Parts.Where(static d => d.Part.Name != PartName.Parse(Image)))
        {
            Assert.AreEqual(RewriteReason.ConformanceChanged, decision.Content.Reason, decision.Part.Name.Value);
        }

        Assert.AreEqual(EntryDecision.Verbatim("ppt/media/image1.png"), Decision(plan, Image).Content);
        Assert.AreEqual(RewriteReason.ConformanceChanged, plan.PackageRelationships.Reason);
        Assert.IsTrue(plan.ContentTypes.IsVerbatim, "The parts and their content types are the same.");
    }

    [TestMethod]
    public void Plan_SavedAsFirstEdition_RewritesXmlPartsAndKeepsTheRelationshipTypes()
    {
        using Run run = new(Deck());
        DirtyPartPlan plan = run.Plan(run.UnchangedParts(), new DirtyPartPlanOptions(OoxmlConformance.Ecma376First));

        Assert.AreEqual(RewriteReason.ConformanceChanged, Decision(plan, Slide1).Content.Reason);
        Assert.IsTrue(Decision(plan, Image).Content.IsVerbatim);
        Assert.IsTrue(plan.PackageRelationships.IsVerbatim, "Transitional and the first edition write the same relationship types.");
    }

    [TestMethod]
    public void Plan_StrictSourceSavedAsLoadedOrAsStrict_ChangesNothing()
    {
        using Run run = new(Deck(), OoxmlConformance.Strict);

        Assert.IsTrue(run.Plan(run.UnchangedParts(), new DirtyPartPlanOptions(OoxmlConformance.AsLoaded)).Parts.All(static d => d.Content.IsVerbatim));
        Assert.IsTrue(run.Plan(run.UnchangedParts(), new DirtyPartPlanOptions(OoxmlConformance.Strict)).Parts.All(static d => d.Content.IsVerbatim));
        Assert.AreEqual(RewriteReason.ConformanceChanged, run.Plan(run.UnchangedParts(), new DirtyPartPlanOptions(OoxmlConformance.Transitional)).PackageRelationships.Reason);
    }

    [TestMethod]
    public void Plan_VariantChanged_RewritesTheMainPartAndTheContentTypes()
    {
        using Run run = new(Deck());
        List<PlannedPart> parts = run.UnchangedParts();
        Replace(parts, Main, static p => p with { ContentType = Pml + "template.main+xml" });

        DirtyPartPlan plan = run.Plan(parts);

        Assert.AreEqual(RewriteReason.ContentTypeChanged, Decision(plan, Main).Content.Reason);
        Assert.AreEqual(RewriteReason.ContentTypeChanged, plan.ContentTypes.Reason);
        Assert.IsTrue(Decision(plan, Slide1).Content.IsVerbatim);
    }

    [TestMethod]
    public void Plan_ContentTypeWithOtherCaseAndSpacing_IsTheSameMediaType()
    {
        using Run run = new(Deck());
        List<PlannedPart> parts = run.UnchangedParts();
        Replace(parts, Image, static p => p with { ContentType = "IMAGE/PNG" });

        Assert.IsTrue(Decision(run.Plan(parts), Image).Content.IsVerbatim);
    }

    // ---- ForceRewrite, new parts and sources that cannot be copied ------------------------------------------------------------------

    [TestMethod]
    public void Plan_ForceRewrite_RewritesEveryEntry()
    {
        using Run run = new(Deck());
        DirtyPartPlan plan = run.Plan(run.UnchangedParts(), new DirtyPartPlanOptions(ForceRewrite: true));

        Assert.AreEqual(RewriteReason.ForceRewrite, plan.ContentTypes.Reason);
        Assert.AreEqual(RewriteReason.ForceRewrite, plan.PackageRelationships.Reason);
        foreach (PartDecision decision in plan.Parts)
        {
            Assert.AreEqual(RewriteReason.ForceRewrite, decision.Content.Reason, decision.Part.Name.Value);
            if (decision.Relationships is { } relationships)
            {
                Assert.AreEqual(RewriteReason.PartRewritten, relationships.Reason);
            }
        }
    }

    [TestMethod]
    public void Plan_WithoutSource_WritesEverythingAsNew()
    {
        using Run run = new(Deck());
        DirtyPartPlan plan = DirtyPartPlanner.Plan(null, run.UnchangedParts(), run.Tracker.PackageRelationships);

        Assert.AreEqual(RewriteReason.NewPart, plan.ContentTypes.Reason);
        Assert.AreEqual(RewriteReason.NewPart, plan.PackageRelationships.Reason);
        Assert.IsTrue(plan.Parts.All(static d => d.Content.Reason == RewriteReason.NewPart));
        Assert.AreEqual(RewriteReason.NewPart, Decision(plan, Main).Relationships!.Value.Reason);
    }

    [TestMethod]
    public void Plan_NewSlideAdded_IsNewAndRewritesTheContentTypes()
    {
        using Run run = new(Deck());
        List<PlannedPart> parts = run.UnchangedParts();
        parts.Add(new PlannedPart(PartName.Parse("/ppt/slides/slide3.xml"), Pml + "slide+xml", []));

        DirtyPartPlan plan = run.Plan(parts);

        Assert.AreEqual(RewriteReason.NewPart, Decision(plan, "/ppt/slides/slide3.xml").Content.Reason);
        Assert.AreEqual(RewriteReason.DependsOnRenamedPart, plan.ContentTypes.Reason);
        Assert.IsTrue(Decision(plan, Slide1).Content.IsVerbatim);
    }

    [TestMethod]
    public void Plan_SourcePartWithoutACopyableEntry_IsRewritten()
    {
        var tracker = new SourcePartTracker();
        var main = PartName.Parse(Main);
        tracker.RegisterPart(new SourcePart(main, Pml + "presentation.main+xml", []) { CanCopy = false });
        tracker.RegisterMainPart(main);
        tracker.RegisterPackageRelationships([], canCopy: false);
        tracker.RegisterContentTypes(canCopy: false);

        DirtyPartPlan plan = DirtyPartPlanner.Plan(tracker, [new PlannedPart(main, Pml + "presentation.main+xml", []) { Source = main }], []);

        Assert.AreEqual(RewriteReason.NoSourceEntry, plan.Parts[0].Content.Reason);
        Assert.AreEqual(RewriteReason.NoSourceEntry, plan.ContentTypes.Reason);
        Assert.AreEqual(RewriteReason.NoSourceEntry, plan.PackageRelationships.Reason);
    }

    [TestMethod]
    public void Plan_UnreachablePartInSource_RewritesTheContentTypes()
    {
        OpcBuilder builder = Deck();
        builder.AddPart(new BuilderPart("/ppt/orphan.xml", "application/xml", Xml));
        using Run run = new(builder);

        DirtyPartPlan plan = run.PlanUnchanged();

        Assert.AreEqual(RewriteReason.DependsOnRenamedPart, plan.ContentTypes.Reason, "The orphan is not written, so the set of parts changes.");
        Assert.IsTrue(plan.Parts.All(static d => d.Content.IsVerbatim));
    }

    [TestMethod]
    public void Plan_DerivedContentChanged_RewritesThePart()
    {
        using Run run = new(Deck());
        List<PlannedPart> parts = run.UnchangedParts();
        Replace(parts, Core, static p => p with { ContentChanged = true });

        Assert.AreEqual(RewriteReason.DerivedContentChanged, Decision(run.Plan(parts), Core).Content.Reason);
    }

    [TestMethod]
    public void Plan_InvalidParts_Throw()
    {
        using Run run = new(Deck());
        List<PlannedPart> twice = run.UnchangedParts();
        twice.Add(twice[0]);
        List<PlannedPart> twoFromOne = run.UnchangedParts();
        twoFromOne.Add(new PlannedPart(PartName.Parse("/ppt/copy.xml"), "application/xml", []) { Source = PartName.Parse(Theme) });

        Assert.ThrowsExactly<ArgumentException>(() => run.Plan(twice));
        Assert.ThrowsExactly<ArgumentException>(() => run.Plan(twoFromOne));
        Assert.ThrowsExactly<ArgumentException>(() => DirtyPartPlanner.Plan(run.Tracker, [], default));
        Assert.ThrowsExactly<ArgumentException>(() => run.Tracker.Register(new TestNode("x"), PartName.Parse("/ppt/unknown.xml")));
    }

    [TestMethod]
    public void IsXmlContentType_RecognisesXmlSubtypes()
    {
        Assert.IsTrue(DirtyPartPlanner.IsXmlContentType(Pml + "slide+xml"));
        Assert.IsTrue(DirtyPartPlanner.IsXmlContentType("application/xml"));
        Assert.IsTrue(DirtyPartPlanner.IsXmlContentType("TEXT/XML"));
        Assert.IsFalse(DirtyPartPlanner.IsXmlContentType("image/png"));
        Assert.IsFalse(DirtyPartPlanner.IsXmlContentType("application/vnd.ms-office.vbaProject"));
        Assert.IsFalse(DirtyPartPlanner.IsXmlContentType("not a type"));
    }

    // ---- entry order and the copier ------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void GetDecision_EveryEntryOfTheOrder_HasADecision()
    {
        using Run run = new(Deck());
        (_, _, TestNode slide2) = run.AttachModel();
        slide2.Value = 1;
        DirtyPartPlan plan = run.PlanUnchanged();
        ImmutableArray<ZipEntryPlan> order = Order(plan, run.Tracker);

        Assert.AreEqual(2 + 8 + 5, order.Length, "Content types, package relationships, eight parts and five relationships parts.");
        Assert.IsTrue(order.All(e => plan.GetDecision(e).IsVerbatim != (e.Part == PartName.Parse(Slide2))));
    }

    [TestMethod]
    public void TryCopy_RewrittenEntry_ReturnsFalseWithoutOpeningTheSource()
    {
        using Run run = new(Deck());
        DirtyPartPlan plan = run.Plan(run.UnchangedParts(), new DirtyPartPlanOptions(ForceRewrite: true));
        var source = new RecordingSource();
        using var output = new MemoryStream();
        using var zip = new DeterministicZipWriter(output, ZipWriteOptions.Default, run.Scope);

        foreach (ZipEntryPlan entry in Order(plan, run.Tracker))
        {
            Assert.IsFalse(VerbatimCopier.TryCopy(zip, source, plan, entry));
        }

        Assert.AreEqual(0, source.Opened.Count);
        Assert.AreEqual(0, zip.EntryCount);
    }

    [TestMethod]
    public void TryCopy_VerbatimEntry_OpensTheSourceItemOfThePlan()
    {
        // A renamed slide is opened under its source item; the raw entry would be written under the new item name.
        using Run run = new(Deck());
        var renamed = PartName.Parse("/ppt/slides/slide5.xml");
        List<PlannedPart> parts = run.UnchangedParts();
        Replace(parts, Slide2, p => p with { Name = renamed });
        DirtyPartPlan plan = run.Plan(parts);
        var source = new RecordingSource();
        using var output = new MemoryStream();
        using var zip = new DeterministicZipWriter(output, ZipWriteOptions.Default, run.Scope);

        Assert.ThrowsExactly<NotSupportedException>(() => VerbatimCopier.TryCopy(zip, source, plan, new ZipEntryPlan("ppt/slides/slide5.xml", ZipEntryKind.Part, renamed)));

        Assert.AreEqual(1, source.Opened.Count);
        Assert.AreEqual("ppt/slides/slide2.xml", source.Opened[0]);
        Assert.AreEqual(0, zip.EntryCount);
    }

    // ---- fixtures -----------------------------------------------------------------------------------------------------------------------

    // presentation -> master (rId1), slide1 (rId2), slide2 (rId3), theme (rId4); master -> layout, theme; layout -> master;
    // slide1 -> layout, image; slide2 -> layout, external hyperlink. Package: core properties, then the presentation.
    private static OpcBuilder Deck()
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship("http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties", "docProps/core.xml");
        builder.AddPackageRelationship(Odr + "officeDocument", "ppt/presentation.xml");
        builder.AddPart(new BuilderPart(Main, Pml + "presentation.main+xml", Xml)
            .AddRelationship(Odr + "slideMaster", "slideMasters/slideMaster1.xml")
            .AddRelationship(Odr + "slide", "slides/slide1.xml")
            .AddRelationship(Odr + "slide", "slides/slide2.xml")
            .AddRelationship(Odr + "theme", "theme/theme1.xml"));
        builder.AddPart(new BuilderPart(Master, Pml + "slideMaster+xml", Xml)
            .AddRelationship(Odr + "slideLayout", "../slideLayouts/slideLayout1.xml")
            .AddRelationship(Odr + "theme", "../theme/theme1.xml"));
        builder.AddPart(new BuilderPart(Layout, Pml + "slideLayout+xml", Xml).AddRelationship(Odr + "slideMaster", "../slideMasters/slideMaster1.xml"));
        builder.AddPart(new BuilderPart(Slide1, Pml + "slide+xml", Xml)
            .AddRelationship(Odr + "slideLayout", "../slideLayouts/slideLayout1.xml")
            .AddRelationship(Odr + "image", "../media/image1.png"));
        builder.AddPart(new BuilderPart(Slide2, Pml + "slide+xml", Xml)
            .AddRelationship(Odr + "slideLayout", "../slideLayouts/slideLayout1.xml")
            .AddRelationship(Odr + "hyperlink", "https://example.org/", OpcTargetMode.External));
        builder.AddPart(new BuilderPart(Image, "image/png", [0x89, 0x50, 0x4E, 0x47]) { Registration = OpcContentTypeRegistration.Default });
        builder.AddPart(new BuilderPart(Theme, "application/vnd.openxmlformats-officedocument.theme+xml", Xml));
        builder.AddPart(new BuilderPart(Core, "application/vnd.openxmlformats-package.core-properties+xml", Xml));
        return builder;
    }

    private static PartDecision Decision(DirtyPartPlan plan, string name)
    {
        Assert.IsTrue(plan.TryGetPart(PartName.Parse(name), out PartDecision? decision), name);
        return decision!;
    }

    private static void Replace(List<PlannedPart> parts, string name, Func<PlannedPart, PlannedPart> change)
    {
        int index = parts.FindIndex(p => p.Name == PartName.Parse(name));
        Assert.IsTrue(index >= 0, name);
        parts[index] = change(parts[index]);
    }

    private static ImmutableArray<ZipEntryPlan> Order(DirtyPartPlan plan, SourcePartTracker tracker)
    {
        var parts = new List<ZipOrderPart>();
        foreach (PartDecision decision in plan.Parts)
        {
            ImmutableArray<PartName> targets = [.. RelationshipPartWriter.Sort(decision.Part.Relationships)
                .Where(static r => r.TargetMode == TargetMode.Internal && r.ResolvedTarget.HasValue)
                .Select(static r => r.ResolvedTarget!.Value)];
            parts.Add(new ZipOrderPart(decision.Part.Name, targets, !decision.Part.Relationships.IsEmpty));
        }

        PartName[] packageTargets = [.. tracker.PackageRelationships.Select(static r => r.ResolvedTarget!.Value)];
        return ZipEntryOrderer.Order(tracker.MainPart, packageTargets, hasPackageRelationships: true, parts);
    }

    private sealed class RecordingSource : IRawEntrySource
    {
        public List<string> Opened { get; } = [];

        public RawZipEntry OpenRawEntry(string itemName)
        {
            Opened.Add(itemName);
            throw new NotSupportedException("The test source has no raw entries.");
        }
    }

    private sealed class Run : IDisposable
    {
        private readonly MemoryStream _source;

        public Run(OpcBuilder builder, OoxmlConformance conformance = OoxmlConformance.Transitional)
        {
            _source = new MemoryStream(builder.Build());
            Scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
            Package = OpcPackage.Open(_source, PackageReadOptions.Default, Scope);
            Tracker = SourcePartTracker.RegisterGraph(PartGraph.Build(Package, Scope), conformance);
        }

        public OperationScope Scope { get; }

        public OpcPackage Package { get; }

        public SourcePartTracker Tracker { get; }

        public TestNodeCollection Slides { get; private set; } = null!;

        // A model as a reader would build it: two slide nodes in a presentation-level list, registered with their parts, and the tracker attached last.
        public (Presentation Presentation, TestNode Slide1, TestNode Slide2) AttachModel(Action<TestNode, TestNode>? build = null)
        {
            var presentation = new Presentation();
            Slides = new TestNodeCollection(presentation);
            TestNode slide1 = Slides.Add(new TestNode("slide1"));
            TestNode slide2 = Slides.Add(new TestNode("slide2"));
            build?.Invoke(slide1, slide2);
            Tracker.Register(slide1, PartName.Parse(Slide1));
            Tracker.Register(slide2, PartName.Parse(Slide2));
            Tracker.Attach(presentation);
            return (presentation, slide1, slide2);
        }

        public List<PlannedPart> UnchangedParts()
        {
            return [.. Tracker.Parts.Where(static p => p.IsReachable).Select(static p => new PlannedPart(p.Name, p.ContentType, p.Relationships) { Source = p.Name })];
        }

        public DirtyPartPlan PlanUnchanged()
        {
            return Plan(UnchangedParts());
        }

        public DirtyPartPlan Plan(List<PlannedPart> parts, DirtyPartPlanOptions options = default)
        {
            return DirtyPartPlanner.Plan(Tracker, parts, Tracker.PackageRelationships, options);
        }

        public void Dispose()
        {
            Tracker.Dispose();
            Package.Dispose();
            Scope.Dispose();
            _source.Dispose();
        }
    }
}
