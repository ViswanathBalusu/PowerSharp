// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Text.Json;
using PowerSharp.Cli.Commands;
using PowerSharp.Cli.Output;
using PowerSharp.Testing;

namespace PowerSharp.Cli.Tests.Integration;

/// <summary>
/// The security cases that hold for every command (T34.12.06, TR-LOW-008): no password in an output, no file left after a signal or a failure, and no file read that the user did not
/// name. Those of single options are in <see cref="SecurityTests"/> and <see cref="CancellationTests"/>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-LOW-008")]
public sealed class CommandSecurityTests
{
    private const string Secret = "S3cret-pässword";

    private const string Content = "BT /F1 12 Tf 10 60 Td (Imported) Tj ET";

    private static readonly string s_pdf =
        "%PDF-1.7\n1 0 obj << /Pages 2 0 R >> endobj 2 0 obj << /Kids [3 0 R] /MediaBox [0 0 200 100] >> endobj "
        + "3 0 obj << /Type /Page /Contents 4 0 R /Resources << /Font << /F1 << /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >> >> >> >> endobj "
        + $"4 0 obj << /Length {Content.Length} >> stream\n{Content}\nendstream endobj trailer << /Root 1 0 R >>";

    // One line for each command; those that write have their output in the folder out.
    private static string[][] Lines(CliRunner cli, string deck)
    {
        string ops = cli.Write("ops.json", """{"ops":[{"op":"setText","target":"slide#1/shape#1","text":"New"}]}""");
        return
        [
            ["convert", deck, "--to", "pdf", "-o", cli["out/deck.pdf"]],
            ["inspect", deck, "--properties", "--text", "--parts", "--hidden-data"],
            ["render", deck, "-o", cli["out"]],
            ["validate", deck],
            ["describe", deck, "--detail", "full"],
            ["apply", deck, "--ops", ops, "-o", cli["out/applied.pptx"]],
            ["lint", deck],
            ["scan", deck],
            ["merge", deck, "-o", cli["out/merged.pptx"]],
            ["compress", deck, "-o", cli["out/small.pptx"]],
            ["diff", deck, deck],
            ["code", "export", deck, cli["out/code"]],
        ];
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [TestCategory(TestCategories.Slow)]
    [Requirement("FR-LOW-144")]
    public void ThePassword_OpensTheFile_AndIsInNoOutputOfAnyCommand()
    {
        using var cli = new CliRunner();
        string deck = cli.Deck(slides: 1, password: Secret);
        cli.Variables["DECK"] = Secret;
        string[][] lines = Lines(cli, deck);
        CollectionAssert.AreEquivalent(
            CommandTable.Create(OutputFormatTable.Default).Commands.Select(static command => command.Name).ToArray(), lines.Select(static line => line[0]).ToArray(), "Every command has a line.");
        foreach (string[] line in lines)
        {
            foreach (string form in new[] { "--verbose", "--json" })
            {
                CliRun run = cli.Run([.. line, "--password-env", "DECK", "--overwrite", "--diagnostics", cli["d.jsonl"], form]);
                Assert.IsTrue(run.ExitCode is 0 or 1, line[0] + ": " + run.Error);
                foreach (string text in new[] { run.Output, run.Error, File.Exists(cli["d.jsonl"]) ? File.ReadAllText(cli["d.jsonl"]) : string.Empty })
                {
                    Assert.DoesNotContain("S3cret", text, line[0]);
                }
            }
        }

        byte[] secret = Encoding.UTF8.GetBytes("S3cret");
        foreach (string file in cli.Files.Where(static file => file.StartsWith("out/", StringComparison.Ordinal)))
        {
            Assert.AreEqual(-1, File.ReadAllBytes(cli[file]).AsSpan().IndexOf(secret), file);
        }
    }

    [TestMethod]
    [Requirement("FR-LOW-156")]
    public void ASignal_LeavesNoFileOfAnyCommand()
    {
        using var cli = new CliRunner();
        string deck = cli.Deck(slides: 1);
        string[][] lines = Lines(cli, deck);
        string[] before = cli.Files;
        foreach (string[] line in lines)
        {
            using var cancellation = new CancellationHandler();
            Assert.IsTrue(cancellation.Signal());
            CliRun run = cli.Run(cancellation, line);
            Assert.AreEqual(ExitCodes.Cancelled, run.ExitCode, line[0] + ": " + run.Error);
            Assert.IsEmpty(run.Output, line[0]);
            CliRunner.AssertList(cli.Files, before);
        }
    }

    [TestMethod]
    [Requirement("FR-LOW-154")]
    public void AFailure_LeavesNoFile_AndKeepsTheOneThatIsThere()
    {
        using var cli = new CliRunner();
        string broken = cli.Write("broken.pptx", "This is no presentation.");
        _ = Directory.CreateDirectory(cli["out"]);
        foreach (string[] line in Lines(cli, broken))
        {
            CliRun run = cli.Run([.. line, "--overwrite"]);
            Assert.AreNotEqual(0, run.ExitCode, line[0]);
            CliRunner.AssertList(cli.Files, "broken.pptx", "ops.json");
        }

        _ = cli.Write("keep.pptx", "keep");
        foreach (string[] line in new string[][] { ["merge", broken, "-o", cli["keep.pptx"]], ["compress", broken, "-o", cli["keep.pptx"]], ["apply", broken, "--ops", cli["ops.json"], "-o", cli["keep.pptx"]] })
        {
            Assert.AreEqual(ExitCodes.Input, cli.Run([.. line, "--overwrite"]).ExitCode, line[0]);
            Assert.AreEqual("keep", File.ReadAllText(cli["keep.pptx"]), line[0]);
        }
    }

    [TestMethod]
    [Requirement("FR-AIS-104")]
    public void ABatch_ImportsFilesBesideIt()
    {
        using var cli = new CliRunner();
        string deck = cli.Deck();
        _ = Directory.CreateDirectory(cli["batch/data"]);
        _ = cli.Write("batch/data/report.pdf", s_pdf);
        _ = cli.Write("batch/plan.html", "<h1>Plan</h1><p>Grow</p>");
        _ = cli.Write("batch/sales.csv", "Region,Sales\nNorth,12\n");
        string ops = cli.Write("batch/ops.json", """
            {"ops":[{"op":"importPdfPages","source":{"path":"data/report.pdf"}},{"op":"importHtmlSlides","source":{"path":"plan.html"}},
            {"op":"importWorkbookTable","source":{"path":"sales.csv"},"range":"A1:B2","slide":"slide#1"}]}
            """);

        CliRun run = cli.Run("apply", deck, "--ops", ops, "-o", cli["out.pptx"], "--json");

        Assert.AreEqual(0, run.ExitCode, run.Output + run.Error);
        _ = run.Json("agent/apply-result");
        string text = cli.Run("inspect", cli["out.pptx"], "--text").Output;
        foreach (string expected in new[] { "Imported", "Plan", "Grow", "North", "slideCount: 4" })
        {
            Assert.Contains(expected, text);
        }
    }

    [TestMethod]
    [DataRow("../report.pdf")]
    [DataRow("data/../../report.pdf")]
    [DataRow("@report.pdf")]
    [DataRow("file:@report.pdf")]
    [DataRow("https://example.com/report.pdf")]
    [DataRow("missing.pdf")]
    public void ABatch_ReadsNoFileElsewhere(string path)
    {
        using var cli = new CliRunner();
        string deck = cli.Deck();
        _ = Directory.CreateDirectory(cli["batch/data"]);
        string outside = cli.Write("report.pdf", s_pdf);
        string source = JsonSerializer.Serialize(path.Replace("file:@report.pdf", new Uri(outside).AbsoluteUri, StringComparison.Ordinal).Replace("@report.pdf", outside, StringComparison.Ordinal));
        string ops = cli.Write("batch/ops.json", "{\"ops\":[{\"op\":\"importPdfPages\",\"source\":{\"path\":" + source + "}}]}");

        CliRun run = cli.Run("apply", deck, "--ops", ops, "-o", cli["out.pptx"], "--json");

        Assert.AreEqual(ExitCodes.Findings, run.ExitCode, run.Output);
        Assert.AreEqual("PSA3101", run.Json("agent/apply-result").GetProperty("errors")[0].GetProperty("code").GetString());
        Assert.IsFalse(File.Exists(cli["out.pptx"]));
    }

    [TestMethod]
    public void OtherOperationsOfABatch_ReadNoFile()
    {
        using var cli = new CliRunner();
        string deck = cli.Deck();
        File.WriteAllBytes(cli["dot.png"], Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg=="));
        string ops = cli.Write(
            "ops.json", """{"ops":[{"op":"addPicture","target":"slide#1","source":{"path":"dot.png"},"altText":"Dot","bounds":{"x":"1in","y":"1in","width":"1in","height":"1in"}}]}""");
        Assert.AreEqual(ExitCodes.Findings, cli.Run("apply", deck, "--ops", ops, "-o", cli["out.pptx"]).ExitCode);
    }
}
