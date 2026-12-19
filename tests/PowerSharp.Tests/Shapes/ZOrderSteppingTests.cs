// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Shapes;
using PowerSharp.Testing;
using static PowerSharp.Tests.Shapes.ShapeDeck;

namespace PowerSharp.Tests.Shapes;

/// <summary>
/// Tests of <c>BringForward</c> and <c>SendBackward</c> with <see cref="ZOrderStep.NextOverlapping"/> and <see cref="ZOrderStep.OnePosition"/>
/// (T09.10.02, FR-SHP-221, FR-SHP-222, spec 09 section 6.12) on siblings that overlap, that do not and that are rotated. The rectangles are small
/// whole numbers of EMU, so that the overlaps can be seen from the numbers; the expected orders follow from the algorithm of section 6.12.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-221")]
[Requirement("FR-SHP-222")]
public sealed class ZOrderSteppingTests
{
    private static ShapeDeck NewDeck(out Dictionary<string, AutoShape> shapes, params (string Name, DeclaredTransform Frame)[] items)
    {
        var deck = new ShapeDeck();
        shapes = [];
        foreach ((string name, DeclaredTransform frame) in items)
        {
            shapes[name] = Add(deck.Slide, new AutoShape { Name = name }, transform: frame);
        }

        return deck;
    }

    private static string Order(ShapeDeck deck)
    {
        return string.Join(",", deck.Slide.Shapes.Shapes.Select(static s => s.Name));
    }

    // a (0,0,100,100) and c (50,50,100,100) overlap; b (500,0,100,100) and d (300,300,50,50) overlap nothing.
    private static ShapeDeck FourShapes(out Dictionary<string, AutoShape> s)
    {
        return NewDeck(out s, ("a", Full(0, 0, 100, 100)), ("b", Full(500, 0, 100, 100)), ("c", Full(50, 50, 100, 100)), ("d", Full(300, 300, 50, 50)));
    }

    // ---- Overlapping siblings ----

    [TestMethod]
    public void BringForward_PassesTheNearestOverlappingSiblingInFront_AndLandsDirectlyAboveIt()
    {
        ShapeDeck deck = FourShapes(out Dictionary<string, AutoShape> s);

        // b does not overlap a; c does: a goes above c.
        deck.Slide.Shapes.Shapes.BringForward(s["a"]);

        Assert.AreEqual("b,c,a,d", Order(deck));
    }

    [TestMethod]
    public void SendBackward_PassesTheNearestOverlappingSiblingBehind_AndLandsDirectlyBelowIt()
    {
        ShapeDeck deck = FourShapes(out Dictionary<string, AutoShape> s);

        // b does not overlap c; a does: c goes below a.
        deck.Slide.Shapes.Shapes.SendBackward(s["c"]);

        Assert.AreEqual("c,a,b,d", Order(deck));
    }

    [TestMethod]
    public void TheNearestOverlappingSibling_IsTheFirstInThatDirection_NotTheLastOne()
    {
        // All three overlap each other: the nearest one in each direction is the target.
        ShapeDeck deck = NewDeck(out Dictionary<string, AutoShape> s, ("a", Full(0, 0, 100, 100)), ("b", Full(10, 10, 100, 100)), ("c", Full(20, 20, 100, 100)));

        deck.Slide.Shapes.Shapes.BringForward(s["a"], ZOrderStep.NextOverlapping);
        Assert.AreEqual("b,a,c", Order(deck));

        deck.Slide.Shapes.Shapes.SendBackward(s["c"], ZOrderStep.NextOverlapping);
        Assert.AreEqual("b,c,a", Order(deck));
    }

    // ---- Siblings that do not overlap ----

    [TestMethod]
    public void WhenNoSiblingInFrontOverlaps_BringForwardMovesByOnePosition()
    {
        ShapeDeck deck = FourShapes(out Dictionary<string, AutoShape> s);

        deck.Slide.Shapes.Shapes.BringForward(s["b"]);

        Assert.AreEqual("a,c,b,d", Order(deck));
    }

    [TestMethod]
    public void WhenNoSiblingBehindOverlaps_SendBackwardMovesByOnePosition()
    {
        ShapeDeck deck = FourShapes(out Dictionary<string, AutoShape> s);

        deck.Slide.Shapes.Shapes.SendBackward(s["d"]);

        Assert.AreEqual("a,b,d,c", Order(deck));
    }

    [TestMethod]
    public void TheFrontmostShape_CannotGoForward_AndTheBackmostCannotGoBack_ForEitherStep()
    {
        ShapeDeck deck = FourShapes(out Dictionary<string, AutoShape> s);
        long version = deck.Presentation.Version;

        foreach (ZOrderStep step in new[] { ZOrderStep.NextOverlapping, ZOrderStep.OnePosition })
        {
            deck.Slide.Shapes.Shapes.BringForward(s["d"], step);
            deck.Slide.Shapes.Shapes.SendBackward(s["a"], step);
        }

        Assert.AreEqual("a,b,c,d", Order(deck));
        Assert.AreEqual(version, deck.Presentation.Version);
    }

    [TestMethod]
    public void RectanglesThatOnlyTouch_DoNotOverlap()
    {
        // t touches a along x = 100; c overlaps both. Passing t would be right only if touching counted.
        ShapeDeck deck = NewDeck(out Dictionary<string, AutoShape> s, ("a", Full(0, 0, 100, 100)), ("t", Full(100, 0, 100, 100)), ("c", Full(50, 50, 100, 100)));

        deck.Slide.Shapes.Shapes.BringForward(s["a"]);

        Assert.AreEqual("t,c,a", Order(deck));
    }

    [TestMethod]
    public void AShapeWithoutHeight_OverlapsWhatItCrosses()
    {
        // The horizontal line l has no area; it crosses a and does not reach x.
        ShapeDeck deck = NewDeck(out Dictionary<string, AutoShape> s, ("a", Full(0, 0, 100, 100)), ("x", Full(500, 500, 10, 10)), ("l", Full(50, 40, 200, 0)));
        Assert.AreEqual(0, s["l"].GetSlideBounds().Height.Emu);

        deck.Slide.Shapes.Shapes.BringForward(s["a"]);
        Assert.AreEqual("x,l,a", Order(deck));

        deck.Slide.Shapes.Shapes.SendBackward(s["x"]);
        Assert.AreEqual("x,l,a", Order(deck), "x is backmost already.");
        deck.Slide.Shapes.Shapes.SendBackward(s["l"]);
        Assert.AreEqual("l,x,a", Order(deck), "Nothing behind l overlaps it: one position.");
    }

    // ---- OnePosition ----

    [TestMethod]
    public void OnePosition_MovesByExactlyOneIndex_WhetherOrNotTheSiblingOverlaps()
    {
        ShapeDeck deck = FourShapes(out Dictionary<string, AutoShape> s);

        // a overlaps c, but the sibling next in front of a is b, which it does not overlap.
        deck.Slide.Shapes.Shapes.BringForward(s["a"], ZOrderStep.OnePosition);
        Assert.AreEqual("b,a,c,d", Order(deck));

        // d overlaps nothing; the sibling next behind it is c.
        deck.Slide.Shapes.Shapes.SendBackward(s["d"], ZOrderStep.OnePosition);
        Assert.AreEqual("b,a,d,c", Order(deck));

        deck.Slide.Shapes.Shapes.SendBackward(s["c"], ZOrderStep.OnePosition);
        Assert.AreEqual("b,a,c,d", Order(deck));
    }

    [TestMethod]
    public void TheShortOverloads_AreNextOverlapping()
    {
        ShapeDeck deck = FourShapes(out Dictionary<string, AutoShape> s);
        ShapeCollection shapes = deck.Slide.Shapes.Shapes;

        shapes.BringForward(s["a"]);
        Assert.AreEqual("b,c,a,d", Order(deck));
        shapes.SendBackward(s["a"]);
        Assert.AreEqual("b,a,c,d", Order(deck), "c is behind a and overlaps it: a goes below c.");
    }

    // ---- Rotated siblings ----

    [TestMethod]
    public void ARotatedSibling_IsMeasuredByItsRotatedBounds_SoItCanMissAShapeItsFrameCovers()
    {
        // r is 200 x 20 at (50, 40): its frame overlaps a (x 50..100). Turned 90 degrees about (150, 50) it covers x 140..160, y -50..150, which does not.
        ShapeDeck deck = NewDeck(out Dictionary<string, AutoShape> s, ("a", Full(0, 0, 100, 100)), ("r", Full(50, 40, 200, 20, degrees: 90)), ("c", Full(0, 0, 100, 100)));
        Assert.AreEqual(Box(140, -50, 20, 200), s["r"].GetSlideBounds());

        deck.Slide.Shapes.Shapes.BringForward(s["a"]);

        Assert.AreEqual("r,c,a", Order(deck), "r is passed over; c is the first sibling that overlaps a.");
    }

    [TestMethod]
    public void ARotatedSibling_IsMeasuredByItsRotatedBounds_SoItCanReachAShapeItsFrameMisses()
    {
        // t is 20 x 200 at (140, -50): its frame misses a. Turned 90 degrees about (150, 50) it covers x 50..250, y 40..60, which overlaps a.
        ShapeDeck deck = NewDeck(out Dictionary<string, AutoShape> s, ("a", Full(0, 0, 100, 100)), ("x", Full(500, 500, 10, 10)), ("t", Full(140, -50, 20, 200, degrees: 90)));
        Assert.AreEqual(Box(50, 40, 200, 20), s["t"].GetSlideBounds());

        deck.Slide.Shapes.Shapes.BringForward(s["a"]);

        Assert.AreEqual("x,t,a", Order(deck));
    }

    [TestMethod]
    public void TheMovingShapeItself_IsMeasuredByItsRotatedBounds_BothWays()
    {
        // m is 200 x 20 at (-50, 40), turned 90 degrees about (50, 50): it covers x 40..60, y -50..150. Its frame (x -50..150, y 40..60) meets neither p nor
        // q, which are 10 x 10 at (45, 120), and only touches n (150, 0, 100, 100); the turned bounds meet p and q and not n.
        ShapeDeck forward = NewDeck(out Dictionary<string, AutoShape> f, ("m", Full(-50, 40, 200, 20, degrees: 90)), ("n", Full(150, 0, 100, 100)), ("q", Full(45, 120, 10, 10)), ("z", Full(500, 500, 10, 10)));
        Assert.AreEqual(Box(40, -50, 20, 200), f["m"].GetSlideBounds());

        forward.Slide.Shapes.Shapes.BringForward(f["m"]);

        Assert.AreEqual("n,q,m,z", Order(forward), "q is the first sibling in front of m that its turned bounds meet.");

        ShapeDeck backward = NewDeck(out Dictionary<string, AutoShape> b, ("p", Full(45, 120, 10, 10)), ("x", Full(500, 500, 10, 10)), ("m", Full(-50, 40, 200, 20, degrees: 90)));

        backward.Slide.Shapes.Shapes.SendBackward(b["m"]);

        Assert.AreEqual("m,p,x", Order(backward), "x is not met; p is the nearest behind m that is.");
    }

    // ---- Groups ----

    [TestMethod]
    public void InsideAScaledGroup_SiblingsAreMeasuredOnTheSlide()
    {
        var deck = new ShapeDeck();
        var group = new GroupShape
        {
            Name = "g",
            DeclaredGroupTransform = new DeclaredGroupTransform(At(1_000, 1_000), Sized(1_000, 1_000), At(0, 0), Sized(500, 500), null, null, null),
        };
        deck.Slide.Shapes.Shapes.Add(group);
        var a = new AutoShape { Name = "a", DeclaredTransform = Full(0, 0, 100, 100) };
        var b = new AutoShape { Name = "b", DeclaredTransform = Full(300, 300, 10, 10) };
        var c = new AutoShape { Name = "c", DeclaredTransform = Full(90, 90, 50, 50) };
        group.Shapes.Add(a);
        group.Shapes.Add(b);
        group.Shapes.Add(c);
        Assert.AreEqual(Box(1_000, 1_000, 200, 200), a.GetSlideBounds());

        group.Shapes.BringForward(a);

        Assert.AreEqual("b,c,a", string.Join(",", group.Shapes.Select(static s => s.Name)));
        Assert.AreEqual("g", string.Join(",", deck.Slide.Shapes.Shapes.Select(static s => s.Name)));
    }

    [TestMethod]
    public void AnUndefinedStep_ThrowsAndChangesNothing()
    {
        ShapeDeck deck = FourShapes(out Dictionary<string, AutoShape> s);

        Assert.AreEqual("step", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => deck.Slide.Shapes.Shapes.BringForward(s["a"], (ZOrderStep)7)).ParamName);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => deck.Slide.Shapes.Shapes.SendBackward(s["a"], (ZOrderStep)(-1)));
        Assert.AreEqual("a,b,c,d", Order(deck));
    }
}
