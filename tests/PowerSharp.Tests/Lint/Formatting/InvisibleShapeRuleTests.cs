// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Lint.Shapes;
using static PowerSharp.Tests.Lint.Formatting.FormattingFixtures;

namespace PowerSharp.Tests.Lint.Formatting;

/// <summary>PSL1002.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class InvisibleShapeRuleTests
{
    [TestMethod]
    public void AShapeThatShowsNothing_IsDeleted()
    {
        using var deck = new ShapeLintDeck();
        _ = Bare(deck);

        _ = deck.FixAndRecheck("PSL1002");

        Assert.IsEmpty(deck.Shapes);
    }

    [TestMethod]
    public void TextAFillOrALine_MakeAShapeVisible()
    {
        using var deck = new ShapeLintDeck();
        Bare(deck).EnsureTextBody().AddParagraph("Seen");
        Bare(deck, 200).Format.Fill = Solid(200, 0, 0);
        Bare(deck, 300).Format.Line = new LineProperties { Fill = Solid(0, 0, 0) };

        Assert.IsEmpty(deck.Findings("PSL1002"));
    }
}
