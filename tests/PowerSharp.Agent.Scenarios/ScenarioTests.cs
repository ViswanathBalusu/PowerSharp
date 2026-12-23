// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Testing;

namespace PowerSharp.Agent.Scenarios;

/// <summary>Runs every scenario file (TR-AIX-005): <c>Scenarios/create-edit-undo</c> (T38.15.02) and <c>Scenarios/fix-lint</c> (T38.15.03).</summary>
[TestClass]
[TestCategory(TestCategories.Agent)]
public sealed class ScenarioTests
{
    internal static string Root => Path.Combine(AppContext.BaseDirectory, "Scenarios");

    /// <summary>The IDs of all scenarios, in ordinal order.</summary>
    public static IEnumerable<object[]> Ids()
    {
        return Directory.EnumerateFiles(Root, "*.json", SearchOption.AllDirectories)
            .Select(static file => Path.ChangeExtension(Path.GetRelativePath(Root, file), null).Replace('\\', '/'))
            .Order(StringComparer.Ordinal)
            .Select(static id => new object[] { id });
    }

    /// <summary>Names a case after its scenario.</summary>
    public static string NameOf(MethodInfo method, object[] data)
    {
        ArgumentNullException.ThrowIfNull(data);
        return (string)data[0];
    }

    [TestMethod]
    [Requirement("TR-AIX-005")]
    [DynamicData(nameof(Ids), DynamicDataDisplayName = nameof(NameOf))]
    public void Run_Scenario_EveryStepPasses(string id)
    {
        Scenario scenario = Read(id);

        LintFinding[] left = [];
        ScenarioReport report = ScenarioRunner.Run(scenario, last => left = [.. last.Findings]);

        Assert.AreEqual(id, scenario.Id, "The ID of a scenario is its path.");
        Assert.IsTrue(report.Succeeded, report.ToString());
        Assert.IsEmpty(left.Where(static finding => finding.SuggestedOps.Count > 0 && FixLintCoverageTests.SuggestsNothing(finding.RuleId)), "FixLintCoverageTests lists the rule as one that suggests nothing.");
    }

    internal static Scenario Read(string id)
    {
        return Scenario.Parse(File.ReadAllText(Path.Combine(Root, id + ".json")));
    }
}
