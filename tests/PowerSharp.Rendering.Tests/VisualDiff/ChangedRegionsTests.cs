// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Diffing;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Vision;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.VisualDiff;

/// <summary>Where the changes of a diff are on a page (T40.03.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-005")]
public sealed class ChangedRegionsTests
{
    [TestMethod]
    public void AMovedShape_GivesTwoRegions()
    {
        using var pair = new DiffPair(static deck => DiffPair.AddBox(deck.Slide, 50, 60, 100, 40), static deck => DiffPair.Move(deck.Slides[0].Shapes.Shapes[0], 400, 300));

        ChangedRegion before = Assert.ContainsSingle(pair.Regions(isAfter: false));
        ChangedRegion after = Assert.ContainsSingle(pair.Regions(isAfter: true));

        AssertNear(new RectangleF(50, 60, 100, 40), before.Bounds);
        AssertNear(new RectangleF(400, 300, 100, 40), after.Bounds);
        Assert.AreSame(before.Changes[0], after.Changes[0]);
    }

    [TestMethod]
    public void OverlappingRegions_Merge_AndOthersStayApart()
    {
        // The first two overlap; the rectangle around them reaches the third. The last one is far away.
        using var pair = new DiffPair(
            static deck =>
            {
                _ = DiffPair.AddBox(deck.Slide, 0, 0, 100, 40);
                _ = DiffPair.AddBox(deck.Slide, 80, 30, 100, 100);
                _ = DiffPair.AddBox(deck.Slide, 10, 90, 30, 30);
                _ = DiffPair.AddBox(deck.Slide, 500, 300, 100, 40);
            },
            static deck =>
            {
                foreach (Shape shape in deck.Slides[0].Shapes.Shapes)
                {
                    ((AutoShape)shape).Format.Fill = PowerSharp.Formatting.Fill.Solid(PowerSharp.Primitives.Colors.ColorSpec.FromSrgb(200, 0, 0));
                }
            });

        IReadOnlyList<ChangedRegion> regions = pair.Regions(isAfter: true);

        Assert.HasCount(2, regions);
        AssertNear(new RectangleF(0, 0, 180, 130), regions[0].Bounds);
        Assert.HasCount(3, regions[0].Changes);
        AssertNear(new RectangleF(500, 300, 100, 40), regions[1].Bounds);
        CollectionAssert.AreEqual(pair.Diff.Changes.ToArray(), regions.SelectMany(static region => region.Changes).ToArray());
    }

    [TestMethod]
    public void AChangedWord_IsTheLineThatItIsOn()
    {
        // Three lines of a box at (100, 100): each paragraph is one line of 24 pt.
        using var pair = new DiffPair(
            static deck => deck.AddTextBox("First line\nSecond line\nThird line", 300, 200),
            static deck => ((AutoShape)deck.Slides[0].Shapes.Shapes[0]).TextBody!.Paragraphs[1].Runs.First().Text = "Second row");

        ChangedRegion before = Assert.ContainsSingle(pair.Regions(isAfter: false));
        ChangedRegion after = Assert.ContainsSingle(pair.Regions(isAfter: true));

        AssertNear(new RectangleF(100, 124, 110, 24), before.Bounds);
        AssertNear(new RectangleF(100, 124, 100, 24), after.Bounds);
        Assert.IsTrue(after.Changes.All(static change => change.ElementKind == DiffElementKind.Text));
    }

    [TestMethod]
    public void AWordInAWrappedParagraph_IsOnlyItsOwnLine()
    {
        // 200 pt hold 20 characters, so the paragraph has the lines "aaaa bbbb cccc dddd " and "eeee ffff".
        using var pair = new DiffPair(
            static deck => deck.AddTextBox("aaaa bbbb cccc dddd eeee ffff", 200, 100),
            static deck => ((AutoShape)deck.Slides[0].Shapes.Shapes[0]).TextBody!.Paragraphs[0].Runs.First().Text = "aaaa bbbb cccc dddd eeee gggg");

        AssertNear(new RectangleF(100, 124, 90, 24), Assert.ContainsSingle(pair.Regions(isAfter: true)).Bounds);
    }

    [TestMethod]
    public void AnAddedAndARemovedShape_AreOnOneSideOnly()
    {
        using var added = new DiffPair(static deck => DiffPair.AddBox(deck.Slide, 0, 0, 50, 50), static deck => DiffPair.AddBox(deck.Slides[0], 300, 200, 100, 100));
        using var removed = new DiffPair(static deck => DiffPair.AddBox(deck.Slide, 0, 0, 50, 50), static deck => deck.Slides[0].Shapes.Shapes.Clear());

        Assert.IsEmpty(added.Regions(isAfter: false));
        AssertNear(new RectangleF(300, 200, 100, 100), Assert.ContainsSingle(added.Regions(isAfter: true)).Bounds);
        AssertNear(new RectangleF(0, 0, 50, 50), Assert.ContainsSingle(removed.Regions(isAfter: false)).Bounds);
        Assert.IsEmpty(removed.Regions(isAfter: true));
    }

    [TestMethod]
    public void AChangeThatThePageDoesNotShow_HasNoRegion()
    {
        using var pair = new DiffPair(static deck => DiffPair.AddBox(deck.Slide, 0, 0, 50, 50), static deck => deck.Slides[0].EnsureNotes().Text = "Say hello");

        Assert.IsNotEmpty(pair.Diff.Changes);
        Assert.IsEmpty(pair.Regions(isAfter: true));
    }

    internal static void AssertNear(RectangleF expected, RectangleF actual)
    {
        foreach ((float a, float b) in new[] { (expected.X, actual.X), (expected.Y, actual.Y), (expected.Right, actual.Right), (expected.Bottom, actual.Bottom) })
        {
            Assert.AreEqual(a, b, 0.6f, $"Expected {expected}, was {actual}.");
        }
    }
}
