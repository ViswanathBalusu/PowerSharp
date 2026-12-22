// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Export.Web.Tests.Markdown;

[TestClass]
public sealed class MarkdownInlineWriterTests
{
    private static string Write(MarkdownFlavor flavor, params MarkdownSegment[] segments)
    {
        var writer = new MarkdownInlineWriter(MarkdownFlavors.Get(flavor), MarkdownFlavors.IsGruber(flavor), reporter: null);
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
}
