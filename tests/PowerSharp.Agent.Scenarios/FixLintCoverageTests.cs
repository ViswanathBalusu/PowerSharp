// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;

namespace PowerSharp.Agent.Scenarios;

/// <summary>
/// Every lint rule that suggests operations has a scenario that applies them and finds nothing afterwards (T38.15.03). A new rule fails this test until it has a <c>fix</c> step, or a
/// place in one of the two lists below that says why it has none.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Agent)]
public sealed class FixLintCoverageTests
{
    // What to do is a decision about the content, or the file does not have what is needed; their remediation is a text. ScenarioTests checks that none of them suggests an operation.
    private static readonly string[] s_suggestNothing =
    [
        "PSL0501", "PSL0502", "PSL0503", "PSL0601", "PSL0602", "PSL0603", "PSL0705", "PSL0712", "PSL0802", "PSL1008", "PSL1009", "PSL1107", "PSL1202", "PSL1308", "PSL1401", "PSL1406", "PSL1502",
        "PSL1503", "PSL1504", "PSL1505", "PSL1509", "PSL1612", "PSL1614", "PSL1807", "PSL2001", "PSL2101", "PSL2102", "PSL2103", "PSL2104", "PSL2105", "PSL2201", "PSL2202", "PSL2203", "PSL2301",
        "PSL2302", "PSL2402", "PSL2405", "PSL2407", "PSL2702", "PSL2705", "PSL2708", "PSL2709", "PSL3003", "PSL3004", "PSL3101", "PSL3102", "PSL3104", "PSL3105", "PSL3201", "PSL3204", "PSL3206",
        "PSL3302", "PSL3303", "PSL3304", "PSL3305", "PSL3501", "PSL3503", "PSL3801", "PSL3803", "PSL3813", "PSL3814", "PSL3827", "PSL3828", "PSL3829", "PSL4003",
    ];

    // Rules that suggest operations, but not in a way that a scenario can show.
    private static readonly Dictionary<string, string> s_notShown = new(StringComparer.Ordinal)
    {
        ["PSL0706"] = "Loading a file and deleting a slide or a show already remove the links that it looks for.",
        ["PSL1101"] = "Its operation shrinks the text and does not clear the finding (spec 11 section 12.4).",
        ["PSL1501"] = "It suggests generateCaptions only to a host that has a caption generator.",
        ["PSL1604"] = "Only code that edits the workbook makes a cache stale; no file and no operation does. ChartLintFixVerificationTests has it.",
        ["PSL1802"] = "No built-in layout hides nodes. SmartArt.SuggestedFixTests has it with a layout definition of its own.",
        ["PSL1901"] = "It suggests a math font that is there, and the fonts of the scenarios have none. MathLayoutRuleTests applies its suggestion and finds nothing afterwards.",
        ["PSL2701"] = "It runs only under an export profile, which a fix step does not have. RenderingPreflightRuleTests applies its suggestion and finds nothing afterwards.",
        ["PSL2703"] = "It runs only under an export profile, which a fix step does not have. CorePreflightRuleTests applies its suggestion and finds nothing afterwards.",
        ["PSL2704"] = "It runs only under an export profile, which a fix step does not have. CorePreflightRuleTests applies its suggestion and finds nothing afterwards.",
        ["PSL2706"] = "It runs only under an export profile, which a fix step does not have. CorePreflightRuleTests applies its suggestion and finds nothing afterwards.",
        ["PSL2707"] = "It runs only under an export profile, which a fix step does not have. CorePreflightRuleTests applies its suggestion and finds nothing afterwards.",
        ["PSL3002"] = "It runs only under an export profile, which a fix step does not have. WebPreflightRuleTests applies its suggestion and finds nothing afterwards.",
        ["PSL3203"] = "It needs the label that a host requires, which is an option of the host. SecurityLintRulesTests applies its suggestion and finds nothing afterwards.",
        ["PSL4020"] = "It needs a policy of the host and the record of a model, which no operation makes. AiDisclosureRuleTests applies its suggestion and finds nothing afterwards.",
    };

    internal static bool SuggestsNothing(string rule)
    {
        return s_suggestNothing.Contains(rule, StringComparer.Ordinal);
    }

    [TestMethod]
    [Requirement("TR-AIX-005")]
    public void EveryRule_HasAScenarioThatFixesIt_OrAReason()
    {
        string[] rules = [.. ScenarioRun.LintRules.Select(static rule => rule.Id)];
        string[] fixedRules = [.. FixScenarios().SelectMany(static scenario => scenario.Steps).Where(static step => step.Kind == ScenarioStepKind.Fix).Select(static step => step.Body["rule"]!.GetValue<string>())];
        string[] listed = [.. s_suggestNothing, .. s_notShown.Keys];

        Assert.IsEmpty(rules.Except(fixedRules).Except(listed), "Rules without a fix step in Scenarios/fix-lint.");
        Assert.IsEmpty(fixedRules.Intersect(listed), "Rules that have a scenario and are in a list.");
        Assert.IsEmpty(listed.Except(rules), "Rules in a list that do not exist.");
    }

    private static IEnumerable<Scenario> FixScenarios()
    {
        return ScenarioTests.Ids().Select(static id => (string)id[0]).Where(static id => id.StartsWith("fix-lint/", StringComparison.Ordinal)).Select(ScenarioTests.Read);
    }
}
