// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.History;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Animation;
using PowerSharp.Formats;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Operations;
using static PowerSharp.Tests.Agent.Refs.RefFixtures;

namespace PowerSharp.Tests.Agent.Transactions;

/// <summary>
/// Tests of the rule for ID allocators (T38.16.02, FR-AIX-034, FR-AIX-036): a rollback (a dry run, a rejected batch, a savepoint, a failed
/// import) restores every allocator, undo and redo never do, and an ID never names two elements that can both be in the deck.
/// </summary>
/// <remarks>
/// The expected IDs are written out where the file format or the specification fixes them (the first slide is 256, the first master
/// 2147483648, the root of a tree 1), or are those of an identical deck that had no rollback. The strict dump (<see cref="ModelStateDump"/>
/// with allocators) reads every field of every allocator by reflection.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-034")]
[Requirement("FR-AIX-036")]
public sealed class AllocatorRollbackTests
{
    public static IEnumerable<object[]> Kinds => AllocatorTestDeck.Kinds.Select(static kind => new object[] { kind });

    // ---- Rollback ----

    [TestMethod]
    public void Rollback_AfterChangingEveryNodeKind_RestoresEveryAllocator()
    {
        using Presentation presentation = NewPresentation();
        var deck = DeckTransactionTests.Deck.Build(presentation);
        var dump = new ModelStateDump(includeAllocators: true);
        string before = dump.Dump(presentation);

        using (var transaction = DeckTransaction.Begin(presentation))
        {
            deck.ChangeEverything();
            Assert.AreNotEqual(before, dump.Dump(presentation));
            transaction.Rollback();
        }

        ModelStateDump.AssertSame(before, dump.Dump(presentation));
        Assert.IsNull(presentation.VersionStamp.AllocatorJournal);
    }

    [TestMethod]
    [DynamicData(nameof(Kinds))]
    public void Rollback_OfACreatedElement_RestoresItsAllocator_AndTheNextOneGetsTheSameId(string kind)
    {
        using var deck = new AllocatorTestDeck();
        var dump = new ModelStateDump(includeAllocators: true);
        string before = deck.Dump(dump);

        string[] first;
        using (var transaction = DeckTransaction.Begin(deck.Presentation))
        {
            first = [deck.Create(kind), deck.Create(kind)];
            Assert.IsTrue(transaction.IsReversible);
            transaction.Rollback();
        }

        ModelStateDump.AssertSame(before, deck.Dump(dump));
        string[] second = [deck.Create(kind), deck.Create(kind)];

        string[] expected = ExpectedIds(kind, 2);
        Assert.AreNotEqual(expected[0], expected[1]);
        CollectionAssert.AreEqual(expected, first);
        CollectionAssert.AreEqual(expected, second);
        deck.AssertUniqueIds();
    }

    [TestMethod]
    public void Rollback_OfTheFirstElements_GivesTheFirstIdsOfTheFormatAgain()
    {
        using Presentation presentation = NewPresentation();
        for (int run = 0; run < 3; run++)
        {
            using var transaction = DeckTransaction.Begin(presentation);
            (SlideMaster master, SlideLayout layout) = AddMasterAndLayout(presentation);
            Slide slide = AddSlide(presentation);
            Section section = presentation.Sections.Add("S", slide);
            TextShape shape = AddTextShape(slide);
            Comment comment = slide.Comments.Add(presentation.CommentAuthors.Add("Ada", "A"), "x");

            Assert.AreEqual(2147483648u, master.Id);
            Assert.AreEqual(2147483649u, layout.Id);
            Assert.AreEqual(256u, slide.Id);
            Assert.AreEqual(1, section.RefNumber);
            Assert.AreEqual(2u, shape.Id);
            Assert.AreEqual(1, comment.RefNumber);
            Assert.AreEqual(0u, comment.Author.LegacyId);
            transaction.Rollback();
        }

        Assert.IsNull(presentation.PageIds.HighestSlideId);
        Assert.IsNull(presentation.PageIds.HighestMasterLayoutId);
        Assert.AreEqual(0, presentation.Ids.GuidCount);
    }

    [TestMethod]
    [DynamicData(nameof(Kinds))]
    public void RollbackToASavepoint_GivesBackOnlyWhatCameAfterIt(string kind)
    {
        string[] expected = ExpectedIds(kind, 3);
        using var deck = new AllocatorTestDeck();

        using var transaction = DeckTransaction.Begin(deck.Presentation);
        Assert.AreEqual(expected[0], deck.Create(kind));
        Savepoint outer = transaction.CreateSavepoint();
        Assert.AreEqual(expected[1], deck.Create(kind));
        Savepoint inner = transaction.CreateSavepoint();
        Assert.AreEqual(expected[2], deck.Create(kind));
        transaction.RollbackTo(inner);
        Assert.AreEqual(expected[2], deck.Create(kind));
        transaction.RollbackTo(outer);
        Assert.AreEqual(expected[1], deck.Create(kind));
        _ = transaction.Commit();

        Assert.AreEqual(expected[2], deck.Create(kind), "A commit keeps every ID.");
        deck.AssertUniqueIds();
    }

    [TestMethod]
    public void Rollback_OfAnIdWithoutAChange_GivesItBack()
    {
        using Presentation presentation = NewPresentation();
        long version = presentation.Version;
        using var transaction = DeckTransaction.Begin(presentation);
        Section never = presentation.Sections.CreateSection("never attached");
        Assert.AreEqual(256u, presentation.PageIds.Allocate(PageKind.Slide));
        Assert.IsEmpty(transaction.Changes, "Handing out an ID is not a change of the deck.");

        transaction.Rollback();

        Section next = presentation.Sections.CreateSection("next");
        Assert.AreEqual(never.RefNumber, next.RefNumber);
        Assert.AreEqual(never.Id, next.Id);
        Assert.AreEqual(256u, presentation.PageIds.Allocate(PageKind.Slide));
        Assert.AreEqual(version, presentation.Version);
    }

    [TestMethod]
    public void Rollback_OfACreationId_GivesItBack()
    {
        using Presentation presentation = NewPresentation();
        var twin = new DeterministicIds(presentation.Ids.Seed);
        uint[] expected = [twin.NewCreationId(), twin.NewCreationId()];
        Assert.AreEqual(expected[0], presentation.Ids.NewCreationId());
        using (var transaction = DeckTransaction.Begin(presentation))
        {
            Assert.AreEqual(expected[1], presentation.Ids.NewCreationId());
            Assert.IsTrue(presentation.Ids.TryReserveCreationId(7));
            transaction.Rollback();
        }

        Assert.IsFalse(presentation.Ids.IsCreationIdUsed(7));
        Assert.AreEqual(expected[1], presentation.Ids.NewCreationId());
    }

    [TestMethod]
    public void Rollback_TakesTheIdFromANodeThatTheCallerStillHolds()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        var shape = new TextShape();
        var inner = new TextShape();
        var group = new GroupShape();
        group.Shapes.Add(inner);
        var page = new Slide(presentation);
        var node = new ParallelTimeNode();
        SlideTiming timing = slide.GetOrCreateTiming();
        using (var transaction = DeckTransaction.Begin(presentation))
        {
            slide.Shapes.Shapes.Add(shape);
            slide.Shapes.Shapes.Add(group);
            _ = presentation.PageIds.AssignNewId(page);
            presentation.Slides.AttachLast(page);
            timing.Root.Timing.Children.Add(node);
            Assert.AreEqual(4u, inner.Id);
            transaction.Rollback();
        }

        Assert.AreEqual(0u, shape.Id);
        Assert.AreEqual(0u, inner.Id);
        Assert.AreEqual(0u, page.PageId);
        Assert.AreEqual(0u, node.Timing.Id);
        TextShape other = AddTextShape(slide);
        slide.Shapes.Shapes.Add(shape);
        slide.Shapes.Shapes.Add(group);
        Slide otherPage = AddSlide(presentation);
        _ = presentation.PageIds.AssignNewId(page);
        presentation.Slides.AttachLast(page);
        var otherNode = new ParallelTimeNode();
        timing.Root.Timing.Children.Add(otherNode);
        timing.Root.Timing.Children.Add(node);

        CollectionAssert.AreEqual(new uint[] { 2, 3, 4, 5 }, new[] { other.Id, shape.Id, group.Id, inner.Id });
        CollectionAssert.AreEqual(new uint[] { 256, 257, 258 }, new[] { slide.Id, otherPage.Id, page.Id });
        CollectionAssert.AreEqual(new uint[] { 1, 2, 3 }, new[] { timing.Root.Timing.Id, otherNode.Timing.Id, node.Timing.Id });
    }

    [TestMethod]
    [DataRow(9u)]
    [DataRow(0u)]
    [DataRow(4000000000u)]
    public void Rollback_OfAShapeWithAnIdFromAFile_ReleasesTheIdAndLeavesItOnTheShape(uint id)
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        var shape = new TextShape();
        shape.SetIdFromFile(id);
        using (var transaction = DeckTransaction.Begin(presentation))
        {
            slide.Shapes.Shapes.Add(shape);
            Assert.AreEqual(id, shape.Id);
            transaction.Rollback();
        }

        Assert.AreEqual(id, shape.Id);
        Assert.AreEqual(2u, AddTextShape(slide).Id);
        slide.Shapes.Shapes.Add(shape);
        Assert.AreEqual(id, shape.Id, "The ID of the file is free in the tree, so the shape keeps it.");
    }

    [TestMethod]
    public void Rollback_OfAMoveToAnotherTree_GivesTheShapeItsOldIdAndTheOtherTreeItsNextId()
    {
        using Presentation presentation = NewPresentation();
        Slide first = AddSlide(presentation);
        Slide second = AddSlide(presentation);
        _ = AddTextShape(first);
        TextShape moved = AddTextShape(first);
        _ = AddTextShape(second);
        _ = AddTextShape(second);
        Assert.AreEqual(3u, moved.Id);
        using (var transaction = DeckTransaction.Begin(presentation))
        {
            Assert.IsTrue(first.Shapes.Shapes.Remove(moved));
            second.Shapes.Shapes.Add(moved);
            Assert.AreEqual(4u, moved.Id);
            transaction.Rollback();
        }

        Assert.AreEqual(3u, moved.Id);
        Assert.AreSame(first.Shapes, moved.Tree);
        Assert.AreEqual(4u, AddTextShape(second).Id);
        Assert.AreEqual(4u, AddTextShape(first).Id);
    }

    [TestMethod]
    public void Rollback_OfATimeNodeThatMovedToAnotherTiming_RestoresItsIdAndItsConditions_AsUndoDoes()
    {
        using Presentation presentation = NewPresentation();
        SlideTiming first = AddSlide(presentation).GetOrCreateTiming();
        SlideTiming second = AddSlide(presentation).GetOrCreateTiming();
        var moved = new ParallelTimeNode();
        first.Root.Timing.Children.Add(moved);
        var child = new ParallelTimeNode();
        moved.Timing.Children.Add(child);
        child.Timing.StartConditions.Add(new TimeCondition(target: new TimeNodeReference(moved.Timing.Id)));
        child.Timing.EndSync = new TimeCondition(target: new TimeNodeReference(moved.Timing.Id));
        second.Root.Timing.Children.Add(new ParallelTimeNode());
        second.Root.Timing.Children.Add(new ParallelTimeNode());
        var dump = new ModelStateDump(includeAllocators: true);
        _ = first.FindNode(1);
        _ = second.FindNode(1);
        string before = dump.Dump(presentation);

        using (var transaction = DeckTransaction.Begin(presentation))
        {
            Move();
            Assert.IsTrue(transaction.IsReversible);
            transaction.Rollback();
        }

        _ = first.FindNode(1);
        _ = second.FindNode(1);
        ModelStateDump.AssertSame(before, dump.Dump(presentation));
        AssertIds(2, 3);

        PresentationHistory history = presentation.EnableHistory(HistoryOptions.Default);
        using (history.BeginChangeSet())
        {
            Move();
        }

        for (int i = 0; i < 2; i++)
        {
            Assert.IsNotNull(history.Undo());
            Assert.AreSame(child, first.FindNode(3));
            AssertIds(2, 3);
            Assert.IsNotNull(history.Redo());
            Assert.AreSame(child, second.FindNode(5));
            AssertIds(4, 5);
        }

        void Move()
        {
            Assert.IsTrue(first.Root.Timing.Children.Remove(moved));
            second.Root.Timing.Children.Add(moved);
            AssertIds(4, 5);
        }

        void AssertIds(uint expectedMoved, uint expectedChild)
        {
            Assert.AreEqual(expectedMoved, moved.Timing.Id);
            Assert.AreEqual(expectedChild, child.Timing.Id);
            Assert.AreEqual(new TimeNodeReference(expectedMoved), child.Timing.StartConditions[0].Target);
            Assert.AreEqual(new TimeNodeReference(expectedMoved), child.Timing.EndSync!.Target);
        }
    }

    [TestMethod]
    public void Rollback_KeepsTheIdOfATimingRootThatAReadCreated()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        var timing = new SlideTiming();
        slide.SetTiming(timing);
        using (var transaction = DeckTransaction.Begin(presentation))
        {
            Assert.AreEqual(1u, timing.Root.Timing.Id);
            timing.Root.Timing.Children.Add(new ParallelTimeNode());
            transaction.Rollback();
        }

        Assert.IsTrue(timing.HasRoot, "Creating the root is not a change, so the rollback leaves it.");
        Assert.AreEqual(1u, timing.Root.Timing.Id);
        var next = new ParallelTimeNode();
        timing.Root.Timing.Children.Add(next);
        Assert.AreEqual(2u, next.Timing.Id);
    }

    [TestMethod]
    public void Rollback_OfAChangedItemId_KeepsThePartFindable()
    {
        using Presentation presentation = NewPresentation();
        CustomXmlPart part = presentation.CustomXmlParts.Add("<a/>");
        Guid original = part.ItemId;
        var changed = new Guid("0f0e0d0c-0b0a-0908-0706-050403020100");
        using (var transaction = DeckTransaction.Begin(presentation))
        {
            part.ItemId = changed;
            transaction.Rollback();
        }

        Assert.AreEqual(original, part.ItemId);
        Assert.AreSame(part, presentation.CustomXmlParts.FindByItemId(original));
        Assert.IsNull(presentation.CustomXmlParts.FindByItemId(changed));
        Assert.AreEqual(changed, presentation.CustomXmlParts.Add(changed, "<b/>").ItemId);
        _ = Assert.ThrowsExactly<ArgumentException>(() => presentation.CustomXmlParts.Add(original, "<c/>"));
    }

    [TestMethod]
    public void Import_ThatFails_RestoresTheAllocators()
    {
        using var deck = new AllocatorTestDeck();
        var dump = new ModelStateDump(includeAllocators: true);
        string before = deck.Dump(dump);

        _ = Assert.ThrowsExactly<InvalidDataException>(() => ImportTransaction.Run(deck.Presentation, transaction =>
        {
            foreach (string kind in AllocatorTestDeck.Kinds)
            {
                _ = deck.Create(kind);
            }

            Assert.IsTrue(transaction.IsOpen);
            throw new InvalidDataException();
        }));

        ModelStateDump.AssertSame(before, deck.Dump(dump));
    }

    // ---- Inexact rollback ----

    [TestMethod]
    [DynamicData(nameof(Kinds))]
    public void Rollback_WithAnIrreversibleChange_KeepsEveryId(string kind)
    {
        string[] expected = ExpectedIds(kind, 3);
        using var deck = new AllocatorTestDeck();

        using (var transaction = DeckTransaction.Begin(deck.Presentation))
        {
            Assert.AreEqual(expected[0], deck.Create(kind));
            Savepoint savepoint = transaction.CreateSavepoint();
            Assert.AreEqual(expected[1], deck.Create(kind));
            _ = deck.Presentation.VersionStamp.Record(ChangeKind.Property, deck.Presentation, null);
            transaction.RollbackTo(savepoint);
            Assert.IsTrue(transaction.IsReversible, "The irreversible change is no longer listed, but what it did stays.");
            transaction.Rollback();
        }

        Assert.AreEqual(expected[2], deck.Create(kind), "What an irreversible change did stays and may carry the IDs, so none is given back.");
    }

    [TestMethod]
    public void ConvertingCommentsInARolledBackTransaction_NeverLeadsToADuplicateId()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        CommentAuthor author = presentation.CommentAuthors.Add("Ada", "A");
        Comment first = slide.Comments.Add(author, "1", new CommentOptions { Storage = CommentStorage.Modern });
        using (var transaction = DeckTransaction.Begin(presentation))
        {
            _ = CommentStorageConverter.Convert(presentation, CommentStorage.Legacy);
            _ = CommentStorageConverter.Convert(presentation, CommentStorage.Modern);
            transaction.Rollback();
        }

        Comment second = slide.Comments.Add(author, "2", new CommentOptions { Storage = CommentStorage.Modern });
        _ = CommentStorageConverter.Convert(presentation, CommentStorage.Legacy);
        _ = CommentStorageConverter.Convert(presentation, CommentStorage.Modern);

        Assert.IsNotNull(first.LegacyIdx);
        Assert.IsNotNull(second.LegacyIdx);
        Assert.AreNotEqual(first.LegacyIdx, second.LegacyIdx);
        Assert.IsNotNull(first.ModernId);
        Assert.IsNotNull(second.ModernId);
        Assert.AreNotEqual(first.ModernId, second.ModernId);
    }

    [TestMethod]
    public void Rollback_OfTheNumbersOfAComment_TakesThemFromTheComment()
    {
        using Presentation presentation = NewPresentation();
        CommentAuthor author = presentation.CommentAuthors.Add("Ada", "A");
        Comment comment = AddSlide(presentation).Comments.Add(author, "1");
        uint index;
        Guid id;
        using (var transaction = DeckTransaction.Begin(presentation))
        {
            comment.LegacyIdx = index = author.LegacyIndexes.Allocate();
            comment.ModernId = id = presentation.Ids.NewCommentId();
            Assert.IsEmpty(transaction.Changes);
            transaction.Rollback();
        }

        Assert.IsNull(comment.LegacyIdx);
        Assert.IsNull(comment.ModernId);
        Assert.AreEqual(1u, index);
        Assert.AreEqual(0u, author.LegacyIndexes.LastIdx);
        Assert.AreEqual(index, author.LegacyIndexes.Allocate());
        Assert.AreEqual(id, presentation.Ids.NewCommentId());
    }

    // ---- Undo and redo ----

    [TestMethod]
    [DynamicData(nameof(Kinds))]
    public void UndoAndRedo_BringBackTheSameId_AndNeverGiveItToAnotherElement(string kind)
    {
        string[] expected = ExpectedIds(kind, 3);
        using var deck = new AllocatorTestDeck();
        PresentationHistory history = deck.Presentation.EnableHistory(HistoryOptions.Default);

        Assert.AreEqual(expected[0], CreateInOneSet());
        string[] withFirst = deck.LiveIds();
        Assert.IsNotNull(history.Undo());

        // A rolled-back transaction between undo and redo takes nothing away from what redo brings back.
        using (var transaction = DeckTransaction.Begin(deck.Presentation))
        {
            Assert.AreEqual(expected[1], deck.Create(kind));
            transaction.Rollback();
        }

        Assert.IsNotNull(history.Redo());
        CollectionAssert.AreEqual(withFirst, deck.LiveIds());
        Assert.IsNotNull(history.Undo());

        // A new change ends the redo of the first one; its ID still never names another element.
        Assert.AreEqual(expected[1], CreateInOneSet());
        string[] withSecond = deck.LiveIds();
        Assert.IsNotNull(history.Undo());
        Assert.IsNotNull(history.Redo());
        CollectionAssert.AreEqual(withSecond, deck.LiveIds());
        Assert.AreEqual(expected[2], CreateInOneSet());
        deck.AssertUniqueIds();

        string CreateInOneSet()
        {
            using (history.BeginChangeSet())
            {
                return deck.Create(kind);
            }
        }
    }

    // ---- The operations engine ----

    [TestMethod]
    [DynamicData(nameof(Kinds))]
    public void DryRunAndFailedBatch_ThenTheRealRun_GiveTheSameIds(string kind)
    {
        using var deck = new AllocatorTestDeck();
        var module = new AllocatorTestModule(deck);
        OperationEngine engine = module.NewEngine();
        DeckOperation[] batch = [new CreateElementOperation { Kind = kind }, new CreateElementOperation { Kind = "shape" }, new CreateElementOperation { Kind = kind }];

        ApplyResult dry = engine.Apply(deck.Presentation, batch, new ApplyOptions(DryRun: true));
        string[] dryIds = module.TakeIssued();
        ApplyResult failed = engine.Apply(deck.Presentation, [.. batch, new CreateElementOperation { Kind = kind, Fail = true }]);
        _ = module.TakeIssued();
        ApplyResult real = engine.Apply(deck.Presentation, batch);
        string[] realIds = module.TakeIssued();

        Assert.AreEqual(ApplyStatus.Applied, dry.Status);
        Assert.AreEqual(ApplyStatus.Rejected, failed.Status);
        Assert.AreEqual(ApplyStatus.Applied, real.Status);
        Assert.HasCount(3, realIds);
        CollectionAssert.AreEqual(dryIds, realIds);
        StringAssert.Contains(CreatedRefs(real), "slide:256/shape:", StringComparison.Ordinal);
        Assert.AreEqual(CreatedRefs(dry), CreatedRefs(real));
        deck.AssertUniqueIds();
    }

    [TestMethod]
    public void NonAtomicBatch_GivesBackTheIdsOfTheFailedOperationOnly()
    {
        using var deck = new AllocatorTestDeck();
        var module = new AllocatorTestModule(deck);
        OperationEngine engine = module.NewEngine();
        DeckOperation[] batch =
        [
            new CreateElementOperation { Kind = "shape" },
            new CreateElementOperation { Kind = "shape", Fail = true },
            new CreateElementOperation { Kind = "shape" },
        ];

        ApplyResult dry = engine.Apply(deck.Presentation, batch, new ApplyOptions(DryRun: true, Atomic: false));
        ApplyResult real = engine.Apply(deck.Presentation, batch, new ApplyOptions(Atomic: false));

        Assert.AreEqual(ApplyStatus.Partial, real.Status);
        Assert.AreEqual(CreatedRefs(dry), CreatedRefs(real));
        string[] issued = module.TakeIssued();
        Assert.HasCount(6, issued);
        Assert.AreEqual(issued[1], issued[2], "The operation after the failed one gets the ID that the failed one had.");
        Assert.AreNotEqual(issued[0], issued[1]);
        deck.AssertUniqueIds();
    }

    [TestMethod]
    public void Batch_AppliedWithoutAChange_KeepsAnIdThatItRead()
    {
        using var deck = new AllocatorTestDeck();
        TextField first = AddFieldWithoutId();
        TextField second = AddFieldWithoutId();
        Assert.IsFalse(first.HasId);
        var module = new AllocatorTestModule(deck) { Read = () => first.Id.ToString("D") };
        OperationEngine engine = module.NewEngine();

        ApplyResult dry = engine.Apply(deck.Presentation, [new CreateElementOperation { Kind = "read" }], new ApplyOptions(DryRun: true));
        Assert.IsFalse(first.HasId, "A dry run leaves nothing behind.");
        ApplyResult real = engine.Apply(deck.Presentation, [new CreateElementOperation { Kind = "read" }]);

        Assert.AreEqual(ApplyStatus.Applied, dry.Status);
        Assert.AreEqual(ApplyStatus.Applied, real.Status);
        string[] read = module.TakeIssued();
        Assert.AreEqual(read[0], read[1]);
        Assert.IsTrue(first.HasId, "The caller saw the ID, so the field keeps it.");
        Assert.AreEqual(read[1], first.Id.ToString("D"));
        Assert.AreNotEqual(first.Id, second.Id);

        // A field that comes into the presentation inside a shape gets its GUID when it is first read.
        TextField AddFieldWithoutId()
        {
            var shape = new TextShape();
            TextField field = shape.EnsureTextBody().AddParagraph("x").AppendField(FieldType.SlideNumber);
            deck.Presentation.Slides[0].Shapes.Shapes.Add(shape);
            return field;
        }
    }

    // ---- Random sequences ----

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(4)]
    [DataRow(5)]
    [DataRow(6)]
    public void RandomSequences_KeepIdsUniqueForever_AndDryRunsEqualRealRuns(int seed)
    {
        const int Steps = 120;
        var random = new Random(seed);
        using var deck = new AllocatorTestDeck();
        var module = new AllocatorTestModule(deck);
        OperationEngine engine = module.NewEngine();
        PresentationHistory history = deck.Presentation.EnableHistory(HistoryOptions.Default);
        var dump = new ModelStateDump(includeAllocators: true);
        var owners = new Dictionary<string, object>(StringComparer.Ordinal);
        int undone = 0;
        int redone = 0;
        int applied = 0;
        for (int step = 0; step < Steps; step++)
        {
            string context = "seed " + Text(seed) + ", step " + Text(step);
            switch (random.Next(10))
            {
                case 0 or 1:
                    undone += history.Undo() is null ? 0 : 1;
                    break;
                case 2 or 3:
                    redone += history.Redo() is null ? 0 : 1;
                    break;
                case 4:
                    _ = deck.Create(RandomKind(random));
                    break;
                case 5:
                    _ = deck.RemoveAny(random.Next());
                    break;
                case 6:
                    {
                        // Rejected whole: the model and every allocator are as they were, and so is what redo brings back.
                        string before = deck.Dump(dump);
                        ApplyResult failed = engine.Apply(deck.Presentation, [.. RandomBatch(random), new CreateElementOperation { Kind = "shape", Fail = true }]);
                        Assert.AreEqual(ApplyStatus.Rejected, failed.Status, context);
                        ModelStateDump.AssertSame(before, deck.Dump(dump), context);
                        break;
                    }

                default:
                    {
                        DeckOperation[] batch = RandomBatch(random);
                        bool atomic = random.Next(3) > 0;
                        if (!atomic)
                        {
                            batch = [new CreateElementOperation { Kind = RandomKind(random), Fail = true }, .. batch];
                        }

                        _ = module.TakeIssued();
                        string before = deck.Dump(dump);
                        ApplyResult dry = engine.Apply(deck.Presentation, batch, new ApplyOptions(DryRun: true, Atomic: atomic));
                        string[] dryIds = module.TakeIssued();
                        ModelStateDump.AssertSame(before, deck.Dump(dump), context);
                        ApplyResult real = engine.Apply(deck.Presentation, batch, new ApplyOptions(Atomic: atomic));
                        CollectionAssert.AreEqual(dryIds, module.TakeIssued(), context);
                        Assert.AreEqual(atomic ? ApplyStatus.Applied : ApplyStatus.Partial, real.Status, context);
                        Assert.AreEqual(dry.Status, real.Status, context);
                        Assert.AreEqual(CreatedRefs(dry), CreatedRefs(real), context);
                        applied++;
                        break;
                    }
            }

            deck.AssertUniqueIds();
            foreach ((string id, object element) in deck.Elements())
            {
                if (owners.TryGetValue(id, out object? owner))
                {
                    Assert.AreSame(owner, element, "The ID " + id + " named another element before; " + context);
                }
                else
                {
                    owners.Add(id, element);
                }
            }
        }

        Assert.IsGreaterThan(5, undone);
        Assert.IsGreaterThan(0, redone);
        Assert.IsGreaterThan(10, applied);
    }

    // The IDs that the first elements of a kind get in a deck where nothing was ever rolled back or undone.
    private static string[] ExpectedIds(string kind, int count)
    {
        using var deck = new AllocatorTestDeck();
        string[] ids = new string[count];
        for (int i = 0; i < count; i++)
        {
            ids[i] = deck.Create(kind);
        }

        CollectionAssert.AllItemsAreUnique(ids);
        return ids;
    }

    private static string RandomKind(Random random)
    {
        return AllocatorTestDeck.Kinds[random.Next(AllocatorTestDeck.Kinds.Count)];
    }

    private static DeckOperation[] RandomBatch(Random random)
    {
        var batch = new DeckOperation[random.Next(1, 5)];
        for (int i = 0; i < batch.Length; i++)
        {
            batch[i] = random.Next(4) == 0
                ? new CreateElementOperation { Kind = "remove", Pick = random.Next() }
                : new CreateElementOperation { Kind = RandomKind(random) };
        }

        return batch;
    }

    private static string CreatedRefs(ApplyResult result)
    {
        return string.Join('|', result.Operations.Select(static operation => operation + "=" + string.Join(',', operation.Created)));
    }

    private static string Text(int value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }
}
