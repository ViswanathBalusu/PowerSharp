// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.Conversion;
using PowerSharp.Testing;

namespace PowerSharp.Cli.Tests.Commands;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LOW-150")]
[Requirement("FR-LOW-202")]
public sealed class ApplyCommandTests
{
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ABatch_ChangesTheOutputAndNotTheInput(bool isFromStandardInput)
    {
        using var cli = new CliRunner();
        string deck = cli.Deck();
        byte[] before = File.ReadAllBytes(deck);
        string batch = Batch(deck, "New text");
        cli.Input = Encoding.UTF8.GetBytes(batch);
        string ops = isFromStandardInput ? "-" : cli.Write("ops.json", batch);
        CliRun run = cli.Run("apply", deck, "--ops", ops, "-o", cli["out.pptx"], "--json");
        Assert.AreEqual(0, run.ExitCode, run.Output + run.Error);
        JsonElement result = run.Json("agent/apply-result");
        Assert.AreEqual("applied", result.GetProperty("status").GetString());
        Assert.AreEqual("New text", TextOf(cli["out.pptx"]));
        CollectionAssert.AreEqual(before, File.ReadAllBytes(deck));
    }

    [TestMethod]
    public void WithoutAnOutput_TheInputIsReplaced_WhenItMayBe()
    {
        using var cli = new CliRunner();
        string deck = cli.Deck();
        string ops = cli.Write("ops.json", Batch(deck, "New text"));
        Assert.AreEqual(7, cli.Run("apply", deck, "--ops", ops).ExitCode);
        CliRun run = cli.Run("apply", deck, "--ops", ops, "--overwrite");
        Assert.AreEqual(0, run.ExitCode, run.Output + run.Error);
        Assert.Contains("applied, 1 operations", run.Output);
        Assert.AreEqual("New text", TextOf(deck));
        CliRunner.AssertList(cli.Files, "deck.pptx", "ops.json");
    }

    [TestMethod]
    public void ADryRun_WritesNothing()
    {
        using var cli = new CliRunner();
        string deck = cli.Deck();
        CliRun run = cli.Run("apply", deck, "--ops", cli.Write("ops.json", Batch(deck, "New text")), "--dry-run", "--json");
        Assert.AreEqual(0, run.ExitCode, run.Output);
        Assert.IsTrue(run.Json("agent/apply-result").GetProperty("isDryRun").GetBoolean());
        Assert.AreEqual("Slide text 1", TextOf(deck));
        Assert.HasCount(2, cli.Files);
        Assert.AreEqual(2, cli.Run("apply", deck, "--ops", cli["ops.json"], "--dry-run", "-o", cli["out.pptx"]).ExitCode);
    }

    [TestMethod]
    public void ARejectedBatch_IsOne_AndWritesNothing()
    {
        using var cli = new CliRunner();
        string deck = cli.Deck();
        string good = Batch(deck, "New text");
        foreach ((string batch, string[] args) in new (string, string[])[]
        {
            ("""{"ops":[{"op":"noSuchOperation"}]}""", []),
            ("""{"ops":[{"op":"setText","target":"slide:9999/shape:2","text":"x"}]}""", []),
            ("not JSON", []),
            (good, ["--if-match-version", "77"]),
        })
        {
            CliRun run = cli.Run(["apply", deck, "--ops", cli.Write("ops.json", batch), "-o", cli["out.pptx"], "--json", .. args]);
            Assert.AreEqual(1, run.ExitCode, batch + run.Error);
            JsonElement result = run.Json("agent/apply-result");
            Assert.AreEqual("rejected", result.GetProperty("status").GetString());
            Assert.IsNotEmpty(result.GetProperty("errors").EnumerateArray().ToArray());
        }

        Assert.IsFalse(File.Exists(cli["out.pptx"]));
        Assert.Contains("error PSA", cli.Run("apply", deck, "--ops", cli.Write("ops.json", "{}"), "--dry-run").Output);
    }

    [TestMethod]
    public void NonAtomic_KeepsWhatSucceeds_AndNoLintHasNoFindings()
    {
        using var cli = new CliRunner();
        string deck = cli.Deck();
        string good = Batch(deck, "New text");
        string ops = cli.Write("ops.json", good.Replace("]}", ",{\"op\":\"setText\",\"target\":\"slide:9999/shape:2\",\"text\":\"x\"}]}", StringComparison.Ordinal));
        Assert.AreEqual(1, cli.Run("apply", deck, "--ops", ops, "-o", cli["out.pptx"]).ExitCode);
        CliRun run = cli.Run("apply", deck, "--ops", ops, "-o", cli["out.pptx"], "--non-atomic", "--no-lint", "--json");
        Assert.AreEqual(0, run.ExitCode, run.Output);
        JsonElement result = run.Json("agent/apply-result");
        Assert.AreEqual("partial", result.GetProperty("status").GetString());
        Assert.IsFalse(result.TryGetProperty("lint", out JsonElement lint) && lint.ValueKind != JsonValueKind.Null);
        Assert.AreEqual("New text", TextOf(cli["out.pptx"]));
        CliRun linted = cli.Run("apply", deck, "--ops", cli.Write("ops.json", good), "--dry-run", "--json");
        Assert.AreEqual(JsonValueKind.Object, linted.Json("agent/apply-result").GetProperty("lint").ValueKind);
    }

    [TestMethod]
    public void TheOperations_AreNeeded()
    {
        using var cli = new CliRunner();
        string deck = cli.Deck();
        Assert.AreEqual(2, cli.Run("apply", deck, "--dry-run").ExitCode);
        Assert.AreEqual(3, cli.Run("apply", deck, "--dry-run", "--ops", cli["none.json"]).ExitCode);
        Assert.AreEqual(2, cli.Run("apply", deck, "--ops", cli.Write("ops.json", "{}"), "-o", cli["out.pdf"]).ExitCode);
    }

    private static string Batch(string deck, string text)
    {
        using var presentation = Presentation.Load(deck);
        return "{\"ops\":[{\"op\":\"setText\",\"target\":\"" + ElementRef.Of(presentation.Slides[0].Shapes.Shapes[0]) + "\",\"text\":\"" + text + "\"}]}";
    }

    private static string TextOf(string deck)
    {
        using var presentation = Presentation.Load(deck);
        return PresentationText.Extract(presentation).Slides[0].Text;
    }
}
