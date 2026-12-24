// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Testing;

namespace PowerSharp.Cli.Tests.Commands;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LOW-146")]
public sealed class InspectCommandTests
{
    [TestMethod]
    public void EveryPart_FollowsItsSchema()
    {
        using var cli = new CliRunner();
        string deck = cli.Deck(change: static presentation =>
        {
            presentation.Properties.Core.Title = "Results";
            presentation.Slides[1].Hidden = true;
        });
        CliRun run = cli.Run("inspect", deck, "--parts", "--properties", "--text", "--hidden-data", "--json");
        Assert.AreEqual(0, run.ExitCode, run.Error);
        JsonElement json = run.Json("cli/inspect-result");
        Assert.AreEqual("pptx", json.GetProperty("format").GetString());
        Assert.AreEqual("transitional", json.GetProperty("conformance").GetString());
        Assert.AreEqual(1, json.GetProperty("hiddenSlideCount").GetInt32());
        Assert.IsTrue(json.GetProperty("parts").EnumerateArray().Any(static part => part.GetProperty("name").GetString()!.EndsWith("presentation.xml", StringComparison.Ordinal)));
        Assert.IsTrue(json.GetProperty("properties").EnumerateArray().Any(static property => property.GetProperty("name").GetString() == "title" && property.GetProperty("value").GetString() == "Results"));
        CliRunner.AssertFollows(json.GetProperty("text"), "agent/presentation-text");
        CliRunner.AssertFollows(json.GetProperty("hiddenData"), "agent/inspection-report");
    }

    [TestMethod]
    public void TextForPeople_HasTheSameFacts()
    {
        using var cli = new CliRunner();
        string deck = cli.Deck(change: static presentation =>
        {
            presentation.Properties.Core.Title = "Results";
            presentation.Slides[1].Hidden = true;
        });
        CliRun run = cli.Run("inspect", deck, "--parts", "--properties", "--hidden-data", "--text");
        Assert.AreEqual(0, run.ExitCode, run.Error);
        Assert.Contains("slideCount: 2\n", run.Output);
        Assert.Contains("property title: Results\n", run.Output);
        Assert.Contains("part /ppt/presentation.xml (application/", run.Output);
        Assert.Contains("hidden data ", run.Output);
        Assert.Contains("Slide text 2", run.Output);
    }

    [TestMethod]
    public void AnEncryptedPresentation_TellsThatItIs()
    {
        using var cli = new CliRunner();
        string deck = cli.Deck(password: "open sesame");
        CliRun closed = cli.Run("inspect", deck, "--json");
        Assert.AreEqual(0, closed.ExitCode, closed.Error);
        JsonElement json = closed.Json("cli/inspect-result");
        Assert.IsTrue(json.GetProperty("isPasswordProtected").GetBoolean());
        Assert.AreEqual(JsonValueKind.Null, json.GetProperty("slideCount").ValueKind);
        Assert.AreEqual(4, cli.Run("inspect", deck, "--text").ExitCode);
        cli.Variables["DECK"] = "open sesame";
        CliRun open = cli.Run("inspect", deck, "--json", "--text", "--password-env", "DECK");
        Assert.AreEqual(0, open.ExitCode, open.Error);
        Assert.AreEqual(2, open.Json("cli/inspect-result").GetProperty("slideCount").GetInt32());
        Assert.AreEqual(3, cli.Run("inspect", Path.GetDirectoryName(deck)!).ExitCode, "A folder is no presentation.");
    }
}
