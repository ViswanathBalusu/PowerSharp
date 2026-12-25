// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.SecurityScanning;
using PowerSharp.Testing;

namespace PowerSharp.Cli.Tests.Commands;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-182")]
[Requirement("FR-ENH-200")]
public sealed class ScanCommandTests
{
    [TestMethod]
    public void ACleanDeck_HasNoFindings_AndTheOutputPromisesNothing()
    {
        using var cli = new CliRunner();
        string deck = cli.Deck();

        CliRun text = cli.Run("scan", deck);
        CliRun json = cli.Run("scan", deck, "--json");

        Assert.AreEqual(0, text.ExitCode, text.Error);
        Assert.Contains("deck.pptx: 0 findings\n", text.Output);
        Assert.Contains(SecurityScanReport.StaticScanNotice, text.Output);
        Assert.AreEqual(0, json.ExitCode, json.Error);
        JsonElement report = json.Json("agent/security-report");
        Assert.AreEqual(0, report.GetProperty("findings").GetArrayLength());
        Assert.AreEqual(SecurityScanReport.StaticScanNotice, report.GetProperty("notice").GetString());
    }

    [TestMethod]
    public void ADangerousLink_IsAnErrorInEveryFormat()
    {
        using var cli = new CliRunner();
        string deck = cli.Deck(change: static deck => deck.Slides[0].Shapes.Shapes[0].ClickAction = Hyperlink.ToUrl("javascript:alert(1)", allowUnsafeScheme: true));

        CliRun text = cli.Run("scan", deck, "--sarif", cli["scan.sarif"]);
        CliRun json = cli.Run("scan", deck, "--json");

        Assert.AreEqual(1, text.ExitCode, text.Error);
        Assert.Contains("error PSL4033: ", text.Output);
        Assert.AreEqual(1, json.ExitCode, json.Error);
        Assert.AreEqual("PSL4033", json.Json("agent/security-report").GetProperty("findings").EnumerateArray().Single().GetProperty("rule").GetString());
        JsonElement result = JsonElement.Parse(File.ReadAllText(cli["scan.sarif"])).GetProperty("runs")[0].GetProperty("results").EnumerateArray().Single();
        Assert.AreEqual(("PSL4033", "error"), (result.GetProperty("ruleId").GetString(), result.GetProperty("level").GetString()));
    }

    // A macro that a click would run is worth a look; the file with the macro would be the error.
    [TestMethod]
    public void AFindingBelowError_DoesNotFail()
    {
        using var cli = new CliRunner();
        string deck = cli.Deck(change: static deck => deck.Slides[0].Shapes.Shapes[0].ClickAction = Hyperlink.RunMacro("Main"));

        CliRun run = cli.Run("scan", deck, "--json");

        JsonElement[] findings = [.. run.Json("agent/security-report").GetProperty("findings").EnumerateArray()];
        Assert.IsNotEmpty(findings);
        Assert.IsFalse(findings.Any(static finding => finding.GetProperty("severity").GetString() == "error"));
        Assert.AreEqual(0, run.ExitCode, run.Error);
    }

    [TestMethod]
    public void WrongInputs_HaveTheirExitCodes()
    {
        using var cli = new CliRunner();
        string deck = cli.Deck(password: "open sesame");

        Assert.AreEqual(4, cli.Run("scan", deck).ExitCode);
        Assert.AreEqual(3, cli.Run("scan", cli["none.pptx"]).ExitCode);
        Assert.AreEqual(2, cli.Run("scan").ExitCode);
        Assert.AreEqual(7, cli.Run("scan", cli.Deck("other.pptx"), "--sarif", cli.Write("there.sarif", "x")).ExitCode, "It exists.");
    }
}
