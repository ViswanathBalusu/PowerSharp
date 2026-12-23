// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations.Formatting;
using PowerSharp.Rendering.Tests.Agent.Lint;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Lint;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-FMT-431")]
public sealed class ContrastFixSuggesterTests
{
    [TestMethod]
    public void TextOnAFilledShape_GetsAThemeColorThatReachesTheRatioAsFill()
    {
        using var deck = new LayoutLintDeck();
        AutoShape box = deck.Box("aaaa", height: 40);
        box.Format.Fill = LayoutLintDeck.Solid(160, 160, 160);
        LayoutLintDeck.Color(box, 255, 255, 255);

        LintFinding finding = deck.FixAndRecheck("PSL3823");

        var fill = (SetFillOperation)finding.SuggestedOps.Single();
        StringAssert.Contains(fill.Fill.Value.ToString(), "theme");
    }
}
