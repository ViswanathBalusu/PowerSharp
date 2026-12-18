// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Repairs;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using static PowerSharp.Tests.Formats.Pptx.Repairs.RepairDeck;

namespace PowerSharp.Tests.Formats.Pptx.Repairs;

/// <summary>
/// Tests of PS2103, malformed XML in a non-main part (<see cref="UnreadablePartRepairs"/>, T21.11.02): one crafted deck per kind of the catalog row of spec 21 section
/// 6.10 (slide, notes slide, layout, slide master, notes and handout masters, theme, other parts), each loaded through the stages of the reader (<see cref="RepairLoad"/>)
/// with the code in the load report once per part, and the strict policy failing the load. The decks are written by hand (<see cref="RepairDeck"/>); the expected slides,
/// layouts, dropped parts and codes are worked out from the parts and relationships of each deck.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPTX-240")]
[Requirement("FR-PPTX-241")]
public sealed class UnreadablePartRepairsTests
{
    // ---- slides -------------------------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Slide_NotWellFormed_IsDroppedWithItsNotesAndComments()
    {
        using var load = RepairLoad.Run(new RepairDeck().With(Slide1, Broken("sld")));

        // Slide 256 is gone; slide 257 stays. Slide 1 relates to notes slide 1 and comments 1, which are dropped with it and never read.
        AssertSequence(load.Presentation.Slides.Select(static s => s.Id), 257u);
        AssertSequence(load.Unreadable.DroppedParts.Select(static p => p.Name.Value), Slide1, Notes1, Comments1);
        Assert.AreEqual(0, load.Notes.Count);
        AssertSequence(load.Repairs(), ("PS2103", Slide1, 1));
        Diagnostic diagnostic = load.Sink.Only("PS2103");
        Assert.AreEqual(Slide1, diagnostic.Location?.PartName);
        Assert.AreEqual(1, diagnostic.Location?.Line);
    }

    [TestMethod]
    public void Slide_NotWellFormed_Strict_FailsWithPS2103()
    {
        CorruptDocumentException thrown = Assert.ThrowsExactly<CorruptDocumentException>(() => RepairLoad.Run(new RepairDeck().With(Slide1, Broken("sld")), RepairPolicy.Strict));

        Assert.AreEqual("PS2103", thrown.Code.Value);
    }

    [TestMethod]
    public void Slide_JunkAfterTheRoot_IsFoundByReadingToTheEnd()
    {
        // The slide mapper stops at the end tag of p:sld; the second element after it is found when the part is read to its end.
        string xml = "<p:sld xmlns:p=\"" + P + "\"><p:cSld><p:spTree><p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/></p:spTree></p:cSld></p:sld><p:sld/>";
        using var load = RepairLoad.Run(new RepairDeck().With(Slide2, xml));

        AssertSequence(load.Presentation.Slides.Select(static s => s.Id), 256u);
        AssertSequence(load.Repairs(), ("PS2103", Slide2, 1));
    }

    // ---- notes slides -------------------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void NotesSlide_NotWellFormed_IsDroppedAndTheSlideStays()
    {
        using var load = RepairLoad.Run(new RepairDeck().With(Notes1, Broken("notes")));

        AssertSequence(load.Presentation.Slides.Select(static s => s.Id), 256u, 257u);
        Assert.AreEqual(0, load.Notes.Count);
        AssertSequence(load.Unreadable.DroppedParts.Select(static p => p.Name.Value), Notes1);
        AssertSequence(load.Repairs(), ("PS2103", Notes1, 1));
    }

    // ---- layouts ------------------------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Layout_NotWellFormed_IsDroppedAndItsSlidesUseTheFirstLayoutOfTheMaster()
    {
        using var load = RepairLoad.Run(new RepairDeck().With(Layout1, Broken("sldLayout")));

        // Master 1 keeps layout 2 (2147483650), now its first layout: slide 256, which used layout 1, is bound to it, as slide 257 already was.
        SlideMaster master = load.Presentation.Masters[0];
        AssertSequence(master.Layouts.Select(static l => l.Id), 2147483650u);
        Slide[] slides = [.. load.Presentation.Slides];
        Assert.AreSame(master.Layouts[0], load.Layouts[slides[0]]);
        Assert.AreSame(master.Layouts[0], load.Layouts[slides[1]]);
        Assert.IsTrue(load.Unreadable.TryRebind(load.Node(Layout1), out SlideLayout? rebound));
        Assert.AreSame(master.Layouts[0], rebound);
        Assert.IsFalse(load.Unreadable.TryRebind(load.Node(Layout2), out _));
        AssertSequence(load.Repairs(), ("PS2103", Layout1, 1));
    }

    [TestMethod]
    public void Layout_EveryLayoutOfAMasterNotWellFormed_SlidesUseTheBlankLayoutOfPS2121()
    {
        using var load = RepairLoad.Run(new RepairDeck().With(Layout1, Broken("sldLayout")).With(Layout2, Broken("sldLayout")));

        // Master 1 has no layout left, so it gets the blank layout, and both slides are bound to it.
        SlideMaster master = load.Presentation.Masters[0];
        SlideLayout blank = master.Layouts.Single();
        Assert.AreSame(load.BlankLayouts.Single(), blank);
        Assert.AreEqual(SlideLayoutType.Blank, blank.LayoutType);
        Assert.IsTrue(load.Layouts.Values.All(l => ReferenceEquals(l, blank)));
        AssertSequence(load.Repairs(), ("PS2103", Layout1, 1), ("PS2103", Layout2, 1), ("PS2121", Master1, 1));
    }

    [TestMethod]
    public void Layout_NotWellFormed_Strict_FailsWithPS2103()
    {
        CorruptDocumentException thrown = Assert.ThrowsExactly<CorruptDocumentException>(() => RepairLoad.Run(new RepairDeck().With(Layout2, Broken("sldLayout")), RepairPolicy.Strict));

        Assert.AreEqual("PS2103", thrown.Code.Value);
    }

    // ---- slide masters ------------------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Master_NotWellFormedAndUnused_IsDropped()
    {
        // No slide uses layout 3, the only layout of master 2.
        using var load = RepairLoad.Run(new RepairDeck().With(Master2, Broken("sldMaster")));

        AssertSequence(load.Presentation.Masters.Select(static m => m.Id), 2147483648u);
        Assert.AreEqual(1, load.Masters.Count);
        AssertSequence(load.Unreadable.DroppedParts.Select(static p => p.Name.Value), Master2);
        AssertSequence(load.Presentation.Slides.Select(static s => s.Id), 256u, 257u);
        AssertSequence(load.Repairs(), ("PS2103", Master2, 1));
    }

    [TestMethod]
    public void Master_NotWellFormedWithSlides_FailsTheLoad()
    {
        CorruptDocumentException thrown = Assert.ThrowsExactly<CorruptDocumentException>(() => RepairLoad.Run(new RepairDeck().With(Master1, Broken("sldMaster"))));

        Assert.AreEqual("PS2103", thrown.Code.Value);
        Assert.AreEqual(Master1, thrown.Location?.PartName);
        Assert.AreEqual(1, thrown.Location?.Line);
        Assert.IsInstanceOfType<XmlException>(thrown.InnerException);
    }

    [TestMethod]
    public void Master_UsedThroughALayoutThatRelatesToIt_HasDependents()
    {
        // Slide 2 uses layout 4, which master 1 does not relate to; layout 4 relates to master 1, so slide 2 depends on master 1.
        using var load = RepairLoad.Run(new RepairDeck { Slide2Layout = Layout4 });
        SlideMaster master = load.Presentation.Masters[0];
        var failure = new UnreadablePart(load.Node(Master1), new DiagnosticLocation(PartName: Master1), new XmlException("Test."));

        Assert.ThrowsExactly<CorruptDocumentException>(() => load.Unreadable.DropMaster(master, failure, [load.Node(Slide2)]));
        Assert.AreEqual(2, load.Presentation.Masters.Count);
    }

    [TestMethod]
    public void Master_TheLastSlideMaster_FailsTheLoad()
    {
        using var load = RepairLoad.Run(new RepairDeck());
        SlideMaster first = load.Presentation.Masters[0];
        SlideMaster second = load.Presentation.Masters[1];

        load.Unreadable.DropMaster(second, Failure(load, Master2), []);
        CorruptDocumentException thrown = Assert.ThrowsExactly<CorruptDocumentException>(() => load.Unreadable.DropMaster(first, Failure(load, Master1), []));

        Assert.AreEqual("PS2103", thrown.Code.Value);
        AssertSequence(load.Presentation.Masters, first);
    }

    [TestMethod]
    public void Master_NotWellFormedAndUnused_Strict_FailsWithPS2103()
    {
        CorruptDocumentException thrown = Assert.ThrowsExactly<CorruptDocumentException>(() => RepairLoad.Run(new RepairDeck().With(Master2, Broken("sldMaster")), RepairPolicy.Strict));

        Assert.AreEqual("PS2103", thrown.Code.Value);
    }

    // ---- notes and handout masters ------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void NotesMaster_NotWellFormedWithNotesSlides_FailsTheLoad()
    {
        CorruptDocumentException thrown = Assert.ThrowsExactly<CorruptDocumentException>(() => RepairLoad.Run(new RepairDeck().With(NotesMaster1, Broken("notesMaster"))));

        Assert.AreEqual("PS2103", thrown.Code.Value);
        Assert.AreEqual(NotesMaster1, thrown.Location?.PartName);
    }

    [TestMethod]
    public void NotesMaster_NotWellFormedWithoutNotesSlides_IsDropped()
    {
        using var load = RepairLoad.Run(new RepairDeck { Slide1HasNotes = false }.With(NotesMaster1, Broken("notesMaster")));

        Assert.IsNull(load.Presentation.NotesMaster);
        AssertSequence(load.Repairs(), ("PS2103", NotesMaster1, 1));
    }

    [TestMethod]
    public void HandoutMaster_NotWellFormed_IsDropped()
    {
        using var load = RepairLoad.Run(new RepairDeck().With(HandoutMaster1, Broken("handoutMaster")));

        Assert.IsNull(load.Presentation.HandoutMaster);
        Assert.IsNotNull(load.Presentation.NotesMaster);
        AssertSequence(load.Unreadable.DroppedParts.Select(static p => p.Name.Value), HandoutMaster1);
        AssertSequence(load.Repairs(), ("PS2103", HandoutMaster1, 1));
    }

    // ---- themes -------------------------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Theme_NotWellFormed_MasterKeepsTheDefaultThemeWithPS0801()
    {
        using var load = RepairLoad.Run(new RepairDeck { ReadThemes = true }.With(Theme1, "<a:theme xmlns:a=\"" + A + "\" name=\"One\"><a:themeElements></a:theme>"));

        // Master 2 reads its theme; master 1 keeps the default theme, whose name is not "One".
        Assert.AreEqual("Two", load.Presentation.Masters[1].Theme.Name);
        Assert.AreNotEqual("One", load.Presentation.Masters[0].Theme.Name);
        AssertSequence(load.Repairs(), ("PS2103", Theme1, 1));
        Assert.AreEqual(Master1, load.Sink.Only("PS0801").Location?.PartName);
    }

    // ---- other parts --------------------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void OtherPart_NotWellFormed_IsKeptAsRawBytes()
    {
        using var load = RepairLoad.Run(new RepairDeck().With(Tags1, "<p:tagLst xmlns:p=\"" + P + "\"><p:tag></p:tagLst>"));
        Assert.IsTrue(load.Parts!.TryGetPart(PartName.Parse(Tags1), out DispatchedPart? tags));
        Assert.AreEqual(PartKind.Tags, tags.Kind);

        Assert.IsFalse(load.Unreadable.TryRead(tags.Node, static r => r.MoveToContent(), out _, out UnreadablePart? failure));
        DispatchedPart kept = load.Unreadable.KeepRaw(tags, failure);

        Assert.AreEqual(PartKind.Unknown, kept.Kind);
        Assert.IsTrue(kept.IsPreserved);
        Assert.AreSame(tags.Node, kept.Node);
        Assert.AreEqual(0, load.Unreadable.DroppedParts.Count);
        AssertSequence(load.Repairs(), ("PS2103", Tags1, 1));
    }

    [TestMethod]
    public void OtherPart_ReportedTwice_IsOneRepairWithTwoOccurrences()
    {
        using var load = RepairLoad.Run(new RepairDeck().With(Comments1, "<p:cmLst xmlns:p=\"" + P + "\"><p:cm></p:cmLst>"));
        Assert.IsTrue(load.Parts!.TryGetPart(PartName.Parse(Comments1), out DispatchedPart? comments));

        Assert.IsFalse(load.Unreadable.TryRead(comments.Node, static r => 0, out _, out UnreadablePart? failure));
        _ = load.Unreadable.KeepRaw(comments, failure);
        _ = load.Unreadable.KeepRaw(comments, failure);

        AssertSequence(load.Repairs(), ("PS2103", Comments1, 2));
        load.Sink.AssertCount("PS2103", 1);
    }

    [TestMethod]
    public void OtherPart_WithoutReport_IsReportedOncePerPart()
    {
        using var load = RepairLoad.Run(new RepairDeck().With(Tags1, "<p:tagLst xmlns:p=\"" + P + "\"><p:tag></p:tagLst>"), withReport: false);
        var repairs = new UnreadablePartRepairs(load.Context);
        Assert.IsTrue(load.Parts!.TryGetPart(PartName.Parse(Tags1), out DispatchedPart? tags));

        Assert.IsFalse(repairs.TryRead(tags.Node, static r => 0, out _, out UnreadablePart? failure));
        _ = repairs.KeepRaw(tags, failure);
        _ = repairs.KeepRaw(tags, failure);

        Diagnostic diagnostic = load.Sink.Only("PS2103");
        Assert.AreEqual(Tags1, diagnostic.Location?.PartName);
        Assert.AreEqual(1, diagnostic.Location?.Line);
    }

    [TestMethod]
    public void OtherPart_Strict_FailsWithPS2103()
    {
        // The strict load itself reads the tags part through the repair, as a loader would.
        RepairDeck deck = new RepairDeck().With(Tags1, "<p:tagLst xmlns:p=\"" + P + "\"><p:tag></p:tagLst>");
        using var source = new MemoryStream(deck.Build().Build());
        DiagnosticsOptions options = DiagnosticsOptions.Default with { Sink = new RecordingDiagnosticsSink() };
        var guard = RepairingDiagnosticsSink.Create(new LoadOptions { Repair = RepairPolicy.Strict, Diagnostics = options });
        using var scope = new OperationScope(ResourceLimits.Server, guard.Reporter);

        CorruptDocumentException thrown = Assert.ThrowsExactly<CorruptDocumentException>(() => guard.Run(() =>
        {
            using var package = OpcPackage.Open(source, PackageReadOptions.Default, scope);
            PackageRepairResult parts = PackageRepairs.Run(package, scope);
            Assert.IsTrue(parts.TryGetPart(PartName.Parse(Tags1), out DispatchedPart? tags));
            var repairs = new UnreadablePartRepairs(new PptxReadContext(scope));
            Assert.IsFalse(repairs.TryRead(tags.Node, static r => 0, out _, out UnreadablePart? failure));
            return repairs.KeepRaw(tags, failure);
        }));

        Assert.AreEqual("PS2103", thrown.Code.Value);
    }

    [TestMethod]
    public void KeepRaw_MainPart_IsFatal()
    {
        using var load = RepairLoad.Run(new RepairDeck());
        Assert.IsTrue(load.Parts!.TryGetPart(PartName.Parse(Main), out DispatchedPart? main));
        var failure = new UnreadablePart(main.Node, new DiagnosticLocation(PartName: Main, Line: 3, Column: 7), new XmlException("Test.", null, 3, 7));

        CorruptDocumentException thrown = Assert.ThrowsExactly<CorruptDocumentException>(() => load.Unreadable.KeepRaw(main, failure));

        Assert.AreEqual(PptxReader.ReadCode, thrown.Code);
        Assert.AreEqual(3, thrown.Location?.Line);
    }

    [TestMethod]
    public void KeepRaw_PageOrThemeOrAnotherPart_Throws()
    {
        using var load = RepairLoad.Run(new RepairDeck());
        foreach (string name in new[] { Slide1, Notes1, Layout1, Master1, NotesMaster1, HandoutMaster1, Theme1 })
        {
            Assert.IsTrue(load.Parts!.TryGetPart(PartName.Parse(name), out DispatchedPart? part));
            Assert.ThrowsExactly<ArgumentException>(() => load.Unreadable.KeepRaw(part, Failure(load, name)), name);
        }

        Assert.IsTrue(load.Parts!.TryGetPart(PartName.Parse(Tags1), out DispatchedPart? tags));
        Assert.ThrowsExactly<ArgumentException>(() => load.Unreadable.KeepRaw(tags, Failure(load, Comments1)));
        Assert.AreEqual(0, load.Repairs().Length);
    }

    [TestMethod]
    public void TryRead_WellFormed_GivesTheResult()
    {
        using var load = RepairLoad.Run(new RepairDeck());

        Assert.IsTrue(load.Unreadable.TryRead(load.Node(Tags1), static r => r.MoveToContent() == XmlNodeType.Element ? r.LocalName : null, out string? root, out UnreadablePart? failure));

        Assert.AreEqual("tagLst", root);
        Assert.IsNull(failure);
    }

    [TestMethod]
    public void Arguments_Null_Throw()
    {
        using var load = RepairLoad.Run(new RepairDeck());
        UnreadablePartRepairs repairs = load.Unreadable;
        UnreadablePart failure = Failure(load, Slide1);
        Assert.ThrowsExactly<ArgumentNullException>(() => new UnreadablePartRepairs(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => repairs.TryRead<int>(null!, static _ => 0, out _, out _));
        Assert.ThrowsExactly<ArgumentNullException>(() => repairs.TryRead<int>(load.Node(Slide1), null!, out _, out _));
        Assert.ThrowsExactly<ArgumentNullException>(() => repairs.DropSlide(null!, failure));
        Assert.ThrowsExactly<ArgumentNullException>(() => repairs.DropSlide(load.Presentation.Slides[0], null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => repairs.DropNotesSlide(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => repairs.DropLayout(null!, failure));
        Assert.ThrowsExactly<ArgumentNullException>(() => repairs.DropMaster(null!, failure, []));
        Assert.ThrowsExactly<ArgumentNullException>(() => repairs.DropMaster(load.Presentation.Masters[0], failure, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => repairs.KeepRaw(null!, failure));
        Assert.ThrowsExactly<ArgumentNullException>(() => repairs.TryRebind(null!, out _));
        Assert.ThrowsExactly<ArgumentNullException>(() => repairs.IsDropped(null!));
        Assert.ThrowsExactly<ArgumentException>(() => repairs.DropMaster(load.Presentation.Slides[0], failure, []));
    }

    // ---- helpers ------------------------------------------------------------------------------------------------------------------------------------------------

    private static UnreadablePart Failure(RepairLoad load, string part)
    {
        return new UnreadablePart(load.Node(part), new DiagnosticLocation(PartName: part, Line: 1, Column: 1), new XmlException("Test.", null, 1, 1));
    }

    private static void AssertSequence<T>(IEnumerable<T> actual, params T[] expected)
    {
        T[] items = [.. actual];
        CollectionAssert.AreEqual(expected, items, "Expected [" + string.Join(", ", expected) + "] but was [" + string.Join(", ", items) + "].");
    }
}
