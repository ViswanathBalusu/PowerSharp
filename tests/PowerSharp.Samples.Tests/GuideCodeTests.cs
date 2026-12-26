// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.DocChecks;
using PowerSharp.Testing;

namespace PowerSharp.Samples.Tests;

/// <summary>The guides whose code is that of a sample: every line of their C# blocks is a line of the sample, which the samples job builds and runs. That every block compiles, and that links lead to files, is
/// checked for all guides by <c>powersharp-doc-checks snippets</c> in the docs job.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-AIS-009")]
public sealed class GuideCodeTests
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
    [DataRow("import-pdf.md", "Import/PdfToDeck")]
    [DataRow("import-html.md", "Import/HtmlToSlides")]
    public void Code_IsThatOfTheSample(string guide, string samples)
    {
        string text = File.ReadAllText(Path.Combine(s_root, "docs", "guides", guide));
        HashSet<string> lines =
        [
            .. samples.Split(' ').SelectMany(static sample => Directory.EnumerateFiles(Path.Combine(s_root, "samples", sample), "*.cs")).SelectMany(File.ReadAllLines).Select(static line => line.Trim()),
        ];
        string[] code = [.. SnippetExtractor.Blocks(text).SelectMany(static block => block.Code.Split('\n')).Select(static line => line.Trim()).Where(static line => line.Length > 0)];

        Assert.IsNotEmpty(code);
        Assert.IsEmpty(code.Where(line => !lines.Contains(line)).ToArray(), "Lines of the guide that no sample has.");
    }
}
