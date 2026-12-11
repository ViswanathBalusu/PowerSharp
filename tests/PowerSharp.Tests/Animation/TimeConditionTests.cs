// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Animation;

/// <summary>
/// Tests of the time conditions, their targets and the condition lists of the nodes (T20.04.05, FR-ANI-040, FR-ANI-041,
/// FR-ANI-042, FR-ANI-043, FR-ANI-044, SR-ANI-040 to SR-ANI-043, chapter 20 section 3.4).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ANI-040")]
[Requirement("FR-ANI-041")]
[Requirement("FR-ANI-042")]
[Requirement("FR-ANI-043")]
[Requirement("FR-ANI-044")]
public sealed class TimeConditionTests
{
    // The 11 events of ST_TLTriggerEvent with their tokens (SR-ANI-041).
    private static readonly (TriggerEvent Event, string Token)[] s_events =
    [
        (TriggerEvent.OnBegin, "onBegin"),
        (TriggerEvent.OnEnd, "onEnd"),
        (TriggerEvent.Begin, "begin"),
        (TriggerEvent.End, "end"),
        (TriggerEvent.OnClick, "onClick"),
        (TriggerEvent.OnDoubleClick, "onDblClick"),
        (TriggerEvent.OnMouseOver, "onMouseOver"),
        (TriggerEvent.OnMouseOut, "onMouseOut"),
        (TriggerEvent.OnNext, "onNext"),
        (TriggerEvent.OnPrevious, "onPrev"),
        (TriggerEvent.OnStopAudio, "onStopAudio"),
    ];

    private static Slide AddSlide(Presentation presentation)
    {
        var slide = new Slide(presentation);
        presentation.PageIds.AssignNewId(slide);
        presentation.Slides.AttachLast(slide);
        return slide;
    }

    private static CollectingDiagnosticsSink Collect(Presentation presentation)
    {
        var sink = new CollectingDiagnosticsSink();
        presentation.EditDiagnostics = new DiagnosticsReporter(sink);
        return sink;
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

    // A timing with a root of id 1 and one child of id 2, the way a reader builds it.
    private static (SlideTiming Timing, ParallelTimeNode Root, ParallelTimeNode Child) NewTiming()
    {
        var timing = new SlideTiming();
        var root = new ParallelTimeNode();
        timing.SetRoot(root);
        var child = new ParallelTimeNode();
        root.Children.Add(child);
        return (timing, root, child);
    }

    // ---- Events (FR-ANI-040, SR-ANI-041) ----

    [TestMethod]
    public void Event_EverySchemaEvent_HasItsToken_AndParsesBack()
    {
        foreach ((TriggerEvent triggerEvent, string token) in s_events)
        {
            var condition = new TimeCondition(triggerEvent);

            Assert.AreEqual(triggerEvent, condition.Event);
            Assert.AreEqual(token, condition.EventToken);
            Assert.AreEqual(condition, TimeCondition.FromFile(token, null, null), token);
        }
    }

    [TestMethod]
    public void Event_Absent_IsNull_AndHasNoToken()
    {
        var condition = new TimeCondition();

        Assert.IsNull(condition.Event);
        Assert.IsNull(condition.EventToken);
        Assert.IsNull(condition.Delay);
        Assert.IsNull(condition.Target);
        Assert.AreEqual(condition, TimeCondition.FromFile(null, null, null));
    }

    [TestMethod]
    public void Event_UnknownToken_IsKeptRaw_AndPartOfEquality()
    {
        var odd = TimeCondition.FromFile("onSomethingNew", TimeValue.Zero, null);
        var other = TimeCondition.FromFile("onOther", TimeValue.Zero, null);

        Assert.AreEqual(TriggerEvent.Unknown, odd.Event);
        Assert.AreEqual("onSomethingNew", odd.EventToken);
        Assert.AreEqual(odd, TimeCondition.FromFile("onSomethingNew", TimeValue.Zero, null));
        Assert.AreNotEqual(odd, other);
        Assert.AreEqual(TriggerEvent.Unknown, (odd with { Delay = TimeValue.FromMilliseconds(5) }).Event, "Copying keeps the raw event.");
        Assert.AreEqual("onSomethingNew", (odd with { Delay = TimeValue.FromMilliseconds(5) }).EventToken);
    }

    [TestMethod]
    public void Event_TokensAreCaseSensitive()
    {
        Assert.AreEqual(TriggerEvent.Unknown, TimeCondition.FromFile("onclick", null, null).Event);
        Assert.AreEqual("onclick", TimeCondition.FromFile("onclick", null, null).EventToken);
    }

    [TestMethod]
    public void Event_MediaBookmark_HasNoTokenOfItsOwn()
    {
        var condition = new TimeCondition(TriggerEvent.OnMediaBookmark, TimeValue.Zero, ElementReference.ForShape(4, "chapter 2"));

        Assert.AreEqual(TriggerEvent.OnMediaBookmark, condition.Event);
        Assert.IsNull(condition.EventToken, "The markup is confirmed by a later task (FR-ANI-045).");
        Assert.AreEqual("chapter 2", ((ElementReference)condition.Target!).BookmarkName);
    }

    [TestMethod]
    public void Event_UnknownAndUndefinedValues_CannotBeAssigned()
    {
        Assert.Throws<ArgumentException>(() => new TimeCondition(TriggerEvent.Unknown));
        Assert.Throws<ArgumentOutOfRangeException>(() => new TimeCondition((TriggerEvent)99));
        var condition = new TimeCondition(TriggerEvent.OnClick);
        Assert.Throws<ArgumentException>(() => condition with { Event = TriggerEvent.Unknown });
        Assert.Throws<ArgumentOutOfRangeException>(() => condition with { Event = (TriggerEvent)(-1) });
        Assert.IsNull((condition with { Event = null }).Event);
    }

    [TestMethod]
    public void Event_AssigningAKnownEventOverAnUnknownOne_DropsTheRawToken()
    {
        var odd = TimeCondition.FromFile("onSomethingNew", null, null);

        TimeCondition fixedUp = odd with { Event = TriggerEvent.OnClick };

        Assert.AreEqual("onClick", fixedUp.EventToken);
    }

    // ---- Delay (FR-ANI-040, SR-ANI-043) ----

    [TestMethod]
    public void Delay_NullIsAbsent_ZeroIsDeclared_AndTheEffectiveDelayDefaultsToZero()
    {
        var absent = new TimeCondition(TriggerEvent.OnBegin);
        var zero = new TimeCondition(TriggerEvent.OnBegin, TimeValue.Zero);

        Assert.IsNull(absent.Delay);
        Assert.AreEqual(TimeValue.Zero, absent.EffectiveDelay);
        Assert.AreEqual(TimeValue.Zero, zero.Delay, "A declared zero is kept.");
        Assert.AreNotEqual(absent, zero);
    }

    [TestMethod]
    public void Delay_Indefinite_MarksAClickGroup()
    {
        var clickGroup = new TimeCondition(delay: TimeValue.Indefinite);

        Assert.IsTrue(clickGroup.Delay!.Value.IsIndefinite);
        Assert.IsTrue(clickGroup.EffectiveDelay.IsIndefinite);
        Assert.IsNull(clickGroup.Event);
    }

    // ---- Targets (FR-ANI-040) ----

    [TestMethod]
    public void Target_TimeNodeReference_HasValueEquality()
    {
        var condition = new TimeCondition(TriggerEvent.OnBegin, TimeValue.Zero, new TimeNodeReference(7));

        Assert.AreEqual(7u, ((TimeNodeReference)condition.Target!).TimeNodeId);
        Assert.AreEqual(condition, new TimeCondition(TriggerEvent.OnBegin, TimeValue.Zero, new TimeNodeReference(7)));
        Assert.AreNotEqual(condition, condition with { Target = new TimeNodeReference(8) });
    }

    [TestMethod]
    public void Target_RuntimeNodeReference_CoversFirstLastAndAll()
    {
        foreach (RuntimeNode node in new[] { RuntimeNode.First, RuntimeNode.Last, RuntimeNode.All })
        {
            var reference = new RuntimeNodeReference(node);

            Assert.AreEqual(node, reference.Node);
            Assert.AreEqual(reference, new RuntimeNodeReference(node));
        }

        Assert.AreNotEqual(new RuntimeNodeReference(RuntimeNode.First), new RuntimeNodeReference(RuntimeNode.All));
        Assert.Throws<ArgumentOutOfRangeException>(() => new RuntimeNodeReference((RuntimeNode)3));
        Assert.AreEqual("first", ConditionTokens.RuntimeNodeToken(RuntimeNode.First));
        Assert.AreEqual("last", ConditionTokens.RuntimeNodeToken(RuntimeNode.Last));
        Assert.AreEqual("all", ConditionTokens.RuntimeNodeToken(RuntimeNode.All));
        Assert.IsTrue(ConditionTokens.TryParseRuntimeNode("last", out RuntimeNode parsed));
        Assert.AreEqual(RuntimeNode.Last, parsed);
        Assert.IsFalse(ConditionTokens.TryParseRuntimeNode("middle", out _));
    }

    [TestMethod]
    public void Target_ElementReference_CoversSlideShapeAndInk()
    {
        var slide = ElementReference.ForSlide();
        var shape = ElementReference.ForShape(4);
        var ink = ElementReference.ForInk(9);

        Assert.AreEqual(ElementTargetKind.Slide, slide.Kind);
        Assert.IsNull(slide.ShapeId);
        Assert.AreEqual(ElementTargetKind.Shape, shape.Kind);
        Assert.AreEqual(4u, shape.ShapeId);
        Assert.IsNull(shape.BookmarkName);
        Assert.AreEqual(ElementTargetKind.Ink, ink.Kind);
        Assert.AreEqual(9u, ink.ShapeId);
        Assert.AreEqual(ElementReference.ForShape(4), shape);
        Assert.AreNotEqual(ElementReference.ForShape(4, "x"), shape);
        Assert.AreNotEqual<ConditionTarget>(shape, new TimeNodeReference(4));
        Assert.Throws<ArgumentException>(() => ElementReference.ForShape(4, string.Empty));
    }

    [TestMethod]
    public void Target_TriggerShape_IsAnOnClickConditionWithAnElementTarget()
    {
        // FR-ANI-044: an interactive trigger is an OnClick start condition whose element target is the trigger shape.
        var timing = new SlideTiming();
        var sequence = new SequenceTimeNode();
        timing.SetRoot(new ParallelTimeNode());
        timing.Root.Children.Add(sequence);

        sequence.Timing.StartConditions.Add(new TimeCondition(TriggerEvent.OnClick, TimeValue.Zero, ElementReference.ForShape(12)));

        TimeCondition trigger = sequence.Timing.StartConditions[0];
        Assert.AreEqual(TriggerEvent.OnClick, trigger.Event);
        Assert.AreEqual(12u, ((ElementReference)trigger.Target!).ShapeId);
    }

    // ---- Condition lists (FR-ANI-041, FR-ANI-042, SR-ANI-042) ----

    [TestMethod]
    public void Lists_AreNeverNull_AreStable_AndAreOwnedByTheirNode()
    {
        var parallel = new ParallelTimeNode();
        var sequence = new SequenceTimeNode();

        ConditionList start = parallel.Timing.StartConditions;
        ConditionList end = parallel.Timing.EndConditions;
        ConditionList previous = sequence.PreviousConditions;

        Assert.AreSame(start, parallel.Timing.StartConditions);
        Assert.AreSame(end, parallel.Timing.EndConditions);
        Assert.AreSame(previous, sequence.PreviousConditions);
        Assert.AreNotSame(start, end);
        Assert.AreSame(parallel.Timing, parallel.Timing.StartConditions.Parent);
        Assert.AreSame(parallel.Timing, parallel.Timing.EndConditions.Parent);
        Assert.AreSame(sequence, sequence.PreviousConditions.Parent);
        Assert.AreSame(sequence, sequence.NextConditions.Parent);
        Assert.AreNotSame(previous, sequence.NextConditions);
        Assert.AreEqual(0, parallel.Timing.StartConditions.Count);
        Assert.IsFalse(parallel.Timing.StartConditions.IsDeclared);
    }

    [TestMethod]
    public void Lists_MutationMethods_KeepTheOrder()
    {
        var node = new ParallelTimeNode();
        ConditionList list = node.Timing.StartConditions;
        var a = new TimeCondition(TriggerEvent.OnBegin);
        var b = new TimeCondition(TriggerEvent.OnClick);
        var c = new TimeCondition(TriggerEvent.OnNext);
        var d = new TimeCondition(TriggerEvent.OnPrevious);

        list.Add(b);
        list.Insert(0, a);
        list.Add(d);
        list.Insert(2, c);

        CollectionAssert.AreEqual(new[] { a, b, c, d }, list.ToArray());
        Assert.AreEqual(2, list.IndexOf(c));
        Assert.IsTrue(list.Contains(b));
        Assert.IsFalse(list.Contains(new TimeCondition(TriggerEvent.OnEnd)));

        list.Move(0, 3);
        CollectionAssert.AreEqual(new[] { b, c, d, a }, list.ToArray());
        list.Move(2, 2);
        CollectionAssert.AreEqual(new[] { b, c, d, a }, list.ToArray());

        Assert.IsTrue(list.Remove(c));
        Assert.IsFalse(list.Remove(c));
        list.RemoveAt(0);
        CollectionAssert.AreEqual(new[] { d, a }, list.ToArray());

        var e = new TimeCondition(TriggerEvent.End);
        list.Replace(1, e);
        CollectionAssert.AreEqual(new[] { d, e }, list.ToArray());
        Assert.AreEqual(e, list[1]);

        list.Clear();
        Assert.AreEqual(0, list.Count);
        Assert.IsFalse(list.IsDeclared);
    }

    [TestMethod]
    public void Lists_ArgumentChecks()
    {
        ConditionList list = new ParallelTimeNode().Timing.StartConditions;
        list.Add(new TimeCondition(TriggerEvent.OnBegin));

        Assert.Throws<ArgumentNullException>(() => list.Add(null!));
        Assert.Throws<ArgumentNullException>(() => list.Insert(0, null!));
        Assert.Throws<ArgumentNullException>(() => list.Replace(0, null!));
        Assert.Throws<ArgumentNullException>(() => list.Remove(null!));
        Assert.Throws<ArgumentNullException>(() => list.IndexOf(null!));
        Assert.Throws<ArgumentOutOfRangeException>(() => list.Insert(2, new TimeCondition()));
        Assert.Throws<ArgumentOutOfRangeException>(() => list.Insert(-1, new TimeCondition()));
        Assert.Throws<ArgumentOutOfRangeException>(() => list.RemoveAt(1));
        Assert.Throws<ArgumentOutOfRangeException>(() => list.Replace(1, new TimeCondition()));
        Assert.Throws<ArgumentOutOfRangeException>(() => list.Move(0, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => list.Move(-1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => _ = list[1]);
        Assert.AreEqual(1, list.Count, "Failed calls change nothing.");
    }

    [TestMethod]
    public void Lists_ChangeWhileEnumerating_Throws()
    {
        ConditionList list = new ParallelTimeNode().Timing.StartConditions;
        list.Add(new TimeCondition(TriggerEvent.OnBegin));
        list.Add(new TimeCondition(TriggerEvent.OnEnd));

        Assert.Throws<InvalidOperationException>(() =>
        {
            foreach (TimeCondition condition in list)
            {
                list.Add(condition);
            }
        });
    }

    [TestMethod]
    public void Lists_EmptyListReadFromAFile_IsDeclaredAndStaysSoUntilCleared()
    {
        // SR-ANI-042: an empty list that a file declares round-trips, an undeclared one is not written.
        ConditionList list = new ParallelTimeNode().Timing.EndConditions;
        Assert.IsFalse(list.IsDeclared);

        list.DeclareEmpty();
        Assert.IsTrue(list.IsDeclared);
        Assert.AreEqual(0, list.Count);

        list.Add(new TimeCondition(TriggerEvent.End));
        list.RemoveAt(0);
        Assert.IsTrue(list.IsDeclared, "The declaration of the file stays when the last condition is removed.");

        list.Clear();
        Assert.IsFalse(list.IsDeclared);

        list.Add(new TimeCondition(TriggerEvent.End));
        Assert.IsTrue(list.IsDeclared);
        list.RemoveAt(0);
        Assert.IsFalse(list.IsDeclared, "A list that gained its conditions through the API is not written when it is empty again.");
    }

    [TestMethod]
    public void Lists_EveryMutation_RecordsExactlyOneChange_AndNoOpsRecordNone()
    {
        using var presentation = Presentation.Create();
        Slide slide = AddSlide(presentation);
        ConditionList list = slide.GetOrCreateTiming().Root.Timing.StartConditions;
        var a = new TimeCondition(TriggerEvent.OnBegin);
        var b = new TimeCondition(TriggerEvent.OnEnd);

        long version = presentation.Version;
        list.Add(a);
        Assert.AreEqual(version + 1, presentation.Version);
        list.Insert(0, b);
        Assert.AreEqual(version + 2, presentation.Version);
        list.Move(0, 1);
        Assert.AreEqual(version + 3, presentation.Version);
        list.Replace(0, new TimeCondition(TriggerEvent.Begin));
        Assert.AreEqual(version + 4, presentation.Version);
        list.RemoveAt(0);
        Assert.AreEqual(version + 5, presentation.Version);
        list.Clear();
        Assert.AreEqual(version + 6, presentation.Version);

        list.Clear();
        list.Add(a);
        long afterAdd = presentation.Version;
        list.Move(0, 0);
        list.Replace(0, a);
        Assert.AreEqual(afterAdd, presentation.Version, "Replacing a condition with an equal one changes nothing.");
        Assert.IsFalse(list.Remove(b));
        Assert.AreEqual(afterAdd, presentation.Version);
    }

    [TestMethod]
    public void Sequence_PreviousAndNextConditions_HoldTheMainSequenceTriggers()
    {
        // The canonical main sequence of section 6.2: onPrev and onNext with delay 0 on the slide.
        var main = new SequenceTimeNode();
        main.PreviousConditions.Add(new TimeCondition(TriggerEvent.OnPrevious, TimeValue.Zero, ElementReference.ForSlide()));
        main.NextConditions.Add(new TimeCondition(TriggerEvent.OnNext, TimeValue.Zero, ElementReference.ForSlide()));

        Assert.AreEqual(1, main.PreviousConditions.Count);
        Assert.AreEqual(1, main.NextConditions.Count);
        Assert.AreEqual(TriggerEvent.OnPrevious, main.PreviousConditions[0].Event);
        Assert.AreEqual(TriggerEvent.OnNext, main.NextConditions[0].Event);
        Assert.AreEqual(0, main.Timing.StartConditions.Count, "The four lists are separate.");
    }

    // ---- End synchronization (FR-ANI-041) ----

    [TestMethod]
    public void EndSync_IsASingleOptionalCondition()
    {
        var node = new SequenceTimeNode();
        var endSync = new TimeCondition(TriggerEvent.End, TimeValue.Zero, new RuntimeNodeReference(RuntimeNode.All));

        Assert.IsNull(node.Timing.EndSync);

        node.Timing.EndSync = endSync;
        Assert.AreEqual(endSync, node.Timing.EndSync);

        node.Timing.EndSync = null;
        Assert.IsNull(node.Timing.EndSync);
    }

    [TestMethod]
    public void EndSync_ChangeRecordsOneMutation_AndTheSameValueNone()
    {
        using var presentation = Presentation.Create();
        CommonTimeNode timing = AddSlide(presentation).GetOrCreateTiming().Root.Timing;
        var endSync = new TimeCondition(TriggerEvent.End, TimeValue.Zero, new RuntimeNodeReference(RuntimeNode.All));

        long version = presentation.Version;
        timing.EndSync = endSync;
        Assert.AreEqual(version + 1, presentation.Version);
        timing.EndSync = new TimeCondition(TriggerEvent.End, TimeValue.Zero, new RuntimeNodeReference(RuntimeNode.All));
        Assert.AreEqual(version + 1, presentation.Version, "An equal condition is no change.");
    }

    // ---- Resolution and PS2011 (FR-ANI-043) ----

    [TestMethod]
    public void Resolve_ReferenceToANodeOfTheTiming_FindsItWithFindNode()
    {
        (SlideTiming timing, ParallelTimeNode root, ParallelTimeNode child) = NewTiming();
        var condition = new TimeCondition(TriggerEvent.OnBegin, TimeValue.Zero, new TimeNodeReference(child.Timing.Id));

        ConditionResolution result = condition.Resolve(timing);

        Assert.IsTrue(result.IsResolved);
        Assert.AreEqual(ConditionResolutionStatus.Resolved, result.Status);
        Assert.AreSame(child, result.Node);
        Assert.AreSame(timing.FindNode(child.Timing.Id), result.Node);
        Assert.AreEqual(child.Timing.Id, result.TimeNodeId);
        Assert.AreSame(root, new TimeCondition(target: new TimeNodeReference(root.Timing.Id)).Resolve(timing).Node);
    }

    [TestMethod]
    public void Resolve_DanglingReference_IsAFailureResult_KeptInTheModel_AndReportedAsPs2011()
    {
        using var presentation = Presentation.Create();
        CollectingDiagnosticsSink sink = Collect(presentation);
        SlideTiming timing = AddSlide(presentation).GetOrCreateTiming();
        var condition = new TimeCondition(TriggerEvent.OnBegin, TimeValue.Zero, new TimeNodeReference(999));
        timing.Root.Timing.StartConditions.Add(condition);

        ConditionResolution result = condition.Resolve(timing);

        Assert.IsFalse(result.IsResolved);
        Assert.AreEqual(ConditionResolutionStatus.MissingTimeNode, result.Status);
        Assert.IsNull(result.Node);
        Assert.AreEqual(999u, result.TimeNodeId);
        Assert.AreEqual(1, sink.Diagnostics.Count);
        Assert.AreEqual("PS2011", sink.Diagnostics[0].Code.ToString());
        Assert.AreEqual(condition, timing.Root.Timing.StartConditions[0], "The reference is kept as read.");
    }

    [TestMethod]
    public void Resolve_SameDanglingIdTwice_IsReportedOnce_AndWithoutAReporterNothingHappens()
    {
        using var presentation = Presentation.Create();
        CollectingDiagnosticsSink sink = Collect(presentation);
        SlideTiming timing = AddSlide(presentation).GetOrCreateTiming();
        var condition = new TimeCondition(target: new TimeNodeReference(999));

        _ = condition.Resolve(timing);
        _ = condition.Resolve(timing);
        _ = new TimeCondition(target: new TimeNodeReference(1000)).Resolve(timing);

        Assert.AreEqual(2, sink.Diagnostics.Count, "One per missing ID.");

        presentation.EditDiagnostics = null;
        Assert.AreEqual(ConditionResolutionStatus.MissingTimeNode, condition.Resolve(timing).Status);
        Assert.AreEqual(ConditionResolutionStatus.MissingTimeNode, condition.Resolve(new SlideTiming()).Status, "A timing outside a presentation has no reporter.");
    }

    [TestMethod]
    public void Resolve_ReferenceToARemovedNode_BecomesDangling()
    {
        (SlideTiming timing, ParallelTimeNode root, ParallelTimeNode child) = NewTiming();
        var condition = new TimeCondition(target: new TimeNodeReference(child.Timing.Id));
        Assert.IsTrue(condition.Resolve(timing).IsResolved);

        root.Children.Remove(child);

        Assert.AreEqual(ConditionResolutionStatus.MissingTimeNode, condition.Resolve(timing).Status);
    }

    [TestMethod]
    public void Resolve_OtherTargets_HaveNoTimeNodeToFind_AndReportNothing()
    {
        using var presentation = Presentation.Create();
        CollectingDiagnosticsSink sink = Collect(presentation);
        SlideTiming timing = AddSlide(presentation).GetOrCreateTiming();

        TimeCondition[] conditions =
        [
            new TimeCondition(),
            new TimeCondition(TriggerEvent.OnClick, TimeValue.Zero, ElementReference.ForShape(3)),
            new TimeCondition(TriggerEvent.End, TimeValue.Zero, new RuntimeNodeReference(RuntimeNode.First)),
        ];

        foreach (TimeCondition condition in conditions)
        {
            ConditionResolution result = condition.Resolve(timing);
            Assert.AreEqual(ConditionResolutionStatus.NoTimeNodeTarget, result.Status);
            Assert.IsFalse(result.IsResolved);
            Assert.IsNull(result.Node);
            Assert.IsNull(result.TimeNodeId);
        }

        Assert.AreEqual(0, sink.Diagnostics.Count);
        Assert.Throws<ArgumentNullException>(() => conditions[0].Resolve(null!));
    }

    // ---- References follow renumbered nodes (FR-ANI-006, FR-ANI-043) ----

    [TestMethod]
    public void Renumbering_ConditionsInsideAnAddedSubtree_FollowTheirNodes()
    {
        (SlideTiming timing, ParallelTimeNode root, _) = NewTiming();

        // A subtree from another timing: its IDs 1 and 2 are used here already.
        var group = new SequenceTimeNode();
        var effect = new ParallelTimeNode();
        group.Timing.SetFileId(1);
        effect.Timing.SetFileId(2);
        group.Children.Add(effect);
        effect.Timing.StartConditions.Add(new TimeCondition(TriggerEvent.OnBegin, TimeValue.Zero, new TimeNodeReference(1)));
        effect.Timing.EndSync = new TimeCondition(TriggerEvent.End, TimeValue.Zero, new TimeNodeReference(2));
        effect.Timing.EndConditions.Add(new TimeCondition(TriggerEvent.OnEnd, null, new RuntimeNodeReference(RuntimeNode.All)));
        group.NextConditions.Add(new TimeCondition(TriggerEvent.OnNext, TimeValue.Zero, new TimeNodeReference(2)));
        group.PreviousConditions.Add(new TimeCondition(TriggerEvent.OnPrevious, TimeValue.Zero, ElementReference.ForSlide()));

        root.Children.Add(group);

        Assert.AreEqual(3u, group.Timing.Id);
        Assert.AreEqual(4u, effect.Timing.Id);
        Assert.AreEqual(new TimeNodeReference(3), effect.Timing.StartConditions[0].Target);
        Assert.AreEqual(new TimeNodeReference(4), effect.Timing.EndSync!.Target);
        Assert.AreEqual(new TimeNodeReference(4), group.NextConditions[0].Target);
        Assert.AreEqual(new RuntimeNodeReference(RuntimeNode.All), effect.Timing.EndConditions[0].Target, "Other targets are left alone.");
        Assert.AreEqual(ElementReference.ForSlide(), group.PreviousConditions[0].Target);
        Assert.AreSame(group, effect.Timing.StartConditions[0].Resolve(timing).Node);
        Assert.AreSame(effect, effect.Timing.EndSync.Resolve(timing).Node);
    }

    [TestMethod]
    public void Renumbering_DuplicateIdsOfAFile_RebindInDocumentOrder()
    {
        // PS2002: later duplicates are renumbered and the conditions that follow them are rebound in document order.
        (SlideTiming timing, ParallelTimeNode root, _) = NewTiming();
        var first = new ParallelTimeNode();
        var between = new ParallelTimeNode();
        var duplicate = new ParallelTimeNode();
        var group = new ParallelTimeNode();
        first.Timing.SetFileId(5);
        between.Timing.SetFileId(7);
        duplicate.Timing.SetFileId(5);
        group.Timing.SetFileId(20);
        group.Children.Add(first);
        group.Children.Add(between);
        group.Children.Add(duplicate);
        var reference = new TimeNodeReference(5);
        first.Timing.StartConditions.Add(new TimeCondition(TriggerEvent.OnBegin, null, reference));
        between.Timing.StartConditions.Add(new TimeCondition(TriggerEvent.OnBegin, null, reference));
        duplicate.Timing.StartConditions.Add(new TimeCondition(TriggerEvent.OnBegin, null, reference));

        root.Children.Add(group);

        Assert.AreEqual(5u, first.Timing.Id);
        Assert.AreEqual(7u, between.Timing.Id);
        Assert.AreEqual(21u, duplicate.Timing.Id, "The duplicate gets an ID above every ID in use.");
        Assert.AreEqual(reference, first.Timing.StartConditions[0].Target);
        Assert.AreEqual(reference, between.Timing.StartConditions[0].Target, "Before the duplicate, 5 still means the first node.");
        Assert.AreEqual(new TimeNodeReference(21), duplicate.Timing.StartConditions[0].Target);
        Assert.AreSame(first, timing.FindNode(5));
    }

    [TestMethod]
    public void Renumbering_ReferenceToANodeOutsideTheSubtree_IsLeftAlone()
    {
        (SlideTiming timing, ParallelTimeNode root, ParallelTimeNode child) = NewTiming();
        var group = new ParallelTimeNode();
        group.Timing.SetFileId(child.Timing.Id);
        group.Timing.StartConditions.Add(new TimeCondition(TriggerEvent.OnBegin, null, new TimeNodeReference(root.Timing.Id)));

        root.Children.Add(group);

        Assert.AreNotEqual(child.Timing.Id, group.Timing.Id);
        Assert.AreEqual(new TimeNodeReference(root.Timing.Id), group.Timing.StartConditions[0].Target);
        Assert.AreSame(root, group.Timing.StartConditions[0].Resolve(timing).Node);
    }

    [TestMethod]
    public void Renumbering_RebindingIsPartOfTheAttachMutation()
    {
        using var presentation = Presentation.Create();
        SlideTiming timing = AddSlide(presentation).GetOrCreateTiming();
        var group = new ParallelTimeNode();
        group.Timing.SetFileId(1);
        group.Timing.StartConditions.Add(new TimeCondition(TriggerEvent.OnBegin, null, new TimeNodeReference(1)));

        long version = presentation.Version;
        timing.Root.Children.Add(group);

        Assert.AreEqual(version + 1, presentation.Version);
        Assert.AreEqual(new TimeNodeReference(group.Timing.Id), group.Timing.StartConditions[0].Target);
    }

    // ---- Preserved-content anchors (FR-ANI-009) ----

    [TestMethod]
    public void PreservedAnchors_CountTheDeclaredConditionListsEndSyncAndIterationBeforeTheChildNodes()
    {
        var node = new ParallelTimeNode();
        Assert.AreEqual(0, node.PreservedChildBase(node.Children));

        node.Timing.StartConditions.Add(new TimeCondition(TriggerEvent.OnBegin));
        Assert.AreEqual(1, node.PreservedChildBase(node.Children));

        node.Timing.EndConditions.DeclareEmpty();
        Assert.AreEqual(2, node.PreservedChildBase(node.Children));

        node.Timing.EndSync = new TimeCondition(TriggerEvent.End);
        node.Timing.Iterate = TextIteration.WithDefaultInterval();
        node.Children.Add(new ParallelTimeNode());
        Assert.AreEqual(4, node.PreservedChildBase(node.Children));
        Assert.AreEqual(5, node.PreservedChildBase(node.SubNodes));
    }

    [TestMethod]
    public void PreservedAnchors_ShiftWhenAListEndSyncOrIterationAppearsOrGoes()
    {
        var node = new ParallelTimeNode();
        node.Children.Add(new ParallelTimeNode());
        node.Preserved.Add(Payload(PreservedAnchor.BeforeChild(0)));
        node.Preserved.Add(Payload(PreservedAnchor.AfterChild(0)));

        node.Timing.StartConditions.Add(new TimeCondition(TriggerEvent.OnBegin));
        Assert.AreEqual(PreservedAnchor.BeforeChild(1), node.Preserved[0].Anchor);
        Assert.AreEqual(PreservedAnchor.AfterChild(1), node.Preserved[1].Anchor);

        node.Timing.StartConditions.Add(new TimeCondition(TriggerEvent.OnEnd));
        Assert.AreEqual(PreservedAnchor.BeforeChild(1), node.Preserved[0].Anchor, "A second condition is no new child.");

        node.Timing.EndSync = new TimeCondition(TriggerEvent.End);
        Assert.AreEqual(PreservedAnchor.BeforeChild(2), node.Preserved[0].Anchor);

        node.Timing.EndSync = new TimeCondition(TriggerEvent.OnEnd);
        Assert.AreEqual(PreservedAnchor.BeforeChild(2), node.Preserved[0].Anchor, "Replacing the end synchronization is no new child.");

        node.Timing.Iterate = TextIteration.WithDefaultInterval();
        Assert.AreEqual(PreservedAnchor.BeforeChild(3), node.Preserved[0].Anchor);

        node.Timing.EndConditions.DeclareEmpty();
        Assert.AreEqual(PreservedAnchor.BeforeChild(4), node.Preserved[0].Anchor);

        node.Timing.StartConditions.Clear();
        node.Timing.EndSync = null;
        node.Timing.Iterate = null;
        node.Timing.EndConditions.Clear();
        Assert.AreEqual(PreservedAnchor.BeforeChild(0), node.Preserved[0].Anchor);
        Assert.AreEqual(PreservedAnchor.AfterChild(0), node.Preserved[1].Anchor);
    }

    [TestMethod]
    public void PreservedAnchors_ThePreviousAndNextListsOfASequenceDoNotShiftThem()
    {
        var sequence = new SequenceTimeNode();
        sequence.Preserved.Add(Payload(PreservedAnchor.BeforeChild(0)));

        sequence.PreviousConditions.Add(new TimeCondition(TriggerEvent.OnPrevious));
        sequence.NextConditions.Add(new TimeCondition(TriggerEvent.OnNext));

        Assert.AreEqual(PreservedAnchor.BeforeChild(0), sequence.Preserved[0].Anchor);
    }
}
