// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;

namespace PowerSharp.Import.Html.Tests.Conversion;

/// <summary>Tests of lists, links, languages and directions (T31.25.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ListAndLinkTests
{
    private const string Hanging = " marL=381000 indent=-342900";

    [TestMethod]
    [DataRow("<ul><li>a</ul>", "a{lvl=0 bu=\u2022" + Hanging + "}")]
    [DataRow("<ul type=circle><li>a</ul>", "a{lvl=0 bu=o" + Hanging + "}")]
    [DataRow("<ul style=\"list-style-type:square\"><li>a</ul>", "a{lvl=0 bu=\u25AA" + Hanging + "}")]
    [DataRow("<menu><li>a</menu>", "a{lvl=0 bu=\u2022" + Hanging + "}")]
    [DataRow("<ul style=\"list-style-type:none\"><li>a</ul>", "a{lvl=0 bu=none" + Hanging + "}")]
    [DataRow("<ul><li>a<ul><li>b<ul><li>c</ul></ul></ul>", "a{lvl=0 bu=\u2022 marL=381000 indent=-342900}|b{lvl=1 bu=o marL=762000 indent=-342900}|c{lvl=2 bu=\u25AA marL=1143000 indent=-342900}")]
    [Requirement("FR-IMP-363")]
    [Requirement("SR-IMP-076")]
    public void Bullets(string html, string expected)
    {
        Assert.AreEqual(expected, HtmlDeck.Paragraphs(html));
    }

    [TestMethod]
    [DataRow("<ol><li>a<li>b</ol>", "ArabicPeriod:1 ArabicPeriod:1")]
    [DataRow("<ol type=a><li>a</ol>", "AlphaLcPeriod:1")]
    [DataRow("<ol type=A><li>a</ol>", "AlphaUcPeriod:1")]
    [DataRow("<ol type=i><li>a</ol>", "RomanLcPeriod:1")]
    [DataRow("<ol type=I><li>a</ol>", "RomanUcPeriod:1")]
    [DataRow("<ol style=\"list-style-type:lower-roman\"><li>a</ol>", "RomanLcPeriod:1")]
    [DataRow("<ol start=5><li>a<li>b</ol>", "ArabicPeriod:5 ArabicPeriod:5")]
    [DataRow("<ol><li>a<li value=7>b<li>c</ol>", "ArabicPeriod:1 ArabicPeriod:7 ArabicPeriod:7", DisplayName = "a restart at an item")]
    [DataRow("<ol><li>a<ol><li>b</ol><li>c</ol>", "ArabicPeriod:1 ArabicPeriod:1 ArabicPeriod:1", DisplayName = "a list inside does not interrupt")]
    [DataRow("<ol><li>a</ol><p>x</p><ol start=2><li>b</ol>", "ArabicPeriod:1 ArabicPeriod:2")]
    [DataRow("<ol><li>a<p>x</p><li>b</ol>", "ArabicPeriod:1 ArabicPeriod:2", DisplayName = "a second paragraph in an item interrupts the numbers of a presentation")]
    [Requirement("FR-IMP-363")]
    [Requirement("SR-IMP-076")]
    public void Numbers(string html, string expected)
    {
        using var deck = new HtmlDeck();
        Assert.AreEqual(expected, string.Join(' ', deck.Import(html).Select(static paragraph => paragraph.Properties.Bullet).OfType<PowerSharp.RichText.Bullet.AutoNumber>().Select(static number => number.Scheme + ":" + number.StartAt)));
        deck.Sink.AssertNone();
    }

    [TestMethod]
    [DataRow("<ol reversed><li>a</ol>", "PS3131(reversed)")]
    [DataRow("<ol style=\"list-style-type:hebrew\"><li>a</ol>", "PS3131(list-style-type)")]
    [Requirement("FR-IMP-363")]
    [Requirement("SR-IMP-076")]
    public void WhatAPresentationCannotCount_IsReported(string html, string expected)
    {
        Assert.AreEqual(expected, HtmlDeck.Codes(html));
        Assert.Contains("bu=ArabicPeriod:1", HtmlDeck.Paragraphs(html));
    }

    [TestMethod]
    [Requirement("FR-IMP-363")]
    public void DeepLists_StayAtTheLastLevel()
    {
        string html = string.Concat(Enumerable.Repeat("<ul><li>a", 12));
        string[] levels = [.. HtmlDeck.Paragraphs(html).Split('|').Select(static paragraph => paragraph.Split(' ')[0][^1..])];
        Assert.AreEqual("0 1 2 3 4 5 6 7 8 8 8 8", string.Join(' ', levels));
    }

    [TestMethod]
    [Requirement("FR-IMP-363")]
    public void SecondParagraphs_HaveNoMarker()
    {
        Assert.AreEqual("a{lvl=0 bu=\u2022" + Hanging + "}|b{lvl=0 bu=none marL=381000 indent=0}", HtmlDeck.Paragraphs("<ul><li><p>a</p><p>b</p></ul>"));
    }

    [TestMethod]
    [DataRow("<a href=\"https://example.org/x\" title=\"T\">a</a>", null, "a{link=https://example.org/x'T'}")]
    [DataRow("<a href=\" \u0001https://exa\nmple.org/a\tb \">a</a>", null, "a{link=https://example.org/ab}", DisplayName = "the preprocessing of WHATWG URL")]
    [DataRow("<a href=\"../c?d#e\">a</a>", "https://example.org/x/y/z", "a{link=https://example.org/x/c?d#e}")]
    [DataRow("<a href=\"\\c\\d\">a</a>", "https://example.org/x/", "a{link=https://example.org/c/d}")]
    [DataRow("<base href=\"https://example.org/b/\"><a href=\"c\">a</a>", null, "a{link=https://example.org/b/c}")]
    [DataRow("<base href=\"https://example.org/b/\"><a href=\"c\">a</a>", "https://example.com/", "a{link=https://example.com/c}")]
    [DataRow("<a href=\"mailto:a@example.org\">a</a>", null, "a{link=mailto:a@example.org}")]
    [DataRow("<a href=\"#x\">a</a>", "https://example.org/", "a", DisplayName = "a fragment alone")]
    [DataRow("<a name=x>a</a>", null, "a")]
    [DataRow("<a href=\"https://example.org/\">a<b>b</b></a>", null, "a{link=https://example.org/}b{b link=https://example.org/}")]
    [Requirement("FR-IMP-365")]
    [Requirement("FR-IMP-402")]
    [Requirement("SR-IMP-078")]
    public void Links(string html, string? baseUri, string expected)
    {
        Assert.AreEqual(expected, HtmlDeck.Runs(html, new HtmlImportOptions { BaseUri = baseUri is null ? null : new Uri(baseUri) }));
    }

    [TestMethod]
    [DataRow("javascript:alert(1)")]
    [DataRow(" JaVa\nScript:alert(1)")]
    [DataRow("data:text/html,a")]
    [DataRow("file:///etc/passwd")]
    [DataRow("vbscript:x")]
    [DataRow("ftp://example.org/")]
    [DataRow("c")]
    [Requirement("FR-IMP-365")]
    public void RefusedAddresses_LeaveTheText(string address)
    {
        using var deck = new HtmlDeck();
        Assert.AreEqual(string.Empty, HtmlDeck.Describe(deck.Import("<a href=\"" + address + "\">a</a>")[0].Runs.First().Properties));
        deck.Sink.AssertCodes("PS3134");
    }

    [TestMethod]
    [Requirement("FR-IMP-365")]
    public void Schemes_AreThoseOfTheOptions()
    {
        var options = new HtmlImportOptions { AllowedUrlSchemes = ["ftp", "javascript"] };
        Assert.AreEqual("a{link=ftp://example.org/}", HtmlDeck.Runs("<a href=\"ftp://example.org/\">a</a>", options));
        Assert.AreEqual("a", HtmlDeck.Runs("<a href=\"https://example.org/\">a</a>", options));
        Assert.AreEqual("a", HtmlDeck.Runs("<a href=\"javascript:a()\">a</a>", options));
    }

    [TestMethod]
    [DataRow("<p lang=de>a <span lang=fr-CA>b</span></p>", "a {lang=de}b{lang=fr-CA}")]
    [DataRow("<p xml:lang=de>a</p>", "a{lang=de}")]
    [DataRow("<p lang=de>a<span lang=\"no such\">b</span></p>", "a{lang=de}b")]
    [Requirement("FR-IMP-366")]
    [Requirement("SR-IMP-075")]
    public void Languages(string html, string expected)
    {
        Assert.AreEqual(expected, HtmlDeck.Runs(html));
    }

    [TestMethod]
    [DataRow("<p dir=rtl>a</p>", "a{rtl}")]
    [DataRow("<div dir=rtl><p>a<p dir=ltr>b</div>", "a{rtl}|b{rtl=0}")]
    [DataRow("<p><bdo dir=rtl>a</bdo></p>", "a{rtl}")]
    [DataRow("<p>x <bdo dir=rtl>a</bdo></p>", "x a")]
    [Requirement("FR-IMP-366")]
    public void Directions(string html, string expected)
    {
        Assert.AreEqual(expected, HtmlDeck.Paragraphs(html));
    }

    [TestMethod]
    [Requirement("FR-IMP-366")]
    public void AnOverrideOfAPart_IsReported()
    {
        Assert.AreEqual("PS3130(bdo)", HtmlDeck.Codes("<p>x <bdo dir=rtl>a</bdo></p><p>y <bdo dir=rtl>a</bdo></p>"));
    }
}
