// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Testing;

namespace PowerSharp.Cli.Tests.Commands;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-025")]
public sealed class CodeCommandTests
{
    [TestMethod]
    public void AFolder_ComesBackAsTheSameDeck()
    {
        using var cli = new CliRunner();
        string deck = cli.Deck();

        CliRun export = cli.Run("code", "export", deck, cli["code"], "--json");
        CliRun import = cli.Run("code", "import", cli["code"], cli["again.pptx"]);

        Assert.AreEqual(0, export.ExitCode, export.Error);
        Assert.AreEqual(2, export.Json("cli/code-result").GetProperty("slideCount").GetInt32());
        Assert.Contains("code/deck.json", cli.Files);
        Assert.HasCount(2, cli.Files.Where(static file => file.StartsWith("code/slides/", StringComparison.Ordinal)).ToArray());
        Assert.AreEqual(0, import.ExitCode, import.Error);
        Assert.Contains("2 slides", import.Output);
        Assert.AreEqual(0, cli.Run("diff", deck, cli["again.pptx"]).ExitCode);
    }

    [TestMethod]
    public void ASingleFile_HasTheMediaInIt()
    {
        using var cli = new CliRunner();
        string deck = cli.Deck();

        CliRun export = cli.Run("code", "export", deck, cli["deck.json"], "--single-file");
        CliRun import = cli.Run("code", "import", cli["deck.json"], cli["again.pptx"], "--single-file");

        Assert.AreEqual(0, export.ExitCode, export.Error);
        CliRunner.AssertFollows(JsonElement.Parse(File.ReadAllText(cli["deck.json"])), "agent/deck-as-code");
        Assert.AreEqual(0, import.ExitCode, import.Error);
        Assert.AreEqual(0, cli.Run("diff", deck, cli["again.pptx"]).ExitCode);
    }

    [TestMethod]
    public void WhatIsThere_IsReplacedOnlyWithOverwrite()
    {
        using var cli = new CliRunner();
        string deck = cli.Deck();
        Assert.AreEqual(0, cli.Run("code", "export", deck, cli["code"]).ExitCode);
        Assert.AreEqual(0, cli.Run("code", "export", deck, cli["deck.json"], "--single-file").ExitCode);

        Assert.AreEqual(7, cli.Run("code", "export", deck, cli["code"]).ExitCode);
        Assert.AreEqual(7, cli.Run("code", "export", deck, cli["deck.json"]).ExitCode);
        Assert.AreEqual(7, cli.Run("code", "export", deck, cli["deck.json"], "--single-file").ExitCode);
        Assert.AreEqual(7, cli.Run("code", "import", cli["code"], deck).ExitCode);
        Assert.AreEqual(0, cli.Run("code", "export", deck, cli["code"], "--overwrite").ExitCode);
        Assert.AreEqual(0, cli.Run("code", "import", cli["code"], deck, "--overwrite").ExitCode);
    }

    [TestMethod]
    public void AViolation_IsAnErrorOfTheInput_WithTheFileAndThePlace()
    {
        using var cli = new CliRunner();
        Assert.AreEqual(0, cli.Run("code", "export", cli.Deck(), cli["code"]).ExitCode);
        string slide = cli.Files.First(static file => file.StartsWith("code/slides/", StringComparison.Ordinal));
        File.WriteAllText(cli[slide], File.ReadAllText(cli[slide]).Replace("\"kind\": \"slide\"", "\"kind\": \"page\"", StringComparison.Ordinal));

        CliRun run = cli.Run("code", "import", cli["code"], cli["again.pptx"]);

        Assert.AreEqual(3, run.ExitCode);
        Assert.Contains("PSA4012", run.Error);
        Assert.Contains(slide["code/".Length..] + " at /kind", run.Error);
        Assert.IsFalse(File.Exists(cli["again.pptx"]));
        Assert.AreEqual(3, cli.Run("code", "import", cli["none"], cli["again.pptx"]).ExitCode);
        Assert.AreEqual(2, cli.Run("code", "convert", cli["code"], cli["again.pptx"]).ExitCode);
    }
}
