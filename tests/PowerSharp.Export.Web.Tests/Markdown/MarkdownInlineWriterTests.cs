// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Export.Web.Tests.Markdown;

[TestClass]
public sealed class MarkdownInlineWriterTests
{
    private static string Write(MarkdownFlavor flavor, params MarkdownSegment[] segments)
    {
        var writer = new MarkdownInlineWriter(new MarkdownEscaper(MarkdownFlavors.Get(flavor), flavor), reporter: null);
        return string.Join('|', writer.Write(segments));
    }

    private static MarkdownSegment Text(string text)
    {
        return new MarkdownSegment(text);
    }

    [TestMethod]
    [DataRow(MarkdownFlavor.Default, "a **b** *c* ***d*** ~~e~~ <u>f</u> x<sup>2</sup>")]
    [DataRow(MarkdownFlavor.CommonMark, "a **b** *c* ***d*** <del>e</del> <u>f</u> x<sup>2</sup>")]
    [DataRow(MarkdownFlavor.Pandoc, "a **b** *c* ***d*** ~~e~~ <u>f</u> x^2^")]
    [DataRow(MarkdownFlavor.Trello, "a **b** *c* ***d*** ~~e~~ f x2")]
    [DataRow(MarkdownFlavor.Markua, "a **b** *c* ***d*** e f x2")]
    public void Formats_FollowTheFlavor(MarkdownFlavor flavor, string expected)
    {
        Assert.AreEqual(expected, Write(
            flavor,
            Text("a "),
            new MarkdownSegment("b ") { IsBold = true },
            new MarkdownSegment("c") { IsItalic = true },
            Text(" "),
            new MarkdownSegment("d") { IsBold = true, IsItalic = true },
            Text(" "),
            new MarkdownSegment("e") { IsStruck = true },
            Text(" "),
            new MarkdownSegment("f") { IsUnderlined = true },
            Text(" x"),
            new MarkdownSegment("2") { Script = 1 }));
    }

    [TestMethod]
    public void EmphasisThatWouldNotOpen_IsWrittenAsHtml()
    {
        Assert.AreEqual("a<strong>(b)</strong>", Write(MarkdownFlavor.Default, Text("a"), new MarkdownSegment("(b)") { IsBold = true }));
        Assert.AreEqual("**a**<em>b</em>", Write(MarkdownFlavor.Default, new MarkdownSegment("a") { IsBold = true }, new MarkdownSegment("b") { IsItalic = true }));
    }

    [TestMethod]
    [DataRow("code", "`code`")]
    [DataRow("a`b", "``a`b``")]
    [DataRow("`x``", "``` `x`` ```")]
    public void CodeSpans_HaveALongerFence_AndNoEscapes(string text, string expected)
    {
        Assert.AreEqual(expected, Write(MarkdownFlavor.Default, new MarkdownSegment(text) { IsCode = true }));
    }

    [TestMethod]
    public void Links_AreFiltered_HaveTitles_AndBareAddressesAreAutolinks()
    {
        Assert.AreEqual(
            "[go](https://example.org/a%28b%29 \"Say \\\"hi\\\"\")",
            Write(MarkdownFlavor.Default, new MarkdownSegment("go") { Url = "https://example.org/a(b)", Title = "Say \"hi\"" }));
        Assert.AreEqual("go", Write(MarkdownFlavor.Default, new MarkdownSegment("go") { Url = "javascript:alert(1)" }));
        Assert.AreEqual("<https://example.org/>", Write(MarkdownFlavor.Default, new MarkdownSegment("https://example.org/") { Url = "https://example.org/" }));
        Assert.AreEqual("see <https://example.org/a_b>.", Write(MarkdownFlavor.Default, Text("see https://example.org/a_b.")));
    }

    [TestMethod]
    public void LineBreaks_SplitTheLines_AndAlikeNeighboursAreOne()
    {
        Assert.AreEqual("**a**|**bc**", Write(MarkdownFlavor.Default, new MarkdownSegment("a\nb") { IsBold = true }, new MarkdownSegment("c") { IsBold = true }));
    }

    private static MarkdownSegment Link(string url, string text = "go", string? title = null)
    {
        return new MarkdownSegment(text) { Url = url, Title = title };
    }

    [TestMethod]
    [DataRow("javascript:alert(1)")]
    [DataRow(" JavaScript:alert(1)")]
    [DataRow("java\tscript:alert(1)")]
    [DataRow("java\u0000script:alert(1)")]
    [DataRow("javascript&colon;alert(1)")]
    [DataRow("&#106;avascript:alert(1)")]
    [DataRow("vbscript:x")]
    [DataRow("data:text/html,<script>alert(1)</script>")]
    [DataRow("file:///etc/passwd")]
    public void LinksWithAForbiddenScheme_AreTextOnly(string url)
    {
        foreach (MarkdownFlavor flavor in Enum.GetValues<MarkdownFlavor>())
        {
            Assert.AreEqual("go", Write(flavor, Link(url)), flavor.ToString());
        }
    }

    [TestMethod]
    [DataRow("https://a.example/x) [y](javascript:z", "https://a.example/x%29%20[y]%28javascript:z")]
    [DataRow("https://a.example/`", "https://a.example/%60")]
    [DataRow("https://a.example/\"onclick=\"x", "https://a.example/%22onclick=%22x")]
    [DataRow("https://a.example/<b>\n", "https://a.example/%3Cb%3E")]
    [DataRow("https://a.example/?a=1&lt;=2&b=3", "https://a.example/?a=1&amp;lt;=2&b=3")]
    [DataRow("https://a.example/\u00FC\u3000", "https://a.example/\u00FC%E3%80%80")]
    public void TheDestinationOfALink_CannotEndIt(string url, string expected)
    {
        Assert.AreEqual("[go](" + expected + ")", Write(MarkdownFlavor.Default, Link(url)));
    }

    [TestMethod]
    [DataRow(MarkdownFlavor.Default, "[go](/a \"x\\\") [y](javascript:z) \\\\ \\&lt; <b>\")")]
    // These end a title at a quote before a parenthesis, whatever stands before the quote.
    [DataRow(MarkdownFlavor.Gruber, "[go](/a \"x&quot;&#41; &#91;y&#93;&#40;javascript:z&#41; &#92; &amp;lt; &lt;b&gt;\")")]
    [DataRow(MarkdownFlavor.Kramdown, "[go](/a \"x&quot;&#41; &#91;y&#93;&#40;javascript:z&#41; &#92; &amp;lt; &lt;b&gt;\")")]
    public void TheTitleOfALink_CannotEndIt(MarkdownFlavor flavor, string expected)
    {
        Assert.AreEqual(expected, Write(flavor, Link("/a", title: "x\") [y](javascript:z) \\ &lt; <b>")));
    }

    [TestMethod]
    [DataRow("https://a.example/onmouseover=\"alert(1)\"", "https://a.example/onmouseover=\"alert(1)\"")]
    [DataRow("https://a.example/[x](javascript:alert(1))", "https://a.example/\\[x\\](javascript:alert(1))")]
    [DataRow("https://a.example/'a", "https://a.example/'a")]
    public void AnAddressThatCouldBeATagOrALink_IsNoAutolink(string text, string expected)
    {
        Assert.AreEqual(expected, Write(MarkdownFlavor.Default, Text(text)));
        Assert.AreEqual("[" + expected + "](", Write(MarkdownFlavor.Default, Link(text, text))[..(expected.Length + 3)]);
    }

    [TestMethod]
    public void EmphasisNextToWideCharacters_IsWrittenAsHtml()
    {
        var bold = new MarkdownSegment("(b)") { IsBold = true };

        Assert.AreEqual("\U00020000<strong>(b)</strong>", Write(MarkdownFlavor.Default, Text("\U00020000"), bold));
        Assert.AreEqual("e\u0301<strong>(b)</strong>", Write(MarkdownFlavor.Default, Text("e\u0301"), bold));
        Assert.AreEqual("\u3000**b**\u00A0", Write(MarkdownFlavor.Default, new MarkdownSegment("\u3000b\u00A0") { IsBold = true }));
    }

    [TestMethod]
    public void ControlCharactersAndLoneSurrogates_AreReplaced()
    {
        Assert.AreEqual("a b c\uFFFD", Write(MarkdownFlavor.Default, Text("a\tb\u0007c\uD800")));
    }

    [TestMethod]
    [DataRow(RepeatedSpaceHandling.None, "a    b")]
    [DataRow(RepeatedSpaceHandling.AlternateToNbsp, "a &nbsp; &nbsp;b")]
    [DataRow(RepeatedSpaceHandling.AllButFirstToNbsp, "a &nbsp;&nbsp;&nbsp;b")]
    public void ARunOfSpaces_GoesOnThroughTheRunsOfALine(RepeatedSpaceHandling spaces, string expected)
    {
        var escaper = new MarkdownEscaper(MarkdownFlavors.Get(MarkdownFlavor.Default), MarkdownFlavor.Default, spaces);
        var writer = new MarkdownInlineWriter(escaper, reporter: null);

        Assert.AreEqual(expected, writer.Write([Text("a "), new MarkdownSegment("  ") { IsItalic = true }, Text(" b  ")]).Single());
        // In a code span a character reference would be shown as it is written.
        Assert.AreEqual(
            "`" + expected.Replace("&nbsp;", "\u00A0", StringComparison.Ordinal) + "`",
            writer.Write([new MarkdownSegment("a    b") { IsCode = true }]).Single());
    }

    [TestMethod]
    public void CodeWithABar_InACell_IsReadTheSameByEveryFlavor()
    {
        var writer = new MarkdownInlineWriter(new MarkdownEscaper(MarkdownFlavors.Get(MarkdownFlavor.Default)), reporter: null);

        Assert.AreEqual("<code>a\\|\\`&lt;b></code>", writer.Write([new MarkdownSegment("a|`<b>") { IsCode = true }], isCell: true).Single());
        Assert.AreEqual("`a`", writer.Write([new MarkdownSegment("a") { IsCode = true }], isCell: true).Single());
    }

    [TestMethod]
    public void HtmlCells_HaveTagsAndEscapedText()
    {
        var writer = new MarkdownInlineWriter(new MarkdownEscaper(MarkdownFlavors.Get(MarkdownFlavor.Gruber), MarkdownFlavor.Gruber), reporter: null);

        Assert.AreEqual(
            "*a* <strong><em>&lt;b&gt;</em></strong><a href=\"https://example.org/%22x\" title=\"&quot;t\">go</a>x<sup>2</sup>no",
            writer.WriteHtml(
            [
                Text("*a* "), new MarkdownSegment("<b>") { IsBold = true, IsItalic = true }, Link("https://example.org/\"x", title: "\"t"),
                Text("x"), new MarkdownSegment("2") { Script = 1 }, Link("javascript:x", "no"),
            ]).Single());
    }

    [TestMethod]
    public void ManyShortRuns_TakeTimeInProportionToTheirNumber()
    {
        MarkdownSegment[] segments = [.. Enumerable.Range(0, 300_000).Select(static _ => new MarkdownSegment("ab") { IsBold = true })];

        Assert.HasCount(600_004, Write(MarkdownFlavor.Default, segments));
    }

    [TestMethod]
    public void AFormula_CannotStartATagOrRunIntoTheText()
    {
        static MarkdownSegment Math(string latex)
        {
            return new MarkdownSegment(string.Empty) { Math = Equations.MathItem.FromLatex(latex) };
        }

        Assert.AreEqual("$a< b$", Write(MarkdownFlavor.Github, Math("a<b")).Replace("< b", "< b", StringComparison.Ordinal));
        Assert.DoesNotContain("<s", Write(MarkdownFlavor.Github, Math("\\text{<script>}")));
        Assert.DoesNotContain("|", Write(MarkdownFlavor.Kramdown, Math("a|b")));
        Assert.AreEqual("a", Write(MarkdownFlavor.Github, Text("a"), Math("{}")));
    }
}
