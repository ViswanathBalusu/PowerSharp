// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;

namespace PowerSharp.Export.Web.Tests.Markdown;

[TestClass]
public sealed class MarkdownEscaperTests
{
    private static MarkdownEscaper For(MarkdownFlavor flavor)
    {
        return new MarkdownEscaper(MarkdownFlavors.Get(flavor), flavor);
    }

    private static string Escape(string text, MarkdownFlavor flavor, bool isCell = false)
    {
        return For(flavor).Escape(text, isCell: isCell);
    }

    [TestMethod]
    [DataRow(MarkdownFlavor.Default, "\\\\ \\` \\* \\_ \\[x\\] \\~ &lt;a&gt; &amp;amp; | $ ^")]
    [DataRow(MarkdownFlavor.Github, "\\\\ \\` \\* \\_ \\[x\\] \\~ &lt;a&gt; &amp;amp; | \\$ ^")]
    [DataRow(MarkdownFlavor.Pandoc, "\\\\ \\` \\* \\_ \\[x\\] \\~ &lt;a&gt; &amp;amp; | \\$ \\^")]
    [DataRow(MarkdownFlavor.Gruber, "\\\\ \\` \\* \\_ \\[x\\] ~ &lt;a&gt; &amp;amp; | $ ^")]
    [DataRow(MarkdownFlavor.Taiga, "\\\\ \\` \\* \\_ \\[x\\] ~ <a> &amp; | $ ^")]
    public void Text_IsEscapedForTheFlavor(MarkdownFlavor flavor, string expected)
    {
        string actual = Escape("\\ ` * _ [x] ~ <a> &amp; | $ ^", flavor);

        Assert.AreEqual(expected.Replace("&gt;", ">", StringComparison.Ordinal), actual);
    }

    [TestMethod]
    public void VerticalBars_AreEscapedInCellsOnly()
    {
        Assert.AreEqual("a\\|b", Escape("a|b", MarkdownFlavor.Default, isCell: true));
        Assert.AreEqual("a\\|b", Escape("a|b", MarkdownFlavor.MarkdownExtra, isCell: true));
        Assert.AreEqual("a|b", Escape("a|b", MarkdownFlavor.MarkdownExtra));
    }

    [TestMethod]
    [DataRow("# a", "\\# a")]
    [DataRow("> a", "\\> a")]
    [DataRow("- a", "\\- a")]
    [DataRow("+ a", "\\+ a")]
    [DataRow("---", "\\---")]
    [DataRow("===", "\\===")]
    [DataRow("~~~", "\\~~~")]
    [DataRow("1. a", "1\\. a")]
    [DataRow("12) a", "12\\) a")]
    [DataRow("-1 degrees", "-1 degrees")]
    [DataRow("1.5 metres", "1.5 metres")]
    [DataRow("**a**", "**a**")]
    public void LineStarts_DoNotStartABlock(string line, string expected)
    {
        Assert.AreEqual(expected, For(MarkdownFlavor.Default).EscapeLineStart(line));
    }

    [TestMethod]
    [DataRow(MarkdownFlavor.Default, "--", "\\--")]
    [DataRow(MarkdownFlavor.Default, "-- text", "-- text")]
    [DataRow(MarkdownFlavor.Default, "-|-", "\\-|-")]
    [DataRow(MarkdownFlavor.Default, "| a", "\\| a")]
    [DataRow(MarkdownFlavor.Default, ":-- | --", "\\:-- | --")]
    [DataRow(MarkdownFlavor.Default, ": definition", "\\: definition")]
    [DataRow(MarkdownFlavor.Default, ":smile", ":smile")]
    [DataRow(MarkdownFlavor.CommonMark, "| a", "| a")]
    [DataRow(MarkdownFlavor.CommonMark, ":-- | --", "\\:-- | --")]
    [DataRow(MarkdownFlavor.Gruber, ":-- | --", ":-- | --")]
    [DataRow(MarkdownFlavor.Default, "1234567890. a", "1234567890\\. a")]
    [DataRow(MarkdownFlavor.Default, "a. b", "a. b")]
    [DataRow(MarkdownFlavor.Pandoc, "a. b", "a\\. b")]
    [DataRow(MarkdownFlavor.Pandoc, "xiv) b", "xiv\\) b")]
    [DataRow(MarkdownFlavor.Pandoc, "(2) b", "(2\\) b")]
    [DataRow(MarkdownFlavor.Pandoc, "a.b", "a.b")]
    [DataRow(MarkdownFlavor.Pandoc, "() b", "() b")]
    [DataRow(MarkdownFlavor.Gruber, "> a", "&gt; a")]
    [DataRow(MarkdownFlavor.Gruber, "===", "&#61;==")]
    [DataRow(MarkdownFlavor.Showdown, "~~~", "&#126;~~")]
    [DataRow(MarkdownFlavor.Kramdown, "^", "&#94;")]
    [DataRow(MarkdownFlavor.Markua, "W> warning", "W\\> warning")]
    [DataRow(MarkdownFlavor.Default, "", "")]
    public void LineStarts_OfTheFlavors_DoNotStartABlock(MarkdownFlavor flavor, string line, string expected)
    {
        Assert.AreEqual(expected, For(flavor).EscapeLineStart(line));
    }

    [TestMethod]
    // Attribute lists would put an event handler on the element before them, and a macro of XWiki runs on the server.
    [DataRow(MarkdownFlavor.Kramdown, "{: onclick=\"x\"}", "\\{: onclick=\"x\"\\}")]
    [DataRow(MarkdownFlavor.Pandoc, "{=html}", "\\{=html\\}")]
    [DataRow(MarkdownFlavor.MarkdownExtra, "{#id .x}", "\\{#id .x\\}")]
    [DataRow(MarkdownFlavor.XWiki, "{{velocity}}", "\\{\\{velocity\\}\\}")]
    [DataRow(MarkdownFlavor.GitLab, "{+ added +}", "\\{+ added +\\}")]
    [DataRow(MarkdownFlavor.Default, "{a}", "{a}")]
    // Every line with a bar is a table for kramdown.
    [DataRow(MarkdownFlavor.Kramdown, "a|b", "a\\|b")]
    [DataRow(MarkdownFlavor.Kramdown, "$$x$$", "\\$\\$x\\$\\$")]
    // Two backslashes start a formula of MultiMarkdown too.
    [DataRow(MarkdownFlavor.MultiMarkdown, "\\(x\\)", "&#92;(x&#92;)")]
    [DataRow(MarkdownFlavor.MultiMarkdown, "a^2 b~2", "a\\^2 b\\~2")]
    [DataRow(MarkdownFlavor.Pandoc, "@cite a@b.org (@ex)", "\\@cite a@b.org (\\@ex)")]
    [DataRow(MarkdownFlavor.Ghost, "==a== x^2^", "\\=\\=a\\=\\= x\\^2\\^")]
    // An autolink and a character reference of CommonMark do not need HTML.
    [DataRow(MarkdownFlavor.Trello, "<javascript:alert(1)> <a@b.org> <b> a < b", "\\<javascript:alert(1)> \\<a@b.org> <b> a < b")]
    [DataRow(MarkdownFlavor.Trello, "&lt; &#60; &amp AT&T", "\\&lt; \\&#60; &amp AT&T")]
    public void TheConstructsOfAFlavor_AreText(MarkdownFlavor flavor, string text, string expected)
    {
        Assert.AreEqual(expected, Escape(text, flavor));
    }

    [TestMethod]
    public void AHeading_KeepsItsLastNumberSign()
    {
        Assert.AreEqual("C\\#", For(MarkdownFlavor.Default).Escape("C#", isHeading: true));
        Assert.AreEqual("C&#35;", For(MarkdownFlavor.Gruber).Escape("C#", isHeading: true));
        Assert.AreEqual("# a", For(MarkdownFlavor.Default).Escape("# a", isHeading: true));
    }

    [TestMethod]
    public void NoFlavorThatPassesHtml_GetsAMarkOfATagFromTheText()
    {
        const string Text = "<script>alert(1)</script> <img src=x onerror=alert(1)> <!-- & -->";
        foreach (MarkdownFlavor flavor in Enum.GetValues<MarkdownFlavor>().Where(static flavor => MarkdownFlavors.Get(flavor).InlineHtml))
        {
            string escaped = Escape(Text, flavor);

            Assert.DoesNotContain("<", escaped, flavor.ToString());
            Assert.Contains("&amp;", escaped, flavor.ToString());
        }
    }

    [TestMethod]
    [DataRow("<", MarkdownFlavor.Trello)]
    [DataRow("<a", MarkdownFlavor.Trello)]
    [DataRow("&", MarkdownFlavor.Trello)]
    [DataRow("&a", MarkdownFlavor.Trello)]
    [DataRow("\\", MarkdownFlavor.MultiMarkdown)]
    [DataRow("1", MarkdownFlavor.Pandoc)]
    public void LongTexts_TakeTimeInProportionToTheirLength(string unit, MarkdownFlavor flavor)
    {
        // A second look at the whole text for each mark would take minutes here.
        string text = string.Concat(Enumerable.Repeat(unit, 2_000_000 / unit.Length));

        Assert.IsGreaterThanOrEqualTo(text.Length, For(flavor).EscapeLineStart(Escape(text, flavor)).Length);
    }

    // Every ASCII punctuation mark, at the start and inside a line: what a CommonMark reader shows is the text again.
    [TestMethod]
    public void TheCorpus_ReadsBackAsTheText()
    {
        for (char mark = '!'; mark <= '~'; mark++)
        {
            if (char.IsAsciiLetterOrDigit(mark))
            {
                continue;
            }

            string text = mark + " a" + mark + "b " + mark;
            string written = For(MarkdownFlavor.Default).EscapeLineStart(Escape(text, MarkdownFlavor.Default));

            var read = new StringBuilder();
            for (int i = 0; i < written.Length; i++)
            {
                // CommonMark: a backslash before ASCII punctuation stands for the punctuation.
                if (written[i] == '\\' && i + 1 < written.Length && char.IsAscii(written[i + 1]) && !char.IsAsciiLetterOrDigit(written[i + 1]) && written[i + 1] != ' ')
                {
                    i++;
                }

                _ = read.Append(written[i]);
            }

            Assert.AreEqual(text, System.Net.WebUtility.HtmlDecode(read.ToString()), written);
        }
    }
}
