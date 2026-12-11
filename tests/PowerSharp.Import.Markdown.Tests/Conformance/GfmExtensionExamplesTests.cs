// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using System.Text;
using PowerSharp.Import.Markdown.Parsing;
using PowerSharp.Testing;

namespace PowerSharp.Import.Markdown.Tests.Conformance;

// Every example of the extension sections of the GitHub Flavored Markdown Spec 0.29-gfm (tables 198-205, task list
// items 279-280, strikethrough 491-493, extended autolinks 622-635, disallowed raw HTML 657), parsed by both phases
// with all GFM inline extensions on and rendered with the test renderer, compared byte for byte with the HTML of the
// specification. T40.10.05 folds this into the full conformance runner.
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-060")]
[Requirement("TR-ENH-004")]
public sealed class GfmExtensionExamplesTests
{
    public TestContext TestContext { get; set; } = null!;

    public static IEnumerable<object[]> Examples
    {
        get
        {
            foreach (SpecExample example in SpecExampleData.GfmExtensions)
            {
                yield return [example.Number, example.Section];
            }
        }
    }

    public static string ExampleName(MethodInfo method, object[] data)
    {
        return $"GFM example {data[0]} ({data[1]})";
    }

    [TestMethod]
    [DynamicData(nameof(Examples), DynamicDataDisplayName = nameof(ExampleName))]
    public void Render_GfmExtensionExample_MatchesTheSpecificationHtml(int number, string section)
    {
        SpecExample example = SpecExampleData.GfmExtensions.Single(e => e.Number == number);

        string html = RenderGfm(example.Markdown);

        Assert.AreEqual(example.Html, html, $"GFM example {number} ({section}), Markdown: {example.Markdown}");
    }

    [TestMethod]
    public void Render_AllGfmExtensionExamples_AllPass()
    {
        List<string> failures = [];
        Dictionary<string, (int Passed, int Total)> bySection = new(StringComparer.Ordinal);
        foreach (SpecExample example in SpecExampleData.GfmExtensions)
        {
            bool passed = string.Equals(RenderGfm(example.Markdown), example.Html, StringComparison.Ordinal);
            (int p, int t) = bySection.GetValueOrDefault(example.Section);
            bySection[example.Section] = (p + (passed ? 1 : 0), t + 1);
            if (!passed)
            {
                failures.Add($"{example.Number} ({example.Section})");
            }
        }

        StringBuilder report = new();
        report.Append($"GFM 0.29-gfm extensions: {SpecExampleData.GfmExtensions.Count - failures.Count} of {SpecExampleData.GfmExtensions.Count} examples pass.");
        foreach ((string section, (int passed, int total)) in bySection)
        {
            report.Append($"\n  {section}: {passed}/{total}");
        }

        TestContext.WriteLine(report.ToString());
        Assert.AreEqual(28, SpecExampleData.GfmExtensions.Count);
        Assert.IsEmpty(failures, report + "\nFailing: " + string.Join(", ", failures));
    }

    // Cases beyond the numbered examples that the GFM spec text states: delimiter row alignments and optional pipes,
    // short rows padded with empty cells in the column alignment, inline content in cells, and task list markers.
    [TestMethod]
    [DataRow("| a |\n|:-|\n| b |\n", "<table>\n<thead>\n<tr>\n<th align=\"left\">a</th>\n</tr>\n</thead>\n<tbody>\n<tr>\n<td align=\"left\">b</td>\n</tr>\n</tbody>\n</table>\n", DisplayName = "left alignment")]
    [DataRow("a | b\n:- | -:\n1 | 2\n", "<table>\n<thead>\n<tr>\n<th align=\"left\">a</th>\n<th align=\"right\">b</th>\n</tr>\n</thead>\n<tbody>\n<tr>\n<td align=\"left\">1</td>\n<td align=\"right\">2</td>\n</tr>\n</tbody>\n</table>\n", DisplayName = "no outer pipes")]
    [DataRow("| a | b |\n|:-:|--:|\n| 1 |\n", "<table>\n<thead>\n<tr>\n<th align=\"center\">a</th>\n<th align=\"right\">b</th>\n</tr>\n</thead>\n<tbody>\n<tr>\n<td align=\"center\">1</td>\n<td align=\"right\"></td>\n</tr>\n</tbody>\n</table>\n", DisplayName = "short row keeps the column alignment")]
    [DataRow("| ~~a~~ | [x](y) |\n|-|-|\n", "<table>\n<thead>\n<tr>\n<th><del>a</del></th>\n<th><a href=\"y\">x</a></th>\n</tr>\n</thead>\n</table>\n", DisplayName = "inline content in header cells")]
    [DataRow("| a |\n| - |\n| b \\| c |\n", "<table>\n<thead>\n<tr>\n<th>a</th>\n</tr>\n</thead>\n<tbody>\n<tr>\n<td>b | c</td>\n</tr>\n</tbody>\n</table>\n", DisplayName = "escaped pipe in a body row")]
    [DataRow("text\n| a |\n| - |\n", "<p>text</p>\n<table>\n<thead>\n<tr>\n<th>a</th>\n</tr>\n</thead>\n</table>\n", DisplayName = "header row interrupts a paragraph")]
    [DataRow("| a | b |\n| - |\n", "<p>| a | b |\n| - |</p>\n", DisplayName = "cell count mismatch")]
    [DataRow("1. [ ] a\n2. [X] b\n", "<ol>\n<li><input disabled=\"\" type=\"checkbox\"> a</li>\n<li><input checked=\"\" disabled=\"\" type=\"checkbox\"> b</li>\n</ol>\n", DisplayName = "task markers in an ordered list")]
    [DataRow("- [ ] a\n\n- [x] b\n", "<ul>\n<li>\n<p><input disabled=\"\" type=\"checkbox\"> a</p>\n</li>\n<li>\n<p><input checked=\"\" disabled=\"\" type=\"checkbox\"> b</p>\n</li>\n</ul>\n", DisplayName = "task markers in a loose list")]
    [DataRow("- [ ]a\n- [y] b\n- [ ]\n- a [ ] b\n", "<ul>\n<li>[ ]a</li>\n<li>[y] b</li>\n<li>[ ]</li>\n<li>a [ ] b</li>\n</ul>\n", DisplayName = "not task markers")]
    [DataRow("[ ] a\n", "<p>[ ] a</p>\n", DisplayName = "task marker outside a list item")]
    public void Render_GfmExtensionBehavior_MatchesTheSpecificationText(string markdown, string expectedHtml)
    {
        Assert.AreEqual(expectedHtml, RenderGfm(markdown));
    }

    internal static string RenderGfm(string markdown)
    {
        return TestHtmlRenderer.Render(MarkdownParser.Parse(markdown, extensions: InlineExtensions.All).Document, filterDisallowedTags: true);
    }
}
