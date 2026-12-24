// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Testing;

namespace PowerSharp.Cli.Tests.Commands;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-182")]
public sealed class SarifOptionTests
{
    [TestMethod]
    public void Lint_WritesSarifBesidesItsOutput()
    {
        using var cli = new CliRunner();
        string deck = cli.Deck();

        CliRun run = cli.Run("lint", deck, "--sarif", cli["lint.sarif"], "--json");

        Assert.AreEqual(cli.Run("lint", deck, "--json").Output, run.Output);
        JsonElement results = Runs(cli["lint.sarif"])[0].GetProperty("results");
        Assert.AreEqual(run.Json("agent/lint-report").GetProperty("findings").GetArrayLength(), results.GetArrayLength());
        Assert.IsTrue(results.EnumerateArray().All(static result => result.GetProperty("ruleId").GetString()!.StartsWith("PSL", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void Inspect_ReportsTheHiddenData_AndOnlyErrorsAreFindings()
    {
        using var cli = new CliRunner();
        string deck = cli.Deck(change: static deck => deck.Slides[1].Hidden = true);

        CliRun run = cli.Run("inspect", deck, "--sarif", cli["inspect.sarif"]);

        JsonElement[] results = [.. Runs(cli["inspect.sarif"])[0].GetProperty("results").EnumerateArray()];
        Assert.IsNotEmpty(results);
        Assert.AreEqual(results.Any(static result => result.GetProperty("level").GetString() == "error") ? 1 : 0, run.ExitCode, run.Error);
        Assert.AreEqual(cli.Run("inspect", deck).Output, run.Output.Replace("hiddenSlideCount: 1\n", string.Empty, StringComparison.Ordinal), "The hidden slides are only known once the deck is loaded.");
    }

    [TestMethod]
    public void Validate_HasOneRunForEachInput_AndSaysWhichCouldNotBeChecked()
    {
        using var cli = new CliRunner();
        string deck = cli.Deck();
        string broken = cli.Write("broken.pptx", "This is no presentation.");

        CliRun run = cli.Run("validate", deck, broken, "--sarif", cli["validate.sarif"]);

        JsonElement[] runs = Runs(cli["validate.sarif"]);
        Assert.AreEqual(3, run.ExitCode, run.Error);
        Assert.HasCount(2, runs);
        Assert.IsFalse(runs[0].TryGetProperty("invocations", out _));
        Assert.IsFalse(runs[1].GetProperty("invocations")[0].GetProperty("executionSuccessful").GetBoolean());
        Assert.AreEqual(7, cli.Run("validate", deck, "--sarif", cli["validate.sarif"]).ExitCode, "It exists.");
    }

    private static JsonElement[] Runs(string path)
    {
        var log = JsonElement.Parse(File.ReadAllText(path));
        Assert.AreEqual("2.1.0", log.GetProperty("version").GetString());
        return [.. log.GetProperty("runs").EnumerateArray()];
    }
}
