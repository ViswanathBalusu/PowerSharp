// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Shapes;
using PowerSharp.Testing;
using static PowerSharp.Tests.Shapes.ShapeDeck;

namespace PowerSharp.Tests.Shapes;

/// <summary>
/// Tests of z-order commands on several shapes (T09.10.03, FR-SHP-223, spec 09 section 6.12): the shapes keep their order among each other
/// however they are listed, the shapes that are not listed keep theirs, a listed shape passes only shapes that are not listed, and the whole command
/// is one change. The expected orders are written out by hand.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-223")]
public sealed class MultiShapeZOrderTests
{
    // Shapes named by letter, in the given z-order, in a row where none overlaps another.
    private static (ShapeDeck Deck, Dictionary<char, AutoShape> Shapes) NewRow(string order)
    {
        var deck = new ShapeDeck();
        var shapes = new Dictionary<char, AutoShape>();
        for (int i = 0; i < order.Length; i++)
        {
            shapes[order[i]] = Add(deck.Slide, new AutoShape { Name = order[i].ToString() }, transform: Full(i * 1_000, 0, 100, 100));
        }

        return (deck, shapes);
    }

    private static string Order(ShapeDeck deck)
    {
        return string.Concat(deck.Slide.Shapes.Shapes.Select(static s => s.Name));
    }

    private static Shape[] Pick(Dictionary<char, AutoShape> shapes, string names)
    {
        return [.. names.Select(c => (Shape)shapes[c])];
    }

    // The three interleaved shapes a, b and c, among x, y and z that are not moved.
    private const string Interleaved = "axbycz";

    [TestMethod]
    public void ThreeInterleavedShapes_GoToTheFront_InTheirOrder()
    {
        (ShapeDeck deck, Dictionary<char, AutoShape> s) = NewRow(Interleaved);

        deck.Slide.Shapes.Shapes.BringToFront(Pick(s, "abc"));

        Assert.AreEqual("xyzabc", Order(deck));
    }

    [TestMethod]
    public void ThreeInterleavedShapes_GoToTheBack_InTheirOrder()
    {
        (ShapeDeck deck, Dictionary<char, AutoShape> s) = NewRow(Interleaved);

        deck.Slide.Shapes.Shapes.SendToBack(Pick(s, "abc"));

        Assert.AreEqual("abcxyz", Order(deck));
    }

    [TestMethod]
    [DataRow("cab")]
    [DataRow("bca")]
    [DataRow("cba")]
    public void TheOrderOfTheList_DoesNotChangeTheResult(string listed)
    {
        (ShapeDeck front, Dictionary<char, AutoShape> f) = NewRow(Interleaved);
        (ShapeDeck back, Dictionary<char, AutoShape> b) = NewRow(Interleaved);
        (ShapeDeck forward, Dictionary<char, AutoShape> w) = NewRow(Interleaved);
        (ShapeDeck backward, Dictionary<char, AutoShape> k) = NewRow(Interleaved);

        front.Slide.Shapes.Shapes.BringToFront(Pick(f, listed));
        back.Slide.Shapes.Shapes.SendToBack(Pick(b, listed));
        forward.Slide.Shapes.Shapes.BringForward(Pick(w, listed), ZOrderStep.OnePosition);
        backward.Slide.Shapes.Shapes.SendBackward(Pick(k, listed), ZOrderStep.OnePosition);

        Assert.AreEqual("xyzabc", Order(front));
        Assert.AreEqual("abcxyz", Order(back));
        Assert.AreEqual("xaybzc", Order(forward));
        Assert.AreEqual("abxcyz", Order(backward));
    }

    [TestMethod]
    public void BringForwardByOnePosition_MovesEachShapePastOneShapeThatIsNotMoved()
    {
        (ShapeDeck deck, Dictionary<char, AutoShape> s) = NewRow(Interleaved);

        deck.Slide.Shapes.Shapes.BringForward(Pick(s, "abc"), ZOrderStep.OnePosition);

        Assert.AreEqual("xaybzc", Order(deck));
    }

    [TestMethod]
    public void SendBackwardByOnePosition_MovesEachShapePastOneShapeThatIsNotMoved()
    {
        (ShapeDeck deck, Dictionary<char, AutoShape> s) = NewRow(Interleaved);

        deck.Slide.Shapes.Shapes.SendBackward(Pick(s, "abc"), ZOrderStep.OnePosition);

        // The backmost shape a has nothing behind it; b and c pass one shape each.
        Assert.AreEqual("abxcyz", Order(deck));
    }

    [TestMethod]
    public void ShapesThatAreBlocked_StayWhileTheOthersMove_AndNeverPassEachOther()
    {
        (ShapeDeck deck, Dictionary<char, AutoShape> s) = NewRow("abxc");

        // c is frontmost and cannot move; b and a pass x one after the other, and a does not pass b.
        deck.Slide.Shapes.Shapes.BringForward(Pick(s, "abc"), ZOrderStep.OnePosition);

        Assert.AreEqual("xabc", Order(deck));
    }

    [TestMethod]
    public void ShapesThatAlreadyAreAtTheFrontOrTheBack_ChangeNothing_AndRecordNothing()
    {
        (ShapeDeck deck, Dictionary<char, AutoShape> s) = NewRow("xyabc");
        long version = deck.Presentation.Version;

        deck.Slide.Shapes.Shapes.BringToFront(Pick(s, "abc"));
        deck.Slide.Shapes.Shapes.BringForward(Pick(s, "bac"));
        deck.Slide.Shapes.Shapes.SendToBack(Pick(s, "xy"));
        deck.Slide.Shapes.Shapes.SendBackward(Pick(s, "yx"));

        Assert.AreEqual("xyabc", Order(deck));
        Assert.AreEqual(version, deck.Presentation.Version);
    }

    [TestMethod]
    public void ShapesThatOverlapEachOther_DoNotBlockOneAnother_AndKeepTheirOrder()
    {
        // a and b overlap and both overlap x: both pass x, and a stays behind b.
        var deck = new ShapeDeck();
        AutoShape a = Add(deck.Slide, new AutoShape { Name = "a" }, transform: Full(0, 0, 100, 100));
        AutoShape b = Add(deck.Slide, new AutoShape { Name = "b" }, transform: Full(10, 10, 100, 100));
        Add(deck.Slide, new AutoShape { Name = "x" }, transform: Full(50, 50, 100, 100));

        deck.Slide.Shapes.Shapes.BringForward([b, a]);
        Assert.AreEqual("xab", Order(deck));

        deck.Slide.Shapes.Shapes.SendBackward([a, b]);
        Assert.AreEqual("abx", Order(deck));
    }

    [TestMethod]
    public void EachShape_StepsToItsOwnNextOverlappingSibling_ButNotPastAShapeThatMustStayInFront()
    {
        // a overlaps only r, which is in front of everything; b overlaps nothing. b moves one position, past q; a would go past r, but must stay behind b.
        var deck = new ShapeDeck();
        AutoShape a = Add(deck.Slide, new AutoShape { Name = "a" }, transform: Full(0, 0, 100, 100));
        Add(deck.Slide, new AutoShape { Name = "p" }, transform: Full(300, 300, 10, 10));
        AutoShape b = Add(deck.Slide, new AutoShape { Name = "b" }, transform: Full(600, 600, 50, 50));
        Add(deck.Slide, new AutoShape { Name = "q" }, transform: Full(800, 800, 10, 10));
        Add(deck.Slide, new AutoShape { Name = "r" }, transform: Full(20, 20, 10, 10));

        deck.Slide.Shapes.Shapes.BringForward([a, b]);

        Assert.AreEqual("pqabr", Order(deck));
    }

    [TestMethod]
    public void TheMirrorCase_GoingBackward_IsTheMirrorImage()
    {
        // The deck of the previous test turned around.
        var deck = new ShapeDeck();
        Add(deck.Slide, new AutoShape { Name = "r" }, transform: Full(20, 20, 10, 10));
        Add(deck.Slide, new AutoShape { Name = "q" }, transform: Full(800, 800, 10, 10));
        AutoShape b = Add(deck.Slide, new AutoShape { Name = "b" }, transform: Full(600, 600, 50, 50));
        Add(deck.Slide, new AutoShape { Name = "p" }, transform: Full(300, 300, 10, 10));
        AutoShape a = Add(deck.Slide, new AutoShape { Name = "a" }, transform: Full(0, 0, 100, 100));

        deck.Slide.Shapes.Shapes.SendBackward([a, b]);

        Assert.AreEqual("rbaqp", Order(deck));
    }

    [TestMethod]
    public void AMultiShapeCommand_IsOneVersionAndOneUndoStep_AndKeepsTheIds()
    {
        (ShapeDeck deck, Dictionary<char, AutoShape> s) = NewRow(Interleaved);
        Presentation presentation = deck.Presentation;
        uint[] ids = [.. deck.Slide.Shapes.Shapes.Select(static x => x.Id)];
        long version = presentation.Version;
        int sets = presentation.History!.ChangeSets.Count;

        deck.Slide.Shapes.Shapes.BringToFront(Pick(s, "abc"));

        Assert.AreEqual(version + 1, presentation.Version);
        Assert.AreEqual(sets + 1, presentation.History.ChangeSets.Count);
        Assert.IsNotNull(presentation.History.Undo());
        Assert.AreEqual(Interleaved, Order(deck));
        Assert.IsNotNull(presentation.History.Redo());
        Assert.AreEqual("xyzabc", Order(deck));
        CollectionAssert.AreEquivalent(ids, deck.Slide.Shapes.Shapes.Select(static x => x.Id).ToArray());
        foreach (AutoShape shape in s.Values)
        {
            Assert.AreSame(deck.Slide.Shapes, shape.Parent);
        }
    }
}
