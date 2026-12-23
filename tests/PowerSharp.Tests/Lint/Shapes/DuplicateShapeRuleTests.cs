// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Lint.Shapes;

/// <summary>PSL0907: a shape that lies on another one that looks the same.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-450")]
public sealed class DuplicateShapeRuleTests
{
    [TestMethod]
    public void TwoEqualShapesOnOnePlace_TheUpperOneIsDeleted()
    {
        using var deck = new ShapeLintDeck();
        AutoShape below = deck.Rectangle(100, 100, text: "Total");
        _ = deck.Rectangle(100, 100, text: "Total");

        _ = deck.FixAndRecheck("PSL0907");

        Assert.AreSame(below, deck.Shapes[0]);
        Assert.HasCount(1, deck.Shapes);
    }

    [TestMethod]
    public void AnotherFill_AnotherText_AndAnotherPlace_AreNoFinding()
    {
        using var deck = new ShapeLintDeck();
        _ = deck.Rectangle(100, 100, text: "Total");
        deck.Rectangle(100, 100, text: "Total").Format.Fill = new SolidFill(ColorSpec.FromSrgb(200, 0, 0));
        _ = deck.Rectangle(100, 100, text: "Sum");
        _ = deck.Rectangle(101, 100, text: "Total");

        Assert.IsEmpty(deck.Findings("PSL0907"));
    }
}
