// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;

namespace PowerSharp.Import.Html.Tests.Conversion;

/// <summary>Tests of tables and images in text bodies (T31.25.04, FR-IMP-364, FR-IMP-368).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class InlineTablesTests
{
    [TestMethod]
    [DataRow("<table><tr><th>a<th>b<tr><td>c<td>d</table>", "a\tb|c\td")]
    [DataRow("x<table><tr><td>a</table>y", "x|a|y")]
    [DataRow("<table><tr><td>a<td><td>c</table>", "a\t\tc", DisplayName = "an empty cell")]
    [DataRow("<table><tfoot><tr><td>f</tfoot><tbody><tr><td>b</tbody><thead><tr><td>h</thead><caption>c</caption></table>", "c|h|b|f", DisplayName = "the order in which a browser shows the rows")]
    [DataRow("<table><tr><td><p>a</p><p>b</p><td>c<br>d</table>", "a b\tc/d", DisplayName = "blocks in a cell")]
    [DataRow("<table><tr><td>a<table><tr><td>b<td>c<tr><td>d</table><td>e</table>", "a b c d\te", DisplayName = "a table in a cell")]
    [DataRow("<table><tr><td>a<tr hidden><td>b<tr><td>c</table>", "a|c")]
    [Requirement("FR-IMP-364")]
    public void Rows_AreParagraphs(string html, string expected)
    {
        Assert.AreEqual(expected, HtmlDeck.Texts(html));
    }

    [TestMethod]
    [Requirement("FR-IMP-364")]
    public void HeaderCells_AreBold()
    {
        Assert.AreEqual("a{b}\t{}b", HtmlDeck.Runs("<table><tr><th>a<td>b</table>").Replace("\tb", "\t{}b", StringComparison.Ordinal));
    }

    [TestMethod]
    [DataRow(HtmlImagePolicy.Ignore, "a b", "PS3136()")]
    [DataRow(HtmlImagePolicy.AltText, "a X b", "")]
    [DataRow(HtmlImagePolicy.Pictures, "a X b", "")]
    [Requirement("FR-IMP-368")]
    public void Images_FollowThePolicy(HtmlImagePolicy policy, string expected, string codes)
    {
        var options = new HtmlImportOptions { Images = policy };
        const string Html = "a <img src=x.png alt=X> b";
        Assert.AreEqual(expected, HtmlDeck.Texts(Html, options));
        Assert.AreEqual(codes, HtmlDeck.Codes(Html, options));
    }

    [TestMethod]
    [Requirement("FR-IMP-368")]
    public void ManyImages_AreOneDiagnostic()
    {
        using var deck = new HtmlDeck();
        _ = deck.Import("a<img src=x><img src=y>");
        deck.Sink.AssertCount("PS3136", 1);
    }
}
