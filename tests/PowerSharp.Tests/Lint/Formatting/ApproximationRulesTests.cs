// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Lint.Shapes;
using static PowerSharp.Tests.Lint.Formatting.FormattingFixtures;

namespace PowerSharp.Tests.Lint.Formatting;

/// <summary>PSL1007, PSL1008 and PSL1009.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ApproximationRulesTests
{
    [TestMethod]
    public void ASketchedLine_IsMadePlain()
    {
        using var deck = new ShapeLintDeck();
        deck.Rectangle(100, 100).Format.Line = new LineProperties { Fill = Solid(0, 0, 0), Width = Length.FromPoints(2), Sketch = new LineSketch(LineSketchType.Curved) };

        _ = deck.FixAndRecheck("PSL1007");
    }

    [TestMethod]
    public void APlainShape_IsNoFinding()
    {
        using var deck = new ShapeLintDeck();
        _ = deck.Rectangle(100, 100);

        Assert.IsEmpty(deck.Findings("PSL1007"));
    }

    [TestMethod]
    public void ALinkedPictureFill_IsReported_WithoutASuggestion()
    {
        using var deck = new ShapeLintDeck();
        deck.Rectangle(100, 100).Format.Fill = new PictureFill(new Blip { Link = new Uri("cat.png", UriKind.Relative) });

        Assert.IsEmpty(deck.Findings("PSL1008").Single().SuggestedOps);
    }

    [TestMethod]
    public void APictureFillWithTooFewPixels_IsReported()
    {
        using var deck = new ShapeLintDeck();
        LineAndPictureRulesTests.Picture(deck, 50, 50);

        Assert.HasCount(1, deck.Findings("PSL1009"));
    }

    [TestMethod]
    public void APictureFillWithEnoughPixels_IsNoFinding_AndNotLinked()
    {
        using var deck = new ShapeLintDeck();
        LineAndPictureRulesTests.Picture(deck, 300, 300);

        Assert.IsEmpty(deck.Findings("PSL1009"));
        Assert.IsEmpty(deck.Findings("PSL1008"));
    }
}
