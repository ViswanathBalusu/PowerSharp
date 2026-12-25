// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Arrangement;
using PowerSharp.Testing;
using static PowerSharp.Tests.Shapes.ShapeDeck;

namespace PowerSharp.Tests.Shapes.Arrangement;

/// <summary>The candidate lines of the smart guides (FR-SHP-237, T09.20.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-237")]
public sealed class SmartGuideCandidateTests
{
    [TestMethod]
    public void Lines_ComeFromTheEdgesAndMiddlesOfVisibleSiblingsAndOfTheSlide()
    {
        var deck = new ShapeDeck();
        AutoShape other = Add(deck.Slide, new AutoShape(), transform: Full(100, 200, 40, 10));
        AutoShape hidden = Add(deck.Slide, new AutoShape(), transform: Full(500, 600, 40, 10));
        hidden.IsHidden = true;
        AutoShape moving = Add(deck.Slide, new AutoShape(), transform: Full(900, 900, 40, 10));

        var guides = SmartGuides.Collect(deck.Slide.Shapes.Shapes, [moving], new Size2D(new Length(1000), new Length(800)));

        CollectionAssert.AreEqual(new long[] { 0, 100, 120, 140, 500, 1000 }, guides.Index(GuideAxis.X).Within(500, 500).Select(static line => line.Coordinate).ToArray());
        CollectionAssert.AreEqual(new long[] { 0, 200, 205, 210, 400, 800 }, guides.Index(GuideAxis.Y).Within(400, 400).Select(static line => line.Coordinate).ToArray());
        GuideLine middle = guides.Index(GuideAxis.X).Within(120, 0).Single();
        Assert.AreEqual(GuideKind.Center, middle.Kind);
        Assert.AreSame(other, middle.Refs.Single());
    }

    [TestMethod]
    public void ATurnedShape_GivesTheLinesOfTheRectangleItCovers()
    {
        GuideRect covered = SmartGuides.BoundsOf(new GuideRect(100, 100, 40, 10), 90);

        Assert.AreEqual(new GuideRect(115, 85, 10, 40), covered);
    }
}
