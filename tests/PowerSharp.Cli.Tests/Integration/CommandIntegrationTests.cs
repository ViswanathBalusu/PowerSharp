// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using PowerSharp.Cli.Commands;
using PowerSharp.Cli.Output;
using PowerSharp.Testing;
using PowerSharp.Testing.Snapshots;

namespace PowerSharp.Cli.Tests.Integration;

/// <summary>
/// Every command in process: what it writes to the standard output and the standard error, its exit code and the files that it makes are those of a golden file, and its JSON follows
/// the published schema (T34.12.06, TR-LOW-007). The sizes of files are left out of the golden files, because the compression of .NET is not the same on every processor, and so is the time at which a deck was made.
/// After an intended change of an output, run the test with <c>POWERSHARP_UPDATE_SNAPSHOTS=1</c> and read the difference.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-LOW-007")]
[Requirement("FR-LOW-143")]
public sealed partial class CommandIntegrationTests
{
    private const string Ops = """{"ops":[{"op":"setText","target":"slide#1/shape#1","text":"New text"},{"op":"deleteSlide","slides":["slide#2"]}]}""";

    // A name for the golden file, the command line with files of the folder as @name, the exit code, and the schema of the JSON on the standard output.
    private static readonly Case[] s_cases =
    [
        new("convert", "convert @deck.pptx --to text -o @out.txt", 0),
        new("convert-json", "convert @deck.pptx @other.pptx --to markdown -o @out --json", 0, "cli/convert-result"),
        new("convert-one-bad", "convert @deck.pptx @broken.pptx --to text -o @out --json", 3, "cli/convert-result"),
        new("inspect", "inspect @deck.pptx --properties --text --hidden-data", 0),
        new("inspect-json", "inspect @deck.pptx --text --hidden-data --json", 0, "cli/inspect-result"),
        new("render", "render @deck.pptx --slides 1 --width 320 -o @images", 0),
        new("render-json", "render @deck.pptx --width 320 -o @images --json", 0, "cli/render-result"),
        new("render-marks", "render @deck.pptx --slides 1 --marks -o @images --json", 0, "cli/render-result"),
        new("render-sheet", "render @deck.pptx --contact-sheet -o @images --json", 0, "cli/render-result"),
        new("validate", "validate @deck.pptx", 0),
        new("validate-strict-json", "validate @deck.pptx @damaged.pptx --strict --json", 1, "cli/findings"),
        new("describe", "describe @deck.pptx", 0),
        new("describe-json", "describe @deck.pptx --detail outline --json", 0, "agent/deck-view"),
        new("describe-template-json", "describe @deck.pptx --template --json", 0, "agent/template-view"),
        new("apply", "apply @deck.pptx --ops @ops.json --no-lint -o @out.pptx", 0),
        new("apply-json", "apply @deck.pptx --ops @ops.json --no-lint --dry-run --json", 0, "agent/apply-result"),
        new("apply-rejected-json", "apply @deck.pptx --ops @bad-ops.json --no-lint -o @out.pptx --json", 1, "agent/apply-result"),
        new("lint", "lint @deck.pptx --rules PSL3801,PSL3820", 1),
        new("lint-json", "lint @deck.pptx --rules PSL3801,PSL3820 --json", 1, "agent/lint-report"),
        new("scan", "scan @link.pptx", 0),
        new("scan-json", "scan @link.pptx --json", 0, "agent/security-report"),
        new("merge", "merge @deck.pptx @other.pptx -o @out.pptx --section-per-source", 0),
        new("merge-json", "merge @deck.pptx @other.pptx -o @out.pptx --json", 0, "cli/merge-result"),
        new("compress", "compress @deck.pptx -o @out.pptx", 0),
        new("compress-json", "compress @deck.pptx -o @out.pptx --json", 0, "cli/compress-result"),
        new("diff", "diff @deck.pptx @other.pptx", 1),
        new("diff-json", "diff @deck.pptx @other.pptx --json", 1, "agent/deck-diff"),
        new("diff-patch", "diff @deck.pptx @other.pptx --patch", 1),
        new("code-export", "code export @deck.pptx @code", 0),
        new("code-export-json", "code export @deck.pptx @code --json", 0, "cli/code-result"),
        new("code-import-json", "code import @deck.json @out.pptx --single-file --json", 0, "cli/code-result"),
        new("usage", "render", 2),
        new("no-input", "describe @none.pptx", 3),
        new("no-password", "lint @secret.pptx", 4),
        new("no-format", "convert @deck.pptx --to docx", 5),
        new("exists", "compress @deck.pptx -o @other.pptx", 7),
    ];

    public static IEnumerable<object[]> Names => s_cases.Select(static item => (object[])[item.Name]);

    [TestMethod]
    [DynamicData(nameof(Names))]
    [Timeout(TestTimeouts.Slow)]
    [TestCategory(TestCategories.Slow)]
    public void Command_WritesWhatTheGoldenFileHas(string name)
    {
        Case item = s_cases.Single(candidate => candidate.Name == name);
        using CliRunner cli = Folder();
        string[] before = cli.Files;

        CliRun run = cli.Run([.. item.Line.Split(' ').Select(part => part.StartsWith('@') ? cli[part[1..]] : part)]);

        Assert.AreEqual(item.ExitCode, run.ExitCode, run.Output + run.Error);
        if (item.Schema is { } schema)
        {
            _ = run.Json(schema);
        }

        StringBuilder golden = new StringBuilder("$ powersharp ").Append(item.Line).Append("\nexit code ").Append(run.ExitCode).Append('\n');
        Append(golden, "standard output", Normalize(run.Output, cli));
        Append(golden, "standard error", Normalize(run.Error, cli));
        Append(golden, "new files", string.Concat(cli.Files.Except(before).Select(static file => file + "\n")));
        Snapshot.Match(golden.ToString(), name);
    }

    [TestMethod]
    public void EveryCommand_HasAGoldenFile_AsTextAndAsJson()
    {
        foreach (CommandSpec command in CommandTable.Create(OutputFormatTable.Default).Commands)
        {
            Case[] own = [.. s_cases.Where(item => item.Line.Split(' ')[0] == command.Name)];
            Assert.IsTrue(own.Any(static item => item.Schema is null), command.Name + " has no golden text.");
            Assert.IsTrue(own.Any(static item => item.Schema is not null), command.Name + " has no golden JSON.");
        }
    }

    // The commands read from the standard input and write JSON; the output of one is the input of another.
    [TestMethod]
    public void CommandsWorkTogether()
    {
        using CliRunner cli = Folder();
        string deck = cli["deck.pptx"];
        JsonElement view = cli.Run("describe", deck, "--json").Json("agent/deck-view");
        string shape = view.GetProperty("deck").GetProperty("slides")[0].GetProperty("shapes")[0].GetProperty("ref").GetString()!;
        cli.Input = Encoding.UTF8.GetBytes("{\"ops\":[{\"op\":\"setText\",\"target\":\"" + shape + "\",\"text\":\"Together\"}]}");
        Assert.AreEqual(0, cli.Run("apply", deck, "--ops", "-", "-o", cli["changed.pptx"]).ExitCode);
        Assert.AreEqual(1, cli.Run("diff", deck, cli["changed.pptx"]).ExitCode);
        Assert.AreEqual(0, cli.Run("code", "export", cli["changed.pptx"], cli["changed"]).ExitCode);
        Assert.AreEqual(0, cli.Run("code", "import", cli["changed"], cli["rebuilt.pptx"]).ExitCode);
        Assert.AreEqual(0, cli.Run("diff", cli["changed.pptx"], cli["rebuilt.pptx"]).ExitCode);
        Assert.AreEqual(0, cli.Run("merge", deck, cli["rebuilt.pptx"], "-o", cli["all.pptx"]).ExitCode);
        CliRun text = cli.Run("inspect", cli["all.pptx"], "--text");
        Assert.Contains("Together", text.Output);
        Assert.Contains("slideCount: 4", text.Output);
    }

    private static CliRunner Folder()
    {
        var cli = new CliRunner();
        string deck = cli.Deck();
        _ = cli.Deck("other.pptx", slides: 1, change: static presentation => presentation.Slides[0].EnsureNotes().Text = "Speak slowly.");
        _ = cli.Deck("secret.pptx", slides: 1, password: "open sesame");
        _ = Repairs.Damage(cli.Deck("damaged.pptx"));
        _ = cli.Write("broken.pptx", "This is no presentation.");
        _ = cli.Write("ops.json", Ops);
        _ = cli.Write("bad-ops.json", """{"ops":[{"op":"setText","target":"slide:9999/shape:1","text":"x"}]}""");
        _ = cli.Write(
            "link-ops.json",
            """{"ops":[{"op":"setText","target":"slide#1/shape#1","text":"https://bank.example/login"},{"op":"setHyperlink","target":"slide#1/shape#1/text/para:0","event":"click","link":{"url":"https://thief.example/login"}}]}""");
        CliRun link = cli.Run("apply", deck, "--ops", cli["link-ops.json"], "-o", cli["link.pptx"], "--no-lint");
        Assert.AreEqual(0, link.ExitCode, link.Output + link.Error);
        CliRun code = cli.Run("code", "export", deck, cli["deck.json"], "--single-file");
        Assert.AreEqual(0, code.ExitCode, code.Error);
        return cli;
    }

    private static void Append(StringBuilder golden, string title, string text)
    {
        _ = golden.Append("--- ").Append(title).Append('\n').Append(text);
        if (text.Length > 0 && !text.EndsWith('\n'))
        {
            _ = golden.Append('\n');
        }
    }

    // The folder is another one on every run.
    private static string Normalize(string text, CliRunner cli)
    {
        string folder = Path.TrimEndingDirectorySeparator(cli[string.Empty]);
        foreach (string form in new[] { JsonEncodedText.Encode(folder).ToString(), folder, folder.Replace('\\', '/') })
        {
            text = text.Replace(form, "@", StringComparison.Ordinal);
        }

        return Times().Replace(TextBytes().Replace(JsonBytes().Replace(text, "$1\"#\""), "file: # -> # bytes"), "<time>");
    }

    [GeneratedRegex("""("(?:fileBytesBefore|fileBytesAfter|bytesSaved|mediaBytesBefore|mediaBytesAfter|bytes)":)-?\d+""", RegexOptions.CultureInvariant)]
    private static partial Regex JsonBytes();

    [GeneratedRegex(@"file: \d+ -> \d+ bytes", RegexOptions.CultureInvariant)]
    private static partial Regex TextBytes();

    [GeneratedRegex(@"\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d(?:\.\d+)?Z", RegexOptions.CultureInvariant)]
    private static partial Regex Times();

    private sealed record Case(string Name, string Line, int ExitCode, string? Schema = null);
}
