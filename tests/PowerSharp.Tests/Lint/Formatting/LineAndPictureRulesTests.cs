// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Lint.Shapes;
using PowerSharp.Tests.Pictures;
using static PowerSharp.Tests.Lint.Formatting.FormattingFixtures;

namespace PowerSharp.Tests.Lint.Formatting;

/// <summary>PSL1004, PSL1005 and PSL1006.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class LineAndPictureRulesTests
{
    [TestMethod]
    public void AVeryThinLine_IsWidened()
    {
        using var deck = new ShapeLintDeck();
        deck.Rectangle(100, 100).Format.Line = new LineProperties { Fill = Solid(0, 0, 0), Width = Length.FromPoints(0.1) };

        _ = deck.FixAndRecheck("PSL1004");
    }

    [TestMethod]
    public void AQuarterPointLine_IsNoFinding()
    {
        using var deck = new ShapeLintDeck();
        deck.Rectangle(100, 100).Format.Line = new LineProperties { Fill = Solid(0, 0, 0), Width = Length.FromPoints(0.25) };

        Assert.IsEmpty(deck.Findings("PSL1004"));
    }

    [TestMethod]
    public void AStretchedPictureFill_Covers()
    {
        using var deck = new ShapeLintDeck();
        Picture(deck, 200, 100);

        _ = deck.FixAndRecheck("PSL1005");
    }

    [TestMethod]
    public void APictureFillOfItsOwnProportions_IsNoFinding()
    {
        using var deck = new ShapeLintDeck();
        Picture(deck, 200, 100, width: 100);

        Assert.IsEmpty(deck.Findings("PSL1005"));
    }

    [TestMethod]
    public void AGlowLargerThanAQuarterOfTheShape_IsMadeSmaller()
    {
        using var deck = new ShapeLintDeck();
        deck.Rectangle(100, 100).Format.Effects = new EffectList(Glow: new Glow(ColorSpec.FromSrgb(0, 0, 0), Length.FromPoints(30)));

        _ = deck.FixAndRecheck("PSL1006");
    }

    [TestMethod]
    public void ASmallSoftEdge_IsNoFinding()
    {
        using var deck = new ShapeLintDeck();
        deck.Rectangle(100, 100).Format.Effects = new EffectList(SoftEdge: new SoftEdge(Length.FromPoints(5)));

        Assert.IsEmpty(deck.Findings("PSL1006"));
    }

    internal static void Picture(ShapeLintDeck deck, int pixelWidth, int pixelHeight, double width = 50)
    {
        PresentationImage image = deck.Presentation.Images.Add(PictureDeck.Png(pixelWidth, pixelHeight));
        deck.Rectangle(100, 100, width, 50).Format.Fill = new PictureFill(new Blip(image.Reference), null, new StretchMode(RelativeRect.None));
    }
}
