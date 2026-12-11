// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using System.Text;
using PowerSharp.Import.Markdown.Parsing;
using PowerSharp.Testing;

namespace PowerSharp.Import.Markdown.Tests.Conformance;

// Every example of CommonMark 0.31.2 (block and inline sections), parsed by both phases with the GFM inline
// extensions off and rendered with the test renderer, compared byte for byte with the HTML of the specification.
// T40.10.05 extends this into the full conformance runner (GFM extension examples, the runner's normalization).
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-060")]
[Requirement("TR-ENH-004")]
public sealed class CommonMarkSpecExamplesTests
{
    public TestContext TestContext { get; set; } = null!;

    public static IEnumerable<object[]> Examples
    {
        get
        {
            foreach (SpecExample example in SpecExampleData.CommonMark)
            {
                yield return [example.Number, example.Section];
            }
        }
    }

    public static string ExampleName(MethodInfo method, object[] data)
    {
        return $"Example {data[0]} ({data[1]})";
    }

    [TestMethod]
    [DynamicData(nameof(Examples), DynamicDataDisplayName = nameof(ExampleName))]
    public void Render_SpecExample_MatchesTheSpecificationHtml(int number, string section)
    {
        SpecExample example = SpecExampleData.CommonMark[number - 1];

        string html = RenderCommonMark(example.Markdown);

        Assert.AreEqual(example.Html, html, $"Example {number} ({section}), Markdown: {example.Markdown}");
    }

    [TestMethod]
    public void Render_AllSpecExamples_AllPass()
    {
        List<string> failures = [];
        Dictionary<string, (int Passed, int Total)> bySection = new(StringComparer.Ordinal);
        foreach (SpecExample example in SpecExampleData.CommonMark)
        {
            bool passed = string.Equals(RenderCommonMark(example.Markdown), example.Html, StringComparison.Ordinal);
            (int p, int t) = bySection.GetValueOrDefault(example.Section);
            bySection[example.Section] = (p + (passed ? 1 : 0), t + 1);
            if (!passed)
            {
                failures.Add($"{example.Number} ({example.Section})");
            }
        }

        StringBuilder report = new();
        report.Append($"CommonMark 0.31.2: {SpecExampleData.CommonMark.Count - failures.Count} of {SpecExampleData.CommonMark.Count} examples pass.");
        foreach ((string section, (int passed, int total)) in bySection)
        {
            report.Append($"\n  {section}: {passed}/{total}");
        }

        TestContext.WriteLine(report.ToString());
        Assert.AreEqual(652, SpecExampleData.CommonMark.Count);
        Assert.IsEmpty(failures, report + "\nFailing: " + string.Join(", ", failures));
    }

    internal static string RenderCommonMark(string markdown)
    {
        return TestHtmlRenderer.Render(MarkdownParser.Parse(markdown, extensions: InlineExtensions.None).Document);
    }
}
