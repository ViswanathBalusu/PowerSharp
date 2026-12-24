// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Testing;

namespace PowerSharp.Cli.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LOW-144")]
[Requirement("FR-LOW-154")]
public sealed class SecurityTests
{
    private const string Secret = "S3cret-pässword";

    [TestMethod]
    [DataRow("\n")]
    [DataRow("\r\n")]
    [DataRow("")]
    public void APasswordInTheStandardInput_IsItsFirstLine(string end)
    {
        using var cli = new CliRunner { Input = Encoding.UTF8.GetBytes(Secret + end + (end.Length > 0 ? "more" : string.Empty)) };
        string deck = cli.Deck(slides: 1, password: Secret);
        CliRun run = cli.Run("convert", deck, "--to", "text", "--password-stdin", "--verbose", "--diagnostics", cli["d.jsonl"]);
        Assert.AreEqual(0, run.ExitCode, run.Error);
        AssertNoSecret(run, cli);
    }

    [TestMethod]
    public void NothingThatCouldBeAPassword_IsWritten()
    {
        using var cli = new CliRunner { Input = Encoding.UTF8.GetBytes(Secret) };
        string deck = cli.Deck(password: "other");
        cli.Variables["DECK"] = Secret;
        foreach (string[] args in new string[][]
        {
            ["--password-env", "DECK"], ["--password-stdin"], ["--password-env", Secret], ["--password-env=" + Secret], ["--password", Secret], ["-p", Secret], ["--password=" + Secret],
            ["--password-env", "DECK", "--password-stdin"], ["--password-stdin=" + Secret],
        })
        {
            CliRun run = cli.Run([.. new[] { "inspect", deck, "--text", "--verbose", "--json", "--overwrite", "--diagnostics", cli["d.jsonl"] }, .. args]);
            Assert.IsTrue(run.ExitCode is 2 or 4, run.Error);
            AssertNoSecret(run, cli);
        }
    }

    [TestMethod]
    public void AnEmptyPassword_IsAUsageError()
    {
        using var cli = new CliRunner();
        string deck = cli.Deck();
        cli.Variables["EMPTY"] = string.Empty;
        Assert.AreEqual(2, cli.Run("inspect", deck, "--password-stdin").ExitCode);
        Assert.AreEqual(2, cli.Run("inspect", deck, "--password-env", "EMPTY").ExitCode);
        cli.Input = new byte[10_000];
        Assert.AreEqual(2, cli.Run("inspect", deck, "--password-stdin").ExitCode, "Too long.");
    }

    [TestMethod]
    public void TheOperationsAndThePassword_AreNotBothInTheStandardInput()
    {
        using var cli = new CliRunner { Input = Encoding.UTF8.GetBytes(Secret) };
        CliRun run = cli.Run("apply", cli.Deck(), "--ops", "-", "--password-stdin", "--dry-run");
        Assert.AreEqual(2, run.ExitCode);
        Assert.Contains("--password-env", run.Error);
    }

    [TestMethod]
    [DataRow("../{name}.{ext}")]
    [DataRow("/{number}.{ext}")]
    [DataRow("a/{number}.{ext}")]
    [DataRow("a\\{number}.{ext}")]
    [DataRow("C:{number}.{ext}")]
    [DataRow("NUL")]
    [DataRow("..")]
    [DataRow("{number}.{ext} ")]
    public void AnOutput_StaysInItsFolder(string pattern)
    {
        using var cli = new CliRunner();
        string deck = cli.Deck("in/deck.pptx");
        foreach (string[] args in new string[][] { ["convert", deck, "--to", "png", "-o", cli["out"] + "/"], ["render", deck, "--out-dir", cli["out"]], ["render", deck, "--vision", "--out-dir", cli["out"]] })
        {
            CliRun run = cli.Run([.. args, "--name-pattern", pattern]);
            Assert.AreEqual(7, run.ExitCode, run.Error);
            CliRunner.AssertList(cli.Files, "in/deck.pptx");
        }
    }

    [TestMethod]
    public void AFileThatExists_StaysWithoutTheOption()
    {
        using var cli = new CliRunner();
        string deck = cli.Deck();
        byte[] before = File.ReadAllBytes(deck);
        string ops = cli.Write("ops.json", """{"ops":[]}""");
        foreach (string name in new[] { "x.pdf", "x.pptx", "deck_002.png", "deck_002.svg", "deck_contact-sheet.json", "x.zip" })
        {
            _ = cli.Write(name, "keep");
        }

        foreach (string[] args in new string[][]
        {
            ["convert", deck, "-o", cli["x.pdf"]], ["convert", deck, "-o", cli["x.pptx"]], ["convert", deck, "--to", "png"], ["convert", deck, "--to", "svg"],
            ["convert", deck, "--to", "png", "-o", cli["x.zip"]], ["render", deck], ["render", deck, "--vision"], ["render", deck, "--contact-sheet"], ["merge", deck, "-o", cli["x.pptx"]],
            ["compress", deck, "-o", cli["x.pptx"]], ["apply", deck, "--ops", ops], ["apply", deck, "--ops", ops, "-o", cli["x.pptx"]], ["lint", deck, "--fix"],
            ["inspect", deck, "--diagnostics", cli["x.pdf"]],
        })
        {
            CliRun run = cli.Run(args);
            Assert.AreEqual(7, run.ExitCode, string.Join(' ', args) + ": " + run.Error);
        }

        Assert.HasCount(8, cli.Files, string.Join(' ', cli.Files));
        CollectionAssert.AreEqual(before, File.ReadAllBytes(deck));
        Assert.AreEqual("keep", File.ReadAllText(cli["x.pdf"]));
        Assert.AreEqual(0, cli.Run("convert", deck, "-o", cli["x.pdf"], "--overwrite").ExitCode);
        Assert.AreEqual("%PDF", Encoding.ASCII.GetString(File.ReadAllBytes(cli["x.pdf"]), 0, 4));
    }

    [TestMethod]
    public void TextOfAFile_CannotSteerTheTerminal()
    {
        using var cli = new CliRunner();
        string deck = cli.Deck(slides: 1, change: static presentation => presentation.Properties.Core.Title = "a\u009b31mb\u202Ec");
        CliRun run = cli.Run("inspect", deck, "--properties");
        Assert.AreEqual(0, run.ExitCode, run.Error);
        Assert.DoesNotContain("\u009b", run.Output);
        Assert.DoesNotContain("\u202E", run.Output);
        Assert.Contains("a\\u009B31mb\\u202Ec", run.Output);
    }

    private static void AssertNoSecret(CliRun run, CliRunner cli)
    {
        Assert.DoesNotContain("S3cret", run.Output);
        Assert.DoesNotContain("S3cret", run.Error);
        if (File.Exists(cli["d.jsonl"]))
        {
            Assert.DoesNotContain("S3cret", File.ReadAllText(cli["d.jsonl"]));
        }
    }
}
