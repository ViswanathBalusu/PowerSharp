// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;
using PowerSharp.Testing;
using static PowerSharp.Tests.RichText.EditFixture;

namespace PowerSharp.Tests.RichText.Markdown;

/// <summary>T11.12.02: mapping Markdown to text (spec 11 section 6.6.5, FR-TXT-251).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-251")]
public sealed class MarkdownTextMapperTests
{
    private const string Bullet = "<a:pPr><a:buChar char=\"\u2022\"/></a:pPr>";

    [TestMethod]
    [DataRow("**a** b", "<a:r><a:rPr b=\"1\"/><a:t>a</a:t></a:r><a:r><a:t> b</a:t></a:r>")]
    [DataRow("_a_", "<a:r><a:rPr i=\"1\"/><a:t>a</a:t></a:r>")]
    [DataRow("~~a~~", "<a:r><a:rPr strike=\"sngStrike\"/><a:t>a</a:t></a:r>")]
    [DataRow("`a`", "<a:r><a:rPr><a:latin typeface=\"Consolas\"/><a:cs typeface=\"Consolas\"/></a:rPr><a:t>a</a:t></a:r>")]
    [DataRow("a\\\nb", "<a:r><a:t>a</a:t></a:r><a:br/><a:r><a:t>b</a:t></a:r>")]
    [DataRow("\\*a&amp;", "<a:r><a:t>*a&amp;</a:t></a:r>")]
    public void Inlines_MapToRunProperties(string markdown, string content)
    {
        TextBody body = Read(P(R("old")));

        body.SetMarkdown(markdown);

        Assert.AreEqual(P(content), Write(body));
    }

    [TestMethod]
    public void Paragraphs_TakeTheTemplateAtTheirPlace_WithoutItsEmphasis()
    {
        TextBody body = Read(P("<a:pPr algn=\"ctr\"/>", R("old", "sz=\"2000\" b=\"1\""), "<a:endParaRPr sz=\"1800\"/>"));

        body.SetMarkdown("one\n\ntwo");

        string expected = P("<a:pPr algn=\"ctr\"/>", R("one", "sz=\"2000\""), "<a:endParaRPr sz=\"1800\"/>")
            + P("<a:pPr algn=\"ctr\"/>", R("two", "sz=\"2000\""), "<a:endParaRPr sz=\"1800\"/>");
        Assert.AreEqual(expected, Write(body));
    }

    [TestMethod]
    public void NestedLists_MapToLevelsAndBullets()
    {
        TextBody body = Read(P(R("old")));

        body.SetMarkdown("- a\n  - b\n\n    more\n3. c\n4. d");

        Assert.AreEqual(
            P(Bullet, R("a"))
            + P("<a:pPr lvl=\"1\"><a:buChar char=\"\u2022\"/></a:pPr>", R("b"))
            + P("<a:pPr lvl=\"1\"><a:buNone/></a:pPr>", R("more"))
            + P("<a:pPr><a:buAutoNum type=\"arabicPeriod\" startAt=\"3\"/></a:pPr>", R("c"))
            + P("<a:pPr><a:buAutoNum type=\"arabicPeriod\" startAt=\"3\"/></a:pPr>", R("d")),
            Write(body));
    }

    [TestMethod]
    public void AListItem_KeepsTheBulletOfItsTemplate()
    {
        TextBody body = Read(P("<a:pPr><a:buChar char=\"-\"/></a:pPr>", R("old")));

        body.SetMarkdown("- a");

        Assert.AreEqual(P("<a:pPr><a:buChar char=\"-\"/></a:pPr>", R("a")), Write(body));
    }

    [TestMethod]
    public void Links_BecomeClickHyperlinksWithATooltip_AndAreSaved_AsOneChange()
    {
        using Presentation deck = LoadDeck(P(R("old")));
        long version = deck.Version;

        BodyOf(deck).SetMarkdown("[site](https://example.com/a \"tip\") and [no](javascript:x)");

        Assert.AreEqual(version + 1, deck.Version);
        Assert.AreEqual("site and no", AgentText.GetText(BodyOf(deck)));
        using Presentation saved = SaveAndLoad(deck);
        IReadOnlyList<HyperlinkRange> links = BodyOf(saved).Paragraphs[0].GetHyperlinkRanges();
        Assert.AreEqual(Hyperlink.ToUrl("https://example.com/a") with { Tooltip = "tip" }, links.Single().Click);
        Assert.AreEqual("site", links.Single().Text);
    }

    [TestMethod]
    public void AnUnsupportedConstruct_StaysAsText_WithPs1112()
    {
        using Presentation deck = LoadDeck(P(R("old")));
        CollectingDiagnosticsSink sink = new();
        deck.EditDiagnostics = new DiagnosticsReporter(sink);

        BodyOf(deck).SetMarkdown("# Title");

        Assert.AreEqual("# Title", AgentText.GetText(BodyOf(deck)));
        Assert.AreEqual("PS1112", sink.Diagnostics.Single().Code.ToString());
    }

    [TestMethod]
    public void TheCodeFontIsAnOption_AndEmptyTextLeavesOneParagraph()
    {
        TextBody body = Read(P(R("old")));

        body.SetMarkdown("`a`", new MarkdownTextOptions { CodeFont = "Courier New" });
        Assert.AreEqual("Courier New", ((Run)body.Paragraphs[0].Items[0]).Properties.Latin!.Typeface);

        body.SetMarkdown(string.Empty);
        Assert.AreEqual(P(), Write(body));
        _ = Assert.ThrowsExactly<ArgumentException>(() => body.SetMarkdown("a", new MarkdownTextOptions { CodeFont = " " }));
    }
}
