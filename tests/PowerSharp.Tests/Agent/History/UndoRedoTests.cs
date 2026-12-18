// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.History;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Formats;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Operations;
using PowerSharp.Tests.Agent.Transactions;
using static PowerSharp.Tests.Agent.Refs.RefFixtures;

namespace PowerSharp.Tests.Agent.History;

/// <summary>
/// Tests of undo and redo (T38.06.03, FR-AIX-040, FR-AIX-153): undo takes the changes of the newest change set back and redo makes them again,
/// for public calls, batches and scopes alike; each is one change of the presentation that increments the version, a new change clears what
/// could be redone, and both refuse while a transaction or a scope is open and on a set that cannot be undone.
/// </summary>
/// <remarks>
/// <para>
/// The tests compare saved bytes. The PPTX writer is a stub in this build (E21 is open), so the presentation is saved through
/// <see cref="Presentation.Save(Stream, DocumentFormat, SaveOptions?, FormatTable)"/> with a test writer that writes the
/// <see cref="ModelStateDump"/> of the presentation: every field of every object reachable from it, read by reflection, with object identity.
/// It is stricter than a format writer, so equal bytes mean the same model with the same nodes in the same places. The expected bytes are
/// those saved before the change and after it, not values computed by the code under test.
/// </para>
/// <para>
/// The deck is built before history is turned on, so that the setup is not part of the history, as when a loaded deck is edited.
/// </para>
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-040")]
[Requirement("FR-AIX-153")]
public sealed class UndoRedoTests
{
    private static readonly OperationEngine s_engine = new(new OperationRegistryBuilder().Add(new EngineTestModule()).Build());

    // ---- Calls ----

    [TestMethod]
    public void Undo_OfACall_RestoresTheSavedBytes_AndRedoMakesTheChangeAgain()
    {
        using var deck = Deck.Create();
        byte[] before = deck.Save();
        deck.Title.Name = "Renamed";
        byte[] after = deck.Save();
        ChangeSet set = Assert.ContainsSingle(deck.History.ChangeSets);

        ChangeSet? undone = deck.History.Undo();

        Assert.AreSame(set, undone);
        Assert.AreEqual("Title", deck.Title.Name);
        CollectionAssert.AreEqual(before, deck.Save());
        Assert.IsEmpty(deck.History.ChangeSets);
        Assert.AreSame(set, Assert.ContainsSingle(deck.History.UndoneChangeSets));

        ChangeSet? redone = deck.History.Redo();

        Assert.AreSame(set, redone);
        Assert.AreEqual("Renamed", deck.Title.Name);
        CollectionAssert.AreEqual(after, deck.Save());
        Assert.AreSame(set, Assert.ContainsSingle(deck.History.ChangeSets));
        Assert.IsEmpty(deck.History.UndoneChangeSets);
    }

    [TestMethod]
    public void UndoAndRedo_EachIncrementTheVersionOnce_AndAreNotRecordedAsChangeSets()
    {
        using var deck = Deck.Create();
        deck.Title.Name = "Renamed";
        long afterChange = deck.Presentation.Version;
        ChangeSet set = deck.History.ChangeSets[0];

        _ = deck.History.Undo();
        long afterUndo = deck.Presentation.Version;
        _ = deck.History.Redo();
        long afterRedo = deck.Presentation.Version;

        Assert.AreEqual(afterChange + 1, afterUndo);
        Assert.AreEqual(afterUndo + 1, afterRedo);
        Assert.AreSame(set, Assert.ContainsSingle(deck.History.ChangeSets), "Neither the undo nor the redo is a set of its own.");
        Assert.AreEqual(1L, set.Id);
        Assert.AreEqual(afterChange, set.VersionAfter, "A set keeps the versions it was recorded with.");
    }

    [TestMethod]
    public void Calls_AreUndoneNewestFirst_AndRedoneOldestFirst_EachStepGivingTheBytesSavedThen()
    {
        using var deck = Deck.Create();
        var saved = new List<byte[]> { deck.Save() };
        deck.Title.Name = "Name01";
        saved.Add(deck.Save());
        TextShape added = AddTextShape(deck.Slide);
        saved.Add(deck.Save());
        added.Name = "Added";
        saved.Add(deck.Save());
        deck.Title.AltText = "Alternative text";
        saved.Add(deck.Save());
        Assert.HasCount(4, deck.History.ChangeSets);

        for (int step = 3; step >= 0; step--)
        {
            Assert.IsNotNull(deck.History.Undo());
            CollectionAssert.AreEqual(saved[step], deck.Save(), "After undoing down to step " + step + ".");
        }

        Assert.IsNull(added.Parent, "The inserted shape is detached again.");
        Assert.IsFalse(deck.History.CanUndo);
        Assert.IsNull(deck.History.Undo(), "Nothing is left to undo.");
        CollectionAssert.AreEqual(new long[] { 4, 3, 2, 1 }, deck.History.UndoneChangeSets.Select(static set => set.Id).ToArray());

        for (int step = 1; step <= 4; step++)
        {
            Assert.IsNotNull(deck.History.Redo());
            CollectionAssert.AreEqual(saved[step], deck.Save(), "After redoing up to step " + step + ".");
        }

        Assert.AreSame(deck.Slide.Shapes, added.Tree, "The same shape object is back in the slide.");
        Assert.IsFalse(deck.History.CanRedo);
        Assert.IsNull(deck.History.Redo());
        CollectionAssert.AreEqual(new long[] { 1, 2, 3, 4 }, deck.History.ChangeSets.Select(static set => set.Id).ToArray());
    }

    [TestMethod]
    public void UndoAndRedo_RepeatedManyTimes_KeepGivingTheSameBytes()
    {
        using var deck = Deck.Create();
        byte[] before = deck.Save();
        using (deck.History.BeginChangeSet())
        {
            TextShape added = AddTextShape(deck.Slide, "Added");
            added.EnsureTextBody().AddParagraph("Hello");
            deck.Title.Name = "Renamed";
            Assert.IsTrue(deck.Slide.Shapes.Shapes.Remove(deck.Title));
        }

        byte[] after = deck.Save();

        for (int i = 0; i < 4; i++)
        {
            _ = deck.History.Undo();
            CollectionAssert.AreEqual(before, deck.Save(), "Undo " + i + ".");
            _ = deck.History.Redo();
            CollectionAssert.AreEqual(after, deck.Save(), "Redo " + i + ".");
        }
    }

    // ---- Batches and scopes ----

    [TestMethod]
    public void Undo_OfAnAppliedBatch_RestoresTheBytes_AndRedoBringsBackTheSameShape()
    {
        using var deck = Deck.Create();
        byte[] before = deck.Save();
        ApplyResult result = s_engine.Apply(
            deck.Presentation,
            [
                new AddBoxOperation { Slide = deck.SlideRef, Name = "B1" },
                new RenameShapeOperation { Target = deck.TitleRef, Name = "T2" },
            ]);
        Assert.AreEqual(ApplyStatus.Applied, result.Status);
        byte[] after = deck.Save();
        Shape box = deck.Slide.Shapes.Shapes[^1];
        Assert.AreEqual("B1", box.Name);

        ChangeSet? undone = deck.History.Undo();

        Assert.IsNotNull(undone);
        Assert.AreEqual(ChangeSetSource.Batch, undone.Source);
        CollectionAssert.AreEqual(before, deck.Save());
        Assert.IsNull(box.Parent);

        _ = deck.History.Redo();

        CollectionAssert.AreEqual(after, deck.Save());
        Assert.AreSame(box, deck.Slide.Shapes.Shapes[^1], "Redo puts the same node back, so its ref stays valid.");
        Assert.AreEqual("T2", deck.Title.Name);
    }

    [TestMethod]
    public void Undo_OfAScopeThatChangesEveryNodeKind_RestoresTheExactModel_AndRedoTheChangedOne()
    {
        using Presentation presentation = NewPresentation();
        var deck = DeckTransactionTests.Deck.Build(presentation);
        PresentationHistory history = presentation.EnableHistory(HistoryOptions.Default);
        var saver = new Saver();
        byte[] before = saver.Save(presentation);

        using (history.BeginChangeSet("Everything"))
        {
            deck.ChangeEverything();

            // Removing a slide reads its comment collection, which is created on first read; create those of the slide that was added.
            foreach (Slide slide in presentation.Slides)
            {
                _ = slide.CustomData;
                _ = slide.Comments;
            }
        }

        byte[] after = saver.Save(presentation);
        ChangeSet set = Assert.ContainsSingle(history.ChangeSets);
        Assert.IsTrue(set.IsReversible);
        Assert.IsGreaterThan(30, set.ChangeCount);

        for (int i = 0; i < 2; i++)
        {
            _ = history.Undo();
            ModelStateDump.AssertSame(Encoding.UTF8.GetString(before), Encoding.UTF8.GetString(saver.Save(presentation)), "Undo " + i + ".");
            deck.AssertIdentitiesKept();
            _ = history.Redo();
            ModelStateDump.AssertSame(Encoding.UTF8.GetString(after), Encoding.UTF8.GetString(saver.Save(presentation)), "Redo " + i + ".");
        }
    }

    [TestMethod]
    public void UndoAndRedo_OfEveryCollectionChange_RestoreTheBytes()
    {
        using var deck = Deck.Create();
        Presentation presentation = deck.Presentation;
        var first = new Slide(presentation);
        var second = new Slide(presentation);
        var replacement = new Slide(presentation);
        presentation.PageIds.AssignNewId(first);
        presentation.PageIds.AssignNewId(second);
        presentation.PageIds.AssignNewId(replacement);
        var saved = new List<byte[]> { deck.Save() };

        presentation.Slides.AttachRangeAt(0, [first, second]);
        saved.Add(deck.Save());
        Assert.IsTrue(presentation.Slides.MoveItem(0, 2));
        saved.Add(deck.Save());
        _ = presentation.Slides.ReplaceAt(1, replacement);
        saved.Add(deck.Save());
        Assert.IsTrue(presentation.Slides.DetachItem(first));
        saved.Add(deck.Save());
        presentation.Slides.DetachAll();
        saved.Add(deck.Save());
        presentation.Slides.AttachLast(first);
        saved.Add(deck.Save());
        Assert.HasCount(6, deck.History.ChangeSets);

        for (int round = 0; round < 2; round++)
        {
            for (int step = 5; step >= 0; step--)
            {
                _ = deck.History.Undo();
                CollectionAssert.AreEqual(saved[step], deck.Save(), "Round " + round + ", undo to step " + step + ".");
            }

            for (int step = 1; step <= 6; step++)
            {
                _ = deck.History.Redo();
                CollectionAssert.AreEqual(saved[step], deck.Save(), "Round " + round + ", redo to step " + step + ".");
            }
        }
    }

    [TestMethod]
    public void UndoAndRedo_OfSlotsAndPreservedAnchors_RestoreTheBytes()
    {
        using var deck = Deck.Create();
        TextBody body = deck.Title.EnsureTextBody();
        _ = body.AddParagraph("One");
        _ = body.AddParagraph("Two");
        PreservedPayload anchored = Payload("after0", PreservedAnchor.AfterChild(0));
        body.Preserved.Add(anchored);
        ListStyle listStyle = body.ListStyle;
        int setup = deck.History.ChangeSets.Count;
        byte[] before = deck.Save();

        using (deck.History.BeginChangeSet())
        {
            _ = listStyle.GetOrCreateLevel(0);
            body.RemoveParagraphAt(0);
            _ = body.InsertParagraph(0, "Inserted");
            body.MoveParagraph(0, body.Paragraphs.Count - 1);
            body.Preserved.Add(Payload("added", PreservedAnchor.ExtensionList));
        }

        _ = AddTextShape(deck.Slide, "Second").EnsureTextBody();
        byte[] after = deck.Save();
        Assert.HasCount(setup + 4, deck.History.ChangeSets, "The scope, the insert of the shape, its name and its text body.");

        for (int i = 0; i < 4; i++)
        {
            Assert.IsNotNull(deck.History.Undo());
        }

        CollectionAssert.AreEqual(before, deck.Save());
        Assert.AreSame(anchored, body.Preserved.Single());

        for (int i = 0; i < 4; i++)
        {
            Assert.IsNotNull(deck.History.Redo());
        }

        Assert.IsFalse(deck.History.CanRedo);
        CollectionAssert.AreEqual(after, deck.Save());
    }

    // ---- Redo cleared by new changes ----

    [TestMethod]
    public void NewChange_AfterAnUndo_ClearsWhatCouldBeRedone()
    {
        using var deck = Deck.Create();
        deck.Title.Name = "Name01";
        deck.Title.Name = "Name02";
        _ = deck.History.Undo();
        Assert.IsTrue(deck.History.CanRedo);
        long usedWithUndone = deck.History.UsedBytes;

        deck.Title.AltText = "New change";

        Assert.IsEmpty(deck.History.UndoneChangeSets);
        Assert.IsFalse(deck.History.CanRedo);
        Assert.IsNull(deck.History.Redo());
        Assert.AreEqual("Name01", deck.Title.Name);
        CollectionAssert.AreEqual(new long[] { 1, 3 }, deck.History.ChangeSets.Select(static set => set.Id).ToArray());
        Assert.AreEqual(deck.History.ChangeSets.Sum(static set => set.SizeBytes), deck.History.UsedBytes);
        Assert.AreEqual(usedWithUndone - 218L + deck.History.ChangeSets[^1].SizeBytes, deck.History.UsedBytes, "The undone rename, whose old name was Name01, took 218 bytes.");
    }

    [TestMethod]
    public void NewBatch_AfterAnUndo_ClearsWhatCouldBeRedone()
    {
        using var deck = Deck.Create();
        deck.Title.Name = "Name01";
        _ = deck.History.Undo();

        ApplyResult result = s_engine.Apply(deck.Presentation, [new RenameShapeOperation { Target = deck.TitleRef, Name = "T2" }]);

        Assert.AreEqual(ApplyStatus.Applied, result.Status);
        Assert.IsEmpty(deck.History.UndoneChangeSets);
    }

    [TestMethod]
    public void DryRunRejectedBatchAndEmptyScope_AfterAnUndo_KeepWhatCanBeRedone()
    {
        using var deck = Deck.Create();
        deck.Title.Name = "Name01";
        byte[] after = deck.Save();
        _ = deck.History.Undo();

        _ = s_engine.Apply(deck.Presentation, [new RenameShapeOperation { Target = deck.TitleRef, Name = "T2" }], new ApplyOptions(DryRun: true));
        _ = s_engine.Apply(
            deck.Presentation,
            [
                new RenameShapeOperation { Target = deck.TitleRef, Name = "T3" },
                new RenameShapeOperation { Target = deck.SlideRef + "/shape:4000", Name = "Missing" },
            ]);
        deck.History.BeginChangeSet().Dispose();
        deck.Title.Name = "Title";

        Assert.IsTrue(deck.History.CanRedo, "None of these changed the presentation.");
        _ = deck.History.Redo();
        CollectionAssert.AreEqual(after, deck.Save());
    }

    // ---- Refusals ----

    [TestMethod]
    public void UndoAndRedo_WithNothingToDo_ReturnNull_AndLeaveTheVersion()
    {
        using var deck = Deck.Create();
        long version = deck.Presentation.Version;

        Assert.IsFalse(deck.History.CanUndo);
        Assert.IsFalse(deck.History.CanRedo);
        Assert.IsNull(deck.History.Undo());
        Assert.IsNull(deck.History.Redo());
        Assert.AreEqual(version, deck.Presentation.Version);
    }

    [TestMethod]
    public void UndoAndRedo_WhileATransactionIsOpen_Throw_AndChangeNothing()
    {
        using var deck = Deck.Create();
        deck.Title.Name = "Name01";
        deck.Title.Name = "Name02";
        _ = deck.History.Undo();
        long version = deck.Presentation.Version;

        using (var transaction = DeckTransaction.Begin(deck.Presentation))
        {
            Assert.ThrowsExactly<InvalidOperationException>(() => deck.History.Undo());
            Assert.ThrowsExactly<InvalidOperationException>(() => deck.History.Redo());
            Assert.AreEqual(version, deck.Presentation.Version);
            transaction.Rollback();
        }

        Assert.AreEqual("Name01", deck.Title.Name);
        Assert.ContainsSingle(deck.History.ChangeSets);
        Assert.ContainsSingle(deck.History.UndoneChangeSets);
    }

    [TestMethod]
    public void UndoAndRedo_WhileAScopeIsOpen_Throw_AndChangeNothing()
    {
        using var deck = Deck.Create();
        deck.Title.Name = "Name01";
        deck.Title.Name = "Name02";
        _ = deck.History.Undo();

        using (deck.History.BeginChangeSet())
        {
            Assert.ThrowsExactly<InvalidOperationException>(() => deck.History.Undo());
            Assert.ThrowsExactly<InvalidOperationException>(() => deck.History.Redo());
        }

        Assert.AreEqual("Name01", deck.Title.Name);
        Assert.IsTrue(deck.History.CanRedo, "The empty scope recorded no set.");
    }

    [TestMethod]
    public void Undo_OfASetThatCannotBeUndone_Throws_AndChangesNothing()
    {
        using var deck = Deck.Create();
        deck.Title.Name = "Name01";
        _ = deck.Presentation.VersionStamp.Record(ChangeKind.Property, deck.Presentation, null);
        long version = deck.Presentation.Version;

        Assert.IsFalse(deck.History.CanUndo);
        Assert.ThrowsExactly<InvalidOperationException>(() => deck.History.Undo());

        Assert.AreEqual(version, deck.Presentation.Version);
        Assert.HasCount(2, deck.History.ChangeSets);
        Assert.IsEmpty(deck.History.UndoneChangeSets);
        Assert.AreEqual("Name01", deck.Title.Name);
    }

    [TestMethod]
    public void UndoAndRedo_OnAReplacedHistory_Throw()
    {
        using var deck = Deck.Create();
        deck.Title.Name = "Name01";
        PresentationHistory first = deck.History;

        _ = deck.Presentation.EnableHistory(HistoryOptions.Default);

        Assert.IsFalse(first.CanUndo);
        Assert.ThrowsExactly<InvalidOperationException>(() => first.Undo());
        Assert.ThrowsExactly<InvalidOperationException>(() => first.Redo());
        Assert.AreEqual("Name01", deck.Title.Name);
    }

    [TestMethod]
    public void UndoAndRedo_OnADisposedPresentation_Throw()
    {
        var deck = Deck.Create();
        deck.Title.Name = "Name01";
        PresentationHistory history = deck.History;
        deck.Dispose();

        Assert.ThrowsExactly<ObjectDisposedException>(() => history.Undo());
        Assert.ThrowsExactly<ObjectDisposedException>(() => history.Redo());
    }

    // ---- Detached nodes ----

    [TestMethod]
    public void Undo_OfARemoval_PutsBackANodeThatWasChangedWhileDetached_InItsChangedState()
    {
        // The known limitation of history: a node changed while detached, outside a scope or transaction, is not a change of the presentation.
        using var deck = Deck.Create();
        TextShape title = deck.Title;
        Assert.IsTrue(deck.Slide.Shapes.Shapes.Remove(title));
        title.Name = "Changed while detached";

        _ = deck.History.Undo();

        Assert.AreSame(deck.Slide.Shapes, title.Tree);
        Assert.AreEqual("Changed while detached", title.Name);
    }

    [TestMethod]
    public void Undo_OfAScopeThatRemovesAndChangesANode_PutsItBackAsItWas()
    {
        using var deck = Deck.Create();
        byte[] before = deck.Save();
        using (deck.History.BeginChangeSet())
        {
            Assert.IsTrue(deck.Slide.Shapes.Shapes.Remove(deck.Title));
            deck.Title.Name = "Changed while detached";
        }

        _ = deck.History.Undo();

        Assert.AreEqual("Title", deck.Title.Name);
        CollectionAssert.AreEqual(before, deck.Save());
    }

    // ---- Memory ----

    [TestMethod]
    public void UsedBytes_CountsUndoneSets_UntilANewChangeClearsThem()
    {
        using var deck = Deck.Create();
        deck.Title.Name = "Name01";
        deck.Title.Name = "Name02";
        Assert.AreEqual(216L + 218L, deck.History.UsedBytes);

        _ = deck.History.Undo();
        _ = deck.History.Undo();

        Assert.AreEqual(216L + 218L, deck.History.UsedBytes, "Undone sets stay in memory for redo.");
        deck.Title.Name = "Name03";
        Assert.AreEqual(216L, deck.History.UsedBytes, "The rename of Title takes 216 bytes; the undone sets are gone.");
    }

    [TestMethod]
    public void MaxBytes_StillHolds_AfterUndoRedoAndNewChanges()
    {
        using var deck = Deck.Create(maxBytes: 654);
        for (int i = 1; i <= 5; i++)
        {
            deck.Title.Name = "Name0" + i;
        }

        _ = deck.History.Undo();
        _ = deck.History.Undo();
        _ = deck.History.Redo();
        Assert.IsLessThanOrEqualTo(654L, deck.History.UsedBytes);
        deck.Title.Name = "Name06";
        deck.Title.Name = "Name07";

        Assert.IsLessThanOrEqualTo(654L, deck.History.UsedBytes);
        CollectionAssert.AreEqual(new long[] { 4, 6, 7 }, deck.History.ChangeSets.Select(static set => set.Id).ToArray());
        Assert.AreEqual(deck.History.ChangeSets.Sum(static set => set.SizeBytes), deck.History.UsedBytes);
    }

    private static PreservedPayload Payload(string name, PreservedAnchor anchor)
    {
        return PreservedPayload.CreateXml(PreservedFormat.Ooxml, PreservedKind.Element, anchor, "urn:test", name, "<t:" + name + " xmlns:t=\"urn:test\"/>", "t");
    }

    /// <summary>Saves a presentation through the public save entry point with a writer that writes its <see cref="ModelStateDump"/>.</summary>
    private sealed class Saver : IPresentationWriter
    {
        private static readonly DocumentFormat[] s_formats = [DocumentFormat.Pptx];
        private readonly ModelStateDump _dump = new();
        private readonly FormatTable _table;

        public Saver()
        {
            _table = new FormatTable([], [this]);
        }

        public IReadOnlyList<DocumentFormat> Formats => s_formats;

        public byte[] Save(Presentation presentation)
        {
            using var stream = new MemoryStream();
            presentation.Save(stream, DocumentFormat.Pptx, null, _table);
            return stream.ToArray();
        }

        public void Write(Presentation presentation, Stream stream, DocumentFormat format, SaveOptions options)
        {
            byte[] bytes = new UTF8Encoding(false).GetBytes(_dump.Dump(presentation));
            stream.Write(bytes, 0, bytes.Length);
        }

        public ValueTask WriteAsync(Presentation presentation, Stream stream, DocumentFormat format, SaveOptions options, CancellationToken cancellationToken)
        {
            Write(presentation, stream, format, options);
            return ValueTask.CompletedTask;
        }
    }

    /// <summary>A presentation with one slide and a text shape named "Title", and history turned on after the setup.</summary>
    private sealed class Deck : IDisposable
    {
        private readonly Saver _saver = new();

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

        public byte[] Save()
        {
            return _saver.Save(Presentation);
        }

        public void Dispose()
        {
            Presentation.Dispose();
        }
    }
}
