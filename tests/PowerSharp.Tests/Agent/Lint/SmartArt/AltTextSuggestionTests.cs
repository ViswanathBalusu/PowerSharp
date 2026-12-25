// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Operations.SmartArt;

namespace PowerSharp.Tests.Agent.Lint.SmartArt;

/// <summary>PSL3810 suggests the summary of a diagram as its alternative text (T18.32.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SMA-272")]
public sealed class AltTextSuggestionTests
{
    [TestMethod]
    public void SuggestedOperation_SetsTheCandidate_AndClearsTheFinding()
    {
        using Presentation presentation = SmartArtOps.Deck();
        var linter = new DeckLinter(new LintRuleRegistryBuilder().AddCore().Build());

        LintFinding finding = linter.Lint(presentation).Findings.Single(static found => found.RuleId == "PSL3810");
        var suggested = (SetAltTextOperation)finding.SuggestedOps.Single();
        Assert.AreEqual(SmartArtOps.Frame(presentation).Diagram.GetAccessibleSummary().AltTextCandidate, suggested.AltText);
        Assert.AreEqual("Basic Block List diagram with 3 items: Plan, Build.", suggested.AltText);

        _ = SmartArtOps.Applied(presentation, suggested);
        Assert.IsFalse(linter.Lint(presentation).Findings.Any(static found => found.RuleId == "PSL3810"));
    }
}
