// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using PowerSharp.RichText.Markdown;
using PowerSharp.Testing;

namespace PowerSharp.Tests.RichText.Markdown;

/// <summary>
/// The Markdown subset (T11.12.01, spec 11 section 6.6.5): every example of the CommonMark 0.31.2 specification that uses only the subset gives the blocks and
/// formatting of its HTML, and every other one a warning.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-251")]
public sealed partial class MarkdownSubsetParserTests
{
    public static IEnumerable<object[]> SpecExamples => ReadExamples().Select(static example => new object[] { example.Number, example.Markdown, example.Html });

    [GeneratedRegex("<[^>]+>|[^<]+")]
    private static partial Regex HtmlToken();

    [GeneratedRegex("(\\w+)=\"([^\"]*)\"")]
    private static partial Regex HtmlAttribute();

    private static IEnumerable<(int Number, string Markdown, string Html)> ReadExamples()
    {
        using Stream stream = typeof(MarkdownSubsetParserTests).Assembly.GetManifestResourceStream("commonmark-0.31.2.json")!;
        using var document = JsonDocument.Parse(stream);
        return [.. document.RootElement.EnumerateArray().Select(static example =>
            (example.GetProperty("example").GetInt32(), example.GetProperty("markdown").GetString()!, example.GetProperty("html").GetString()!))];
    }

    // One line for each block: its kind, depth and list start, and its content as text{styles} and [text]{styles}(target "title").
    private static string Describe(IEnumerable<MarkdownBlock> blocks)
    {
        return string.Join('\n', blocks.Select(static block => Head(block) + string.Concat(block.Inlines.Select(Describe))));
    }

    private static string Head(MarkdownBlock block)
    {
        string kind = block.Kind switch
        {
            MarkdownBlockKind.Paragraph => "p",
            MarkdownBlockKind.BulletItem => "-",
            MarkdownBlockKind.OrderedItem => block.FirstNumber.ToString(CultureInfo.InvariantCulture) + ".",
            _ => "+",
        };
        return kind + block.Depth.ToString(CultureInfo.InvariantCulture) + (block.StartsList ? "! " : " ");
    }

    private static string Describe(MarkdownInline inline)
    {
        string styles = string.Concat(
            inline.Styles.HasFlag(MarkdownStyles.Strong) ? "b" : string.Empty,
            inline.Styles.HasFlag(MarkdownStyles.Emphasis) ? "i" : string.Empty,
            inline.Styles.HasFlag(MarkdownStyles.Strikethrough) ? "s" : string.Empty,
            inline.Styles.HasFlag(MarkdownStyles.Code) ? "c" : string.Empty);
        string text = inline.Kind == MarkdownInlineKind.HardBreak ? "\\" : inline.Text;
        string styled = styles.Length == 0 ? text : text + "{" + styles + "}";
        return inline.Link is { } link ? "[" + styled + "](" + Uri.UnescapeDataString(link.Destination) + (link.Title is null ? ")" : " \"" + link.Title + "\")") : styled;
    }

    private static string Read(string markdown)
    {
        MarkdownSubset result = MarkdownSubsetParser.Parse(markdown);
        Assert.IsEmpty(result.Warnings);
        return Describe(result.Blocks);
    }

    // Reads the HTML of an example into blocks; null when it has an element outside the subset.
    private static List<MarkdownBlock>? FromHtml(string html)
    {
        var blocks = new List<MarkdownBlock>();
        var inlines = new List<MarkdownInline>();
        var lists = new Stack<(bool IsOrdered, int First, bool HasItem)>();
        var items = new Stack<(MarkdownBlock Item, bool HasContent)>();
        var styles = new List<MarkdownStyles>();
        MarkdownLink? link = null;
        bool inParagraph = false;
        foreach (string token in HtmlToken().Matches(html).Select(static match => match.Value))
        {
            if (token[0] != '<')
            {
                string text = WebUtility.HtmlDecode(token).Replace('\n', ' ');
                if (inParagraph || items.Count > 0)
                {
                    inlines.Add(new MarkdownInline(MarkdownInlineKind.Text, text, styles.Aggregate(MarkdownStyles.None, static (all, style) => all | style), link));
                }

                continue;
            }

            string name = token.Trim('<', '>', '/', ' ').Split(' ')[0];
            bool isEnd = token[1] == '/';
            var attributes = HtmlAttribute().Matches(token).ToDictionary(static match => match.Groups[1].Value, static match => WebUtility.HtmlDecode(match.Groups[2].Value));
            switch (name)
            {
                case "p":
                    Flush(isParagraph: isEnd);
                    inParagraph = !isEnd;
                    break;
                case "ul" or "ol" when !isEnd:
                    Flush();
                    lists.Push((name == "ol", name == "ol" ? int.Parse(attributes.GetValueOrDefault("start", "1"), CultureInfo.InvariantCulture) : 0, false));
                    break;
                case "ul" or "ol":
                    _ = lists.Pop();
                    break;
                case "li" when !isEnd:
                    (bool isOrdered, int first, bool hasItem) = lists.Pop();
                    var item = new MarkdownBlock(isOrdered ? MarkdownBlockKind.OrderedItem : MarkdownBlockKind.BulletItem, lists.Count, !hasItem, first);
                    lists.Push((isOrdered, first, true));
                    if (items.Count > 0)
                    {
                        items.Push(items.Pop() with { HasContent = true });
                    }

                    blocks.Add(item);
                    items.Push((item, false));
                    break;
                case "li":
                    Flush();
                    _ = items.Pop();
                    break;
                case "em" or "strong" or "code" when isEnd:
                    styles.RemoveAt(styles.Count - 1);
                    break;
                case "em" or "strong" or "code":
                    styles.Add(name switch { "em" => MarkdownStyles.Emphasis, "strong" => MarkdownStyles.Strong, _ => MarkdownStyles.Code });
                    break;
                case "a":
                    link = isEnd ? null : new MarkdownLink(attributes["href"], attributes.GetValueOrDefault("title"));
                    break;
                case "br":
                    inlines.Add(new MarkdownInline(MarkdownInlineKind.HardBreak, string.Empty, styles.Aggregate(MarkdownStyles.None, static (all, style) => all | style), link));
                    break;
                default:
                    return null;
            }
        }

        return blocks;

        void Flush(bool isParagraph = false)
        {
            List<MarkdownInline> content = Normalize(inlines);
            inlines.Clear();
            if (content.Count == 0 && !isParagraph)
            {
                return;
            }

            MarkdownBlock block;
            if (items.Count == 0)
            {
                block = new MarkdownBlock(MarkdownBlockKind.Paragraph, 0);
                blocks.Add(block);
            }
            else
            {
                (MarkdownBlock item, bool hasContent) = items.Pop();
                block = hasContent ? new MarkdownBlock(MarkdownBlockKind.ItemParagraph, item.Depth) : item;
                items.Push((item, true));
                if (hasContent)
                {
                    blocks.Add(block);
                }
            }

            block.Inlines = content;
        }
    }

    // Joins neighbours of one look, drops the line end behind a break and the white space at the ends.
    private static List<MarkdownInline> Normalize(List<MarkdownInline> inlines)
    {
        var result = new List<MarkdownInline>();
        foreach (MarkdownInline inline in inlines)
        {
            MarkdownInline next = result.Count > 0 && result[^1].Kind == MarkdownInlineKind.HardBreak && inline.Text.StartsWith(' ') ? inline with { Text = inline.Text[1..] } : inline;
            if (next.Kind == MarkdownInlineKind.Text && next.Text.Length == 0)
            {
                continue;
            }

            if (result.Count > 0 && result[^1].Kind == next.Kind && next.Kind == MarkdownInlineKind.Text && result[^1].Styles == next.Styles && ReferenceEquals(result[^1].Link, next.Link))
            {
                result[^1] = result[^1] with { Text = result[^1].Text + next.Text };
            }
            else
            {
                result.Add(next);
            }
        }

        if (result.Count > 0 && result[0] is { Styles: MarkdownStyles.None, Kind: MarkdownInlineKind.Text } first)
        {
            result[0] = first with { Text = first.Text.TrimStart(' ') };
        }

        if (result.Count > 0 && result[^1] is { Styles: MarkdownStyles.None, Kind: MarkdownInlineKind.Text } last)
        {
            result[^1] = last with { Text = last.Text.TrimEnd(' ') };
        }

        _ = result.RemoveAll(static inline => inline.Kind == MarkdownInlineKind.Text && inline.Text.Length == 0);
        return result;
    }

    [TestMethod]
    [DynamicData(nameof(SpecExamples))]
    public void Parse_AnExampleOfTheSpecification_GivesItsHtmlOrAWarning(int number, string markdown, string html)
    {
        MarkdownSubset result = MarkdownSubsetParser.Parse(markdown);

        if (result.Warnings.Count > 0)
        {
            return;
        }

        List<MarkdownBlock>? expected = FromHtml(html);
        Assert.IsNotNull(expected, "Example " + number + " uses a construct outside the subset, but there is no warning.");

        // The HTML shows a line feed that a character reference stands for as white space.
        string actual = string.Join('\n', result.Blocks.Select(static block => Describe([block]).Replace('\n', ' ')));
        Assert.AreEqual(Describe(expected), actual, "Example " + number);
    }

    [TestMethod]
    public void Parse_TheSpecification_CoversTheSubset()
    {
        int compared = ReadExamples().Count(static example => MarkdownSubsetParser.Parse(example.Markdown).Warnings.Count == 0);

        // Emphasis has 132 examples, code spans 22, links 90 and lists 74; most of them stay inside the subset.
        Assert.IsGreaterThan(300, compared);
    }

    [TestMethod]
    [DataRow("***a** b*", "p0 a{bi} b{i}")]
    [DataRow("*a **b***", "p0 a {i}b{bi}")]
    [DataRow("~~a *b*~~ ~c~ ~~~~", "p0 a {s}b{is} ~c~ ~~~~")]
    [DataRow("[a **b**](u 't') c", "p0 [a ](u \"t\")[b{b}](u \"t\") c")]
    [DataRow("a\nb  \nc\\\nd", "p0 a b\\c\\d")]
    [DataRow("- a\n  - b\n    1. c\n    2. d\n- e", "-0! a\n-1! b\n1.2! c\n1.2 d\n-0 e")]
    [DataRow("7. a\n9. b\n\n   c", "7.0! a\n7.0 b\n+0 c")]
    [DataRow("- a\n+ b", "-0! a\n-0! b")]
    [DataRow("a\r\n\r\nb\rc", "p0 a\np0 b c")]
    [DataRow("&copy; &#1;&nope; \\& \0", "p0 \u00A9 \uFFFD&nope; & \uFFFD")]
    [DataRow("", "")]
    public void Parse_TheSubset_GivesBlocksAndStyles(string markdown, string expected)
    {
        Assert.AreEqual(expected, Read(markdown));
    }

    [TestMethod]
    [DataRow("# A *b*", nameof(MarkdownConstruct.Heading), "p0 # A b{i}")]
    [DataRow("A\n===", nameof(MarkdownConstruct.Heading), "p0 A\np0 ===")]
    [DataRow("> **a**", nameof(MarkdownConstruct.BlockQuote), "p0 > a{b}")]
    [DataRow("```cs\n*a*\n\n```\nb", nameof(MarkdownConstruct.CodeBlock), "p0 ```cs\np0 *a*\np0 \np0 ```\np0 b")]
    [DataRow("    *a*\n    b", nameof(MarkdownConstruct.CodeBlock), "p0     *a*\np0     b")]
    [DataRow("a\n\n* * *", nameof(MarkdownConstruct.ThematicBreak), "p0 a\np0 * * *")]
    [DataRow("|a|*b*|\n|-|:-:|\n|1|2|\n\nc", nameof(MarkdownConstruct.Table), "p0 |a|*b*|\np0 |-|:-:|\np0 |1|2|\np0 c")]
    [DataRow("- [x] a", nameof(MarkdownConstruct.TaskListItem), "-0! [x] a")]
    [DataRow("[a]: /b", nameof(MarkdownConstruct.LinkReferenceDefinition), "p0 [a]: /b")]
    [DataRow("a\n[b]: /c", "", "p0 a [b]: /c")]
    [DataRow("[a\n\\]]: /b", nameof(MarkdownConstruct.LinkReferenceDefinition), "p0 [a ]]: /b")]
    [DataRow("<div>\n*a*\n</div>", nameof(MarkdownConstruct.Html), "p0 <div>\np0 *a*\np0 </div>")]
    [DataRow("a <b c=\"*\">*d*", nameof(MarkdownConstruct.Html), "p0 a <b c=\"*\">d{i}")]
    [DataRow("*a* ![b *c*](d) *e*", nameof(MarkdownConstruct.Image), "p0 a{i} ![b *c*](d) e{i}")]
    [DataRow("<https://a.b/*c*>", nameof(MarkdownConstruct.Autolink), "p0 <https://a.b/*c*>")]
    [DataRow("<a.b@c.de>", nameof(MarkdownConstruct.Autolink), "p0 <a.b@c.de>")]
    public void Parse_AnotherConstruct_StaysTextWithAWarning(string markdown, string construct, string expected)
    {
        MarkdownSubset result = MarkdownSubsetParser.Parse(markdown);

        Assert.AreEqual(construct, string.Join(',', result.Warnings.Select(static warning => warning.Construct)));
        Assert.AreEqual(expected, Describe(result.Blocks));
    }

    [TestMethod]
    public void Parse_Warnings_NameTheLine()
    {
        MarkdownSubset result = MarkdownSubsetParser.Parse("a\nb <i>c\n![d](e)\n\n- f\n\n  # g");

        Assert.AreEqual("Html 2, Image 3, Heading 7", string.Join(", ", result.Warnings.Select(static warning => warning.Construct + " " + warning.Line)));
    }

    [TestMethod]
    public void Parse_ListsBeyondTheDepthLimit_KeepTheMarkers()
    {
        MarkdownSubset result = MarkdownSubsetParser.Parse(string.Concat(Enumerable.Repeat("- ", MarkdownSubsetParser.MaxListDepth + 2)) + "a");

        Assert.HasCount(MarkdownSubsetParser.MaxListDepth, result.Blocks);
        Assert.AreEqual("- - a", result.Blocks[^1].Inlines.Single().Text);
        Assert.AreEqual(MarkdownConstruct.DeepListItem, result.Warnings.Single().Construct);
    }

    [TestMethod]
    [DataRow("[")]
    [DataRow("![")]
    [DataRow("[a](")]
    [DataRow("[a](b \"")]
    [DataRow("*a ")]
    [DataRow("_a* ")]
    [DataRow("a**b")]
    [DataRow("[a](b)")]
    [DataRow("[ ![a](b)")]
    [DataRow("<!--")]
    [DataRow("a <b c='")]
    [DataRow("<a b=\"c")]
    [DataRow("a@")]
    [DataRow("<a:")]
    [DataRow("&#")]
    [DataRow("- ")]
    [DataRow("a|")]
    [DataRow("> ")]
    [DataRow("`a``")]
    public void Parse_ARepeatedConstruct_IsLinear(string unit)
    {
        const int Count = 100_000;
        string onOneLine = string.Concat(Enumerable.Repeat(unit, Count));
        string onLines = string.Concat(Enumerable.Repeat(unit + "\n", Count));
        var time = Stopwatch.StartNew();

        Assert.IsNotEmpty(MarkdownSubsetParser.Parse(onOneLine).Blocks);
        Assert.IsNotNull(MarkdownSubsetParser.Parse(onLines));

        Assert.IsLessThan(20, time.Elapsed.TotalSeconds);
    }

    [TestMethod]
    public void Parse_BacktickRunsOfGrowingLength_IsLinear()
    {
        var text = new StringBuilder();
        for (int i = 1; i <= 2_000; i++)
        {
            _ = text.Append('e').Append('`', i);
        }

        var time = Stopwatch.StartNew();
        Assert.HasCount(1, MarkdownSubsetParser.Parse(text.ToString()).Blocks);
        Assert.IsLessThan(20, time.Elapsed.TotalSeconds);
    }

    [TestMethod]
    public void Parse_Null_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => MarkdownSubsetParser.Parse(null!));
    }
}
