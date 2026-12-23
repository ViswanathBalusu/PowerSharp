// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Lint.Shapes;

/// <summary>PSL0901: shapes of one slide with the same name or none.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-450")]
public sealed class ShapeNameRuleTests
{
    [TestMethod]
    public void TwoShapesOfOneName_TheSecondIsRenamed()
    {
        using var deck = new ShapeLintDeck();
        deck.Rectangle(0, 0).Name = "card";
        deck.Rectangle(100, 0).Name = "card";

        var operation = (SetShapeNameOperation)deck.FixAndRecheck("PSL0901").SuggestedOps[0];

        Assert.AreEqual("card 2", operation.Name);
    }

    [TestMethod]
    public void AShapeWithoutAName_IsNamed()
    {
        using var deck = new ShapeLintDeck();
        deck.Rectangle(0, 0).Name = string.Empty;

        _ = deck.FixAndRecheck("PSL0901");
    }

    [TestMethod]
    public void DistinctNames_AreNoFinding()
    {
        using var deck = new ShapeLintDeck();
        deck.Rectangle(0, 0).Name = "one";
        deck.Rectangle(100, 0).Name = "two";

        Assert.IsEmpty(deck.Findings("PSL0901"));
    }
}
