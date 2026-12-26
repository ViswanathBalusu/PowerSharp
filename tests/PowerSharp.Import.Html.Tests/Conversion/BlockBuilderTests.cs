// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;
using PowerSharp.Testing;

namespace PowerSharp.Import.Html.Tests.Conversion;

/// <summary>Tests of the blocks and the white space of a document (T31.25.01, FR-IMP-360 to FR-IMP-362).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-360")]
[Requirement("FR-IMP-361")]
[Requirement("FR-IMP-362")]
public sealed class BlockBuilderTests
{
    [TestMethod]
    [DataRow("<p>a</p><p>b</p>", "a|b")]
    [DataRow("a<p>b</p>c", "a|b|c", DisplayName = "text between blocks")]
    [DataRow("<div>a<div>b</div>c</div>d", "a|b|c|d", DisplayName = "nested blocks")]
    [DataRow("<div><div><div>a</div></div></div>", "a")]
    [DataRow("a<b>b</b><i>c</i>", "abc", DisplayName = "inline content is one paragraph")]
    [DataRow("a<span>b<p>c</p>d</span>e", "ab|c|de", DisplayName = "a block in an inline element")]
    [DataRow("<p></p><div> <p>\n</p></div>a", "a", DisplayName = "empty blocks")]
    [DataRow("<p><br></p>a", "|a", DisplayName = "an empty block with a line break")]
    [DataRow("a<hr>b", "a|b")]
    [DataRow("<dl><dt>a<dd>b</dl>", "a|b")]
    [DataRow("<section>a</section><article>b</article><header>c</header><footer>d</footer><main>e</main><nav>f</nav><aside>g</aside><address>h</address><center>i</center>", "a|b|c|d|e|f|g|h|i")]
    [DataRow("<figure>a<figcaption>b</figcaption></figure><details>c<summary>d</summary></details><blockquote>e</blockquote><h1>f</h1><h6>g</h6><pre>h</pre>", "a|b|c|d|e|f|g|h")]
    [DataRow("<span style=\"display:block\">a</span><div style=\"display:inline\">b</div>c", "a|bc", DisplayName = "display")]
    [DataRow("", "")]
    [DataRow("   ", "")]
    [DataRow("<!-- a --><script>b()</script><style>c{}</style><title>d</title>", "")]
    public void Blocks_BecomeParagraphs(string html, string expected)
    {
        Assert.AreEqual(expected, HtmlDeck.Texts(html));
    }

    [TestMethod]
    [DataRow("a<br>b", "a/b")]
    [DataRow("a<br><br>b", "a//b")]
    [DataRow("a<br>", "a", DisplayName = "the last line break ends the line")]
    [DataRow("a<br><br>", "a/")]
    [DataRow("a <br> b", "a/b", DisplayName = "spaces around a line break")]
    [DataRow("a<wbr>b", "ab")]
    [DataRow("a&shy;b", "a\u00ADb")]
    [DataRow("a\u2028b", "a/b")]
    public void LineBreaks_StayInTheParagraph(string html, string expected)
    {
        Assert.AreEqual(expected, HtmlDeck.Texts(html));
    }

    [TestMethod]
    [DataRow("normal", " a \t\n b\n\nc ", "a b c")]
    [DataRow("nowrap", " a \t\n b\n\nc ", "a b c")]
    [DataRow("pre", " a \t\n b\n\nc ", " a \t/ b//c ")]
    [DataRow("pre-wrap", " a \t\n b\n\nc ", " a \t/ b//c ")]
    [DataRow("break-spaces", " a \t\n b\n\nc ", " a \t/ b//c ")]
    [DataRow("pre-line", " a \t\n b\n\nc ", "a/b//c")]
    public void WhiteSpace_FollowsTheProperty(string value, string text, string expected)
    {
        Assert.AreEqual(expected, HtmlDeck.Texts("<div style=\"white-space:" + value + "\">" + text + "</div>"));
    }

    [TestMethod]
    [DataRow("a <b> b</b> <i>c</i>", "a b c", DisplayName = "spaces collapse across elements")]
    [DataRow("<p> a</p> <p>b </p>", "a|b")]
    [DataRow("a&nbsp; b", "a\u00A0 b", DisplayName = "a no-break space stays")]
    [DataRow("<pre>\na\n b</pre>", "a/ b", DisplayName = "the first line feed of pre")]
    [DataRow("a <span style=\"white-space:pre\"> b</span>", "a  b")]
    public void WhiteSpace_CollapsesInAParagraph(string html, string expected)
    {
        Assert.AreEqual(expected, HtmlDeck.Texts(html));
    }

    [TestMethod]
    [DataRow("<p>a<p hidden>b<p>c", "a|c")]
    [DataRow("<p style=\"display:none\">b</p>c", "c")]
    [DataRow("a<span style=\"visibility:hidden\">b<b style=\"visibility:visible\">c</b></span>d", "acd")]
    [DataRow("a<span style=\"visibility:collapse\">b</span>", "a")]
    [DataRow("a<template>b</template><noembed>c</noembed><noframes>d</noframes>", "a")]
    [Requirement("FR-IMP-367")]
    public void HiddenContent_IsLeftOut(string html, string expected)
    {
        Assert.AreEqual(expected, HtmlDeck.Texts(html));
    }

    [TestMethod]
    [DataRow("<p>He said <q>a <q>b</q></q></p>", "He said \u201Ca \u2018b\u2019\u201D")]
    public void Quotations_GetTheirMarks(string html, string expected)
    {
        Assert.AreEqual(expected, HtmlDeck.Texts(html));
    }

    [TestMethod]
    [DataRow("<!--StartFragment--><i>b</i> c<!--EndFragment-->", "b c")]
    [DataRow("<p>a <!--StartFragment-->b<!--EndFragment--> c</p><p>d</p>", "b")]
    [Requirement("FR-IMP-349")]
    public void AFragment_IsImportedAlone(string html, string expected)
    {
        Assert.AreEqual(expected, HtmlDeck.Texts(html));
    }

    // The whole way from the text of the clipboard: the header and its offsets, the cut inside a run, and the styles of the elements around the fragment.
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    [Requirement("FR-IMP-349")]
    public void ACopiedPart_HasTheStylesOfTheElementsAroundIt(bool offsets)
    {
        const string Before = "<html><head><style>p { color: #ff0000 }</style></head><body style=\"font-size: 20pt\"><div style=\"font-weight: bold\"><p>before ";
        const string Inside = "<i>gr\u00F6\u00DFer</i> text";
        const string After = " after</p></div><p>next</p></body></html>";
        string start = offsets ? string.Empty : "<!--StartFragment-->";
        string end = offsets ? string.Empty : "<!--EndFragment-->";
        string html = Before + start + Inside + end + After;
        if (offsets)
        {
            int header = Header(0, 0, 0, 0).Length;
            int first = header + System.Text.Encoding.UTF8.GetByteCount(Before);
            html = Header(header, header + System.Text.Encoding.UTF8.GetByteCount(html), first, first + System.Text.Encoding.UTF8.GetByteCount(Inside)) + html;
        }

        using var deck = new HtmlDeck();
        IReadOnlyList<Paragraph> copied = deck.Import(html);
        Assert.AreEqual("gr\u00F6\u00DFer text", HtmlDeck.Texts(copied));

        // The same runs in a page of their own that has the styles on them.
        using var other = new HtmlDeck();
        IReadOnlyList<Paragraph> whole = other.Import("<p style=\"color: #ff0000; font-size: 20pt; font-weight: bold\">" + Inside + "</p>");
        string Describe(IReadOnlyList<Paragraph> paragraphs)
        {
            return string.Join('|', paragraphs.Single().Runs.Select(static run => run.Text + HtmlDeck.Describe(run.Properties)));
        }

        Assert.AreEqual(Describe(whole), Describe(copied));

        static string Header(int page, int pageEnd, int fragment, int fragmentEnd)
        {
            return string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Version:0.9\r\nStartHTML:{page:D10}\r\nEndHTML:{pageEnd:D10}\r\nStartFragment:{fragment:D10}\r\nEndFragment:{fragmentEnd:D10}\r\nSourceURL:https://example.org/\r\n");
        }
    }

    [TestMethod]
    [Requirement("FR-IMP-350")]
    [Requirement("TR-IMP-016")]
    public void DeepNesting_KeepsTheText()
    {
        using var deck = new HtmlDeck();
        string html = string.Concat(Enumerable.Repeat("<div>", 100_000)) + "a" + string.Concat(Enumerable.Repeat("</div>", 100_000)) + "b";
        Assert.AreEqual("a|b", HtmlDeck.Texts(deck.Import(html)));
        deck.Sink.AssertCount("PS3137", 1);
    }

    [TestMethod]
    [Requirement("TR-IMP-016")]
    public void TooManyParagraphs_FailAndChangeNothing()
    {
        using var deck = new HtmlDeck();
        long version = deck.Presentation.Version;
        var options = new HtmlImportOptions { Limits = new HtmlImportLimits { MaxParagraphs = 10 } };
        Assert.HasCount(10, deck.Import(string.Concat(Enumerable.Repeat("<p>a", 10)), options));
        long after = deck.Presentation.Version;
        Assert.AreNotEqual(version, after);
        ResourceLimitExceededException error = Assert.ThrowsExactly<ResourceLimitExceededException>(() => deck.Import(string.Concat(Enumerable.Repeat("<p>a", 11)), options));
        Assert.AreEqual("HtmlImportLimits.MaxParagraphs", error.LimitId.Name);
        Assert.AreEqual(after, deck.Presentation.Version);
        Assert.HasCount(10, deck.Body.Paragraphs);
    }

    [TestMethod]
    [Requirement("TR-IMP-016")]
    public void TooManyCharacters_Fail()
    {
        using var deck = new HtmlDeck();
        var options = new HtmlImportOptions { Limits = new HtmlImportLimits { MaxInputChars = 100 } };
        Assert.AreEqual("a", HtmlDeck.Texts(deck.Import("a", options)));
        Assert.ThrowsExactly<ResourceLimitExceededException>(() => deck.Import(new string('a', 101), options));
        Assert.HasCount(1, deck.Body.Paragraphs);
    }
}
