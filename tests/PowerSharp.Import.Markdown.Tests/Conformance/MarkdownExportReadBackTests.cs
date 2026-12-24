// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Export.Web;
using PowerSharp.Import.Markdown.Parsing;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Import.Markdown.Tests.Conformance;

/// <summary>
/// Reads what the Markdown export writes with the parser of this library, which passes every example of the CommonMark specification and of the extensions of GitHub
/// (spec 30 FR-WEB-238, TR-WEB-008): the text of a deck comes back as the same text, and never as a heading, a list, a table, a link or HTML.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-WEB-238")]
[Requirement("TR-WEB-008")]
public sealed class MarkdownExportReadBackTests
{
    private const string Start = "<h1>Presentation</h1>\n<h2>Slide 1</h2>\n";

    private static readonly string[] s_corpus =
    [
        "# heading", "###### six", "## closed ##", "#", "> quote", "- item", "+ item", "* item", "-", "1. one", "12) twelve", "1.", "0. zero",
        "---", "- - -", "***", "___", "===", "=", "--", "``` js", "~~~ js", "~~~", "    code", "| a | b |", "a | b", ":-- | --:", "|---|", ":-:", "-:",
        "[text](javascript:alert(1))", "![img](x.png \"t\")", "[ref]: javascript:alert(1)", "[ref][ref]", "[^1]: note", "[x] done", "<javascript:alert(1)>", "<a@example.org>",
        "<script>alert(1)</script>", "<!-- comment", "-->", "</p>", "<b onclick=\"x\">b</b>", "&lt;script&gt;", "&#60;", "&copy;", "AT&T", "*em*", "**strong**", "_em_", "__s__", "~~struck~~",
        "`code`", "``", "a`b", "\\", "\\\\", "a\\", "\\*", "\\<b>", "back\\slash \\`tick", "\"quotes\" 'single'", "a*b*c", "snake_case_name", "2 * 3 * 4",
        "*", "_", "tab\there", "\u00A0nbsp", "\u202Eright to left", "\u200B# zero width", "\U0001D44D* math", "e\u0301*", "日本語*強調*", "$x$", "{: onclick=\"alert(1)\"}",
    ];

    public static IEnumerable<object[]> Corpus => s_corpus.Select(static text => new object[] { text });

    private static Presentation Deck(params string[] paragraphs)
    {
        var deck = Presentation.Create();
        Slide slide = deck.Slides.Add(deck.Layouts[^1]);
        foreach (Shape placeholder in slide.Shapes.Shapes.ToArray())
        {
            _ = slide.Shapes.Shapes.Remove(placeholder);
        }

        var box = new Rect2D(Length.FromPoints(10), Length.FromPoints(10), Length.FromPoints(300), Length.FromPoints(100));
        foreach (string paragraph in paragraphs)
        {
            _ = slide.Shapes.Shapes.AddTextBox(box, paragraph);
        }

        return deck;
    }

    private static string Read(string markdown, bool isGitHub)
    {
        return TestHtmlRenderer.Render(MarkdownParser.Parse(markdown, extensions: isGitHub ? InlineExtensions.Strikethrough : InlineExtensions.None).Document);
    }

    private static MarkdownExportOptions Of(bool isGitHub)
    {
        return new MarkdownExportOptions { Flavor = isGitHub ? MarkdownFlavor.Github : MarkdownFlavor.CommonMark };
    }

    private static string Html(string text)
    {
        return text.Trim(' ').Replace("&", "&amp;", StringComparison.Ordinal).Replace("<", "&lt;", StringComparison.Ordinal).Replace(">", "&gt;", StringComparison.Ordinal)
            .Replace("\"", "&quot;", StringComparison.Ordinal).Replace('\t', ' ');
    }

    [TestMethod]
    [DynamicData(nameof(Corpus))]
    public void AParagraph_ReadsBackAsItsText(string text)
    {
        using Presentation deck = Deck(text);
        foreach (bool isGitHub in new[] { false, true })
        {
            string markdown = deck.ToMarkdown(Of(isGitHub));

            Assert.AreEqual(Start + "<p>" + Html(text) + "</p>\n", Read(markdown, isGitHub), markdown);
        }
    }

    [TestMethod]
    [DynamicData(nameof(Corpus))]
    public void ALineAfterABreak_ReadsBackAsItsText(string text)
    {
        using Presentation deck = Deck("first | line");
        Paragraph paragraph = ((AutoShape)deck.Slides[0].Shapes.Shapes[0]).TextBody!.Paragraphs[0];
        _ = paragraph.AppendLineBreak();
        _ = paragraph.AppendRun(text);
        foreach (bool isGitHub in new[] { false, true })
        {
            string markdown = deck.ToMarkdown(Of(isGitHub));

            Assert.AreEqual(Start + "<p>first | line<br />\n" + Html(text) + "</p>\n", Read(markdown, isGitHub), markdown);
        }
    }

    [TestMethod]
    [DynamicData(nameof(Corpus))]
    public void BoldTextAndLinks_ReadBackAsTheirText(string text)
    {
        using Presentation deck = Deck("a", "b");
        Run bold = Run(deck, 0);
        bold.Text = text;
        bold.Properties.Bold = true;
        Run link = Run(deck, 1);
        link.Text = text;
        link.Properties.ClickHyperlink = Hyperlink.ToUrl("https://example.org/a`b?x=(1)&copy;=2") with { Tooltip = text };
        foreach (bool isGitHub in new[] { false, true })
        {
            string markdown = deck.ToMarkdown(Of(isGitHub));
            string html = Read(markdown, isGitHub);

            string tip = text.Trim();

            // The spaces around bold text are outside its marks; a browser does not show those at the start of a line.
            string before = text.StartsWith('\u00A0') ? "\u00A0" : string.Empty;
            string start = text[..(text.Length - text.TrimStart().Length)];
            Assert.AreEqual(
                Start + "<p>" + before + "<strong>" + Html(text.Trim()) + "</strong></p>\n<p><a href=\"https://example.org/a%60b?x=%281%29&amp;copy;=2\" title=\"" + Html(tip) + "\">" + start + Html(text.Trim()) + "</a></p>\n",
                html.Replace("&nbsp;", "\u00A0", StringComparison.Ordinal),
                markdown);
        }
    }

    [TestMethod]
    public void TheWholeCorpus_AsTitleNotesCommentsAndNames_KeepsTheStructure()
    {
        foreach (string text in s_corpus)
        {
            using Presentation deck = Deck("body");
            deck.Properties.Core.Title = text;
            deck.Slides[0].EnsureNotes().NotesText!.SetText(text);
            _ = deck.Slides[0].Comments.Add(deck.CommentAuthors.Add(text, "A"), text, new CommentOptions { Created = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero) });

            string markdown = deck.ToMarkdown(new MarkdownExportOptions { Flavor = MarkdownFlavor.CommonMark, IncludeComments = true });

            string encoded = Html(text.Trim());
            string expected = "<h1>" + Html(text) + "</h1>\n<h2>Slide 1</h2>\n<p>body</p>\n<blockquote>\n<p><strong>Notes</strong></p>\n<p>" + Html(text)
                + "</p>\n</blockquote>\n<blockquote>\n<p><strong>" + encoded + "</strong> (2026-01-02): " + Html(text) + "</p>\n</blockquote>\n";
            Assert.AreEqual(expected.Replace("</blockquote>\n<blockquote>", "</blockquote>|<blockquote>", StringComparison.Ordinal), Read(markdown, isGitHub: false).Replace("</blockquote>\n<blockquote>", "</blockquote>|<blockquote>", StringComparison.Ordinal), markdown);
        }
    }

    [TestMethod]
    public void EveryPairOfPunctuation_ReadsBackAsItsText()
    {
        // Each pair of marks at the start, inside and at the end of a line.
        char[] marks = [.. Enumerable.Range('!', '~' - '!' + 1).Select(static code => (char)code).Where(static mark => !char.IsAsciiLetterOrDigit(mark))];
        var texts = new List<string>();
        foreach (char first in marks)
        {
            foreach (char second in marks)
            {
                texts.Add($"{first}{second} a{first}b{second} {first}{second}");
            }
        }

        using Presentation deck = Deck([.. texts]);
        foreach (bool isGitHub in new[] { false, true })
        {
            var expected = new StringBuilder(Start);
            foreach (string text in texts)
            {
                _ = expected.Append("<p>").Append(Html(text)).Append("</p>\n");
            }

            Assert.AreEqual(expected.ToString(), Read(deck.ToMarkdown(Of(isGitHub)), isGitHub));
        }
    }

    [TestMethod]
    public void NamesOfPictures_ReadBackAsTheAlternateText()
    {
        foreach (string text in s_corpus)
        {
            using Presentation deck = Deck("body");
            PresentationImage image = deck.Images.Add(new MemoryStream(Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==")));
            PictureFrame frame = deck.Slides[0].Shapes.Shapes.AddPicture(image.Reference, new Rect2D(default, default, Length.FromPoints(10), Length.FromPoints(10)));
            frame.AltText = text;

            string markdown = deck.ToMarkdown(new MarkdownExportOptions { Flavor = MarkdownFlavor.Trello, ImageSaving = static _ => "a.png" });

            string html = Read(markdown, isGitHub: true);
            Assert.AreEqual(Start + "<p>body</p>\n<p><img src=\"a.png\" alt=\"" + Html(string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))) + "\" /></p>\n", html, markdown);
        }
    }

    private static Run Run(Presentation deck, int shape)
    {
        return ((AutoShape)deck.Slides[0].Shapes.Shapes[shape]).TextBody!.Paragraphs[0].Runs.First();
    }
}
