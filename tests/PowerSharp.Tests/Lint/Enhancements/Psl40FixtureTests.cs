// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.Lint;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Lint.Enhancements;

/// <summary>Every enhancement rule reports its positive deck, is silent for its negative one, and what it suggests clears the finding (T40.36.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-ENH-018")]
public sealed class Psl40FixtureTests
{
    // Codes of the catalog whose rule is not in the core: PSL4010 measures text, so it is in PowerSharp.Rendering, and PseudoLocalizedOverflowRuleTests has its decks.
    private static readonly string[] s_ruleElsewhere = ["PSL4010"];

    public static IEnumerable<object[]> Fixtures => Psl40FixtureHarness.All.Select(static fixture => new object[] { fixture.RuleId });

    [TestMethod]
    [DynamicData(nameof(Fixtures))]
    [Timeout(TestTimeouts.Slow)]
    public void ARule_KeepsWhatItsFixturesSay(string rule)
    {
        Psl40FixtureHarness.Verify(Psl40FixtureHarness.All.Single(fixture => fixture.RuleId == rule));
    }

    [TestMethod]
    public void EveryRuleOfTheCatalog_HasAFixture()
    {
        string[] codes = [.. CodeCatalog.All.Select(static info => info.Code.ToString()).Where(static code => code.StartsWith("PSL40", StringComparison.Ordinal))];
        string[] rules = [.. LintRuleRegistry.Core.Rules.Select(static rule => rule.Id).Where(static id => id.StartsWith("PSL40", StringComparison.Ordinal))];
        string[] fixtures = [.. Psl40FixtureHarness.All.Select(static fixture => fixture.RuleId)];

        CollectionAssert.AllItemsAreUnique(fixtures);
        CollectionAssert.AreEquivalent(codes, rules.Concat(s_ruleElsewhere).ToArray());
        CollectionAssert.AreEquivalent(rules, fixtures, "Register the fixtures of a new rule in Psl40FixtureHarness.");
    }
}
