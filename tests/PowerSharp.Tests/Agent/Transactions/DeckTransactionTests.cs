// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Animation;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using static PowerSharp.Tests.Agent.Refs.RefFixtures;

namespace PowerSharp.Tests.Agent.Transactions;

/// <summary>
/// Tests of <see cref="DeckTransaction"/> (T38.03.06, FR-AIX-031, FR-AIX-140): every mutation inside a transaction records a reversible
/// change, savepoints nest, rollback restores the exact model and commit publishes the changes once.
/// </summary>
/// <remarks>
/// The task asks to compare saved bytes after a rollback; the PPTX writer is still a stub (E21), so the tests compare
/// <see cref="ModelStateDump"/>, which reads every field of every reachable object by reflection, object identity included.
/// </remarks>
[TestClass]
public sealed class DeckTransactionTests
{
    // ---- Exact rollback ----

    [TestMethod]
    public void Rollback_AfterChangingEveryNodeKind_RestoresTheExactModel()
    {
        using Presentation presentation = NewPresentation();
        var deck = Deck.Build(presentation);
        var dump = new ModelStateDump();
        string before = dump.Dump(presentation);

        using (var transaction = DeckTransaction.Begin(presentation))
        {
            deck.ChangeEverything();
            Assert.IsTrue(transaction.IsReversible, Describe(transaction.IrreversibleChanges));
            Assert.IsGreaterThan(30, transaction.Changes.Count, "Every mutation records at least one change.");
            Assert.AreNotEqual(before, dump.Dump(presentation), "The mutations changed the model.");
            transaction.Rollback();
            Assert.AreEqual(DeckTransactionState.RolledBack, transaction.State);
        }

        ModelStateDump.AssertSame(before, dump.Dump(presentation));
        deck.AssertIdentitiesKept();
    }

    [TestMethod]
    public void Dispose_OfAnOpenTransaction_RollsItBack()
    {
        using Presentation presentation = NewPresentation();
        var deck = Deck.Build(presentation);
        var dump = new ModelStateDump();
        string before = dump.Dump(presentation);

        using (DeckTransaction.Begin(presentation))
        {
            deck.ChangeEverything();
        }

        ModelStateDump.AssertSame(before, dump.Dump(presentation));
        Assert.IsNull(DeckTransaction.GetOpen(presentation));
    }

    [TestMethod]
    public void Rollback_OfAMoveIntoANewGroup_AfterTheShapeWasChangedWhileDetached_RestoresIt()
    {
        using Presentation presentation = NewPresentation();
        var deck = Deck.Build(presentation);
        var dump = new ModelStateDump();
        string before = dump.Dump(presentation);
        Slide second = presentation.Slides[1];

        using var transaction = DeckTransaction.Begin(presentation);
        TextShape moved = deck.Title;
        Assert.IsTrue(deck.First.Shapes.Shapes.Remove(moved));
        moved.Name = "Changed while detached";
        moved.EnsureTextBody().Paragraphs[0].AppendRun(" more");
        var group = new GroupShape();
        group.Name = "New group";
        group.Shapes.Add(moved);
        moved.AltText = "Changed inside the new group";
        second.Shapes.Shapes.Add(group);
        Assert.AreNotEqual(0u, deck.Title.Id);
        Assert.IsTrue(transaction.IsReversible, Describe(transaction.IrreversibleChanges));
        transaction.Rollback();

        ModelStateDump.AssertSame(before, dump.Dump(presentation));
        Assert.AreSame(deck.First.Shapes, moved.Tree);
        Assert.IsFalse(group.Presentation is not null, "The new group is detached again.");
        Assert.IsNull(group.Parent);
    }

    [TestMethod]
    public void Rollback_RestoresTheAnchorsOfPreservedContent_AfterChildrenAroundThemChanged()
    {
        using Presentation presentation = NewPresentation();
        var deck = Deck.Build(presentation);
        TextBody body = deck.Title.EnsureTextBody();
        PreservedPayload after0 = Payload("after0", PreservedAnchor.AfterChild(0));
        PreservedPayload before1 = Payload("before1", PreservedAnchor.BeforeChild(1));
        body.Preserved.Add(after0);
        body.Preserved.Add(before1);
        PreservedPayload[] anchorsBefore = [.. body.Preserved];
        var dump = new ModelStateDump();
        string before = dump.Dump(presentation);

        using var transaction = DeckTransaction.Begin(presentation);
        body.RemoveParagraphAt(0);
        _ = body.InsertParagraph(0, "Inserted");
        body.MoveParagraph(0, body.Paragraphs.Count - 1);
        body.Preserved.Add(Payload("added", PreservedAnchor.ExtensionList));
        Assert.IsTrue(body.Preserved.Remove(after0));
        transaction.Rollback();

        CollectionAssert.AreEqual(anchorsBefore, body.Preserved.ToArray());
        ModelStateDump.AssertSame(before, dump.Dump(presentation));
    }

    [TestMethod]
    public void Rollback_OfAReplacedBlob_RestoresTheBlobReference()
    {
        using Presentation presentation = NewPresentation();
        CustomXmlPart part = presentation.CustomXmlParts.Add("<a/>");
        var dump = new ModelStateDump();
        string before = dump.Dump(presentation);

        using var transaction = DeckTransaction.Begin(presentation);
        part.SetXml("<b>changed</b>");
        Assert.AreEqual("<b>changed</b>", part.GetXml());
        transaction.Rollback();

        Assert.AreEqual("<a/>", part.GetXml());
        ModelStateDump.AssertSame(before, dump.Dump(presentation));
    }

    [TestMethod]
    public void Rollback_OfSlotChanges_PutsTheOldChildBackAndDetachesTheNewOne()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        TextShape shape = AddTextShape(slide, "No body yet");
        var dump = new ModelStateDump();
        string before = dump.Dump(presentation);

        using var transaction = DeckTransaction.Begin(presentation);
        TextBody body = shape.EnsureTextBody();
        Assert.AreSame(shape, body.Parent);
        Assert.AreEqual(ChangeRecordKind.Slot, transaction.Changes[^1].Kind);
        transaction.Rollback();

        Assert.IsNull(shape.TextBody);
        Assert.IsNull(body.Parent);
        ModelStateDump.AssertSame(before, dump.Dump(presentation));
    }

    [TestMethod]
    public void Rollback_OfSlotsHeldInAnArray_RestoresTheLevelsOfAListStyle()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        ListStyle listStyle = AddTextShape(slide, "Text").EnsureTextBody().ListStyle;
        ParagraphProperties second = listStyle.GetOrCreateLevel(1);
        var dump = new ModelStateDump();
        string before = dump.Dump(presentation);

        using var transaction = DeckTransaction.Begin(presentation);
        ParagraphProperties first = listStyle.GetOrCreateLevel(0);
        listStyle.ClearLevel(1);
        _ = listStyle.GetOrCreateDefaultLevel();
        Assert.IsTrue(transaction.IsReversible, Describe(transaction.IrreversibleChanges));
        transaction.Rollback();

        Assert.IsNull(listStyle.GetLevel(0));
        Assert.IsNull(first.Parent);
        Assert.AreSame(second, listStyle.GetLevel(1));
        Assert.AreSame(listStyle, second.Parent);
        ModelStateDump.AssertSame(before, dump.Dump(presentation));
    }

    // ---- Savepoints ----

    [TestMethod]
    public void RollbackTo_UndoesOnlyTheChangesAfterTheSavepoint_AndKeepsTheTransactionOpen()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        TextShape shape = AddTextShape(slide, "Original");

        // Removing a shape reads the comments of its slide, which creates the collection on first use; create it before the dump.
        _ = slide.Comments;
        var dump = new ModelStateDump();

        using var transaction = DeckTransaction.Begin(presentation);
        shape.Name = "First change";
        string atSavepoint = dump.Dump(presentation);
        int changesAtSavepoint = transaction.Changes.Count;
        Savepoint savepoint = transaction.CreateSavepoint("op1");
        shape.Name = "Second change";
        _ = AddTextShape(slide, "Added after the savepoint");
        transaction.RollbackTo(savepoint);

        ModelStateDump.AssertSame(atSavepoint, dump.Dump(presentation));
        Assert.AreEqual(changesAtSavepoint, transaction.Changes.Count);
        Assert.IsTrue(transaction.IsOpen);
        Assert.IsTrue(savepoint.IsActive, "Rolling back to a savepoint keeps it.");

        shape.Name = "Third change";
        _ = transaction.Commit();
        Assert.AreEqual("Third change", shape.Name);
        Assert.AreEqual(1, slide.Shapes.Shapes.Count);
    }

    [TestMethod]
    public void Savepoints_Nest_AndRollingBackToAnOuterOneEndsTheInnerOnes()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        TextShape shape = AddTextShape(slide, "0");

        using var transaction = DeckTransaction.Begin(presentation);
        Savepoint outer = transaction.CreateSavepoint("outer");
        shape.Name = "1";
        Savepoint middle = transaction.CreateSavepoint("middle");
        shape.Name = "2";
        Savepoint inner = transaction.CreateSavepoint("inner");
        shape.Name = "3";
        Assert.AreEqual(0, outer.Depth);
        Assert.AreEqual(2, inner.Depth);
        CollectionAssert.AreEqual(new[] { outer, middle, inner }, transaction.Savepoints.ToArray());

        transaction.RollbackTo(inner);
        Assert.AreEqual("2", shape.Name);
        transaction.RollbackTo(outer);
        Assert.AreEqual("0", shape.Name);
        Assert.IsFalse(middle.IsActive);
        Assert.IsFalse(inner.IsActive);
        Assert.IsTrue(outer.IsActive);
        Assert.ThrowsExactly<ArgumentException>(() => transaction.RollbackTo(middle));
        CollectionAssert.AreEqual(new[] { outer }, transaction.Savepoints.ToArray());
    }

    [TestMethod]
    public void Release_KeepsTheChanges_AndEndsTheSavepointAndTheOnesInsideIt()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        TextShape shape = AddTextShape(slide, "0");

        using var transaction = DeckTransaction.Begin(presentation);
        Savepoint outer = transaction.CreateSavepoint();
        shape.Name = "1";
        Savepoint inner = transaction.CreateSavepoint();
        shape.Name = "2";
        transaction.Release(outer);

        Assert.AreEqual("2", shape.Name);
        Assert.IsFalse(outer.IsActive);
        Assert.IsFalse(inner.IsActive);
        Assert.IsEmpty(transaction.Savepoints);
        transaction.Rollback();
        Assert.AreEqual("0", shape.Name, "Released changes still belong to the transaction.");
    }

    [TestMethod]
    public void Savepoint_OfAnotherTransaction_IsRefused()
    {
        using Presentation first = NewPresentation();
        using Presentation second = NewPresentation();
        using var one = DeckTransaction.Begin(first);
        using var two = DeckTransaction.Begin(second);
        Savepoint foreign = two.CreateSavepoint();

        Assert.ThrowsExactly<ArgumentException>(() => one.RollbackTo(foreign));
        Assert.ThrowsExactly<ArgumentException>(() => one.Release(foreign));
        Assert.ThrowsExactly<ArgumentNullException>(() => one.RollbackTo(null!));
    }

    // ---- Commit and publication ----

    [TestMethod]
    public void Commit_PublishesTheChangesOnce_AndKeepsThem()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        TextShape shape = AddTextShape(slide, "Before");
        var published = new List<ChangeSet>();
        DeckTransactionEvents.Of(presentation).Committed += published.Add;
        long versionBefore = presentation.Version;

        var transaction = DeckTransaction.Begin(presentation);
        Savepoint savepoint = transaction.CreateSavepoint();
        shape.Name = "After";
        TextShape added = AddTextShape(slide, "Added");
        transaction.Release(savepoint);
        Assert.IsEmpty(published, "Nothing is published before the commit.");
        ChangeSet changes = transaction.Commit();

        Assert.HasCount(1, published);
        Assert.AreSame(changes, published[0]);
        Assert.AreEqual(versionBefore, changes.VersionBefore);
        Assert.AreEqual(presentation.Version, changes.VersionAfter);
        Assert.IsTrue(changes.IsReversible);
        CollectionAssert.AreEqual(transaction.Changes.ToArray(), changes.Records.ToArray());
        Assert.AreEqual("After", shape.Name);
        Assert.AreSame(slide.Shapes, added.Tree);
        Assert.AreEqual(DeckTransactionState.Committed, transaction.State);
        Assert.ThrowsExactly<InvalidOperationException>(() => transaction.Commit());
        Assert.ThrowsExactly<InvalidOperationException>(() => transaction.Rollback());
        Assert.ThrowsExactly<InvalidOperationException>(() => transaction.CreateSavepoint());
        transaction.Dispose();
        Assert.HasCount(1, published, "A commit publishes exactly once.");

        shape.Name = "Outside any transaction";
        Assert.HasCount(1, published);
    }

    [TestMethod]
    public void Rollback_PublishesNothing()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        TextShape shape = AddTextShape(slide, "Before");
        int published = 0;
        DeckTransactionEvents.Of(presentation).Committed += _ => published++;

        using (var transaction = DeckTransaction.Begin(presentation))
        {
            shape.Name = "After";
            transaction.Rollback();
        }

        Assert.AreEqual(0, published);
    }

    [TestMethod]
    public void ChangeRecords_DescribeEachMutation_InOrder()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        TextShape first = AddTextShape(slide, "First");
        TextShape second = AddTextShape(slide, "Second");

        using var transaction = DeckTransaction.Begin(presentation);
        first.Name = "Renamed";
        slide.Shapes.Shapes.Move(0, 1);
        Assert.IsTrue(slide.Shapes.Shapes.Remove(second));
        var added = new TextShape();
        slide.Shapes.Shapes.Add(added);
        slide.Shapes.Shapes.Clear();

        ChangeRecord[] records = [.. transaction.Changes.Where(static record => record.Kind != ChangeRecordKind.Property || record.Node is TextShape { Name: "Renamed" } or TextShape { Name: "First" })];
        Assert.AreEqual(ChangeRecordKind.Property, records[0].Kind);
        Assert.AreSame(first, records[0].Node);
        Assert.AreEqual("First", ((FieldChangeRecord<string>)records[0]).OldValue);
        var move = (CollectionChangeRecord)transaction.Changes.Single(static record => record.Kind == ChangeRecordKind.Move);
        Assert.AreEqual(0, move.PreviousIndex);
        Assert.AreEqual(1, move.Index);
        Assert.AreSame(first, move.Node);
        Assert.AreSame(slide.Shapes, move.Scope);
        ChangeRecord remove = transaction.Changes.Single(static record => record.Kind == ChangeRecordKind.Remove);
        Assert.AreSame(second, remove.Node);
        ChangeRecord insert = transaction.Changes.Single(static record => record.Kind == ChangeRecordKind.Insert);
        Assert.AreSame(added, insert.Node);
        var clear = (CollectionChangeRecord)transaction.Changes.Single(static record => record.Kind == ChangeRecordKind.Clear);
        CollectionAssert.AreEqual(new ModelNode[] { first, added }, clear.Removed.ToArray());
        Assert.IsTrue(transaction.Changes.All(static record => record.IsReversible));
    }

    // ---- Guards ----

    [TestMethod]
    public void Begin_WhileATransactionIsOpen_Throws_AndBeginAfterTheEndWorks()
    {
        using Presentation presentation = NewPresentation();
        var transaction = DeckTransaction.Begin(presentation);
        Assert.AreSame(transaction, DeckTransaction.GetOpen(presentation));
        Assert.ThrowsExactly<InvalidOperationException>(() => DeckTransaction.Begin(presentation));
        transaction.Rollback();

        using var next = DeckTransaction.Begin(presentation);
        Assert.AreSame(next, DeckTransaction.GetOpen(presentation));
    }

    [TestMethod]
    public void Begin_OnADisposedPresentation_Throws()
    {
        Presentation presentation = NewPresentation();
        presentation.Dispose();
        Assert.ThrowsExactly<ObjectDisposedException>(() => DeckTransaction.Begin(presentation));
        Assert.ThrowsExactly<ArgumentNullException>(() => DeckTransaction.Begin(null!));
    }

    [TestMethod]
    public void Version_KeepsGrowing_AndARollbackIsOneChange()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        TextShape shape = AddTextShape(slide, "0");
        var seen = new List<long>();
        presentation.VersionStamp.Changed += change => seen.Add(change.Version);
        long start = presentation.Version;

        using var transaction = DeckTransaction.Begin(presentation);
        shape.Name = "1";
        shape.AltText = "alt";
        _ = AddTextShape(slide, "added");
        Assert.AreEqual(start + 4, presentation.Version, "Adding a named shape is two changes.");
        transaction.Rollback();

        Assert.AreEqual(start + 5, presentation.Version, "The rollback is one recorded change, so caches keyed by the version recompute.");
        CollectionAssert.AreEqual(new[] { start + 1, start + 2, start + 3, start + 4, start + 5 }, seen);
    }

    [TestMethod]
    public void EmptyTransaction_RollsBackWithoutAChange()
    {
        using Presentation presentation = NewPresentation();
        long start = presentation.Version;
        using var transaction = DeckTransaction.Begin(presentation);
        transaction.Rollback();
        Assert.AreEqual(start, presentation.Version);
    }

    [TestMethod]
    public void MutationThatDoesNotDescribeItself_IsReportedAsIrreversible()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        TextShape shape = AddTextShape(slide, "0");
        int firstSlideNumber = presentation.FirstSlideNumber;

        using var transaction = DeckTransaction.Begin(presentation);
        shape.Name = "1";
        UnjournaledChange.SetFirstSlideNumber(presentation, firstSlideNumber + 4);
        Assert.IsFalse(transaction.IsReversible);
        ChangeRecord irreversible = transaction.IrreversibleChanges.Single();
        Assert.AreEqual(ChangeRecordKind.Irreversible, irreversible.Kind);
        Assert.AreSame(presentation, irreversible.Scope);
        transaction.Rollback();

        Assert.AreEqual("0", shape.Name, "The reversible changes are undone.");
        Assert.AreEqual(firstSlideNumber + 4, presentation.FirstSlideNumber, "The irreversible change stays, as reported.");
    }

    [TestMethod]
    public void IrreversibleChanges_AfterASavepoint_AreForgottenWhenItIsRolledBackTo()
    {
        using Presentation presentation = NewPresentation();
        using var transaction = DeckTransaction.Begin(presentation);
        Savepoint savepoint = transaction.CreateSavepoint();
        UnjournaledChange.SetFirstSlideNumber(presentation, 7);
        Assert.IsFalse(transaction.IsReversible);
        transaction.RollbackTo(savepoint);
        Assert.IsTrue(transaction.IsReversible);
        Assert.IsEmpty(transaction.IrreversibleChanges);
    }

    [TestMethod]
    public void WithoutATransaction_TheModelRecordsNothing_AndDetachedNodesAreNotTracked()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        TextShape shape = AddTextShape(slide, "0");
        Assert.IsNull(presentation.VersionStamp.Journal);
        Assert.IsTrue(slide.Shapes.Shapes.Remove(shape));
        Assert.IsNull(shape.TrackedBy);

        using (var transaction = DeckTransaction.Begin(presentation))
        {
            slide.Shapes.Shapes.Add(shape);
            Assert.IsTrue(slide.Shapes.Shapes.Remove(shape));
            Assert.AreSame(presentation.VersionStamp, shape.TrackedBy, "A node removed inside a transaction stays tracked while detached.");
            Assert.IsFalse(shape.IsAttached);
            Assert.IsNull(shape.Parent);
            _ = transaction.Commit();
        }

        Assert.IsNull(shape.TrackedBy, "The commit ends the tracking.");
        Assert.IsNull(presentation.VersionStamp.Journal);
        var other = new GroupShape();
        other.Shapes.Add(shape);
        Assert.AreSame(other, shape.Parent);
    }

    private static PreservedPayload Payload(string name, PreservedAnchor anchor)
    {
        return PreservedPayload.CreateXml(PreservedFormat.Ooxml, PreservedKind.Element, anchor, "urn:test", name, "<t:" + name + " xmlns:t=\"urn:test\"/>", "t");
    }

    private static string Describe(IReadOnlyList<ChangeRecord> records)
    {
        return "Irreversible: " + string.Join("; ", records.Select(static record => record.Scope.GetType().Name + " " + ((IrreversibleChangeRecord)record).Change.ToString() + " " + record.Node?.GetType().Name));
    }

    /// <summary>A deck with every kind of node the model has so far, and the edits that change each of them; the history tests reuse it.</summary>
    internal sealed class Deck
    {
        private readonly List<(ModelNode Node, object? Owner)> _identities = [];

        private Deck(Presentation presentation)
        {
            Presentation = presentation;
        }

        public Presentation Presentation { get; }

        public SlideMaster Master { get; private set; } = null!;

        public SlideLayout Layout { get; private set; } = null!;

        public Slide First { get; private set; } = null!;

        public TextShape Title { get; private set; } = null!;

        public GroupShape Group { get; private set; } = null!;

        public AutoShape Inner { get; private set; } = null!;

        public CommentAuthor Author { get; private set; } = null!;

        public Comment Comment { get; private set; } = null!;

        public CustomXmlPart Part { get; private set; } = null!;

        public SequenceTimeNode Sequence { get; private set; } = null!;

        public static Deck Build(Presentation presentation)
        {
            var deck = new Deck(presentation);
            (deck.Master, deck.Layout) = AddMasterAndLayout(presentation);
            deck.First = AddSlide(presentation);
            Slide second = AddSlide(presentation);
            deck.Title = AddTextShape(deck.First, "Title");
            TextBody body = deck.Title.EnsureTextBody();
            _ = body.AddParagraph("Hello");
            _ = body.AddParagraph("World");
            deck.Group = new GroupShape { Name = "Group" };
            deck.First.Shapes.Shapes.Add(deck.Group);
            deck.Inner = new AutoShape { Name = "Inner" };
            deck.Group.Shapes.Add(deck.Inner);
            deck.Group.Shapes.Add(new AutoShape { Name = "Inner 2" });
            deck.Group.Preserved.Add(Payload("groupExt", PreservedAnchor.BeforeChild(1)));
            _ = AddTextShape(second, "Second title");
            _ = AddTextShape(deck.Layout, "Layout shape");
            deck.Author = presentation.CommentAuthors.Add("Ada", "A");
            deck.Comment = deck.First.Comments.Add(deck.Author, "Check this");
            deck.First.CustomData.Tags.Add("tag", "value");
            deck.Part = presentation.CustomXmlParts.Add("<data/>");
            SlideTiming timing = deck.First.GetOrCreateTiming();
            deck.Sequence = new SequenceTimeNode();
            timing.Root.Timing.Children.Add(deck.Sequence);

            // Reading lazily created members creates them; do it before the "before" state is taken.
            foreach (Slide slide in presentation.Slides)
            {
                _ = slide.CustomData;
                _ = slide.Comments;
            }

            _ = deck.Layout.CustomData;
            _ = deck.Sequence.Timing.Children;
            _ = deck.Master.CustomData;
            deck.RememberIdentities();
            return deck;
        }

        public void ChangeEverything()
        {
            Presentation presentation = Presentation;
            Slide second = presentation.Slides[1];

            // Slides and pages: properties, insert, move, remove.
            First.Hidden = true;
            First.Name = "Renamed slide";
            Layout.Name = "Renamed layout";
            Slide added = AddSlide(presentation);
            _ = AddTextShape(added, "On the new slide");
            Assert.IsTrue(presentation.Slides.MoveItem(2, 0));
            Assert.IsTrue(presentation.Slides.DetachItem(second));
            second.Name = "Changed while removed";

            // Shapes: properties, insert, z-order, remove, move into a new group, regroup.
            Title.Name = "New title";
            Title.AltText = "Alt";
            Title.IsHidden = true;
            Title.IsDecorative = true;
            var extra = new AutoShape { Name = "Extra" };
            First.Shapes.Shapes.Insert(0, extra);
            First.Shapes.Shapes.Move(0, 2);
            Assert.IsTrue(Group.Shapes.Remove(Inner));
            Inner.Name = "Inner, detached";
            var regroup = new GroupShape { Name = "Regroup" };
            regroup.Shapes.Add(Inner);
            First.Shapes.Shapes.Add(regroup);
            Group.Shapes.Clear();

            // Text: paragraphs, runs, run and paragraph properties.
            TextBody body = Title.EnsureTextBody();
            Run run = body.Paragraphs.SelectMany(static paragraph => paragraph.Items).OfType<Run>().First();
            run.Text = "Changed";
            run.Properties.Bold = true;
            run.Properties.Size = new Length(381_000);
            _ = body.Paragraphs[1].AppendRun(" again");
            _ = body.InsertParagraph(1, "Inserted");
            body.MoveParagraph(0, 2);
            body.RemoveParagraphAt(1);

            // Comments and authors.
            Comment.Text = "Changed comment";
            _ = Comment.AddReply(Author, "A reply");
            Author.Name = "Grace";
            _ = presentation.CommentAuthors.Add("Linus", "L");

            // Custom data, custom XML (a blob reference) and preserved content.
            First.CustomData.Tags.Add("tag2", "value2");
            Assert.IsTrue(First.CustomData.Tags.Remove("tag"));
            Part.SetXml("<data changed=\"1\"/>");
            _ = presentation.CustomXmlParts.Add("<another/>");
            Title.Preserved.Add(Payload("shapeExt", PreservedAnchor.ExtensionList));
            Group.Preserved.Clear();

            // Animation timing.
            Sequence.Timing.Children.Add(new ParallelTimeNode());
        }

        public void AssertIdentitiesKept()
        {
            foreach ((ModelNode node, object? owner) in _identities)
            {
                Assert.AreSame(owner, node.Owner, node.DiagnosticName);
            }
        }

        private void RememberIdentities()
        {
            foreach (Slide slide in Presentation.Slides)
            {
                _identities.Add((slide, slide.Owner));
                foreach (Shape shape in slide.Shapes.Descendants())
                {
                    _identities.Add((shape, shape.Owner));
                }
            }

            _identities.Add((Comment, Comment.Owner));
            _identities.Add((Author, Author.Owner));
            _identities.Add((Part, Part.Owner));
        }
    }
}
