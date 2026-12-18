// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.History;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Operations;
using static PowerSharp.Tests.Agent.Refs.RefFixtures;

namespace PowerSharp.Tests.Agent.History;

/// <summary>
/// Tests of the change sets that history records (T38.06.02, FR-AIX-150, FR-AIX-152): a committed transaction or applied batch is one set, a
/// mutating call outside a transaction is one set, a <see cref="ChangeSetScope"/> joins what happens inside it into one set, every set
/// reports a size, and the oldest sets are discarded when the history takes more than <see cref="HistoryOptions.MaxBytes"/>.
/// </summary>
/// <remarks>
/// <para>
/// Sizes are checked against the formula of <see cref="ChangeSet.SizeBytes"/> worked out by hand: the set takes 96 bytes, each record 8 bytes of
/// reference and its own size, and a record of a changed string field takes 64 bytes for the record, 8 for the offset, 8 for the reference to
/// the old value, and 22 plus 2 bytes for each character of the old value. Renaming a shape that is called "Title" therefore takes
/// 96 + 8 + 64 + 8 + 8 + 22 + 10 = 216 bytes, and one that is called "Name01" takes 218.
/// </para>
/// <para>
/// The deck is built before history is turned on, so that the setup is not part of the history, as when a loaded deck is edited.
/// </para>
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-150")]
[Requirement("FR-AIX-152")]
public sealed class ChangeSetTests
{
    private static readonly OperationEngine s_engine = new(new OperationRegistryBuilder().Add(new EngineTestModule()).Build());

    // ---- Public calls outside a transaction ----

    [TestMethod]
    public void Call_OutsideATransaction_IsOneChangeSet()
    {
        using var deck = Deck.Create();
        long before = deck.Presentation.Version;

        deck.Title.Name = "Renamed";

        ChangeSet set = Assert.ContainsSingle(deck.History.ChangeSets);
        Assert.AreEqual(1L, set.Id);
        Assert.AreEqual(ChangeSetSource.Call, set.Source);
        Assert.IsNull(set.Label);
        Assert.AreEqual(before, set.VersionBefore);
        Assert.AreEqual(deck.Presentation.Version, set.VersionAfter);
        Assert.AreEqual(before + 1, set.VersionAfter);
        Assert.AreEqual(1, set.ChangeCount);
        Assert.IsTrue(set.IsReversible);
        Assert.AreEqual(216L, set.SizeBytes);
        Assert.AreEqual(216L, deck.History.UsedBytes);
        Assert.AreEqual(0L, deck.History.EvictedCount);
    }

    [TestMethod]
    public void Calls_EachBecomeTheirOwnSet_InOrder_WithChainedVersions()
    {
        using var deck = Deck.Create();

        deck.Title.Name = "Name01";
        TextShape added = AddTextShape(deck.Slide);
        deck.Title.Name = "Name02";

        IReadOnlyList<ChangeSet> sets = deck.History.ChangeSets;
        Assert.HasCount(3, sets, "A rename, the insert of the shape, and a rename.");
        CollectionAssert.AreEqual(new long[] { 1, 2, 3 }, sets.Select(static set => set.Id).ToArray());
        Assert.IsTrue(sets.All(static set => set.Source == ChangeSetSource.Call));
        for (int i = 1; i < sets.Count; i++)
        {
            Assert.AreEqual(sets[i - 1].VersionAfter, sets[i].VersionBefore, "Set " + i + " starts where the set before it ended.");
        }

        Assert.AreEqual(deck.Presentation.Version, sets[^1].VersionAfter);
        Assert.AreEqual(sets.Sum(static set => set.SizeBytes), deck.History.UsedBytes);
        Assert.AreSame(deck.Slide.Shapes, added.Tree);
    }

    [TestMethod]
    public void CallThatTheModelMakesOneChange_IsOneSet_WithAllItsRecords()
    {
        using var deck = Deck.Create();
        long before = deck.Presentation.Version;

        using (ChangeBatch.Begin(deck.Title))
        {
            deck.Title.Name = "Renamed";
            deck.Title.AltText = "Alternative text";
            _ = AddTextShape(deck.Slide, "Second");
        }

        ChangeSet set = Assert.ContainsSingle(deck.History.ChangeSets);
        Assert.AreEqual(ChangeSetSource.Call, set.Source);
        Assert.AreEqual(before, set.VersionBefore);
        Assert.AreEqual(before + 1, set.VersionAfter, "The presentation counts the composite call as one change.");
        Assert.IsGreaterThanOrEqualTo(4, set.ChangeCount, "Two properties, the insert of the shape and its name.");
    }

    [TestMethod]
    public void Mutation_ThatChangesNothing_RecordsNoSet()
    {
        using var deck = Deck.Create();

        deck.Title.Name = "Title";

        Assert.IsEmpty(deck.History.ChangeSets);
        Assert.AreEqual(0L, deck.History.UsedBytes);
    }

    [TestMethod]
    public void Changes_BeforeHistoryWasEnabled_AreNotRecorded()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        TextShape title = AddTextShape(slide, "Title");
        title.Name = "Before history";

        PresentationHistory history = presentation.EnableHistory(HistoryOptions.Default);

        Assert.IsEmpty(history.ChangeSets);
        title.Name = "After history";
        Assert.ContainsSingle(history.ChangeSets);
    }

    [TestMethod]
    public void WithoutHistory_NothingIsRecordedAndNoJournalIsAttached()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);

        TextShape title = AddTextShape(slide, "Title");
        title.Name = "Renamed";

        Assert.IsNull(presentation.History);
        Assert.IsNull(presentation.VersionStamp.Journal);
    }

    [TestMethod]
    public void EnableHistoryAgain_ReplacesTheHistory_AndTheOldOneStopsRecording()
    {
        using var deck = Deck.Create();
        deck.Title.Name = "Name01";
        PresentationHistory first = deck.History;

        PresentationHistory second = deck.Presentation.EnableHistory(new HistoryOptions { MaxBytes = 5_000 });
        deck.Title.Name = "Name02";

        Assert.AreNotSame(first, second);
        Assert.AreSame(second, deck.Presentation.History);
        Assert.ContainsSingle(first.ChangeSets);
        Assert.ContainsSingle(second.ChangeSets);
        Assert.AreEqual(1L, second.ChangeSets[0].Id, "The new history counts from 1.");
        Assert.AreEqual(5_000L, second.MaxBytes);
        Assert.ThrowsExactly<InvalidOperationException>(() => first.BeginChangeSet());
    }

    [TestMethod]
    public void EnableHistory_WhileATransactionIsOpen_Throws_AndKeepsTheOldHistory()
    {
        using var deck = Deck.Create();
        using var transaction = DeckTransaction.Begin(deck.Presentation);

        Assert.ThrowsExactly<InvalidOperationException>(() => deck.Presentation.EnableHistory(HistoryOptions.Default));

        transaction.Rollback();
        Assert.AreSame(deck.History, deck.Presentation.History);
        deck.Title.Name = "Renamed";
        Assert.ContainsSingle(deck.History.ChangeSets);
    }

    [TestMethod]
    public void RemovedShape_IsNoLongerTracked_AfterItsSetWasRecorded()
    {
        using var deck = Deck.Create();
        TextShape extra = AddTextShape(deck.Slide, "Extra");

        Assert.IsTrue(deck.Slide.Shapes.Shapes.Remove(extra));

        Assert.IsNull(extra.TrackedBy, "Only the open transaction tracks a detached subtree; the set holds the node itself.");
        int sets = deck.History.ChangeSets.Count;
        extra.Name = "Changed while detached";
        Assert.HasCount(sets, deck.History.ChangeSets, "A change of a detached node is not a change of the presentation.");
    }

    [TestMethod]
    public void Change_ThatDoesNotDescribeItself_IsASetThatCannotBeUndone()
    {
        using var deck = Deck.Create();

        _ = deck.Presentation.VersionStamp.Record(ChangeKind.Property, deck.Presentation, null);

        ChangeSet set = Assert.ContainsSingle(deck.History.ChangeSets);
        Assert.IsFalse(set.IsReversible);
        Assert.AreEqual(1, set.ChangeCount);
        Assert.AreEqual(ChangeSetSource.Call, set.Source);
    }

    // ---- Transactions and batches ----

    [TestMethod]
    public void AppliedBatch_IsOneBatchSet()
    {
        using var deck = Deck.Create();
        long before = deck.Presentation.Version;

        ApplyResult result = s_engine.Apply(
            deck.Presentation,
            [
                new AddBoxOperation { Slide = deck.SlideRef, Name = "B1" },
                new RenameShapeOperation { Target = deck.TitleRef, Name = "T2" },
                new RenameShapeOperation { Target = deck.TitleRef, Name = "T3" },
            ]);

        Assert.AreEqual(ApplyStatus.Applied, result.Status);
        ChangeSet set = Assert.ContainsSingle(deck.History.ChangeSets);
        Assert.AreEqual(ChangeSetSource.Batch, set.Source);
        Assert.IsNull(set.Label);
        Assert.AreEqual(1L, set.Id);
        Assert.AreEqual(before, set.VersionBefore);
        Assert.AreEqual(result.VersionAfter, set.VersionAfter);
        Assert.AreEqual(deck.Presentation.Version, set.VersionAfter);
        Assert.IsGreaterThanOrEqualTo(4, set.ChangeCount, "The shape and its name, and two renames.");
        Assert.IsTrue(set.IsReversible);
        Assert.AreEqual(set.SizeBytes, deck.History.UsedBytes);
        Assert.IsGreaterThan(216L, set.SizeBytes);
    }

    [TestMethod]
    public void DryRunAndRejectedBatches_RecordNothing()
    {
        using var deck = Deck.Create();

        ApplyResult dry = s_engine.Apply(
            deck.Presentation,
            [new RenameShapeOperation { Target = deck.TitleRef, Name = "T2" }],
            new ApplyOptions(DryRun: true));
        ApplyResult rejected = s_engine.Apply(
            deck.Presentation,
            [
                new RenameShapeOperation { Target = deck.TitleRef, Name = "T3" },
                new RenameShapeOperation { Target = deck.SlideRef + "/shape:4000", Name = "Missing" },
            ]);

        Assert.AreEqual(ApplyStatus.Applied, dry.Status);
        Assert.AreEqual(ApplyStatus.Rejected, rejected.Status);
        Assert.IsEmpty(deck.History.ChangeSets);
        Assert.AreEqual("Title", deck.Title.Name);
        Assert.AreEqual(0L, deck.History.UsedBytes);
    }

    [TestMethod]
    public void BatchThatChangesNothing_RecordsNoSet()
    {
        using var deck = Deck.Create();

        ApplyResult result = s_engine.Apply(deck.Presentation, []);

        Assert.AreEqual(ApplyStatus.Applied, result.Status);
        Assert.IsEmpty(deck.History.ChangeSets);
    }

    [TestMethod]
    public void RolledBackTransaction_RecordsNoSet_AndHistoryKeepsRecordingAfterIt()
    {
        using var deck = Deck.Create();
        IChangeJournal? ambient = deck.Presentation.VersionStamp.Journal;
        Assert.IsNotNull(ambient);

        using (var transaction = DeckTransaction.Begin(deck.Presentation))
        {
            Assert.AreNotSame(ambient, deck.Presentation.VersionStamp.Journal, "The transaction takes the journal over.");
            deck.Title.Name = "Rolled back";
            transaction.Rollback();
        }

        Assert.IsEmpty(deck.History.ChangeSets);
        Assert.AreSame(ambient, deck.Presentation.VersionStamp.Journal, "The ambient journal is back.");
        deck.Title.Name = "After";
        ChangeSet set = Assert.ContainsSingle(deck.History.ChangeSets);
        Assert.AreEqual(ChangeSetSource.Call, set.Source);
        Assert.AreEqual(1L, set.Id);
    }

    [TestMethod]
    public void CommittedTransaction_IsOneBatchSet_BetweenTheCallsBeforeAndAfterIt()
    {
        using var deck = Deck.Create();
        deck.Title.Name = "Name01";

        using (var transaction = DeckTransaction.Begin(deck.Presentation))
        {
            deck.Title.Name = "Name02";
            deck.Title.AltText = "Alt";
            _ = AddTextShape(deck.Slide, "Shape");
            ChangeSet committed = transaction.Commit();
            Assert.AreEqual(ChangeSetSource.Batch, committed.Source);
        }

        deck.Title.Name = "Name03";

        IReadOnlyList<ChangeSet> sets = deck.History.ChangeSets;
        Assert.HasCount(3, sets);
        CollectionAssert.AreEqual(
            new[] { ChangeSetSource.Call, ChangeSetSource.Batch, ChangeSetSource.Call },
            sets.Select(static set => set.Source).ToArray());
        CollectionAssert.AreEqual(new long[] { 1, 2, 3 }, sets.Select(static set => set.Id).ToArray());
        Assert.IsGreaterThanOrEqualTo(4, sets[1].ChangeCount);
        Assert.AreEqual(sets[0].VersionAfter, sets[1].VersionBefore);
        Assert.AreEqual(sets[1].VersionAfter, sets[2].VersionBefore);
    }

    [TestMethod]
    public void CommitWithoutChanges_RecordsNoSet()
    {
        using var deck = Deck.Create();

        using var transaction = DeckTransaction.Begin(deck.Presentation);
        ChangeSet committed = transaction.Commit();

        Assert.AreEqual(0, committed.ChangeCount);
        Assert.IsEmpty(deck.History.ChangeSets);
    }

    // ---- Scopes ----

    [TestMethod]
    public void Scope_JoinsTheCallsInsideIt_IntoOneSetWithItsLabel()
    {
        using var deck = Deck.Create();
        long before = deck.Presentation.Version;

        ChangeSet? set;
        using (ChangeSetScope scope = deck.History.BeginChangeSet("Restyle the title"))
        {
            Assert.IsTrue(scope.IsOpen);
            Assert.IsTrue(deck.History.IsScopeOpen);
            Assert.AreEqual("Restyle the title", scope.Label);
            deck.Title.Name = "Name01";
            _ = AddTextShape(deck.Slide, "Second");
            deck.Title.Name = "Name02";
            Assert.IsEmpty(deck.History.ChangeSets, "The set is recorded when the scope ends.");
            set = scope.End();
            Assert.IsFalse(scope.IsOpen);
            Assert.IsFalse(deck.History.IsScopeOpen);
        }

        Assert.IsNotNull(set);
        Assert.AreSame(set, Assert.ContainsSingle(deck.History.ChangeSets));
        Assert.AreEqual(ChangeSetSource.Scope, set.Source);
        Assert.AreEqual("Restyle the title", set.Label);
        Assert.AreEqual(1L, set.Id);
        Assert.AreEqual(before, set.VersionBefore);
        Assert.AreEqual(deck.Presentation.Version, set.VersionAfter);
        Assert.AreEqual(4, set.ChangeCount, "A rename, the insert of the shape, its name and a rename.");
        Assert.IsTrue(set.IsReversible);
        Assert.AreEqual(set.SizeBytes, deck.History.UsedBytes);
        Assert.IsGreaterThan(216L + 218L, set.SizeBytes);
    }

    [TestMethod]
    public void Scope_Disposed_RecordsTheSet()
    {
        using var deck = Deck.Create();

        using (deck.History.BeginChangeSet())
        {
            deck.Title.Name = "Name01";
            deck.Title.Name = "Name02";
        }

        ChangeSet set = Assert.ContainsSingle(deck.History.ChangeSets);
        Assert.AreEqual(ChangeSetSource.Scope, set.Source);
        Assert.IsNull(set.Label);
        Assert.AreEqual(2, set.ChangeCount);
        Assert.AreEqual(338L, set.SizeBytes, "96 for the set, 120 for the record of Title and 122 for the record of Name01.");
    }

    [TestMethod]
    public void Scope_WithoutChanges_RecordsNoSet()
    {
        using var deck = Deck.Create();

        ChangeSetScope scope = deck.History.BeginChangeSet("Nothing");
        ChangeSet? set = scope.End();

        Assert.IsNull(set);
        Assert.IsEmpty(deck.History.ChangeSets);
    }

    [TestMethod]
    public void NestedScopes_MakeOneSet_RecordedWhenTheOutermostEnds_WithItsLabel()
    {
        using var deck = Deck.Create();

        ChangeSetScope outer = deck.History.BeginChangeSet("Outer");
        deck.Title.Name = "Name01";
        ChangeSetScope inner = deck.History.BeginChangeSet("Inner");
        deck.Title.Name = "Name02";

        Assert.IsNull(inner.End(), "An inner scope joins the set of the outer one.");
        Assert.IsTrue(deck.History.IsScopeOpen);
        Assert.IsEmpty(deck.History.ChangeSets);
        deck.Title.Name = "Name03";
        ChangeSet? set = outer.End();

        Assert.IsNotNull(set);
        Assert.AreEqual("Outer", set.Label);
        Assert.AreEqual(3, set.ChangeCount);
        Assert.AreSame(set, Assert.ContainsSingle(deck.History.ChangeSets));
        Assert.IsFalse(deck.History.IsScopeOpen);
    }

    [TestMethod]
    public void Scope_EndedTwice_RecordsOnce_AndTheSecondEndReturnsNull()
    {
        using var deck = Deck.Create();
        ChangeSetScope scope = deck.History.BeginChangeSet();
        deck.Title.Name = "Name01";

        ChangeSet? first = scope.End();
        ChangeSet? second = scope.End();
        scope.Dispose();

        Assert.IsNotNull(first);
        Assert.IsNull(second);
        Assert.ContainsSingle(deck.History.ChangeSets);
    }

    [TestMethod]
    public void Scope_AroundABatchAndCalls_AbsorbsTheBatch_InOrder()
    {
        using var deck = Deck.Create();
        long before = deck.Presentation.Version;

        ChangeSet? set;
        using (ChangeSetScope scope = deck.History.BeginChangeSet("Mixed"))
        {
            deck.Slide.Name = "Slide name";
            ApplyResult result = s_engine.Apply(deck.Presentation, [new RenameShapeOperation { Target = deck.TitleRef, Name = "T2" }]);
            Assert.AreEqual(ApplyStatus.Applied, result.Status);
            deck.Title.AltText = "Alt";
            set = scope.End();
        }

        Assert.IsNotNull(set);
        Assert.AreSame(set, Assert.ContainsSingle(deck.History.ChangeSets), "The batch is part of the scope, not a set of its own.");
        Assert.AreEqual(ChangeSetSource.Scope, set.Source);
        Assert.AreEqual(3, set.ChangeCount, "The slide name, the rename of the batch and the alternative text.");
        Assert.AreEqual(before, set.VersionBefore);
        Assert.AreEqual(deck.Presentation.Version, set.VersionAfter);
        Assert.IsTrue(set.IsReversible);
    }

    [TestMethod]
    public void Scope_AroundARolledBackBatch_RecordsOnlyWhatStayed()
    {
        using var deck = Deck.Create();

        using (deck.History.BeginChangeSet())
        {
            deck.Title.Name = "Name01";
            ApplyResult dry = s_engine.Apply(
                deck.Presentation,
                [new RenameShapeOperation { Target = deck.TitleRef, Name = "T2" }],
                new ApplyOptions(DryRun: true));
            Assert.AreEqual(ApplyStatus.Applied, dry.Status);
        }

        ChangeSet set = Assert.ContainsSingle(deck.History.ChangeSets);
        Assert.AreEqual(1, set.ChangeCount);
        Assert.AreEqual("Name01", deck.Title.Name);
    }

    [TestMethod]
    public void BeginChangeSet_WhileATransactionIsOpen_Throws()
    {
        using var deck = Deck.Create();
        using var transaction = DeckTransaction.Begin(deck.Presentation);

        Assert.ThrowsExactly<InvalidOperationException>(() => deck.History.BeginChangeSet());

        Assert.IsFalse(deck.History.IsScopeOpen);
    }

    [TestMethod]
    public void BeginChangeSet_OnADisposedPresentation_Throws()
    {
        var deck = Deck.Create();
        PresentationHistory history = deck.History;
        deck.Dispose();

        Assert.ThrowsExactly<ObjectDisposedException>(() => history.BeginChangeSet());
    }

    [TestMethod]
    public void BeginTransaction_InsideAScope_FirstTakesTheCallsThatCameBefore()
    {
        using var deck = Deck.Create();
        ChangeSet? set;
        using (ChangeSetScope scope = deck.History.BeginChangeSet())
        {
            deck.Title.Name = "Name01";
            using (var transaction = DeckTransaction.Begin(deck.Presentation))
            {
                deck.Title.Name = "Name02";
                _ = transaction.Commit();
            }

            deck.Title.Name = "Name03";
            set = scope.End();
        }

        Assert.IsNotNull(set);
        Assert.AreEqual(3, set.ChangeCount);
        Assert.ContainsSingle(deck.History.ChangeSets);
    }

    // ---- Size accounting ----

    [TestMethod]
    public void SizeBytes_CountsTheOldStringByItsLength()
    {
        using var deck = Deck.Create();
        deck.Title.Name = new string('x', 100);
        deck.Title.Name = "Short";

        IReadOnlyList<ChangeSet> sets = deck.History.ChangeSets;

        Assert.AreEqual(216L, sets[0].SizeBytes, "The old name was Title: 96 + 8 + 64 + 8 + 8 + 22 + 10.");
        Assert.AreEqual(216L + (2L * 95L), sets[1].SizeBytes, "The old name had 100 characters, 95 more than Title, 2 bytes each.");
        Assert.AreEqual(sets[0].SizeBytes + sets[1].SizeBytes, deck.History.UsedBytes);
    }

    [TestMethod]
    public void SizeBytes_OfARemovedShape_CountsTheNodeThatTheSetKeepsAlive()
    {
        using var deck = Deck.Create();
        TextShape extra = AddTextShape(deck.Slide, "Extra");

        Assert.IsTrue(deck.Slide.Shapes.Shapes.Remove(extra));

        Assert.HasCount(3, deck.History.ChangeSets, "The insert, the name and the removal.");
        ChangeSet insert = deck.History.ChangeSets[0];
        ChangeSet remove = deck.History.ChangeSets[2];
        Assert.AreEqual(ChangeSetSource.Call, remove.Source);
        Assert.AreEqual(insert.SizeBytes + 256L, remove.SizeBytes, "A removal keeps the node alive: 256 bytes more than the insert of it.");
    }

    [TestMethod]
    public void SizeBytes_IncludesTheLabelOfAScope()
    {
        using var deck = Deck.Create();
        ChangeSet? plain;
        using (ChangeSetScope scope = deck.History.BeginChangeSet())
        {
            deck.Title.Name = "Name01";
            plain = scope.End();
        }

        ChangeSet? labeled;
        using (ChangeSetScope scope = deck.History.BeginChangeSet("Twelve chars"))
        {
            deck.Title.Name = "Name02";
            labeled = scope.End();
        }

        Assert.IsNotNull(plain);
        Assert.IsNotNull(labeled);
        Assert.AreEqual(plain.SizeBytes + 22L + 24L + 2L, labeled.SizeBytes, "The old names differ by one character; the label adds 22 + 2 * 12 bytes.");
    }

    // ---- MaxBytes ----

    [TestMethod]
    public void MaxBytes_DiscardsTheOldestSets_UntilTheHistoryFits()
    {
        // Five renames of 216, 218, 218, 218 and 218 bytes; the bound holds exactly the three newest, 3 * 218 = 654.
        using var deck = Deck.Create(maxBytes: 654);

        for (int i = 1; i <= 5; i++)
        {
            deck.Title.Name = "Name0" + i;
        }

        IReadOnlyList<ChangeSet> sets = deck.History.ChangeSets;
        CollectionAssert.AreEqual(new long[] { 3, 4, 5 }, sets.Select(static set => set.Id).ToArray());
        Assert.AreEqual(654L, deck.History.UsedBytes);
        Assert.AreEqual(2L, deck.History.EvictedCount);
        Assert.AreEqual(sets.Sum(static set => set.SizeBytes), deck.History.UsedBytes);
        Assert.AreEqual(deck.Presentation.Version, sets[2].VersionAfter);
    }

    [TestMethod]
    public void MaxBytes_OneByteLess_DiscardsOneMoreSet()
    {
        using var deck = Deck.Create(maxBytes: 653);

        for (int i = 1; i <= 5; i++)
        {
            deck.Title.Name = "Name0" + i;
        }

        CollectionAssert.AreEqual(new long[] { 4, 5 }, deck.History.ChangeSets.Select(static set => set.Id).ToArray());
        Assert.AreEqual(436L, deck.History.UsedBytes);
        Assert.AreEqual(3L, deck.History.EvictedCount);
        Assert.IsLessThanOrEqualTo(653L, deck.History.UsedBytes);
    }

    [TestMethod]
    public void MaxBytes_BelowTheSizeOfOneSet_DiscardsItAtOnce()
    {
        using var deck = Deck.Create(maxBytes: 100);

        deck.Title.Name = "Name01";

        Assert.IsEmpty(deck.History.ChangeSets);
        Assert.AreEqual(0L, deck.History.UsedBytes);
        Assert.AreEqual(1L, deck.History.EvictedCount);
    }

    [TestMethod]
    public void MaxBytes_AppliesToBatchesAndScopes_AndAScopeReturnsItsDiscardedSet()
    {
        using var deck = Deck.Create(maxBytes: 600);

        _ = s_engine.Apply(deck.Presentation, [new RenameShapeOperation { Target = deck.TitleRef, Name = "T2" }]);
        ChangeSet? scoped;
        using (ChangeSetScope scope = deck.History.BeginChangeSet())
        {
            for (int i = 0; i < 5; i++)
            {
                deck.Title.Name = "Name0" + i;
            }

            scoped = scope.End();
        }

        Assert.IsNotNull(scoped);
        Assert.IsGreaterThan(600L, scoped.SizeBytes);
        Assert.IsEmpty(deck.History.ChangeSets);
        Assert.AreEqual(0L, deck.History.UsedBytes);
        Assert.AreEqual(2L, deck.History.EvictedCount);
        Assert.AreEqual(2L, scoped.Id, "The set had its number before it was discarded; numbers are never reused.");
    }

    [TestMethod]
    public void Ids_AreNeverReused_AfterSetsWereDiscarded()
    {
        using var deck = Deck.Create(maxBytes: 436);

        for (int i = 1; i <= 4; i++)
        {
            deck.Title.Name = "Name0" + i;
        }

        CollectionAssert.AreEqual(new long[] { 3, 4 }, deck.History.ChangeSets.Select(static set => set.Id).ToArray());
    }

    /// <summary>A presentation with one slide and a text shape named "Title", and history turned on after the setup.</summary>
    private sealed class Deck : IDisposable
    {
        private Deck(Presentation presentation, Slide slide, TextShape title, PresentationHistory history)
        {
            Presentation = presentation;
            Slide = slide;
            Title = title;
            History = history;
        }

        public Presentation Presentation { get; }

        public Slide Slide { get; }

        public TextShape Title { get; }

        public PresentationHistory History { get; }

        public string SlideRef => "slide:" + Id(Slide.Id);

        public string TitleRef => SlideRef + "/shape:" + Id(Title.Id);

        public static Deck Create(long maxBytes = HistoryOptions.DefaultMaxBytes)
        {
            Presentation presentation = NewPresentation();
            Slide slide = AddSlide(presentation);
            TextShape title = AddTextShape(slide, "Title");

            // Removing a shape reads the comment collection, which is created on first read; create it before history starts.
            _ = slide.Comments;
            PresentationHistory history = presentation.EnableHistory(new HistoryOptions { MaxBytes = maxBytes });
            return new Deck(presentation, slide, title, history);
        }

        public void Dispose()
        {
            Presentation.Dispose();
        }
    }
}
