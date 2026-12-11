// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Animation;

/// <summary>
/// Tests of the timing of a slide, a layout and a master: creation, the root rules and the preserved-content anchors of the timing
/// nodes (T20.04.07, FR-ANI-001, FR-ANI-002, FR-ANI-009, SR-ANI-001, SR-ANI-002, chapter 20 section 4.1).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ANI-001")]
[Requirement("FR-ANI-002")]
[Requirement("FR-ANI-009")]
public sealed class SlideTimingTests
{
    private static Slide AddSlide(Presentation presentation)
    {
        var slide = new Slide(presentation);
        presentation.PageIds.AssignNewId(slide);
        presentation.Slides.AttachLast(slide);
        return slide;
    }

    private static PreservedPayload Payload(PreservedAnchor anchor)
    {
        return PreservedPayload.CreateXml(
            PreservedFormat.Ooxml,
            PreservedKind.Element,
            anchor,
            "urn:test:x",
            "ext",
            "<x:ext xmlns:x=\"urn:test:x\"/>",
            "x");
    }

    // ---- Accessors on the three parts (FR-ANI-001) ----

    [TestMethod]
    public void Slide_HasNoTiming_UntilItIsCreated()
    {
        using var presentation = Presentation.Create();
        Slide slide = AddSlide(presentation);

        Assert.IsNull(slide.Timing);

        SlideTiming timing = slide.GetOrCreateTiming();

        Assert.AreSame(timing, slide.Timing);
        Assert.AreSame(timing, slide.GetOrCreateTiming());
        Assert.AreSame(slide, timing.Parent);
        Assert.AreSame(presentation, timing.Presentation);
    }

    [TestMethod]
    public void Layout_HasNoTiming_UntilItIsCreated()
    {
        var layout = new SlideLayout(new Presentation());

        Assert.IsNull(layout.Timing);

        SlideTiming timing = layout.GetOrCreateTiming();

        Assert.AreSame(timing, layout.Timing);
        Assert.AreSame(timing, layout.GetOrCreateTiming());
        Assert.AreSame(layout, timing.Parent);
        Assert.IsTrue(timing.HasRoot);
    }

    [TestMethod]
    public void Master_HasNoTiming_UntilItIsCreated()
    {
        var master = new SlideMaster(new Presentation());

        Assert.IsNull(master.Timing);

        SlideTiming timing = master.GetOrCreateTiming();

        Assert.AreSame(timing, master.Timing);
        Assert.AreSame(timing, master.GetOrCreateTiming());
        Assert.AreSame(master, timing.Parent);
        Assert.IsTrue(timing.HasRoot);
    }

    [TestMethod]
    public void Timing_IsNotOnThePagesThatHaveNone()
    {
        Assert.IsNull(typeof(NotesSlide).GetProperty("Timing"));
        Assert.IsNull(typeof(NotesMaster).GetProperty("Timing"));
        Assert.IsNull(typeof(HandoutMaster).GetProperty("Timing"));
        Assert.IsNull(typeof(SlideBase).GetProperty("Timing"));
    }

    [TestMethod]
    public void GetOrCreateTiming_IsOneMutation_AndReadingItIsNone()
    {
        using var presentation = Presentation.Create();
        Slide slide = AddSlide(presentation);
        long version = presentation.Version;

        _ = slide.Timing;
        Assert.AreEqual(version, presentation.Version);

        _ = slide.GetOrCreateTiming();
        Assert.AreEqual(version + 1, presentation.Version);

        _ = slide.GetOrCreateTiming();
        _ = slide.Timing!.Root;
        Assert.AreEqual(version + 1, presentation.Version);
    }

    // ---- The created timing and its root (FR-ANI-001, FR-ANI-002) ----

    [TestMethod]
    public void CreatedTiming_HasATmRootParallelRoot()
    {
        SlideTiming timing = new SlideLayout(new Presentation()).GetOrCreateTiming();

        ParallelTimeNode root = timing.Root;

        Assert.IsInstanceOfType<ParallelTimeNode>(root);
        Assert.IsTrue(timing.HasRoot);
        Assert.AreSame(timing, root.Parent);
        Assert.AreEqual(TimeNodeType.TimingRoot, root.Timing.NodeType);
        Assert.AreEqual("tmRoot", root.Timing.NodeTypeToken);
        Assert.AreEqual(1u, root.Timing.Id);
        Assert.AreEqual(TimeValue.Indefinite, root.Timing.Duration);
        Assert.AreEqual(TimeNodeRestart.Never, root.Timing.Restart);
        Assert.AreEqual(0, root.Children.Count);
        Assert.AreSame(root, timing.Root);
        Assert.AreSame(root, timing.FindNode(1));
    }

    [TestMethod]
    public void Root_IsAParallelTimeNode_ByItsType()
    {
        Assert.AreEqual(typeof(ParallelTimeNode), typeof(SlideTiming).GetProperty(nameof(SlideTiming.Root))!.PropertyType);
        Assert.IsNull(typeof(SlideTiming).GetProperty(nameof(SlideTiming.Root))!.SetMethod, "The root is replaced by the readers, not by callers.");
    }

    [TestMethod]
    public void TimingReadWithoutARoot_GetsOneOnFirstUse_WithoutBeingAMutation()
    {
        using var presentation = Presentation.Create();
        Slide slide = AddSlide(presentation);
        var timing = new SlideTiming();
        slide.SetTiming(timing);
        Assert.IsFalse(timing.HasRoot);
        Assert.IsNull(timing.RootOrNull);
        Assert.IsNull(timing.FindNode(1));
        long version = presentation.Version;

        ParallelTimeNode root = timing.Root;

        Assert.IsTrue(timing.HasRoot);
        Assert.AreSame(root, timing.RootOrNull);
        Assert.AreEqual(TimeNodeType.TimingRoot, root.Timing.NodeType);
        Assert.AreEqual(1u, root.Timing.Id);
        Assert.AreSame(root, timing.FindNode(1));
        Assert.AreEqual(version, presentation.Version, "Creating the container the schema requires is not an edit of the content.");
    }

    [TestMethod]
    public void RootReadWithoutANodeType_IsKeptAsRead_AndIsTheRoot()
    {
        var timing = new SlideTiming();
        var read = new ParallelTimeNode();
        read.Timing.SetFileId(1);
        read.Timing.Duration = TimeValue.FromMilliseconds(100);

        timing.SetRoot(read);

        Assert.AreSame(read, timing.Root);
        Assert.IsNull(read.Timing.NodeType, "No nodeType is added to a root that has none.");
        Assert.IsNull(read.Timing.Restart);
        Assert.AreEqual(TimeValue.FromMilliseconds(100), read.Timing.Duration);
        Assert.AreEqual(TimeNodeRestart.Never, read.Timing.GetEffective().Restart.Value, "It is treated as the root.");
        Assert.AreSame(timing, read.Parent);
    }

    [TestMethod]
    public void SetRoot_ReplacesAndRemovesTheRoot_AndCreatesANewOneOnDemand()
    {
        var timing = new SlideTiming();
        ParallelTimeNode first = timing.Root;
        var second = new ParallelTimeNode();

        timing.SetRoot(second);

        Assert.AreSame(second, timing.Root);
        Assert.IsNull(first.Parent, "The old root is detached.");
        Assert.IsNull(timing.FindNode(first.Timing.Id), "The index follows the root.");
        Assert.AreEqual(2u, second.Timing.Id, "IDs are never reused within the timing.");

        timing.SetRoot(null);
        Assert.IsFalse(timing.HasRoot);

        ParallelTimeNode third = timing.Root;
        Assert.AreNotSame(second, third);
        Assert.AreEqual(3u, third.Timing.Id);
        ParallelTimeNode owned = new SlideTiming().Root;
        Assert.Throws<InvalidOperationException>(() => timing.SetRoot(owned));
    }

    [TestMethod]
    public void Root_ReadFromSeveralThreads_IsOneNode()
    {
        var timing = new SlideTiming();
        var roots = new ParallelTimeNode[16];

        Parallel.For(0, roots.Length, i => roots[i] = timing.Root);

        Assert.IsTrue(roots.All(root => ReferenceEquals(root, roots[0])));
        Assert.AreEqual(1u, roots[0].Timing.Id);
    }

    [TestMethod]
    public void Timing_TheSameInstanceCannotBeAttachedToTwoParts()
    {
        using var presentation = Presentation.Create();
        Slide slide = AddSlide(presentation);
        SlideTiming timing = slide.GetOrCreateTiming();

        Slide other = AddSlide(presentation);

        Assert.Throws<InvalidOperationException>(() => other.SetTiming(timing));
        Assert.IsNull(other.Timing);

        slide.SetTiming(null);
        Assert.IsNull(slide.Timing);
        Assert.IsNull(timing.Parent);
        other.SetTiming(timing);
        Assert.AreSame(timing, other.Timing);
    }

    // ---- Preserved-content anchors (FR-ANI-009, SR-ANI-001, SR-ANI-002) ----

    [TestMethod]
    public void PreservedContent_CanBeAnchoredOnEveryTimingNodeType()
    {
        var timing = new SlideTiming();
        var parallel = new ParallelTimeNode();
        var sequence = new SequenceTimeNode();
        var exclusive = new ExclusiveTimeNode();
        timing.SetRoot(parallel);
        parallel.Children.Add(sequence);
        parallel.Children.Add(exclusive);
        ModelNode[] owners =
        [
            timing, parallel, sequence, exclusive, parallel.Timing, sequence.Timing, exclusive.Timing,
            sequence.PreviousConditions, sequence.NextConditions, sequence.Timing.StartConditions, sequence.Timing.EndConditions,
        ];

        foreach (ModelNode owner in owners)
        {
            owner.Preserved.Add(Payload(PreservedAnchor.AfterChild(0)));
            owner.Preserved.Add(Payload(PreservedAnchor.ExtensionList));
            owner.Preserved.Add(Payload(PreservedAnchor.BeforeChild(0)));

            Assert.IsTrue(owner.HasPreserved, owner.GetType().Name);
            Assert.AreEqual(3, owner.Preserved.Count, owner.GetType().Name);
            Assert.AreEqual(1, owner.Preserved.GetOfKind(PreservedAnchorKind.ExtensionList).Count, owner.GetType().Name);
        }
    }

    [TestMethod]
    public void PreservedContent_ExtraRootNodesOfTheTnLst_StayAfterTheRoot_InOrder()
    {
        // SR-ANI-002: extra root nodes read from a file are preserved in order at the anchor behind the root.
        var timing = new SlideTiming();
        timing.SetRoot(new ParallelTimeNode());
        PreservedPayload first = Payload(PreservedAnchor.AfterChild(0));
        PreservedPayload second = Payload(PreservedAnchor.AfterChild(0));
        timing.Preserved.Add(first);
        timing.Preserved.Add(second);

        IReadOnlyList<PreservedPayload> gap = timing.Preserved.GetInGap(1);

        Assert.AreEqual(2, gap.Count);
        Assert.IsTrue(gap[0].IsSameEntryAs(first));
        Assert.IsTrue(gap[1].IsSameEntryAs(second));
    }

    [TestMethod]
    public void PreservedAnchors_FollowTheRootWhenItAppearsOrGoes()
    {
        var timing = new SlideTiming();
        timing.Preserved.Add(Payload(PreservedAnchor.BeforeChild(0)));
        timing.Preserved.Add(Payload(PreservedAnchor.AfterChild(0)));

        timing.SetRoot(new ParallelTimeNode());
        Assert.AreEqual(PreservedAnchor.BeforeChild(1), timing.Preserved[0].Anchor);
        Assert.AreEqual(PreservedAnchor.AfterChild(1), timing.Preserved[1].Anchor);

        timing.SetRoot(null);
        Assert.AreEqual(PreservedAnchor.BeforeChild(0), timing.Preserved[0].Anchor);
        Assert.AreEqual(PreservedAnchor.AfterChild(0), timing.Preserved[1].Anchor);

        _ = timing.Root;
        Assert.AreEqual(PreservedAnchor.BeforeChild(1), timing.Preserved[0].Anchor, "Creating the root on demand shifts them too.");
    }

    [TestMethod]
    public void PreservedContent_OfTheTimingAndItsNodes_IsKeptWhileTheyChange()
    {
        using var presentation = Presentation.Create();
        SlideTiming timing = AddSlide(presentation).GetOrCreateTiming();
        timing.Preserved.Add(Payload(PreservedAnchor.ExtensionList));
        ParallelTimeNode group = new();
        group.Preserved.Add(Payload(PreservedAnchor.ExtensionList));
        timing.Root.Children.Add(group);

        group.Timing.StartConditions.Add(new TimeCondition(TriggerEvent.OnBegin));
        timing.Root.Children.Remove(group);

        Assert.AreEqual(1, timing.Preserved.Count);
        Assert.AreEqual(1, group.Preserved.Count);
        Assert.AreEqual(PreservedAnchor.ExtensionList, group.Preserved[0].Anchor);
    }
}
