// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Cli.Commands;
using PowerSharp.Testing;

namespace PowerSharp.Cli.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LOW-156")]
public sealed class CancellationTests
{
    [TestMethod]
    [DataRow("pdf")]
    [DataRow("png")]
    public void ASignalDuringAConversion_LeavesNothingAndGives130(string format)
    {
        // The signal comes as soon as the command writes its first temporary file.
        using var cancellation = new CancellationHandler();
        using var cli = new CliRunner();
        string deck = cli.Deck("in/deck.pptx", slides: 40);
        _ = Directory.CreateDirectory(cli["out"]);
        CliRun run;
        using (var began = new Timer(_ => Watch(), null, 0, 1))
        {
            run = cli.Run(cancellation, "convert", deck, "--to", format, "-o", cli["out"] + "/");
        }

        Assert.AreEqual(ExitCodes.Cancelled, run.ExitCode, run.Error);
        Assert.Contains("Cancelled", run.Error);
        Assert.IsEmpty(run.Output);
        CliRunner.AssertList(cli.Files, "in/deck.pptx");

        void Watch()
        {
            if (Directory.EnumerateFileSystemEntries(cli["out"]).Any())
            {
                _ = cancellation.Signal();
            }
        }
    }

    [TestMethod]
    public void ASignalWhileSlidesAreDrawn_LeavesNothing()
    {
        // The note that there is no native renderer comes with the first slide.
        using var cancellation = new CancellationHandler();
        using var cli = new CliRunner { OnError = () => cancellation.Signal() };
        CliRun run = cli.Run(cancellation, "render", cli.Deck(slides: 3), "--renderer", "native", "--out-dir", cli["out"]);
        Assert.AreEqual(ExitCodes.Cancelled, run.ExitCode, run.Error);
        Assert.Contains("PS2601", run.Error);
        CliRunner.AssertList(cli.Files, "deck.pptx");
        Assert.IsFalse(Directory.Exists(cli["out"]), "The folder was made for the images.");
    }

    [TestMethod]
    public void ASignalBeforeTheWork_EndsEveryCommand()
    {
        using var cli = new CliRunner();
        string deck = cli.Deck();
        string ops = cli.Write("ops.json", """{"ops":[]}""");
        foreach (string[] args in new string[][]
        {
            ["convert", deck, "--to", "pdf"], ["convert", deck, deck, "--to", "pdf", "-o", cli["out"]], ["render", deck], ["render", deck, "--marks"], ["render", deck, "--contact-sheet"],
            ["validate", deck], ["lint", deck], ["describe", deck], ["describe", deck, "--template"], ["apply", deck, "--ops", ops, "--dry-run"], ["merge", deck, "-o", cli["out.pptx"]], ["compress", deck, "-o", cli["out.pptx"]],
        })
        {
            using var cancellation = new CancellationHandler();
            Assert.IsTrue(cancellation.Signal());
            Assert.AreEqual(ExitCodes.Cancelled, cli.Run(cancellation, args).ExitCode, string.Join(' ', args));
        }

        Assert.HasCount(2, cli.Files, string.Join(' ', cli.Files));
    }

    [TestMethod]
    public void TheSecondSignal_EndsTheProgram()
    {
        using var cancellation = new CancellationHandler();
        cancellation.Listen();
        Assert.IsTrue(cancellation.Signal(), "The program cleans up.");
        Assert.IsFalse(cancellation.Signal(), "The system ends it.");
        Assert.IsFalse(cancellation.IsTimeout);
    }

    [TestMethod]
    public void ASignalAfterTheTimeRanOut_DoesNotChangeTheReason()
    {
        using var cancellation = new CancellationHandler();
        using var cli = new CliRunner { Commands = new CommandTable(new CommandSpec("wait", "Waits.", string.Empty, 0, 0, [], Wait)) };
        Assert.AreEqual(ExitCodes.Limit, cli.Run(cancellation, "wait", "--timeout", "1").ExitCode);
        Assert.IsTrue(cancellation.IsTimeout);

        int Wait(CommandContext context)
        {
            Assert.IsTrue(context.Token.WaitHandle.WaitOne(TimeSpan.FromMinutes(1)));
            _ = cancellation.Signal();
            context.Token.ThrowIfCancellationRequested();
            return 0;
        }
    }
}
