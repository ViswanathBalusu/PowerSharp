// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Import.Markdown.Parsing;
using PowerSharp.Import.Markdown.Syntax;
using PowerSharp.Import.Markdown.Tests.Conformance;
using PowerSharp.Testing;

namespace PowerSharp.Import.Markdown.Tests.Parsing;

// The pathological inline inputs of the reference implementations' test suites (deep nesting, many unmatched
// brackets and emphasis delimiters, long backtick runs, unclosed comments and links), plus the GFM autolink and
// link-deactivation cases this parser adds. This class owns the case table; PathologicalInputTests (T40.10.06) times
// every case at 10 and 100 times a base size and tests the limits. The two tests here build and render trees that
// are far deeper than the default limits allow, to show that neither the parser nor a tree walk recurses.
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-060")]
[Requirement("FR-ENH-401")]
public sealed class InlinePathologicalTests
{
    public static IEnumerable<object[]> Cases
    {
        get
        {
            yield return ["nested strong emphasis", (Func<int, string>)(n => Repeat("*a **a ", n) + "b" + Repeat(" a** a*", n))];
            yield return ["emphasis closers without openers", (Func<int, string>)(n => Repeat("a_ ", n))];
            yield return ["emphasis openers without closers", (Func<int, string>)(n => Repeat("_a ", n))];
            yield return ["3-runs openers without closers", (Func<int, string>)(n => Repeat("a***b ", n))];
            yield return ["link closers without openers", (Func<int, string>)(n => Repeat("a]", n))];
            yield return ["link openers without closers", (Func<int, string>)(n => Repeat("[a", n))];
            yield return ["mismatched openers and closers", (Func<int, string>)(n => Repeat("*a_ ", n))];
            yield return ["openers and closers multiple of 3", (Func<int, string>)(n => "a**b" + Repeat("c* ", n))];
            yield return ["link openers and emphasis closers", (Func<int, string>)(n => Repeat("[ a_", n))];
            yield return ["pattern [ (](", (Func<int, string>)(n => Repeat("[ (](", n))];
            yield return ["nested brackets", (Func<int, string>)(n => Repeat("[", n) + "a" + Repeat("]", n))];
            yield return ["nested images", (Func<int, string>)(n => Repeat("![", n) + "a" + Repeat("](b)", n))];
            yield return ["many links after many openers", (Func<int, string>)(n => Repeat("[", n) + Repeat("[a](b)", n))];
            yield return ["many links after many image openers", (Func<int, string>)(n => Repeat("![", n) + Repeat("[a](b)", n))];
            yield return ["unclosed links A", (Func<int, string>)(n => Repeat("[a](<b", n))];
            yield return ["unclosed links B", (Func<int, string>)(n => Repeat("[a](b", n))];
            yield return ["unclosed link titles", (Func<int, string>)(n => Repeat("[a](b 'c", n))];
            yield return ["long reference labels", (Func<int, string>)(n => Repeat("[" + new string('x', 990) + "][", n / 100))];
            yield return ["unclosed comments", (Func<int, string>)(n => Repeat("a <!--", n))];
            yield return ["unclosed processing instructions", (Func<int, string>)(n => Repeat("a <?", n))];
            yield return ["unclosed declarations", (Func<int, string>)(n => Repeat("a <!A", n))];
            yield return ["unclosed CDATA", (Func<int, string>)(n => Repeat("a <![CDATA[", n))];
            yield return ["unclosed attribute values", (Func<int, string>)(n => Repeat("<a b=\"c", n))];
            yield return ["unclosed autolinks", (Func<int, string>)(n => Repeat("<http://a", n))];
            yield return ["backticks of growing length", (Func<int, string>)(n => Backticks((int)Math.Sqrt(4.0 * n)))];
            yield return ["unmatched backtick runs", (Func<int, string>)(n => Repeat("`a``b", n))];
            yield return ["NUL characters", (Func<int, string>)(n => Repeat("abc" + (char)0 + "de", n))];
            yield return ["entity-like text", (Func<int, string>)(n => Repeat("&#abcdef &amp", n))];
            yield return ["hard and soft breaks", (Func<int, string>)(n => Repeat("a  \nb\\\nc\n", n))];
            yield return ["strikethrough openers without closers", (Func<int, string>)(n => Repeat("~a ", n))];
            yield return ["www domains with underscores", (Func<int, string>)(n => "www." + Repeat("_a_www.", n))];
            yield return ["many at signs", (Func<int, string>)(n => Repeat("a@b", n))];
            yield return ["long e-mail local parts", (Func<int, string>)(n => Repeat("aaaaaaaa@", n))];

            // GFM tables and task lists (T40.10.04): block-level cases through the same harness.
            yield return ["table with many rows", (Func<int, string>)(n => "| a | b |\n| - | - |\n" + Repeat("| c `d` | *e* |\n", n / 10))];
            yield return ["table body rows with many cells", (Func<int, string>)(n => "| a |\n| - |\n" + Repeat("|a", n) + "\n")];
            yield return ["table header row with many cells", (Func<int, string>)(n => Repeat("|a", n) + "\n|-|\n")];
            yield return ["table delimiter rows without a table", (Func<int, string>)(n => Repeat("| a | b |\n", n / 4))];
            yield return ["table header and delimiter cell count mismatch", (Func<int, string>)(n => Repeat("| a | b |\n| - |\n", n / 8))];
            yield return ["table cells with escaped pipes", (Func<int, string>)(n => "| a |\n| - |\n" + Repeat("| \\| \\\\| \\", n / 10) + "\n")];
            yield return ["many one-row tables", (Func<int, string>)(n => Repeat("| a |\n| - |\n\n", n / 10))];
            yield return ["tables in nested block quotes", (Func<int, string>)(n => Repeat("> | a |\n> | - |\n> | b |\n>\n", n / 20))];
            yield return ["task list item with a long paragraph", (Func<int, string>)(n => "- [x] " + Repeat("a ", n / 2))];
            yield return ["task list items with long lines", (Func<int, string>)(n => Repeat("- [ ] " + new string('a', 90) + "\n", n / 100))];
        }
    }

    public static string CaseName(System.Reflection.MethodInfo method, object[] data)
    {
        return (string)data[0];
    }

    [TestMethod]
    public void Parse_DeeplyNestedEmphasis_BuildsAndRendersTheTreeWithoutRecursion()
    {
        const int Depth = 50_000;
        string markdown = Repeat("*a **a ", Depth) + "b" + Repeat(" a** a*", Depth);

        DocumentNode document = MarkdownParser.Parse(markdown, new MarkdownLimits { MaxInlineDepth = int.MaxValue }).Document;
        int containers = 0;
        MarkdownNode? current = document.Children[0].Children.FirstOrDefault(c => c is InlineContainerNode);
        while (current is not null)
        {
            containers++;
            current = current.Children.FirstOrDefault(c => c is InlineContainerNode);
        }

        string html = TestHtmlRenderer.Render(document);

        Assert.AreEqual(2 * Depth, containers);
        Assert.StartsWith("<p><em>a <strong>a <em>a <strong>a ", html);
        Assert.EndsWith(" a</strong> a</em></p>\n", html);
    }

    [TestMethod]
    public void Parse_DeeplyNestedBrackets_StayText()
    {
        string markdown = Repeat("[", 50_000) + "a" + Repeat("]", 50_000);

        string html = CommonMarkSpecExamplesTests.RenderCommonMark(markdown);

        Assert.AreEqual("<p>" + markdown + "</p>\n", html);
    }

    private static string Repeat(string text, int count)
    {
        StringBuilder builder = new(text.Length * count);
        for (int i = 0; i < count; i++)
        {
            builder.Append(text);
        }

        return builder.ToString();
    }

    private static string Backticks(int count)
    {
        StringBuilder builder = new();
        for (int i = 1; i <= count; i++)
        {
            builder.Append('e').Append('`', i);
        }

        return builder.ToString();
    }
}
