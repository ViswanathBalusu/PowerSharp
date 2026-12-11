// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using PowerSharp.Import.Markdown.Parsing;
using PowerSharp.Testing;

namespace PowerSharp.Import.Markdown.Tests.Parsing;

// The block-level examples of the CommonMark 0.31.2 specification, checked at tree level. T40.10.05 adds the full
// conformance runner (HTML output of every example); this class and SpecBlockExamples.cs go away then.
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-060")]
[Requirement("TR-ENH-004")]
public sealed class SpecBlockExamplesTests
{
    public static IEnumerable<object[]> Examples
    {
        get
        {
            foreach (SpecBlockExample example in SpecBlockExamples.All)
            {
                yield return [example.Number, example.Section, example.Markdown, example.ExpectedTree];
            }
        }
    }

    public static string ExampleName(MethodInfo method, object[] data)
    {
        return $"Example {data[0]} ({data[1]})";
    }

    [TestMethod]
    [DynamicData(nameof(Examples), DynamicDataDisplayName = nameof(ExampleName))]
    public void Parse_SpecExample_BuildsTheExpectedBlockTree(int number, string section, string markdown, string expectedTree)
    {
        BlockParseResult result = BlockParser.Parse(markdown);

        Assert.AreEqual(expectedTree.ReplaceLineEndings("\n"), BlockTreeFormatter.Format(result.Document), $"Example {number} ({section})");
    }

    [TestMethod]
    public void Examples_Table_CoversTheBlockSectionsOfTheSpecification()
    {
        string[] sections = [.. SpecBlockExamples.All.Select(e => e.Section).Distinct()];

        string[] expected =
        [
            "Tabs", "Precedence", "Thematic breaks", "ATX headings", "Setext headings", "Indented code blocks",
            "Fenced code blocks", "HTML blocks", "Link reference definitions", "Paragraphs", "Blank lines",
            "Block quotes", "List items", "Lists",
        ];

        CollectionAssert.IsSubsetOf(expected, sections);
        Assert.IsGreaterThan(250, SpecBlockExamples.All.Count);
    }
}
