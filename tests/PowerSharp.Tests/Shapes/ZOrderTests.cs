// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Animation;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using static PowerSharp.Tests.Shapes.ShapeDeck;

namespace PowerSharp.Tests.Shapes;

/// <summary>
/// Tests of <c>BringToFront</c>, <c>SendToBack</c> and <c>Move</c> (T09.10.01, FR-SHP-220, FR-SHP-224, IR-SHP-010): the resulting orders, which
/// are written out by hand, and that a z-order change is one undoable change that keeps the shape itself: its ID, its ref, what points at it by
/// ID, and the anchors of preserved content, and that the model sees it as a move and not as a removal and an insertion.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-220")]
[Requirement("FR-SHP-224")]
[Requirement("IR-SHP-010")]
public sealed class ZOrderTests
{
    private static readonly Guid s_creation = new("0a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d");

    // Shapes "a" to "e" in a row, in this z-order, none of them overlapping.
    private static (ShapeDeck Deck, AutoShape[] Shapes) NewRow(int count = 5)
    {
        var deck = new ShapeDeck();
        var shapes = new AutoShape[count];
        for (int i = 0; i < count; i++)
        {
            shapes[i] = Add(deck.Slide, new AutoShape { Name = ((char)('a' + i)).ToString() }, transform: Full(i * 1_000, 0, 100, 100));
        }

        return (deck, shapes);
    }

    private static string Order(ShapeCollection shapes)
    {
        return string.Concat(shapes.Select(static s => s.Name));
    }

    private static ShapeCollection Root(ShapeDeck deck)
    {
        return deck.Slide.Shapes.Shapes;
    }

    // ---- BringToFront and SendToBack ----

    [TestMethod]
    public void BringToFront_MovesTheShapeToTheEnd_AndKeepsTheOrderOfTheOthers()
    {
        (ShapeDeck deck, AutoShape[] s) = NewRow();

        Root(deck).BringToFront(s[1]);

        Assert.AreEqual("acdeb", Order(Root(deck)));
        Assert.AreEqual(4, s[1].ZIndex);
        Root(deck).BringToFront(s[0]);
        Assert.AreEqual("cdeba", Order(Root(deck)));
    }

    [TestMethod]
    public void SendToBack_MovesTheShapeToTheStart_AndKeepsTheOrderOfTheOthers()
    {
        (ShapeDeck deck, AutoShape[] s) = NewRow();

        Root(deck).SendToBack(s[3]);

        Assert.AreEqual("dabce", Order(Root(deck)));
        Assert.AreEqual(0, s[3].ZIndex);
        Root(deck).SendToBack(s[4]);
        Assert.AreEqual("edabc", Order(Root(deck)));
    }

    [TestMethod]
    public void AShapeThatIsFrontmostOrBackmostAlready_StaysAndRecordsNothing()
    {
        (ShapeDeck deck, AutoShape[] s) = NewRow();
        long version = deck.Presentation.Version;
        int sets = deck.Presentation.History!.ChangeSets.Count;

        Root(deck).BringToFront(s[4]);
        Root(deck).SendToBack(s[0]);

        Assert.AreEqual("abcde", Order(Root(deck)));
        Assert.AreEqual(version, deck.Presentation.Version);
        Assert.AreEqual(sets, deck.Presentation.History.ChangeSets.Count);
    }

    [TestMethod]
    public void Move_PutsTheShapeAtTheIndex_AndTheShapesBetweenShiftByOne()
    {
        (ShapeDeck deck, AutoShape[] s) = NewRow();

        Root(deck).Move(0, 3);
        Assert.AreEqual("bcdae", Order(Root(deck)));
        Root(deck).Move(4, 1);
        Assert.AreEqual("becda", Order(Root(deck)));
        Assert.AreEqual(3, s[3].ZIndex);
    }

    [TestMethod]
    public void TheCommands_WorkInsideAGroup_AndLeaveTheParentCollectionAlone()
    {
        var deck = new ShapeDeck();
        AutoShape below = Add(deck.Slide, new AutoShape { Name = "below" }, transform: Full(0, 0, 10, 10));
        var group = new GroupShape { Name = "group" };
        deck.Slide.Shapes.Shapes.Add(group);
        AutoShape[] inside = [.. "xyz".Select(c => new AutoShape { Name = c.ToString(), DeclaredTransform = Full(0, 0, 10, 10) })];
        foreach (AutoShape shape in inside)
        {
            group.Shapes.Add(shape);
        }

        group.Shapes.BringToFront(inside[0]);
        Assert.AreEqual("yzx", Order(group.Shapes));
        group.Shapes.SendToBack(inside[2]);
        Assert.AreEqual("zyx", Order(group.Shapes));
        group.Shapes.Move(0, 1);
        Assert.AreEqual("yzx", Order(group.Shapes));

        Assert.AreEqual("below" + "group", string.Concat(Root(deck).Select(static s => s.Name)));
        Assert.AreSame(group, inside[0].ParentGroup);
        Assert.AreSame(below, Root(deck)[0]);
    }

    // ---- One change, kept identity ----

    [TestMethod]
    public void EachCommand_IsOneChangeOfTheVersion_AndOneUndoStep()
    {
        (ShapeDeck deck, AutoShape[] s) = NewRow();
        Presentation presentation = deck.Presentation;
        Action[] commands =
        [
            () => Root(deck).BringToFront(s[1]),
            () => Root(deck).SendToBack(s[3]),
            () => Root(deck).Move(0, 4),
            () => Root(deck).BringToFront([s[0], s[2]]),
            () => Root(deck).SendToBack([s[3], s[2]]),
        ];

        foreach (Action command in commands)
        {
            string before = Order(Root(deck));
            long version = presentation.Version;
            int sets = presentation.History!.ChangeSets.Count;

            command();
            string after = Order(Root(deck));

            Assert.AreNotEqual(before, after);
            Assert.AreEqual(version + 1, presentation.Version);
            Assert.AreEqual(sets + 1, presentation.History.ChangeSets.Count);
            Assert.IsNotNull(presentation.History.Undo());
            Assert.AreEqual(before, Order(Root(deck)));
            Assert.IsNotNull(presentation.History.Redo());
            Assert.AreEqual(after, Order(Root(deck)));
        }
    }

    [TestMethod]
    public void AZOrderChange_KeepsIds_Refs_AndWhatPointsAtTheShapeById()
    {
        (ShapeDeck deck, AutoShape[] s) = NewRow();
        s[1].CreationId = s_creation;
        uint[] ids = [.. s.Select(static shape => shape.Id)];
        string[] refs = [.. s.Select(static shape => ElementRef.Of(shape).ToString())];
        var animationTarget = ElementReference.ForShape(s[1].Id);
        CommentAuthor author = deck.Presentation.CommentAuthors.Add("Ada", "A");
        Comment comment = deck.Slide.Comments.Add(author, "note", new CommentOptions { Storage = CommentStorage.Modern });
        comment.Anchor = new ShapeAnchor(s[1].Id, s_creation);
        s[1].ClickAction = Hyperlink.ToUrl("https://example.com/target");

        Root(deck).BringToFront(s[1]);
        Root(deck).SendToBack(s[4]);
        Root(deck).Move(2, 0);

        CollectionAssert.AreEqual(ids, s.Select(static shape => shape.Id).ToArray());
        CollectionAssert.AreEqual(refs, s.Select(static shape => ElementRef.Of(shape).ToString()).ToArray());
        for (int i = 0; i < s.Length; i++)
        {
            Assert.AreSame(s[i], deck.Slide.Shapes.FindById(ids[i]));
            Assert.AreSame(s[i], ElementRef.Of(s[i]).Resolve(deck.Presentation).Node);
            Assert.AreSame(deck.Slide.Shapes, s[i].Tree);
            Assert.AreSame(deck.Slide.Shapes, s[i].Parent);
        }

        Assert.AreSame(s[1], deck.Slide.Shapes.FindById(animationTarget.ShapeId!.Value), "An animation target names the shape by ID.");
        Assert.AreEqual(new ShapeAnchor(s[1].Id, s_creation), comment.Anchor, "Moving a shape does not retarget the comments of the shape to the slide.");
        Assert.AreEqual("https://example.com/target", s[1].ClickAction!.Url);
        Assert.AreEqual(0, deck.Sink.Count, "No PS0709 or any other diagnostic is reported.");
    }

    [TestMethod]
    public void AMove_IsReportedAsOneMove_AndNotAsARemovalAndAnInsertion()
    {
        (ShapeDeck deck, AutoShape[] s) = NewRow();
        var changes = new List<PresentationChange>();
        deck.Presentation.VersionStamp.Changed += changes.Add;

        Root(deck).BringToFront(s[0]);
        Root(deck).SendToBack(s[3]);
        Root(deck).Move(1, 2);

        Assert.HasCount(3, changes);
        Assert.IsTrue(changes.All(static c => c.Kind == ChangeKind.Move));
        Assert.AreSame(s[0], changes[0].Node);
        Assert.AreEqual(4, changes[0].Index);
        Assert.AreEqual(0, changes[0].PreviousIndex);
        Assert.AreSame(s[3], changes[1].Node);
        Assert.AreEqual(0, changes[1].Index);
        Assert.AreEqual(2, changes[1].PreviousIndex, "After a went to the front the order is b c d e a.");
        Assert.AreSame(deck.Slide.Shapes, changes[0].Scope);
    }

    [TestMethod]
    public void SeveralMoves_AreReportedAsOneChangeOfTheCollectionOwner()
    {
        (ShapeDeck deck, AutoShape[] s) = NewRow();
        var changes = new List<PresentationChange>();
        deck.Presentation.VersionStamp.Changed += changes.Add;

        Root(deck).BringToFront([s[0], s[1]]);

        PresentationChange change = Assert.ContainsSingle(changes);
        Assert.AreEqual(ChangeKind.Property, change.Kind);
        Assert.AreSame(deck.Slide.Shapes, change.Scope);
    }

    [TestMethod]
    public void MovingAShape_KeepsPreservedPayloadsWithTheChildrenTheyAreAnchoredTo()
    {
        (ShapeDeck deck, AutoShape[] s) = NewRow(4);
        ShapeTree tree = deck.Slide.Shapes;
        tree.Preserved.Add(Payload("before-c", PreservedAnchor.BeforeChild(2)));
        tree.Preserved.Add(Payload("after-d", PreservedAnchor.AfterChild(3)));

        // [a b c d] -> [b c d a]: the payload in front of c stays in front of c, the one behind d stays behind d.
        Root(deck).BringToFront(s[0]);

        Assert.AreEqual(PreservedAnchor.BeforeChild(1), Anchor(tree, "before-c"));
        Assert.AreEqual(PreservedAnchor.AfterChild(2), Anchor(tree, "after-d"));
        Assert.AreEqual(2, tree.Preserved.Count, "No payload is dropped or duplicated.");

        Assert.IsNotNull(deck.Presentation.History!.Undo());
        Assert.AreEqual(PreservedAnchor.BeforeChild(2), Anchor(tree, "before-c"));
        Assert.AreEqual(PreservedAnchor.AfterChild(3), Anchor(tree, "after-d"));
    }

    private static PreservedPayload Payload(string name, PreservedAnchor anchor)
    {
        return PreservedPayload.CreateXml(PreservedFormat.Ooxml, PreservedKind.Element, anchor, "urn:test", name, "<t:" + name + " xmlns:t=\"urn:test\"/>", "t");
    }

    private static PreservedAnchor Anchor(ShapeTree tree, string name)
    {
        return tree.Preserved.Single(p => p.LocalName == name).Anchor;
    }

    // ---- Arguments ----

    [TestMethod]
    public void AShapeThatIsNotInTheCollection_ThrowsAndChangesNothing()
    {
        var deck = new ShapeDeck();
        var group = new GroupShape();
        var child = new AutoShape();
        group.Shapes.Add(child);
        Root(deck).Add(group);
        var detached = new AutoShape();
        long version = deck.Presentation.Version;

        Assert.AreEqual("shape", Assert.ThrowsExactly<ArgumentException>(() => Root(deck).BringToFront(child)).ParamName);
        Assert.ThrowsExactly<ArgumentException>(() => Root(deck).SendToBack(detached));
        Assert.ThrowsExactly<ArgumentException>(() => Root(deck).BringToFront([group, detached]));
        Assert.ThrowsExactly<ArgumentException>(() => Root(deck).BringToFront([group, group]));
        Assert.ThrowsExactly<ArgumentNullException>(() => Root(deck).BringToFront((Shape)null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => Root(deck).SendToBack((IReadOnlyList<Shape>)null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => Root(deck).SendToBack([group, null!]));
        Assert.AreEqual(version, deck.Presentation.Version);
    }

    [TestMethod]
    public void AnEmptyList_ChangesNothing()
    {
        (ShapeDeck deck, _) = NewRow(3);
        long version = deck.Presentation.Version;

        Root(deck).BringToFront([]);
        Root(deck).SendToBack([]);

        Assert.AreEqual("abc", Order(Root(deck)));
        Assert.AreEqual(version, deck.Presentation.Version);
    }
}
