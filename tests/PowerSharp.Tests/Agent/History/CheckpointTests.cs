// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.History;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Operations;
using static PowerSharp.Tests.Agent.Refs.RefFixtures;

namespace PowerSharp.Tests.Agent.History;

/// <summary>
/// Tests of the checkpoints of the history (T38.06.04, FR-AIX-151): <c>Checkpoint(name)</c> marks the present state, the list shows the marks in
/// the order they were made, and <c>UndoTo(name)</c> undoes change sets, newest first, until the marked state is back.
/// </summary>
/// <remarks>
/// <para>
/// Each rename of the shape "Title" to "NameNN" is one change set, numbered from 1, so the expected state after any step is its name. The
/// sizes in the eviction test are those worked out in <see cref="ChangeSetTests"/>: the first rename takes 216 bytes and each later one 218.
/// </para>
/// <para>
/// The deck is built before history is turned on, so that the setup is not part of the history, as when a loaded deck is edited.
/// </para>
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-151")]
public sealed class CheckpointTests
{
    private static readonly OperationEngine s_engine = new(new OperationRegistryBuilder().Add(new EngineTestModule()).Build());

    // ---- Checkpoint and the list ----

    [TestMethod]
    public void Checkpoint_MarksTheNewestChangeSet_AndIsListedInTheOrderItWasMade()
    {
        using var deck = Deck.Create();
        deck.Rename(1);
        deck.Rename(2);
        long versionAtFirst = deck.Presentation.Version;

        HistoryCheckpoint first = deck.History.Checkpoint("first");
        deck.Rename(3);
        HistoryCheckpoint second = deck.History.Checkpoint("second");

        Assert.AreEqual("first", first.Name);
        Assert.AreEqual(2L, first.ChangeSetId);
        Assert.AreEqual(versionAtFirst, first.Version);
        Assert.AreEqual(3L, second.ChangeSetId);
        Assert.AreEqual(deck.Presentation.Version, second.Version);
        Assert.HasCount(2, deck.History.Checkpoints);
        Assert.AreSame(first, deck.History.Checkpoints[0]);
        Assert.AreSame(second, deck.History.Checkpoints[1]);
    }

    [TestMethod]
    public void Checkpoint_ChangesNothing_NotTheVersionNorTheChangeSets()
    {
        using var deck = Deck.Create();
        deck.Rename(1);
        long version = deck.Presentation.Version;

        _ = deck.History.Checkpoint("mark");

        Assert.AreEqual(version, deck.Presentation.Version);
        Assert.HasCount(1, deck.History.ChangeSets);
        Assert.AreEqual(216L, deck.History.UsedBytes);
        Assert.IsEmpty(deck.History.UndoneChangeSets);
    }

    [TestMethod]
    public void Checkpoint_OnAnEmptyHistory_MarksTheStart_AndUndoToGoesBackToIt()
    {
        using var deck = Deck.Create();
        long version = deck.Presentation.Version;

        HistoryCheckpoint start = deck.History.Checkpoint("start");
        deck.Rename(1);
        deck.Rename(2);
        int undone = deck.History.UndoTo("start");

        Assert.AreEqual(0L, start.ChangeSetId);
        Assert.AreEqual(version, start.Version);
        Assert.AreEqual(2, undone);
        Assert.AreEqual("Title", deck.Title.Name);
        Assert.IsEmpty(deck.History.ChangeSets);
        Assert.HasCount(2, deck.History.UndoneChangeSets);
    }

    [TestMethod]
    public void Checkpoint_UnderANameInUse_MovesTheMarkToThePresentState()
    {
        using var deck = Deck.Create();
        deck.Rename(1);
        HistoryCheckpoint old = deck.History.Checkpoint("a");
        _ = deck.History.Checkpoint("b");
        deck.Rename(2);

        HistoryCheckpoint moved = deck.History.Checkpoint("a");

        Assert.AreEqual(1L, old.ChangeSetId, "A checkpoint is read-only.");
        Assert.AreEqual(2L, moved.ChangeSetId);
        Assert.AreEqual("b,a", Names(deck.History));
        Assert.AreEqual(0, deck.History.UndoTo("a"));
    }

    [TestMethod]
    public void Checkpoint_Names_AreComparedOrdinally()
    {
        using var deck = Deck.Create();

        _ = deck.History.Checkpoint("Mark");
        _ = deck.History.Checkpoint("mark");

        Assert.HasCount(2, deck.History.Checkpoints);
    }

    [TestMethod]
    public void Checkpoint_InvalidName_Throws()
    {
        using var deck = Deck.Create();

        Assert.ThrowsExactly<ArgumentNullException>(() => deck.History.Checkpoint(null!));
        Assert.ThrowsExactly<ArgumentException>(() => deck.History.Checkpoint(string.Empty));
        Assert.ThrowsExactly<ArgumentException>(() => deck.History.Checkpoint(new string('x', 257)));
        Assert.IsEmpty(deck.History.Checkpoints);

        HistoryCheckpoint longest = deck.History.Checkpoint(new string('x', 256));

        Assert.AreEqual(256, PresentationHistory.MaxCheckpointNameLength);
        Assert.AreEqual(256, longest.Name.Length);
    }

    // ---- UndoTo ----

    [TestMethod]
    public void UndoTo_UndoesTheSetsAfterTheMark_NewestFirst_AsOneVersionStepEach()
    {
        using var deck = Deck.Create();
        deck.Rename(1);
        deck.Rename(2);
        _ = deck.History.Checkpoint("mark");
        deck.Rename(3);
        deck.Rename(4);
        long version = deck.Presentation.Version;

        int undone = deck.History.UndoTo("mark");

        Assert.AreEqual(2, undone);
        Assert.AreEqual("Name02", deck.Title.Name);
        CollectionAssert.AreEqual(new long[] { 1, 2 }, deck.History.ChangeSets.Select(static set => set.Id).ToArray());
        CollectionAssert.AreEqual(new long[] { 4, 3 }, deck.History.UndoneChangeSets.Select(static set => set.Id).ToArray());
        Assert.AreEqual(version + 2, deck.Presentation.Version, "Each undone set is one change of the presentation, as with Undo.");
        Assert.HasCount(1, deck.History.Checkpoints, "The checkpoint stays.");
    }

    [TestMethod]
    public void UndoTo_ThenRedo_BringsTheSetsBackOldestFirst_AndKeepsTheCheckpoint()
    {
        using var deck = Deck.Create();
        deck.Rename(1);
        _ = deck.History.Checkpoint("mark");
        deck.Rename(2);
        deck.Rename(3);

        _ = deck.History.UndoTo("mark");
        Assert.AreEqual("Name01", deck.Title.Name);
        _ = deck.History.Redo();
        Assert.AreEqual("Name02", deck.Title.Name);
        _ = deck.History.Redo();
        Assert.AreEqual("Name03", deck.Title.Name);

        Assert.AreEqual(2, deck.History.UndoTo("mark"), "The checkpoint was kept while its sets were undone and redone.");
        Assert.AreEqual("Name01", deck.Title.Name);
    }

    [TestMethod]
    public void UndoTo_AtTheMark_DoesNothing()
    {
        using var deck = Deck.Create();
        deck.Rename(1);
        _ = deck.History.Checkpoint("mark");
        long version = deck.Presentation.Version;

        int undone = deck.History.UndoTo("mark");

        Assert.AreEqual(0, undone);
        Assert.AreEqual(version, deck.Presentation.Version);
        Assert.AreEqual("Name01", deck.Title.Name);
        Assert.HasCount(1, deck.History.ChangeSets);
    }

    [TestMethod]
    public void UndoTo_TakesBackAnInsertedShape_AndAnAppliedBatch()
    {
        using var deck = Deck.Create();
        _ = deck.History.Checkpoint("clean");
        TextShape added = AddTextShape(deck.Slide, "Added");
        _ = s_engine.Apply(deck.Presentation, [new RenameShapeOperation { Target = deck.TitleRef, Name = "Renamed" }]);
        Assert.AreSame(deck.Slide.Shapes, added.Tree);
        Assert.AreEqual("Renamed", deck.Title.Name);

        int sets = deck.History.ChangeSets.Count;
        Assert.IsGreaterThanOrEqualTo(2, sets, "The insertion and the batch are at least two sets.");

        int undone = deck.History.UndoTo("clean");

        Assert.AreEqual(sets, undone);
        Assert.IsEmpty(deck.History.ChangeSets);
        Assert.IsNull(added.Parent);
        Assert.AreEqual("Title", deck.Title.Name);
    }

    [TestMethod]
    public void UndoTo_AMarkThatIsAhead_Throws_AndChangesNothing()
    {
        using var deck = Deck.Create();
        deck.Rename(1);
        deck.Rename(2);
        _ = deck.History.Checkpoint("late");
        _ = deck.History.Undo();
        long version = deck.Presentation.Version;

        Assert.ThrowsExactly<InvalidOperationException>(() => deck.History.UndoTo("late"));

        Assert.AreEqual(version, deck.Presentation.Version);
        Assert.AreEqual("Name01", deck.Title.Name);
        Assert.HasCount(1, deck.History.ChangeSets);
        Assert.HasCount(1, deck.History.UndoneChangeSets);

        _ = deck.History.Redo();

        Assert.AreEqual(0, deck.History.UndoTo("late"));
    }

    [TestMethod]
    public void UndoTo_UnknownName_Throws()
    {
        using var deck = Deck.Create();
        deck.Rename(1);
        _ = deck.History.Checkpoint("mark");

        Assert.ThrowsExactly<ArgumentNullException>(() => deck.History.UndoTo(null!));
        Assert.ThrowsExactly<ArgumentException>(() => deck.History.UndoTo("Mark"));
        Assert.AreEqual("Name01", deck.Title.Name);
        Assert.HasCount(1, deck.History.ChangeSets);
    }

    [TestMethod]
    public void UndoTo_ThroughASetThatCannotBeUndone_Throws_AndChangesNothing()
    {
        using var deck = Deck.Create();
        deck.Rename(1);
        _ = deck.History.Checkpoint("mark");
        _ = deck.Presentation.VersionStamp.Record(ChangeKind.Property, deck.Presentation, null);
        deck.Rename(2);
        long version = deck.Presentation.Version;

        Assert.ThrowsExactly<InvalidOperationException>(() => deck.History.UndoTo("mark"));

        Assert.AreEqual(version, deck.Presentation.Version);
        Assert.AreEqual("Name02", deck.Title.Name);
        Assert.HasCount(3, deck.History.ChangeSets);
        Assert.IsEmpty(deck.History.UndoneChangeSets);
    }

    // ---- When a checkpoint goes ----

    [TestMethod]
    public void NewChangeSet_AfterAnUndo_DropsTheCheckpointsThatCanNoLongerBeReached()
    {
        using var deck = Deck.Create();
        deck.Rename(1);
        deck.Rename(2);
        _ = deck.History.Checkpoint("early");
        deck.Rename(3);
        _ = deck.History.Checkpoint("late");
        Assert.AreEqual(1, deck.History.UndoTo("early"));
        Assert.HasCount(2, deck.History.Checkpoints);

        deck.Rename(4);

        Assert.AreEqual("early", Names(deck.History));
        Assert.AreEqual(1, deck.History.UndoTo("early"));
        Assert.AreEqual("Name02", deck.Title.Name);
    }

    [TestMethod]
    public void Eviction_DropsTheCheckpointsBeforeTheOldestStateThatUndoCanReach()
    {
        // Five renames of 216, 218, 218, 218 and 218 bytes; the bound holds the three newest after the fifth, 3 * 218 = 654.
        using var deck = Deck.Create(maxBytes: 654);
        deck.Rename(1);
        _ = deck.History.Checkpoint("after1");
        deck.Rename(2);
        _ = deck.History.Checkpoint("after2");
        deck.Rename(3);
        _ = deck.History.Checkpoint("after3");
        deck.Rename(4);

        Assert.AreEqual(
            "after1,after2,after3",
            Names(deck.History),
            "Set 1 is gone, but the state after it is the start of the history that is kept.");

        deck.Rename(5);

        Assert.AreEqual("after2,after3", Names(deck.History));
        CollectionAssert.AreEqual(new long[] { 3, 4, 5 }, deck.History.ChangeSets.Select(static set => set.Id).ToArray());
        Assert.AreEqual(3, deck.History.UndoTo("after2"));
        Assert.AreEqual("Name02", deck.Title.Name);
        Assert.IsEmpty(deck.History.ChangeSets);
    }

    [TestMethod]
    public void Checkpoint_OnAHistoryWhoseSetsWereAllDiscarded_MarksThePresentState_UntilTheNextSetIsDiscarded()
    {
        using var deck = Deck.Create(maxBytes: 100);
        deck.Rename(1);
        Assert.IsEmpty(deck.History.ChangeSets);

        HistoryCheckpoint mark = deck.History.Checkpoint("now");

        Assert.AreEqual(1L, mark.ChangeSetId, "The number of the last set that was discarded.");
        Assert.AreEqual(0, deck.History.UndoTo("now"));
        Assert.AreEqual("Name01", deck.Title.Name);

        deck.Rename(2);

        Assert.IsEmpty(deck.History.Checkpoints, "The next set was discarded at once, so the marked state cannot be reached any more.");
        Assert.IsEmpty(deck.History.ChangeSets);
    }

    // ---- Refusals ----

    [TestMethod]
    public void CheckpointAndUndoTo_WhileAScopeIsOpen_Throw()
    {
        using var deck = Deck.Create();
        deck.Rename(1);
        _ = deck.History.Checkpoint("mark");

        using (deck.History.BeginChangeSet())
        {
            deck.Rename(2);
            Assert.ThrowsExactly<InvalidOperationException>(() => deck.History.Checkpoint("inside"));
            Assert.ThrowsExactly<InvalidOperationException>(() => deck.History.UndoTo("mark"));
        }

        Assert.HasCount(1, deck.History.Checkpoints);
        Assert.AreEqual(1, deck.History.UndoTo("mark"));
    }

    [TestMethod]
    public void CheckpointAndUndoTo_OnAReplacedHistory_Throw()
    {
        using var deck = Deck.Create();
        deck.Rename(1);
        _ = deck.History.Checkpoint("mark");
        PresentationHistory first = deck.History;

        PresentationHistory second = deck.Presentation.EnableHistory(HistoryOptions.Default);

        Assert.ThrowsExactly<InvalidOperationException>(() => first.Checkpoint("again"));
        Assert.ThrowsExactly<InvalidOperationException>(() => first.UndoTo("mark"));
        Assert.IsEmpty(second.Checkpoints, "A new history starts without checkpoints.");
        Assert.AreEqual("Name01", deck.Title.Name);
    }

    private static string Names(PresentationHistory history)
    {
        return string.Join(',', history.Checkpoints.Select(static item => item.Name));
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

        /// <summary>Renames the title to "Name" and the two-digit number: one change set.</summary>
        public void Rename(int number)
        {
            Title.Name = "Name" + number.ToString("00", CultureInfo.InvariantCulture);
        }

        public void Dispose()
        {
            Presentation.Dispose();
        }
    }
}
