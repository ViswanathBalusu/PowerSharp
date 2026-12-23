// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Lint.Shapes;

/// <summary>PSL0905 and PSL0908: rotations that are almost right angles, and text shown upside down.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-450")]
public sealed class RotationRulesTests
{
    [TestMethod]
    public void AlmostARightAngle_IsSetToIt()
    {
        using var deck = new ShapeLintDeck();
        AutoShape shape = deck.Rectangle(100, 100);
        ShapeLintDeck.Turn(shape, 89.5);

        _ = deck.FixAndRecheck("PSL0905");

        Assert.AreEqual(90, shape.GetEffectiveFrame().Value.Rotation.Degrees);
    }

    [TestMethod]
    public void AClearTilt_AndARightAngle_AreNoFinding()
    {
        using var deck = new ShapeLintDeck();
        ShapeLintDeck.Turn(deck.Rectangle(100, 100), 87);
        ShapeLintDeck.Turn(deck.Rectangle(200, 100), 270);

        Assert.IsEmpty(deck.Findings("PSL0905"));
    }

    [TestMethod]
    public void TextTurnedUpsideDown_IsTurnedBack()
    {
        using var deck = new ShapeLintDeck();
        ShapeLintDeck.Turn(deck.Rectangle(100, 100, text: "Total"), 180);

        Assert.IsInstanceOfType<SetRotationOperation>(deck.FixAndRecheck("PSL0908").SuggestedOps[0]);
    }

    [TestMethod]
    public void TextFlippedVertically_IsUnflipped()
    {
        using var deck = new ShapeLintDeck();
        ShapeLintDeck.Turn(deck.Rectangle(100, 100, text: "Total"), 0, flipVertical: true);

        Assert.IsInstanceOfType<SetFlipOperation>(deck.FixAndRecheck("PSL0908").SuggestedOps[0]);
    }

    [TestMethod]
    public void UprightText_AndATurnedShapeWithoutText_AreNoFinding()
    {
        using var deck = new ShapeLintDeck();
        ShapeLintDeck.Turn(deck.Rectangle(100, 100, text: "Total"), 90);
        ShapeLintDeck.Turn(deck.Rectangle(200, 100), 180);
        ShapeLintDeck.Turn(deck.Rectangle(300, 100, text: "Flipped and turned"), 180, flipVertical: true);

        Assert.IsEmpty(deck.Findings("PSL0908"));
    }
}
