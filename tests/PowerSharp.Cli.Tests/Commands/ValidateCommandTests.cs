// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Testing;

namespace PowerSharp.Cli.Tests.Commands;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LOW-148")]
public sealed class ValidateCommandTests
{
    [TestMethod]
    public void AGoodPresentation_HasNoFindings()
    {
        using var cli = new CliRunner();
        CliRun run = cli.Run("validate", cli.Deck(), "--strict", "--json");
        Assert.AreEqual(0, run.ExitCode, run.Output);
        JsonElement json = run.Json("cli/findings");
        Assert.AreEqual(0, json.GetProperty("counted").GetInt32());
        Assert.AreEqual("warning", json.GetProperty("threshold").GetString());
    }

    [TestMethod]
    public void ARepair_IsAFinding_AndStrictFailsOnIt()
    {
        using var cli = new CliRunner();
        string deck = Repairs.Damage(cli.Deck());
        CliRun plain = cli.Run("validate", deck, "--json");
        CliRun strict = cli.Run("validate", deck, "--strict", "--json");
        JsonElement finding = strict.Json("cli/findings").GetProperty("results")[0].GetProperty("findings")[0];
        Assert.AreEqual("warning", finding.GetProperty("level").GetString(), strict.Output);
        Assert.StartsWith("PS", finding.GetProperty("ruleId").GetString());
        Assert.AreEqual(0, plain.ExitCode, "A repair that loses nothing is a warning.");
        Assert.AreEqual(1, strict.ExitCode);
        CliRun text = cli.Run("validate", deck, "--strict");
        Assert.AreEqual(1, text.ExitCode);
        Assert.Contains(": warning PS", text.Output);
        Assert.Contains("[/ppt/slides/slide1.xml]", text.Output);
        Assert.IsEmpty(text.Error, "A finding is not a diagnostic as well.");
    }

    [TestMethod]
    public void SeveralInputs_AreCheckedToTheEnd()
    {
        using var cli = new CliRunner();
        _ = cli.Deck("in/a.pptx");
        _ = Repairs.Damage(cli.Deck("in/deep/b.pptx"));
        byte[] bytes = File.ReadAllBytes(cli["in/a.pptx"]);
        File.WriteAllBytes(cli["in/broken.pptx"], bytes[..100]);
        CliRun run = cli.Run("validate", cli["in"], "--recursive", "--strict", "--json");
        JsonElement[] results = [.. run.Json("cli/findings").GetProperty("results").EnumerateArray()];
        Assert.HasCount(3, results);
        int error = results[1].GetProperty("error").GetProperty("exitCode").GetInt32();
        Assert.AreEqual(error, run.ExitCode, "An input that cannot be checked is more than a finding.");
        Assert.IsTrue(error is 3 or 5);
        Assert.IsNotEmpty(results[2].GetProperty("findings").EnumerateArray().ToArray());
    }
}
