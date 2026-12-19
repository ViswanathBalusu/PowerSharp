// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Testing;

namespace PowerSharp.Tests.HeaderFooter;

/// <summary>
/// Tests of the header and footer flags of masters, layouts, the notes master and the handout master (T07.06.01, FR-DOM-120,
/// spec 07 section 6.2 step 1): an absent <c>p:hf</c> (<see langword="null"/>) against a present one, the defaults of a present one,
/// the precedence of a layout's own flags over its master's, and the journal of a change.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-120")]
public sealed class HeaderFooterFlagsTests
{
    private static readonly HeaderFooterFlags s_allOff = new(SlideNumber: false, Header: false, Footer: false, DateTime: false);

    // ---- Fixtures ----

    private static SlideMaster AddMaster(Presentation presentation)
    {
        var master = new SlideMaster(presentation);
        _ = presentation.PageIds.AssignNewId(master);
        presentation.Masters.AttachLast(master);
        return master;
    }

    private static SlideLayout AddLayout(Presentation presentation, SlideMaster master)
    {
        var layout = new SlideLayout(presentation);
        _ = presentation.PageIds.AssignNewId(layout);
        master.Layouts.AttachLast(layout);
        return layout;
    }

    private static (Presentation Presentation, SlideMaster Master, SlideLayout Layout) MasterWithLayout()
    {
        var presentation = new Presentation();
        SlideMaster master = AddMaster(presentation);
        SlideLayout layout = AddLayout(presentation, master);
        return (presentation, master, layout);
    }

    private static void AssertFlags(HeaderFooterFlags flags, bool slideNumber, bool header, bool footer, bool dateTime)
    {
        Assert.AreEqual(slideNumber, flags.SlideNumber, nameof(HeaderFooterFlags.SlideNumber));
        Assert.AreEqual(header, flags.Header, nameof(HeaderFooterFlags.Header));
        Assert.AreEqual(footer, flags.Footer, nameof(HeaderFooterFlags.Footer));
        Assert.AreEqual(dateTime, flags.DateTime, nameof(HeaderFooterFlags.DateTime));
    }

    // ---- The value: defaults, equality ----

    [TestMethod]
    public void Flags_Default_EveryItemIsOn()
    {
        // CT_HeaderFooter declares each of sldNum, hdr, ftr and dt with default true.
        AssertFlags(new HeaderFooterFlags(), slideNumber: true, header: true, footer: true, dateTime: true);
    }

    [TestMethod]
    public void Flags_NamedArguments_SetOnlyTheNamedItem()
    {
        AssertFlags(new HeaderFooterFlags(Footer: false), slideNumber: true, header: true, footer: false, dateTime: true);
        AssertFlags(new HeaderFooterFlags(DateTime: false), slideNumber: true, header: true, footer: true, dateTime: false);
        AssertFlags(new HeaderFooterFlags(SlideNumber: false), slideNumber: false, header: true, footer: true, dateTime: true);
        AssertFlags(new HeaderFooterFlags(Header: false), slideNumber: true, header: false, footer: true, dateTime: true);
    }

    [TestMethod]
    public void Flags_PositionalOrder_IsSlideNumberHeaderFooterDateTime()
    {
        var flags = new HeaderFooterFlags(false, true, false, true);

        AssertFlags(flags, slideNumber: false, header: true, footer: false, dateTime: true);
    }

    [TestMethod]
    public void Flags_Equality_IsByValue()
    {
        Assert.AreEqual(new HeaderFooterFlags(), new HeaderFooterFlags(true, true, true, true));
        Assert.AreNotEqual(new HeaderFooterFlags(), new HeaderFooterFlags(Header: false));
        Assert.AreEqual(new HeaderFooterFlags().GetHashCode(), new HeaderFooterFlags(true, true, true, true).GetHashCode());
    }

    [TestMethod]
    public void Flags_With_ChangesOneItemAndLeavesTheOriginal()
    {
        var original = new HeaderFooterFlags();

        HeaderFooterFlags changed = original with { Footer = false };

        AssertFlags(changed, slideNumber: true, header: true, footer: false, dateTime: true);
        AssertFlags(original, slideNumber: true, header: true, footer: true, dateTime: true);
    }

    // ---- Null versus present, on the four kinds that carry the flags ----

    [TestMethod]
    public void NewPages_HaveNoFlags()
    {
        var presentation = new Presentation();

        Assert.IsNull(new SlideMaster(presentation).HeaderFooter);
        Assert.IsNull(new SlideLayout(presentation).HeaderFooter);
        Assert.IsNull(new NotesMaster(presentation).HeaderFooter);
        Assert.IsNull(new HandoutMaster(presentation).HeaderFooter);
    }

    [TestMethod]
    public void Master_Flags_AbsentAndPresentWithDefaultsAreDifferentStates()
    {
        (_, SlideMaster master, _) = MasterWithLayout();
        Assert.IsNull(master.HeaderFooter);

        master.HeaderFooter = new HeaderFooterFlags();

        Assert.IsNotNull(master.HeaderFooter, "An element with every attribute at its default is not an absent element.");
        AssertFlags(master.HeaderFooter, slideNumber: true, header: true, footer: true, dateTime: true);

        master.HeaderFooter = null;

        Assert.IsNull(master.HeaderFooter);
    }

    [TestMethod]
    public void Layout_Flags_AbsentAndPresentWithDefaultsAreDifferentStates()
    {
        (_, _, SlideLayout layout) = MasterWithLayout();

        layout.HeaderFooter = new HeaderFooterFlags();

        Assert.IsNotNull(layout.HeaderFooter);
        AssertFlags(layout.HeaderFooter, slideNumber: true, header: true, footer: true, dateTime: true);

        layout.HeaderFooter = null;

        Assert.IsNull(layout.HeaderFooter);
    }

    [TestMethod]
    public void NotesMaster_Flags_AbsentAndPresentWithDefaultsAreDifferentStates()
    {
        var presentation = new Presentation();
        var notesMaster = new NotesMaster(presentation);
        _ = presentation.SetNotesMaster(notesMaster);

        notesMaster.HeaderFooter = new HeaderFooterFlags(Header: false);

        AssertFlags(notesMaster.HeaderFooter, slideNumber: true, header: false, footer: true, dateTime: true);

        notesMaster.HeaderFooter = new HeaderFooterFlags();

        Assert.IsNotNull(notesMaster.HeaderFooter);
        AssertFlags(notesMaster.HeaderFooter, slideNumber: true, header: true, footer: true, dateTime: true);

        notesMaster.HeaderFooter = null;

        Assert.IsNull(notesMaster.HeaderFooter);
    }

    [TestMethod]
    public void HandoutMaster_Flags_AbsentAndPresentWithDefaultsAreDifferentStates()
    {
        var presentation = new Presentation();
        var handoutMaster = new HandoutMaster(presentation);
        _ = presentation.SetHandoutMaster(handoutMaster);

        handoutMaster.HeaderFooter = s_allOff;

        Assert.AreEqual(s_allOff, handoutMaster.HeaderFooter);

        handoutMaster.HeaderFooter = new HeaderFooterFlags();

        Assert.IsNotNull(handoutMaster.HeaderFooter);
        AssertFlags(handoutMaster.HeaderFooter, slideNumber: true, header: true, footer: true, dateTime: true);

        handoutMaster.HeaderFooter = null;

        Assert.IsNull(handoutMaster.HeaderFooter);
    }

    [TestMethod]
    public void Flags_OfOnePage_DoNotChangeThoseOfOthers()
    {
        (_, SlideMaster master, SlideLayout layout) = MasterWithLayout();

        master.HeaderFooter = new HeaderFooterFlags(Footer: false);

        Assert.IsNull(layout.HeaderFooter, "A layout's own flags stay absent; only the effective flags follow the master.");
    }

    // ---- Mutations ----

    [TestMethod]
    public void Setter_NewValue_IsOneMutationOnEachKind()
    {
        var presentation = new Presentation();
        SlideMaster master = AddMaster(presentation);
        SlideLayout layout = AddLayout(presentation, master);
        var notesMaster = new NotesMaster(presentation);
        _ = presentation.SetNotesMaster(notesMaster);
        var handoutMaster = new HandoutMaster(presentation);
        _ = presentation.SetHandoutMaster(handoutMaster);

        long version = presentation.Version;
        master.HeaderFooter = s_allOff;
        Assert.AreEqual(version + 1, presentation.Version, "Master.");
        layout.HeaderFooter = s_allOff;
        Assert.AreEqual(version + 2, presentation.Version, "Layout.");
        notesMaster.HeaderFooter = s_allOff;
        Assert.AreEqual(version + 3, presentation.Version, "Notes master.");
        handoutMaster.HeaderFooter = s_allOff;
        Assert.AreEqual(version + 4, presentation.Version, "Handout master.");
    }

    [TestMethod]
    public void Setter_EqualValue_ChangesNothing_EvenForADifferentInstance()
    {
        (Presentation presentation, SlideMaster master, SlideLayout layout) = MasterWithLayout();
        master.HeaderFooter = new HeaderFooterFlags(Footer: false);
        layout.HeaderFooter = null;
        long version = presentation.Version;

        master.HeaderFooter = new HeaderFooterFlags(Footer: false);
        layout.HeaderFooter = null;

        Assert.AreEqual(version, presentation.Version);
    }

    [TestMethod]
    public void Setter_NullToDefaultsAndBack_EachCountsAsAChange()
    {
        (Presentation presentation, SlideMaster master, _) = MasterWithLayout();
        long version = presentation.Version;

        master.HeaderFooter = new HeaderFooterFlags();
        master.HeaderFooter = null;

        Assert.AreEqual(version + 2, presentation.Version);
    }

    [TestMethod]
    public void Rollback_RestoresAbsentFlagsAndEarlierFlags_OnEachKind()
    {
        var presentation = new Presentation();
        SlideMaster master = AddMaster(presentation);
        SlideLayout layout = AddLayout(presentation, master);
        var notesMaster = new NotesMaster(presentation);
        _ = presentation.SetNotesMaster(notesMaster);
        var handoutMaster = new HandoutMaster(presentation);
        _ = presentation.SetHandoutMaster(handoutMaster);
        var earlier = new HeaderFooterFlags(Footer: false);
        layout.HeaderFooter = earlier;

        using (var transaction = DeckTransaction.Begin(presentation))
        {
            master.HeaderFooter = new HeaderFooterFlags();
            layout.HeaderFooter = s_allOff;
            notesMaster.HeaderFooter = s_allOff;
            handoutMaster.HeaderFooter = new HeaderFooterFlags(DateTime: false);
            Assert.IsTrue(transaction.IsReversible);

            transaction.Rollback();
        }

        Assert.IsNull(master.HeaderFooter);
        Assert.AreSame(earlier, layout.HeaderFooter);
        Assert.IsNull(notesMaster.HeaderFooter);
        Assert.IsNull(handoutMaster.HeaderFooter);
    }

    [TestMethod]
    public void Rollback_OfAssigningNull_BringsTheFlagsBack()
    {
        (Presentation presentation, SlideMaster master, _) = MasterWithLayout();
        var flags = new HeaderFooterFlags(SlideNumber: false);
        master.HeaderFooter = flags;

        using (var transaction = DeckTransaction.Begin(presentation))
        {
            master.HeaderFooter = null;
            Assert.IsNull(master.HeaderFooter);

            transaction.Rollback();
        }

        Assert.AreSame(flags, master.HeaderFooter);
    }

    [TestMethod]
    public void Revert_OfACommittedChange_RestoresTheFlags_AndCountsAsOneMutation()
    {
        (Presentation presentation, SlideMaster master, SlideLayout layout) = MasterWithLayout();
        master.HeaderFooter = new HeaderFooterFlags();
        ChangeSet changes;
        using (var transaction = DeckTransaction.Begin(presentation))
        {
            master.HeaderFooter = s_allOff;
            layout.HeaderFooter = new HeaderFooterFlags(Header: false);
            changes = transaction.Commit();
        }

        long version = presentation.Version;
        _ = DeckTransaction.Revert(presentation, changes.Records);

        AssertFlags(master.HeaderFooter!, slideNumber: true, header: true, footer: true, dateTime: true);
        Assert.IsNull(layout.HeaderFooter);
        Assert.AreEqual(version + 1, presentation.Version, "An undo is one mutation (FR-AIX-153).");
    }

    // ---- GetEffectiveFlags ----

    [TestMethod]
    public void EffectiveFlags_NeitherLayoutNorMasterDeclares_AllItemsOff()
    {
        (_, _, SlideLayout layout) = MasterWithLayout();

        Assert.AreEqual(s_allOff, HeaderFooterRules.GetEffectiveFlags(layout));
    }

    [TestMethod]
    public void EffectiveFlags_LayoutWithoutOwnFlags_TakesTheMastersFlags()
    {
        (_, SlideMaster master, SlideLayout layout) = MasterWithLayout();
        master.HeaderFooter = new HeaderFooterFlags(SlideNumber: false, DateTime: false);

        HeaderFooterFlags effective = HeaderFooterRules.GetEffectiveFlags(layout);

        AssertFlags(effective, slideNumber: false, header: true, footer: true, dateTime: false);
    }

    [TestMethod]
    public void EffectiveFlags_LayoutFlags_WinOverTheMastersFlags()
    {
        (_, SlideMaster master, SlideLayout layout) = MasterWithLayout();
        master.HeaderFooter = new HeaderFooterFlags();
        layout.HeaderFooter = new HeaderFooterFlags(SlideNumber: true, Header: false, Footer: false, DateTime: true);

        HeaderFooterFlags effective = HeaderFooterRules.GetEffectiveFlags(layout);

        AssertFlags(effective, slideNumber: true, header: false, footer: false, dateTime: true);
    }

    [TestMethod]
    public void EffectiveFlags_LayoutFlagsAllOn_WinOverAMasterWithAllOff()
    {
        (_, SlideMaster master, SlideLayout layout) = MasterWithLayout();
        master.HeaderFooter = s_allOff;
        layout.HeaderFooter = new HeaderFooterFlags();

        AssertFlags(HeaderFooterRules.GetEffectiveFlags(layout), slideNumber: true, header: true, footer: true, dateTime: true);
    }

    [TestMethod]
    public void EffectiveFlags_LayoutFlagsAllOff_WinOverAMasterWithAllOn()
    {
        (_, SlideMaster master, SlideLayout layout) = MasterWithLayout();
        master.HeaderFooter = new HeaderFooterFlags();
        layout.HeaderFooter = s_allOff;

        Assert.AreEqual(s_allOff, HeaderFooterRules.GetEffectiveFlags(layout));
    }

    [TestMethod]
    public void EffectiveFlags_LayoutWithOwnDefaults_IsNotTheSameAsAbsent()
    {
        (_, SlideMaster master, SlideLayout layout) = MasterWithLayout();
        master.HeaderFooter = new HeaderFooterFlags(Footer: false);

        AssertFlags(HeaderFooterRules.GetEffectiveFlags(layout), slideNumber: true, header: true, footer: false, dateTime: true);

        layout.HeaderFooter = new HeaderFooterFlags();

        AssertFlags(HeaderFooterRules.GetEffectiveFlags(layout), slideNumber: true, header: true, footer: true, dateTime: true);
    }

    [TestMethod]
    public void EffectiveFlags_FollowLaterChanges_OfTheMasterAndTheLayout()
    {
        (_, SlideMaster master, SlideLayout layout) = MasterWithLayout();
        master.HeaderFooter = new HeaderFooterFlags();
        Assert.AreEqual(new HeaderFooterFlags(), HeaderFooterRules.GetEffectiveFlags(layout));

        master.HeaderFooter = s_allOff;
        Assert.AreEqual(s_allOff, HeaderFooterRules.GetEffectiveFlags(layout));

        layout.HeaderFooter = new HeaderFooterFlags(Footer: false);
        Assert.AreEqual(new HeaderFooterFlags(Footer: false), HeaderFooterRules.GetEffectiveFlags(layout));

        layout.HeaderFooter = null;
        Assert.AreEqual(s_allOff, HeaderFooterRules.GetEffectiveFlags(layout));
    }

    [TestMethod]
    public void EffectiveFlags_LayoutInNoMaster_UsesOnlyItsOwnFlags()
    {
        var layout = new SlideLayout(new Presentation());

        Assert.IsNull(layout.Master);
        Assert.AreEqual(s_allOff, HeaderFooterRules.GetEffectiveFlags(layout));

        layout.HeaderFooter = new HeaderFooterFlags(Footer: false);

        Assert.AreEqual(new HeaderFooterFlags(Footer: false), HeaderFooterRules.GetEffectiveFlags(layout));
    }

    [TestMethod]
    public void EffectiveFlags_OtherMastersFlags_DoNotLeakIn()
    {
        var presentation = new Presentation();
        SlideMaster first = AddMaster(presentation);
        first.HeaderFooter = new HeaderFooterFlags();
        SlideMaster second = AddMaster(presentation);
        SlideLayout layout = AddLayout(presentation, second);

        Assert.AreEqual(s_allOff, HeaderFooterRules.GetEffectiveFlags(layout));
    }

    [TestMethod]
    public void EffectiveFlags_NullLayout_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => HeaderFooterRules.GetEffectiveFlags(null!));
    }
}
