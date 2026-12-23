// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;

namespace PowerSharp.Tests.Lint.Shapes;

/// <summary>PSL0906: a shape without area.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-450")]
public sealed class DegenerateShapeRuleTests
{
    [TestMethod]
    public void ARectangleWithoutWidth_IsDeleted()
    {
        using var deck = new ShapeLintDeck();
        _ = deck.Rectangle(100, 100, width: 0);

        _ = deck.FixAndRecheck("PSL0906");

        Assert.IsEmpty(deck.Shapes);
    }

    [TestMethod]
    public void AFlatLine_AndARectangle_AreNoFinding()
    {
        using var deck = new ShapeLintDeck();
        _ = deck.Shapes.AddLine(ShapeLintDeck.At(10, 10), ShapeLintDeck.At(100, 10));
        _ = deck.Rectangle(100, 100);
        _ = deck.Rectangle(200, 100, height: 0, text: "Shown");

        Assert.IsEmpty(deck.Findings("PSL0906"));
    }
}
