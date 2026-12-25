// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;
using PowerSharp.Testing;

namespace PowerSharp.Samples.Tests;

/// <summary>The guides whose code is that of a sample: every line of their C# blocks is a line of the sample, which the samples job builds and runs, and their links lead to files.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-AIS-009")]
public sealed partial class GuideCodeTests
{
    private static readonly string s_root = Testing.Corpus.Corpus.Default.RepositoryRoot;

    [TestMethod]
    [DataRow("ai-features.md", "Ai/AiFeatures")]
    [DataRow("ai-tools.md", "Ai/FunctionCalling Mcp/EmbeddedServer")]
    [DataRow("provenance-and-ai-disclosure.md", "PowerSharp.Samples.Provenance")]
    [DataRow("security-scanning.md", "PowerSharp.Samples.Provenance")]
    [DataRow("markdown-to-deck.md", "PowerSharp.Samples.MarkdownToDeck")]
    [DataRow("accessibility.md", "PowerSharp.Samples.MarkdownToDeck")]
    [DataRow("inspect-and-sanitize.md", "PowerSharp.Samples.Sanitize")]
    [DataRow("template-binding.md", "PowerSharp.Samples.TemplateBinding")]
    [DataRow("deck-as-code.md", "PowerSharp.Samples.DeckAsCode")]
    [DataRow("typed-templates.md", "PowerSharp.Samples.TypedTemplate")]
    [DataRow("operation-log.md", "PowerSharp.Samples.OperationLog")]
    [DataRow("rehearsal.md", "PowerSharp.Samples.Rehearsal")]
    [DataRow("render-cache.md", "PowerSharp.Samples.DistributedRenderCache")]
    public void Code_IsThatOfTheSample(string guide, string samples)
    {
        string text = File.ReadAllText(Path.Combine(s_root, "docs", "guides", guide));
        HashSet<string> lines =
        [
            .. samples.Split(' ').SelectMany(static sample => Directory.EnumerateFiles(Path.Combine(s_root, "samples", sample), "*.cs")).SelectMany(File.ReadAllLines).Select(static line => line.Trim()),
        ];
        string[] code = [.. CodeBlock().Matches(text).SelectMany(static block => block.Groups[1].Value.Split('\n')).Select(static line => line.Trim()).Where(static line => line.Length > 0)];

        Assert.IsNotEmpty(code);
        Assert.IsEmpty(code.Where(line => !lines.Contains(line)).ToArray(), "Lines of the guide that no sample has.");
    }

    [TestMethod]
    [DataRow("ai-features.md")]
    [DataRow("ai-tools.md")]
    [DataRow("provenance-and-ai-disclosure.md")]
    [DataRow("security-scanning.md")]
    [DataRow("markdown-to-deck.md")]
    [DataRow("accessibility.md")]
    [DataRow("inspect-and-sanitize.md")]
    [DataRow("template-binding.md")]
    [DataRow("deck-as-code.md")]
    [DataRow("typed-templates.md")]
    [DataRow("operation-log.md")]
    [DataRow("rehearsal.md")]
    [DataRow("render-cache.md")]
    public void Links_LeadToFiles(string guide)
    {
        string folder = Path.Combine(s_root, "docs", "guides");
        string[] missing =
        [
            .. Link().Matches(File.ReadAllText(Path.Combine(folder, guide))).Select(static link => link.Groups[1].Value)
                .Where(target => !target.Contains("://", StringComparison.Ordinal) && !Path.Exists(Path.GetFullPath(Path.Combine(folder, target)))),
        ];
        Assert.IsEmpty(missing);
    }

    [GeneratedRegex("^```csharp\r?\n(.*?)^```", RegexOptions.Singleline | RegexOptions.Multiline, 1000)]
    private static partial Regex CodeBlock();

    [GeneratedRegex(@"\]\(([^)#]+)[^)]*\)", RegexOptions.None, 1000)]
    private static partial Regex Link();
}
