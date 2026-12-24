// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Rendering.Lint;
using PowerSharp.Testing;

namespace PowerSharp.Cli.Tests.Commands;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LOW-151")]
[Requirement("FR-LOW-202")]
public sealed class LintCommandTests
{
    [TestMethod]
    [Requirement("FR-LOW-157")]
    public void TheReport_IsTheOneOfTheLinter()
    {
        using var cli = new CliRunner();
        string deck = cli.Deck();
        CliRun run = cli.Run("lint", deck, "--json");
        Assert.AreEqual(1, run.ExitCode, run.Error);
        Assert.IsNotEmpty(run.Json("agent/lint-report").GetProperty("findings").EnumerateArray().ToArray());

        using var presentation = Presentation.Load(deck);
        using var measurement = new LayoutMeasurement();
        var linter = new DeckLinter(new LintRuleRegistryBuilder().AddCore().Add(new RenderingLintModule(measurement)).Build());
        Assert.AreEqual(linter.Lint(presentation).ToJson(OperationRegistry.Core) + "\n", run.Output);
    }

    [TestMethod]
    public void TheSeverity_DecidesWhatIsReportedAndTheExitCode()
    {
        using var cli = new CliRunner();
        string deck = cli.Deck();
        string[] all = Severities(cli.Run("lint", deck, "--json"));
        CliRun warnings = cli.Run("lint", deck, "--json", "--min-severity", "warning");
        CollectionAssert.AreEqual(all.Where(static severity => severity != "info").ToArray(), Severities(warnings));
        CliRun errors = cli.Run("lint", deck, "--json", "--min-severity", "error");
        int count = all.Count(static severity => severity == "error");
        Assert.HasCount(count, Severities(errors));
        Assert.AreEqual(count > 0 ? 1 : 0, errors.ExitCode);
        Assert.AreEqual(2, cli.Run("lint", deck, "--min-severity", "high").ExitCode);
    }

    [TestMethod]
    public void Rules_AreTheOnlyOnesThatRun()
    {
        using var cli = new CliRunner();
        string deck = cli.Deck();
        string[] rules = Rules(cli.Run("lint", deck, "--json"));
        string rule = rules[0];
        CliRunner.AssertList(Rules(cli.Run("lint", deck, "--json", "--rules", rule)), rule);
        CliRun text = cli.Run("lint", deck, "--rules", rule);
        Assert.Contains(" " + rule + ": ", text.Output);
        CliRun unknown = cli.Run("lint", deck, "--rules", "PSL9999");
        Assert.AreEqual(2, unknown.ExitCode);
        Assert.Contains("PSL9999", unknown.Error);
        Assert.AreEqual(2, cli.Run("lint", deck, "--rules", ",").ExitCode);
    }

    [TestMethod]
    [Requirement("FR-LOW-158")]
    public void AConfigFile_SetsRulesSeveritiesAndTheThreshold()
    {
        using var cli = new CliRunner();
        string deck = cli.Deck();
        string rule = Rules(cli.Run("lint", deck, "--json"))[0];
        string config = cli.Write("lint.json", "{\"minSeverity\":\"error\",\"onlyEnabledRules\":true,\"rules\":{\"" + rule + "\":{\"enabled\":true,\"severity\":\"error\"}}}");
        CliRun run = cli.Run("lint", deck, "--json", "--config", config);
        Assert.AreEqual(1, run.ExitCode, run.Error);
        CliRunner.AssertList(Rules(run), rule);
        CliRunner.AssertList(Severities(run).Distinct(), "error");
        Assert.AreEqual(0, cli.Run("lint", deck, "--config", cli.Write("lint.json", "{\"onlyEnabledRules\":true,\"rules\":{\"" + rule + "\":{\"enabled\":false}}}")).ExitCode);
        foreach (string wrong in new[] { "{\"rules\":{\"PSL9999\":{}}}", "{\"rules\":{\"" + rule + "\":{\"thresholds\":{\"none\":1}}}}", "{\"severity\":\"info\"}", "{\"minSeverity\":\"high\"}" })
        {
            Assert.AreEqual(2, cli.Run("lint", deck, "--config", cli.Write("lint.json", wrong)).ExitCode, wrong);
        }
    }

    [TestMethod]
    public void Fix_WritesACorrectedPresentation()
    {
        using var cli = new CliRunner();
        string deck = cli.Deck();
        byte[] before = File.ReadAllBytes(deck);
        JsonElement report = cli.Run("lint", deck, "--json").Json("agent/lint-report");
        JsonElement fixable = report.GetProperty("findings").EnumerateArray().First(static finding => finding.GetProperty("suggestedOps").GetArrayLength() > 0);
        string rule = fixable.GetProperty("ruleId").GetString()!;
        CliRun run = cli.Run("lint", deck, "--rules", rule, "--fix", "-o", cli["fixed.pptx"], "--json");
        Assert.AreEqual(0, run.ExitCode, run.Output + run.Error);
        Assert.IsEmpty(run.Json("agent/lint-report").GetProperty("findings").EnumerateArray().ToArray());
        Assert.Contains("corrections were applied", run.Error);
        Assert.AreEqual(0, cli.Run("lint", cli["fixed.pptx"], "--rules", rule).ExitCode);
        CollectionAssert.AreEqual(before, File.ReadAllBytes(deck));
        Assert.AreEqual(2, cli.Run("lint", deck, "-o", cli["other.pptx"]).ExitCode, "Without --fix there is no output.");
    }

    private static string[] Severities(CliRun run)
    {
        return [.. run.Json("agent/lint-report").GetProperty("findings").EnumerateArray().Select(static finding => finding.GetProperty("severity").GetString()!)];
    }

    private static string[] Rules(CliRun run)
    {
        return [.. run.Json("agent/lint-report").GetProperty("findings").EnumerateArray().Select(static finding => finding.GetProperty("ruleId").GetString()!).Distinct()];
    }
}
