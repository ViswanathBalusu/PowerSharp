// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Cli.Commands;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Cli.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LOW-142")]
public sealed class ExitCodeTests
{
    [TestMethod]
    public void Success_IsZero()
    {
        using var cli = new CliRunner();
        Assert.AreEqual(ExitCodes.Success, cli.Run("inspect", cli.Deck()).ExitCode);
    }

    [TestMethod]
    public void FindingsAndRejectedBatches_AreOne()
    {
        using var cli = new CliRunner();
        string deck = cli.Deck();
        Assert.AreEqual(ExitCodes.Findings, cli.Run("lint", deck).ExitCode);
        string ops = cli.Write("ops.json", """{"ops":[{"op":"setText","target":"slide:9999/shape:2","text":"x"}]}""");
        Assert.AreEqual(ExitCodes.Findings, cli.Run("apply", deck, "--ops", ops, "--dry-run").ExitCode);
    }

    [TestMethod]
    public void AWrongCommandLine_IsTwo()
    {
        using var cli = new CliRunner();
        Assert.AreEqual(ExitCodes.Usage, cli.Run().ExitCode);
        Assert.AreEqual(ExitCodes.Usage, cli.Run("convert", cli.Deck()).ExitCode);
        Assert.AreEqual(ExitCodes.Usage, cli.Run("convert", cli["deck.pptx"], "--to", "pdf", "--slides", "x").ExitCode);
        Assert.AreEqual(ExitCodes.Usage, cli.Run("convert", cli["deck.pptx"], "--to", "text", "--slides", "7").ExitCode, "The deck has two slides.");
        Assert.AreEqual(ExitCodes.Usage, cli.Run("convert", cli["deck.pptx"], "--to", "png", "--name-pattern", "{what}").ExitCode);
    }

    [TestMethod]
    public void AnInputThatCannotBeRead_IsThree()
    {
        using var cli = new CliRunner();
        Assert.AreEqual(ExitCodes.Input, cli.Run("inspect", cli["none.pptx"]).ExitCode);
        Assert.AreEqual(ExitCodes.Input, cli.Run("convert", cli["none.pptx"], "--to", "pdf").ExitCode);
        byte[] bytes = File.ReadAllBytes(cli.Deck());
        File.WriteAllBytes(cli["half.pptx"], bytes[..100]);
        CliRun run = cli.Run("convert", cli["half.pptx"], "--to", "text");
        Assert.AreEqual(ExitCodes.Input, run.ExitCode, run.Error);
        Assert.AreEqual(ExitCodes.Input, cli.Run("convert", cli.Write("text.pptx", "This is no presentation."), "--to", "pdf").ExitCode);
        Assert.AreEqual(ExitCodes.Input, cli.Run("merge", cli["deck.pptx"], cli["none.pptx"], "-o", cli["out.pptx"]).ExitCode);
    }

    [TestMethod]
    public void AMissingOrWrongPassword_IsFour()
    {
        using var cli = new CliRunner();
        string deck = cli.Deck(password: "open sesame");
        cli.Variables["DECK"] = "wrong";
        Assert.AreEqual(ExitCodes.Password, cli.Run("convert", deck, "--to", "text").ExitCode);
        Assert.AreEqual(ExitCodes.Password, cli.Run("convert", deck, "--to", "text", "--password-env", "DECK").ExitCode);
        Assert.AreEqual(ExitCodes.Password, cli.Run("lint", deck).ExitCode);
        Assert.AreEqual(ExitCodes.Password, cli.Run("merge", deck, "-o", cli["out.pptx"]).ExitCode);
        cli.Variables["DECK"] = "open sesame";
        Assert.AreEqual(ExitCodes.Success, cli.Run("convert", deck, "--to", "text", "--password-env", "DECK").ExitCode);
    }

    [TestMethod]
    public void AFormatOrFeatureThatIsNotThere_IsFive()
    {
        using var cli = new CliRunner();
        Assert.AreEqual(ExitCodes.Unsupported, cli.Run("convert", cli.Deck(), "--to", "docx").ExitCode);
        CliRun docx = cli.Run("convert", cli["deck.pptx"], "--to", "docx");
        Assert.AreEqual(1, docx.Error.Split('\n').Count(static line => line.StartsWith("error", StringComparison.Ordinal)), "The error is there once: " + docx.Error);
        Assert.AreEqual(ExitCodes.Unsupported, cli.Run("validate", cli["deck.pptx"], "--schema").ExitCode);
    }

    [TestMethod]
    public void ALimitOrTheTime_IsSix()
    {
        using var cli = new CliRunner { Commands = new CommandTable(new CommandSpec("wait", "Waits.", string.Empty, 0, 0, [], Wait)) };
        CliRun run = cli.Run("wait", "--timeout", "1");
        Assert.AreEqual(ExitCodes.Limit, run.ExitCode);
        Assert.Contains("--timeout allows: 1 s", run.Error);

        static int Wait(CommandContext context)
        {
            Assert.IsTrue(context.Token.WaitHandle.WaitOne(TimeSpan.FromMinutes(1)));
            context.Token.ThrowIfCancellationRequested();
            return 0;
        }
    }

    [TestMethod]
    public void AGreatInput_StopsAtTheMemoryThatTheUserGives()
    {
        using var cli = new CliRunner();
        string deck = cli.Deck();
        _ = Repairs.Change(deck, "ppt/slides/slide1.xml", static xml => xml.Replace("</p:sld>", string.Concat(Enumerable.Repeat("<!--" + new string('x', 1000) + "-->", 40_000)) + "</p:sld>", StringComparison.Ordinal));
        CliRun run = cli.Run("convert", deck, "--to", "text", "--max-memory", "16");
        Assert.AreEqual(ExitCodes.Limit, run.ExitCode, run.Error);
        Assert.DoesNotContain("deck.txt", string.Join(' ', cli.Files));
    }

    [TestMethod]
    public void AnOutputThatExistsOrCannotBeWritten_IsSeven()
    {
        using var cli = new CliRunner();
        string deck = cli.Deck();
        _ = cli.Write("out.txt", "keep");
        CliRun taken = cli.Run("convert", deck, "-o", cli["out.txt"]);
        Assert.AreEqual(ExitCodes.Output, taken.ExitCode);
        Assert.Contains("--overwrite", taken.Error);
        Assert.AreEqual("keep", File.ReadAllText(cli["out.txt"]));
        Assert.AreEqual(ExitCodes.Output, cli.Run("convert", deck, "-o", Path.Combine(cli["out.txt"], "below.txt")).ExitCode, "A file is where the folder would be.");
        Assert.AreEqual(ExitCodes.Output, cli.Run("convert", deck, "--to", "png", "--name-pattern", "../{number}.png").ExitCode);
        Assert.AreEqual(ExitCodes.Output, cli.Run("convert", deck, "--to", "png", "--name-pattern", "same.png").ExitCode);
        CliRunner.AssertList(cli.Files, "deck.pptx", "out.txt");
    }

    [TestMethod]
    public void TheCodesOfTheChapter_AreTheOnesOfTheProgram()
    {
        int[] codes =
        [
            ExitCodes.Success, ExitCodes.Findings, ExitCodes.Usage, ExitCodes.Input, ExitCodes.Password, ExitCodes.Unsupported, ExitCodes.Limit, ExitCodes.Output, ExitCodes.Cancelled,
        ];
        int[] expected = [0, 1, 2, 3, 4, 5, 6, 7, 130];
        CollectionAssert.AreEqual(expected, codes);
        Assert.AreEqual(130, ErrorMapper.Map(new OperationCanceledException())!.ExitCode);
        Assert.AreEqual(3, ErrorMapper.Map(new InputException(new IOException("x")))!.ExitCode);
        Assert.AreEqual(3, ErrorMapper.Map(new InputException(new UnauthorizedAccessException("x")))!.ExitCode);
        Assert.AreEqual(3, ErrorMapper.Map(new InvalidOperationException("x"))!.ExitCode, "A presentation that cannot be saved.");
        Assert.AreEqual("Use --overwrite to replace it.", ErrorMapper.Map(new IOException("Set Overwrite to replace it."))!.Message);
        Assert.AreEqual(7, ErrorMapper.Map(new IOException("x"))!.ExitCode);
        Assert.IsNull(ErrorMapper.Map(new InvalidDataException("x"))?.Code);
        Assert.IsNull(ErrorMapper.Map(new KeyNotFoundException()), "A defect of the program is not hidden behind an exit code.");
        Assert.AreEqual(5, ErrorMapper.ExitCodeOfExport("PSA2701"));
        Assert.AreEqual(7, ErrorMapper.ExitCodeOfExport("PSA2704"));
        Assert.AreEqual(2, ErrorMapper.ExitCodeOfExport("PSA2703"));
    }
}
