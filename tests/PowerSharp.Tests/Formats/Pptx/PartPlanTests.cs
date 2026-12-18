// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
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
/// Tests of the assembly of a save plan (T21.02.07; spec 21 section 3.3 steps 1 and 2, FR-PPTX-069, FR-PPTX-074): which parts of a set of candidates are
/// reachable from the package relationships, which are dropped, the invariants of the parts that stay, and the decisions and the order that the plan carries.
/// The expected sets are worked out by hand from the relationship graph of each deck.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPTX-069")]
[Requirement("FR-PPTX-074")]
public sealed class PartPlanTests
{
    private const string Odr = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
    private const string Pml = "application/vnd.openxmlformats-officedocument.presentationml.";
    private const string Main = "/ppt/presentation.xml";
    private const string Master = "/ppt/slideMasters/slideMaster1.xml";
    private const string Layout = "/ppt/slideLayouts/slideLayout1.xml";
    private const string Slide1 = "/ppt/slides/slide1.xml";
    private const string Slide2 = "/ppt/slides/slide2.xml";
    private const string Notes2 = "/ppt/notesSlides/notesSlide2.xml";
    private const string NotesMaster = "/ppt/notesMasters/notesMaster1.xml";
    private const string Image1 = "/ppt/media/image1.png";
    private const string Image2 = "/ppt/media/image2.png";
    private const string Image3 = "/ppt/media/image3.png";
    private const string Core = "/docProps/core.xml";
    private const string CustomItem = "/customXml/item1.xml";
    private const string CoreType = "http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties";

    // ---- removed images -----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Build_ImageNoSlideRefersToAnyMore_IsDroppedAndNeverBecomesAnEntry()
    {
        // Slide 1 had image 1 and slide 2 has image 2; the picture of slide 1 was deleted, so its relationship is gone.
        List<PartPlanEntry> parts = Deck();
        Replace(parts, Slide1, static e => e with { Part = e.Part with { Relationships = [R("rId1", "slideLayout", Layout)] } });

        var plan = PartPlan.Build(null, parts, PackageRelationships());

        CollectionAssert.AreEqual(new[] { PartName.Parse(Image1) }, plan.DroppedParts.ToArray());
        Assert.IsFalse(plan.TryGetEntry(PartName.Parse(Image1), out _));
        Assert.IsTrue(plan.TryGetEntry(PartName.Parse(Image2), out PartPlanEntry? kept));
        Assert.IsTrue(kept!.IsBlob, "A media file is a blob part.");
        Assert.IsFalse(plan.Order.Any(static e => e.ItemName.Contains("image1", StringComparison.Ordinal)));
        Assert.IsTrue(plan.Order.Any(static e => e.ItemName == "ppt/media/image2.png"));
        Assert.AreEqual(parts.Count - 1, plan.Entries.Length);
        Assert.IsEmpty(plan.DroppedRelationships);
    }

    [TestMethod]
    public void Build_ImageUsedByTwoSlides_StaysWhileOneSlideRemains()
    {
        List<PartPlanEntry> parts = Deck();
        Replace(parts, Slide2, static e => e with { Part = e.Part with { Relationships = [.. e.Part.Relationships, R("rId3", "image", Image1)] } });
        Replace(parts, Main, static e => e with { Part = e.Part with { Relationships = [.. e.Part.Relationships.Where(static r => r.ResolvedTarget != PartName.Parse(Slide1))] } });
        parts.RemoveAll(static e => e.Name == PartName.Parse(Slide1));

        var plan = PartPlan.Build(null, parts, PackageRelationships());

        Assert.IsTrue(plan.TryGetEntry(PartName.Parse(Image1), out _), "Slide 2 still refers to image 1.");
        Assert.IsEmpty(plan.DroppedParts);
    }

    // ---- removed slides with notes --------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Build_RemovedSlideWithNotes_DropsTheSlideItsNotesAndTheImageOnlyItUsed()
    {
        // Slide 2 has a notes slide and image 3; the presentation no longer lists slide 2. The notes slide points back to the slide, which does
        // not keep either alive. The notes master is related from the presentation and stays.
        List<PartPlanEntry> parts = Deck(withNotes: true);
        Replace(parts, Main, static e => e with { Part = e.Part with { Relationships = [.. e.Part.Relationships.Where(static r => r.ResolvedTarget != PartName.Parse(Slide2))] } });

        var plan = PartPlan.Build(null, parts, PackageRelationships());

        // Dropped parts keep the order of the candidates: slide 2, its notes slide, then the images in the order they were listed.
        CollectionAssert.AreEqual(
            new[] { PartName.Parse(Slide2), PartName.Parse(Notes2), PartName.Parse(Image2), PartName.Parse(Image3) },
            plan.DroppedParts.ToArray());
        Assert.IsTrue(plan.TryGetEntry(PartName.Parse(NotesMaster), out _), "The notes master is reachable from the presentation.");
        Assert.IsTrue(plan.TryGetEntry(PartName.Parse(Image1), out _), "Slide 1 keeps its image.");
        string[] written = [.. plan.Order.Select(static e => e.ItemName)];
        Assert.IsFalse(written.Any(static n => n.Contains("slide2", StringComparison.Ordinal) || n.Contains("notesSlide2", StringComparison.Ordinal) || n.Contains("image3", StringComparison.Ordinal)), string.Join(",", written));

    }

    [TestMethod]
    public void Build_OrphanSlideWithoutLayout_DoesNotFailTheSave()
    {
        List<PartPlanEntry> parts = Deck(withNotes: true);
        Replace(parts, Main, static e => e with { Part = e.Part with { Relationships = [.. e.Part.Relationships.Where(static r => r.ResolvedTarget != PartName.Parse(Slide2))] } });
        Replace(parts, Slide2, static e => e with { Part = e.Part with { Relationships = [] } });

        var plan = PartPlan.Build(null, parts, PackageRelationships());

        Assert.IsTrue(plan.DroppedParts.Contains(PartName.Parse(Slide2)));
    }

    // ---- invariants ----------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Build_MasterWithoutLayouts_ThrowsInvalidOperationExceptionNamingTheMaster()
    {
        List<PartPlanEntry> parts = Deck();
        Replace(parts, Master, static e => e with { Part = e.Part with { Relationships = [] } });
        // The layout is still related from slide 1, so it stays; the master does not relate to any layout.

        InvalidOperationException exception = Assert.ThrowsExactly<InvalidOperationException>(() => PartPlan.Build(null, parts, PackageRelationships()));

        Assert.Contains("master:2147483649", exception.Message);
        Assert.Contains("INV-DOM-3", exception.Message);
    }

    [TestMethod]
    public void Build_PresentationWithoutAMaster_ThrowsNamingTheDeck()
    {
        // The master part is gone from the model; the relationships that named it are dropped with it.
        List<PartPlanEntry> parts = Deck();
        parts.RemoveAll(static e => e.Name == PartName.Parse(Master));

        InvalidOperationException exception = Assert.ThrowsExactly<InvalidOperationException>(() => PartPlan.Build(null, parts, PackageRelationships()));

        Assert.Contains("deck", exception.Message);
        Assert.Contains("slide master", exception.Message);
    }

    [TestMethod]
    public void Build_SlideWithoutLayout_ThrowsNamingTheSlide()
    {
        List<PartPlanEntry> parts = Deck();
        Replace(parts, Slide2, static e => e with { Part = e.Part with { Relationships = [] } });

        InvalidOperationException exception = Assert.ThrowsExactly<InvalidOperationException>(() => PartPlan.Build(null, parts, PackageRelationships()));

        Assert.Contains("slide:258", exception.Message);
        Assert.Contains("INV-DOM-1", exception.Message);
    }

    [TestMethod]
    public void Build_ViolatingPartWithoutAnElementRef_IsNamedByItsPartName()
    {
        List<PartPlanEntry> parts = Deck();
        Replace(parts, Slide1, static e => e with { Part = e.Part with { Relationships = [] }, ElementRef = null });

        InvalidOperationException exception = Assert.ThrowsExactly<InvalidOperationException>(() => PartPlan.Build(null, parts, PackageRelationships()));

        Assert.Contains(Slide1, exception.Message);
    }

    [TestMethod]
    public void Build_SeveralViolations_NamesTheMasterBeforeTheSlidesInTheOrderOfTheCandidates()
    {
        List<PartPlanEntry> parts = Deck();
        Replace(parts, Slide1, static e => e with { Part = e.Part with { Relationships = [] } });
        Replace(parts, Master, static e => e with { Part = e.Part with { Relationships = [] } });

        InvalidOperationException exception = Assert.ThrowsExactly<InvalidOperationException>(() => PartPlan.Build(null, parts, PackageRelationships()));

        Assert.Contains("master:2147483649", exception.Message);
        Assert.DoesNotContain("slide:257", exception.Message);
    }

    [TestMethod]
    public void Build_NoPresentationPart_ThrowsNamingTheDeck()
    {
        List<PartPlanEntry> parts = Deck();
        parts.Add(Entry(Core, "application/vnd.openxmlformats-package.core-properties+xml", PartKind.CoreProperties, null));
        ImmutableArray<Relationship> package = [R("rId1", CoreType, Core)];

        InvalidOperationException exception = Assert.ThrowsExactly<InvalidOperationException>(() => PartPlan.Build(null, parts, package));

        Assert.Contains("deck", exception.Message);
        Assert.Contains("presentation part", exception.Message);
    }

    [TestMethod]
    public void Build_ValidDeckWithoutNotes_PassesTheInvariants()
    {
        var plan = PartPlan.Build(null, Deck(), PackageRelationships());

        Assert.AreEqual(PartName.Parse(Main), plan.MainPart);
        Assert.IsEmpty(plan.DroppedParts);
        Assert.AreEqual(Deck().Count, plan.Entries.Length);
    }

    // ---- relationships --------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Build_RelationshipToAPartThatIsNotACandidate_IsDroppedAndListed()
    {
        List<PartPlanEntry> parts = Deck();
        Replace(parts, Slide1, static e => e with { Part = e.Part with { Relationships = [.. e.Part.Relationships, R("rId9", "image", "/ppt/media/gone.png")] } });
        ImmutableArray<Relationship> package = [.. PackageRelationships(), R("rId9", "extended-properties", "/docProps/app.xml")];

        var plan = PartPlan.Build(null, parts, package);

        Assert.AreEqual(2, plan.DroppedRelationships.Length);
        Assert.AreEqual(new DroppedRelationship(default, "rId9", PartName.Parse("/docProps/app.xml")), plan.DroppedRelationships[0], "The package relationships come first.");
        Assert.AreEqual(new DroppedRelationship(PartName.Parse(Slide1), "rId9", PartName.Parse("/ppt/media/gone.png")), plan.DroppedRelationships[1]);
        Assert.IsTrue(plan.TryGetEntry(PartName.Parse(Slide1), out PartPlanEntry? slide));
        Assert.IsFalse(slide!.Part.Relationships.Any(static r => r.Id == "rId9"));
        Assert.IsFalse(plan.PackageRelationships.Any(static r => r.Id == "rId9"));
        Assert.AreEqual(2, slide.Part.Relationships.Length, "The layout and the image stay.");
    }

    [TestMethod]
    public void Build_ExternalAndUnresolvedRelationships_AreKept()
    {
        List<PartPlanEntry> parts = Deck();
        var external = new Relationship("rId7", Odr + "hyperlink", "https://example.org/", TargetMode.External);
        var unresolved = new Relationship("rId8", Odr + "image", "../media/x.png", TargetMode.Internal);
        Replace(parts, Slide2, e => e with { Part = e.Part with { Relationships = [.. e.Part.Relationships, external, unresolved] } });

        var plan = PartPlan.Build(null, parts, PackageRelationships());

        Assert.IsEmpty(plan.DroppedRelationships);
        Assert.IsTrue(plan.TryGetEntry(PartName.Parse(Slide2), out PartPlanEntry? slide));
        Assert.IsTrue(slide!.Part.Relationships.Contains(external));
        Assert.IsTrue(slide.Part.Relationships.Contains(unresolved));
    }

    [TestMethod]
    public void Build_PartsReachableOnlyFromThePackageRelationships_AreKeptInTheOrderOfSection67()
    {
        List<PartPlanEntry> parts = Deck();
        parts.Add(Entry(Core, "application/vnd.openxmlformats-package.core-properties+xml", PartKind.CoreProperties, null));
        parts.Add(Entry(CustomItem, "application/xml", PartKind.CustomXmlItem, null));
        parts.Add(Entry("/ppt/unreferenced.xml", "application/xml", PartKind.Unknown, null));
        ImmutableArray<Relationship> package =
        [
            R("rId1", "officeDocument", Main),
            R("rId2", CoreType, Core),
            R("rId3", "customXml", CustomItem),
        ];

        var plan = PartPlan.Build(null, parts, package);

        CollectionAssert.AreEqual(new[] { PartName.Parse("/ppt/unreferenced.xml") }, plan.DroppedParts.ToArray());
        string[] names = [.. plan.Order.Where(static e => e.Kind == ZipEntryKind.Part).Select(static e => e.ItemName)];
        Assert.AreEqual("docProps/core.xml", names[0], "Section 6.7 step 3.");
        Assert.AreEqual("ppt/presentation.xml", names[1], "Section 6.7 step 4.");
        Assert.AreEqual("customXml/item1.xml", names[^1], "Section 6.7 step 6: reachable only from the package relationships.");
    }

    [TestMethod]
    public void Build_Cycles_DoNotLoopAndAKeptPartIsListedOnce()
    {
        // Master and layout relate to each other, the slides relate to the layout, and the notes slide relates back to its slide.
        var plan = PartPlan.Build(null, Deck(withNotes: true), PackageRelationships());

        Assert.IsEmpty(plan.DroppedParts);
        Assert.AreEqual(plan.Entries.Length, plan.Entries.Select(static e => e.Name).Distinct().Count());
        Assert.AreEqual(plan.Entries.Length + 2 + plan.Entries.Count(static e => !e.Part.Relationships.IsEmpty), plan.Order.Length);
    }

    // ---- the decisions and the order ----------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Build_PartsOfAModelWithoutASource_AreWrittenFromTheModel()
    {
        var plan = PartPlan.Build(null, Deck(), PackageRelationships());

        Assert.AreEqual(RewriteReason.NewPart, plan.Dirty.ContentTypes.Reason);
        Assert.IsTrue(plan.Dirty.Parts.All(static d => d.Content.Reason == RewriteReason.NewPart));
        Assert.AreEqual("[Content_Types].xml", plan.Order[0].ItemName);
        Assert.AreEqual("_rels/.rels", plan.Order[1].ItemName);
    }

    [TestMethod]
    public void Build_Twice_GivesTheSamePlan()
    {
        List<PartPlanEntry> parts = Deck(withNotes: true);
        Replace(parts, Main, static e => e with { Part = e.Part with { Relationships = [.. e.Part.Relationships.Where(static r => r.ResolvedTarget != PartName.Parse(Slide2))] } });

        var first = PartPlan.Build(null, parts, PackageRelationships());
        var second = PartPlan.Build(null, parts, PackageRelationships());

        CollectionAssert.AreEqual(first.Order.ToArray(), second.Order.ToArray());
        CollectionAssert.AreEqual(first.DroppedParts.ToArray(), second.DroppedParts.ToArray());
        CollectionAssert.AreEqual(first.Entries.Select(static e => e.Name).ToArray(), second.Entries.Select(static e => e.Name).ToArray());
    }

    [TestMethod]
    public void Build_UnchangedLoadedDeck_CopiesEverythingAndDropsNothing()
    {
        using Loaded loaded = new(SourceDeck());

        PartPlan plan = loaded.Build(loaded.Candidates());

        Assert.IsEmpty(plan.DroppedParts);
        Assert.AreEqual(EntryDecision.Verbatim("[Content_Types].xml"), plan.Dirty.ContentTypes);
        Assert.AreEqual(EntryDecision.Verbatim("_rels/.rels"), plan.Dirty.PackageRelationships);
        Assert.IsTrue(plan.Dirty.Parts.All(static d => d.Content.IsVerbatim));
    }

    [TestMethod]
    public void Build_LoadedDeckWithARemovedSlideAndItsImage_RewritesOnlyWhatTheRemovalTouches()
    {
        using Loaded loaded = new(SourceDeck());
        List<PartPlanEntry> parts = loaded.Candidates();
        // Slide 2 and its image are removed: the presentation no longer relates to slide 2, and slide 2 is not a candidate any more. Image 2 stays in
        // the candidates, as a blob that the model still holds, with nothing referring to it.
        parts.RemoveAll(static e => e.Name == PartName.Parse(Slide2));
        Replace(parts, Main, static e => e with { Part = e.Part with { Relationships = [.. e.Part.Relationships.Where(static r => r.ResolvedTarget != PartName.Parse(Slide2))] } });

        PartPlan plan = loaded.Build(parts);

        CollectionAssert.AreEqual(new[] { PartName.Parse(Image2) }, plan.DroppedParts.ToArray());
        Assert.AreEqual(RewriteReason.DependsOnRenamedPart, plan.Dirty.ContentTypes.Reason, "The set of parts changed.");
        Assert.IsTrue(plan.Dirty.TryGetPart(PartName.Parse(Main), out PartDecision? main));
        Assert.AreEqual(RewriteReason.RelationshipsChanged, main!.Content.Reason);
        Assert.IsTrue(plan.Dirty.TryGetPart(PartName.Parse(Slide1), out PartDecision? slide1));
        Assert.IsTrue(slide1!.Content.IsVerbatim);
        Assert.IsTrue(slide1.Relationships!.Value.IsVerbatim);
        Assert.IsFalse(plan.Order.Any(static e => e.ItemName.Contains("image2", StringComparison.Ordinal) || e.ItemName.Contains("slide2", StringComparison.Ordinal)));
        Assert.AreEqual(EntryDecision.Verbatim("_rels/.rels"), plan.Dirty.PackageRelationships, "The package relationships did not change.");
    }

    [TestMethod]
    public void Build_LoadedDeckWithAnImageNoSlideUsesAnyMore_StopsWritingTheBlobAndRewritesTheSlide()
    {
        using Loaded loaded = new(SourceDeck());
        List<PartPlanEntry> parts = loaded.Candidates();
        Replace(parts, Slide1, static e => e with { Part = e.Part with { Relationships = [.. e.Part.Relationships.Where(static r => r.ResolvedTarget != PartName.Parse(Image1))] } });

        PartPlan plan = loaded.Build(parts);

        CollectionAssert.AreEqual(new[] { PartName.Parse(Image1) }, plan.DroppedParts.ToArray());
        Assert.IsTrue(plan.Dirty.TryGetPart(PartName.Parse(Slide1), out PartDecision? slide1));
        Assert.AreEqual(RewriteReason.RelationshipsChanged, slide1!.Content.Reason);
        Assert.IsFalse(plan.Order.Any(static e => e.ItemName == "ppt/media/image1.png"));
    }

    // ---- arguments --------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Build_InvalidArguments_Throw()
    {
        List<PartPlanEntry> twice = Deck();
        twice.Add(twice[0]);
        List<PartPlanEntry> relationshipsPart = Deck();
        relationshipsPart.Add(Entry("/ppt/_rels/presentation.xml.rels", "application/xml", PartKind.Unknown, null));
        List<PartPlanEntry> uninitialized = Deck();
        uninitialized.Add(new PartPlanEntry(new PlannedPart(PartName.Parse("/ppt/x.xml"), "application/xml", default), PartKind.Unknown));
        List<PartPlanEntry> withNull = Deck();
        withNull.Add(null!);

        Assert.ThrowsExactly<ArgumentNullException>(() => PartPlan.Build(null, null!, PackageRelationships()));
        Assert.ThrowsExactly<ArgumentNullException>(() => PartPlan.Build(null, withNull, PackageRelationships()));
        Assert.ThrowsExactly<ArgumentException>(() => PartPlan.Build(null, Deck(), default));
        Assert.ThrowsExactly<ArgumentException>(() => PartPlan.Build(null, twice, PackageRelationships()));
        Assert.ThrowsExactly<ArgumentException>(() => PartPlan.Build(null, relationshipsPart, PackageRelationships()));
        Assert.ThrowsExactly<ArgumentException>(() => PartPlan.Build(null, uninitialized, PackageRelationships()));
    }

    // ---- helpers ----------------------------------------------------------------------------------------------------------------------------------

    private static ImmutableArray<Relationship> PackageRelationships()
    {
        return [R("rId1", "officeDocument", Main)];
    }

    // An internal relationship whose target is the part with the given name; the type is a short name of the officeDocument family or a full URI.
    private static Relationship R(string id, string type, string target)
    {
        string fullType = type.Contains("://", StringComparison.Ordinal) ? type : Odr + type;
        return new Relationship(id, fullType, target, TargetMode.Internal) { ResolvedTarget = PartName.Parse(target) };
    }

    private static PartPlanEntry Entry(string name, string contentType, PartKind kind, string? elementRef, params Relationship[] relationships)
    {
        return new PartPlanEntry(new PlannedPart(PartName.Parse(name), contentType, [.. relationships]), kind) { ElementRef = elementRef };
    }

    private static void Replace(List<PartPlanEntry> parts, string name, Func<PartPlanEntry, PartPlanEntry> change)
    {
        int index = parts.FindIndex(e => e.Name == PartName.Parse(name));
        Assert.IsGreaterThanOrEqualTo(0, index, name);
        parts[index] = change(parts[index]);
    }

    // The deck of the tests: a master with one layout, two slides with an image each, and optionally a notes master, a notes slide for slide 2 and a third
    // image that only slide 2 uses. Images are listed after the pages, so the order of the dropped parts is the order of this list.
    private static List<PartPlanEntry> Deck(bool withNotes = false)
    {
        var main = new List<Relationship> { R("rId1", "slideMaster", Master), R("rId2", "slide", Slide1), R("rId3", "slide", Slide2) };
        var slide2 = new List<Relationship> { R("rId1", "slideLayout", Layout), R("rId2", "image", Image2) };
        if (withNotes)
        {
            main.Add(R("rId4", "notesMaster", NotesMaster));
            slide2.Add(R("rId3", "notesSlide", Notes2));
            slide2.Add(R("rId4", "image", Image3));
        }

        var parts = new List<PartPlanEntry>
        {
            Entry(Main, Pml + "presentation.main+xml", PartKind.Presentation, "deck", [.. main]),
            Entry(Master, Pml + "slideMaster+xml", PartKind.SlideMaster, "master:2147483649", R("rId1", "slideLayout", Layout)),
            Entry(Layout, Pml + "slideLayout+xml", PartKind.SlideLayout, "layout:2147483650", R("rId1", "slideMaster", Master)),
            Entry(Slide1, Pml + "slide+xml", PartKind.Slide, "slide:257", R("rId1", "slideLayout", Layout), R("rId2", "image", Image1)),
            Entry(Slide2, Pml + "slide+xml", PartKind.Slide, "slide:258", [.. slide2]),
        };
        if (withNotes)
        {
            parts.Add(Entry(NotesMaster, Pml + "notesMaster+xml", PartKind.NotesMaster, "notesMaster"));
            parts.Add(Entry(Notes2, Pml + "notesSlide+xml", PartKind.NotesSlide, "notes:258", R("rId1", "notesMaster", NotesMaster), R("rId2", "slide", Slide2)));
        }

        parts.Add(Entry(Image1, "image/png", PartKind.Image, null));
        parts.Add(Entry(Image2, "image/png", PartKind.Image, null));
        if (withNotes)
        {
            parts.Add(Entry(Image3, "image/png", PartKind.Image, null));
        }

        return parts;
    }

    private static OpcBuilder SourceDeck()
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(Odr + "officeDocument", "ppt/presentation.xml");
        builder.AddPart(new BuilderPart(Main, Pml + "presentation.main+xml", "<x/>")
            .AddRelationship(Odr + "slideMaster", "slideMasters/slideMaster1.xml")
            .AddRelationship(Odr + "slide", "slides/slide1.xml")
            .AddRelationship(Odr + "slide", "slides/slide2.xml"));
        builder.AddPart(new BuilderPart(Master, Pml + "slideMaster+xml", "<x/>").AddRelationship(Odr + "slideLayout", "../slideLayouts/slideLayout1.xml"));
        builder.AddPart(new BuilderPart(Layout, Pml + "slideLayout+xml", "<x/>").AddRelationship(Odr + "slideMaster", "../slideMasters/slideMaster1.xml"));
        builder.AddPart(new BuilderPart(Slide1, Pml + "slide+xml", "<x/>")
            .AddRelationship(Odr + "slideLayout", "../slideLayouts/slideLayout1.xml")
            .AddRelationship(Odr + "image", "../media/image1.png"));
        builder.AddPart(new BuilderPart(Slide2, Pml + "slide+xml", "<x/>")
            .AddRelationship(Odr + "slideLayout", "../slideLayouts/slideLayout1.xml")
            .AddRelationship(Odr + "image", "../media/image2.png"));
        builder.AddPart(new BuilderPart(Image1, "image/png", [1, 2, 3]) { Registration = OpcContentTypeRegistration.Default });
        builder.AddPart(new BuilderPart(Image2, "image/png", [4, 5, 6]) { Registration = OpcContentTypeRegistration.Default });
        return builder;
    }

    /// <summary>A source package that is read through the part graph, so that the plan has a tracker to compare with.</summary>
    private sealed class Loaded : IDisposable
    {
        private readonly MemoryStream _source;
        private readonly OperationScope _scope;
        private readonly OpcPackage _package;
        private readonly SourcePartTracker _tracker;

        public Loaded(OpcBuilder builder)
        {
            _source = new MemoryStream(builder.Build());
            _scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
            _package = OpcPackage.Open(_source, PackageReadOptions.Default, _scope);
            _tracker = SourcePartTracker.RegisterGraph(PartGraph.Build(_package, _scope));
        }

        // The parts as the model would write them back: every loaded part under its own name, with the kind of its content type.
        public List<PartPlanEntry> Candidates()
        {
            var parts = new List<PartPlanEntry>();
            foreach (SourcePart part in _tracker.Parts.Where(static p => p.IsReachable))
            {
                PartKind kind = PptxPartTable.TryGetByContentType(part.ContentType, out PptxPartRow? row) ? row.Kind : PartKind.Unknown;
                parts.Add(new PartPlanEntry(new PlannedPart(part.Name, part.ContentType, part.Relationships) { Source = part.Name }, kind));
            }

            return parts;
        }

        public PartPlan Build(List<PartPlanEntry> parts)
        {
            return PartPlan.Build(_tracker, parts, _tracker.PackageRelationships);
        }

        public void Dispose()
        {
            _tracker.Dispose();
            _package.Dispose();
            _scope.Dispose();
            _source.Dispose();
        }
    }
}
