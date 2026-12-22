// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;

namespace PowerSharp.Export.Web.Tests.Markdown;

[TestClass]
public sealed class MarkdownEscaperTests
{
    private static string Escape(string text, MarkdownFlavor flavor, bool isCell = false)
    {
        return MarkdownEscaper.Escape(text, MarkdownFlavors.Get(flavor), MarkdownFlavors.IsGruber(flavor), isCell: isCell);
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
        Assert.AreEqual("a&#124;b", Escape("a|b", MarkdownFlavor.Gruber, isCell: true));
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
        Assert.AreEqual(expected, MarkdownEscaper.EscapeLineStart(line, isGruber: false));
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
            string written = MarkdownEscaper.EscapeLineStart(Escape(text, MarkdownFlavor.Default), isGruber: false);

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
