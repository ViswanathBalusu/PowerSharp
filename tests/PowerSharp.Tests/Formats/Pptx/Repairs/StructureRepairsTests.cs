// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Repairs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using static PowerSharp.Tests.Formats.Pptx.Repairs.RepairDeck;

namespace PowerSharp.Tests.Formats.Pptx.Repairs;

/// <summary>
/// Tests of the structure repairs of spec 21 section 6.10 (<see cref="StructureRepairs"/>, T21.11.03): one crafted deck per code (PS2114, PS2119, PS2120, PS2121), each
/// loaded through the stages of the reader (<see cref="RepairLoad"/>) with the code in the load report once per part, and the strict policy failing the load where the
/// row is marked "strict fails". The decks are written by hand (<see cref="RepairDeck"/>); the expected parts, layouts and codes are worked out from the parts and
/// relationships of each deck.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPTX-139")]
[Requirement("FR-PPTX-140")]
[Requirement("FR-PPTX-240")]
[Requirement("FR-PPTX-241")]
public sealed class StructureRepairsTests
{
    // ---- PS2114: settings parts missing -------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Ps2114_SettingsPartsMissing_ReadAsDefaultsOncePerPart()
    {
        using var load = RepairLoad.Run(new RepairDeck { Settings = false });

        SettingsPartsFound settings = load.Findings!.Settings;
        Assert.IsNull(settings.PresentationProperties);
        Assert.IsNull(settings.ViewProperties);
        Assert.IsNull(settings.TableStyles);
        AssertSequence(load.Repairs(), ("PS2114", PresProps, 1), ("PS2114", ViewProps, 1), ("PS2114", TableStyles, 1));
        Assert.AreEqual(DiagnosticSeverity.Info, load.Sink.With("PS2114")[0].Severity);
    }

    [TestMethod]
    public void Ps2114_SettingsPartsPresent_AreFoundWithoutARepair()
    {
        using var load = RepairLoad.Run(new RepairDeck());

        SettingsPartsFound settings = load.Findings!.Settings;
        Assert.AreEqual(PresProps, settings.PresentationProperties?.Name.Value);
        Assert.AreEqual(ViewProps, settings.ViewProperties?.Name.Value);
        Assert.AreEqual(TableStyles, settings.TableStyles?.Name.Value);
        Assert.AreEqual(0, load.Repairs().Length);
    }

    [TestMethod]
    public void Ps2114_Strict_DoesNotFail()
    {
        using var load = RepairLoad.Run(new RepairDeck { Settings = false }, RepairPolicy.Strict);

        Assert.AreEqual(3, load.Repairs().Length);
        Assert.AreEqual(2, load.Presentation.Slides.Count);
    }

    // ---- PS2119: slide related but not listed -------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Ps2119_SlideRelatedButNotListed_IsIgnored()
    {
        using var load = RepairLoad.Run(new RepairDeck { UnlistedSlide = true });

        AssertSequence(load.Findings!.UnlistedSlides.Select(static p => p.Name.Value), Slide3);
        AssertSequence(load.Presentation.Slides.Select(static s => s.Id), 256u, 257u);
        Assert.AreEqual(2, load.Slides.Count);
        AssertSequence(load.Repairs(), ("PS2119", Slide3, 1));
    }

    [TestMethod]
    public void Ps2119_Strict_FailsWithPS2119()
    {
        CorruptDocumentException thrown = Assert.ThrowsExactly<CorruptDocumentException>(() => RepairLoad.Run(new RepairDeck { UnlistedSlide = true }, RepairPolicy.Strict));

        Assert.AreEqual("PS2119", thrown.Code.Value);
    }

    // ---- PS2120: layout related from a slide but not listed -----------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Ps2120_LayoutNotListed_IsAttachedToItsMasterAndBoundToTheSlide()
    {
        // Slide 2 uses layout 4, which relates to master 1 but no master lists.
        using var load = RepairLoad.Run(new RepairDeck { Slide2Layout = Layout4 });

        MasterLayoutPart attached = load.Unlisted.Single();
        Assert.AreEqual(Layout4, attached.Part.Name.Value);
        Assert.IsNull(attached.RelationshipId);
        SlideMaster master = load.Presentation.Masters[0];
        Assert.AreSame(master, attached.Layout.Master);
        Assert.AreEqual(3, master.Layouts.Count);
        Assert.AreSame(attached.Layout, master.Layouts[2]);
        Assert.AreSame(attached.Layout, load.Layouts[load.Presentation.Slides[1]]);
        AssertSequence(load.Repairs(), ("PS2120", Layout4, 1));
    }

    [TestMethod]
    public void Ps2120_UnlistedLayoutNotWellFormed_IsDroppedAndTheSlideUsesTheFirstLayout()
    {
        using var load = RepairLoad.Run(new RepairDeck { Slide2Layout = Layout4 }.With(Layout4, Broken("sldLayout")));

        SlideMaster master = load.Presentation.Masters[0];
        Assert.AreEqual(2, master.Layouts.Count);
        Assert.AreSame(master.Layouts[0], load.Layouts[load.Presentation.Slides[1]]);
        AssertSequence(load.Repairs(), ("PS2120", Layout4, 1), ("PS2103", Layout4, 1));
    }

    [TestMethod]
    public void Ps2120_DroppedLayoutPart_IsNotAttached()
    {
        // Layout 1 is listed by master 1 but not well-formed; slide 1 still names it, and it is rebound rather than attached again.
        using var load = RepairLoad.Run(new RepairDeck().With(Layout1, Broken("sldLayout")));

        Assert.AreEqual(0, load.Unlisted.Count);
        load.Sink.AssertNone("PS2120");
    }

    [TestMethod]
    public void Ps2120_Strict_FailsWithPS2120()
    {
        CorruptDocumentException thrown = Assert.ThrowsExactly<CorruptDocumentException>(() => RepairLoad.Run(new RepairDeck { Slide2Layout = Layout4 }, RepairPolicy.Strict));

        Assert.AreEqual("PS2120", thrown.Code.Value);
    }

    // ---- PS2121: master without layouts -------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Ps2121_MasterWithoutLayouts_GetsABlankLayout()
    {
        // Master 2 lists no layouts (it still relates to layout 3, which no slide uses).
        using var load = RepairLoad.Run(new RepairDeck { Master2ListsLayout3 = false });

        SlideMaster master = load.Presentation.Masters[1];
        SlideLayout blank = master.Layouts.Single();
        Assert.AreSame(load.BlankLayouts.Single(), blank);
        Assert.AreEqual(SlideLayoutType.Blank, blank.LayoutType);
        Assert.AreEqual("Blank", blank.Name);
        AssertDefaultContent(blank);
        uint[] others = [.. load.Presentation.Masters.Select(static m => m.Id), .. load.Presentation.Masters[0].Layouts.Select(static l => l.Id)];
        Assert.IsTrue(blank.Id >= 2147483648u && !others.Contains(blank.Id), "The blank layout takes a free master-and-layout ID.");
        Assert.AreEqual(2, load.Presentation.Masters[0].Layouts.Count);
        AssertSequence(load.Repairs(), ("PS2121", Master2, 1));
    }

    [TestMethod]
    [Requirement("FR-DOM-321")]
    public void Ps2121_LoadedAndSaved_KeepsTheDefaultContent()
    {
        using var source = new MemoryStream(new RepairDeck { Master2ListsLayout3 = false }.Build().Build());
        using var presentation = Presentation.Load(source);
        SlideLayout blank = presentation.Masters[1].Layouts.Single();
        AssertDefaultContent(blank);

        using var saved = new MemoryStream();
        presentation.Save(saved, DocumentFormat.Pptx, new SaveOptions());
        saved.Position = 0;
        using var reloaded = Presentation.Load(saved);

        SlideLayout again = reloaded.Masters[1].Layouts.Single();
        Assert.AreEqual((SlideLayoutType.Blank, "Blank", blank.Id), (again.LayoutType, again.Name, again.Id));
        AssertDefaultContent(again);
        Assert.IsFalse(reloaded.LoadDiagnostics.Entries.Any(static entry => entry.Code.Value == "PS2121"));
    }

    [TestMethod]
    public void Ps2121_WithoutReport_NamesThePartOfTheMaster()
    {
        using var load = RepairLoad.Run(new RepairDeck { Master2ListsLayout3 = false }, withReport: false);

        Assert.AreEqual(Master2, load.Sink.Only("PS2121").Location?.PartName);
    }

    [TestMethod]
    public void Ps2121_Strict_FailsWithPS2121()
    {
        CorruptDocumentException thrown = Assert.ThrowsExactly<CorruptDocumentException>(() => RepairLoad.Run(new RepairDeck { Master2ListsLayout3 = false }, RepairPolicy.Strict));

        Assert.AreEqual("PS2121", thrown.Code.Value);
    }

    [TestMethod]
    public void WellFormedDeck_HasNoRepairs()
    {
        using var load = RepairLoad.Run(new RepairDeck(), RepairPolicy.Strict);

        Assert.AreEqual(0, load.Repairs().Length);
        Assert.AreEqual(0, load.Unlisted.Count);
        Assert.AreEqual(0, load.BlankLayouts.Count);
        Assert.AreEqual(1, load.Notes.Count);
        Assert.AreSame(load.LayoutOf(Layout1), load.Layouts[load.Presentation.Slides[0]]);
        Assert.AreSame(load.LayoutOf(Layout2), load.Layouts[load.Presentation.Slides[1]]);
    }

    [TestMethod]
    public void Arguments_Null_Throw()
    {
        using var load = RepairLoad.Run(new RepairDeck());
        PartGraphNode main = load.Node(Main);
        Assert.ThrowsExactly<ArgumentNullException>(() => StructureRepairs.FindParts(null!, main, load.Main!));
        Assert.ThrowsExactly<ArgumentNullException>(() => StructureRepairs.FindParts(load.Context, null!, load.Main!));
        Assert.ThrowsExactly<ArgumentNullException>(() => StructureRepairs.FindParts(load.Context, main, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => StructureRepairs.AttachUnlistedLayouts(null!, [], load.Masters));
        Assert.ThrowsExactly<ArgumentNullException>(() => StructureRepairs.AttachUnlistedLayouts(load.Context, null!, load.Masters));
        Assert.ThrowsExactly<ArgumentNullException>(() => StructureRepairs.AttachUnlistedLayouts(load.Context, [], null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => StructureRepairs.AddBlankLayouts(null!, load.Presentation, load.Masters));
        Assert.ThrowsExactly<ArgumentNullException>(() => StructureRepairs.AddBlankLayouts(load.Context, null!, load.Masters));
        Assert.ThrowsExactly<ArgumentNullException>(() => StructureRepairs.AddBlankLayouts(load.Context, load.Presentation, null!));
    }

    /// <summary>Asserts that a layout has the shapes of the blank layout of the default template: the date, the footer and the slide number, without frames of their own.</summary>
    internal static void AssertDefaultContent(SlideLayout blank)
    {
        AssertSequence(blank.Shapes.Shapes.Select(static shape => shape.Placeholder!.Value.Type), PlaceholderType.DateTime, PlaceholderType.Footer, PlaceholderType.SlideNumber);
        AssertSequence(blank.Shapes.Shapes.Select(static shape => shape.Name), "Date 1", "Footer 2", "Slide Number 3");
        Assert.IsTrue(blank.Shapes.Shapes.All(static shape => shape.Transform is null), "The frames come from the master.");
    }

    private static void AssertSequence<T>(IEnumerable<T> actual, params T[] expected)
    {
        T[] items = [.. actual];
        CollectionAssert.AreEqual(expected, items, "Expected [" + string.Join(", ", expected) + "] but was [" + string.Join(", ", items) + "].");
    }
}
