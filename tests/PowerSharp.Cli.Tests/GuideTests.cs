// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;
using PowerSharp.Cli.Commands;
using PowerSharp.Cli.Output;
using PowerSharp.Testing;

namespace PowerSharp.Cli.Tests;

/// <summary>The guide of the command line, docs/guides/cli.md, is true: every example of it runs, and it names every command and option (T34.13.02).</summary>
[TestClass]
[TestCategory(TestCategories.Integration)]
[Requirement("FR-LOW-140")]
public sealed partial class GuideTests
{
    private static readonly string s_guide = File.ReadAllText(Path.Combine(Testing.Corpus.Corpus.Default.RepositoryRoot, "docs", "guides", "cli.md"));

    [TestMethod]
    public void EveryCommandAndOption_IsInTheGuide()
    {
        var table = CommandTable.Create(OutputFormatTable.Default);
        string[] missing =
        [
            .. table.Commands.Where(static command => !s_guide.Contains("\n## " + command.Name + "\n", StringComparison.Ordinal)).Select(static command => command.Name),
            .. table.Commands.SelectMany(static command => command.Options).Concat(GlobalOptions.Specs)
                .Where(static option => !Regex.IsMatch(s_guide, "--" + option.Name + @"(?![\w-])", RegexOptions.CultureInvariant))
                .Select(static option => "--" + option.Name),
        ];

        Assert.IsEmpty(missing, string.Join(' ', missing));
    }

    [TestMethod]
    [Timeout(120_000, CooperativeCancellation = true)]
    public void EveryExample_Runs()
    {
        using var runner = new CliRunner();
        _ = runner.Deck("deck.pptx");
        _ = runner.Deck("before.pptx");
        _ = runner.Deck("after.pptx", slides: 3);
        _ = runner.Deck("a.pptx");
        _ = runner.Deck("b.pptx");
        _ = runner.Deck("design.pptx");
        _ = runner.Deck("decks/one.pptx");
        _ = runner.Write("ops.json", """{"ops":[{"op":"replaceText","find":"Slide","replace":"Page"}]}""");
        _ = runner.Write("options.json", "{}");
        _ = runner.Write("lint.json", "{}");

        string[] examples = [.. ShellBlock().Matches(s_guide).SelectMany(static match => match.Groups[1].Value.Split('\n'))
            .Where(static line => line.StartsWith("powersharp ", StringComparison.Ordinal))];
        Assert.IsGreaterThan(20, examples.Length);

        // The names of files and folders are those of the folder of the runner; every other word stays as it is.
        string[] names = ["deck.pptx", "before.pptx", "after.pptx", "a.pptx", "b.pptx", "design.pptx", "decks", "ops.json", "options.json", "lint.json"];
        HashSet<string> paths = new(names, StringComparer.Ordinal);
        foreach (string example in examples)
        {
            string[] words = example.Split(' ')[1..];
            for (int i = 0; i < words.Length; i++)
            {
                bool output = i > 0 && words[i - 1] is "-o" or "--sarif" or "--visual";
                bool target = words[0] == "code" && i is 2 or 3;
                if (output || target || paths.Contains(words[i]))
                {
                    paths.Add(words[i]);
                    words[i] = runner[words[i]];
                }
            }

            CliRun run = runner.Run(words);

            // Findings and differences are a result, not a failure.
            bool findings = words[0] is "diff" or "lint" or "scan" or "validate" or "inspect";
            Assert.IsTrue(run.ExitCode == ExitCodes.Success || (findings && run.ExitCode == ExitCodes.Findings), example + " ended with " + run.ExitCode + ": " + run.Error);
        }
    }

    [GeneratedRegex("```shell\n(.*?)```", RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex ShellBlock();
}
