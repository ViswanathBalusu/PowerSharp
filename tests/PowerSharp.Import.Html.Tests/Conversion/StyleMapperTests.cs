// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.Testing;

namespace PowerSharp.Import.Html.Tests.Conversion;

/// <summary>Tests of the properties of runs and paragraphs (T31.25.02, spec 31 section 5.2). The text box of the tests has 18 pt text.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class StyleMapperTests
{
    [TestMethod]
    [DataRow("<b>a</b>", "a{b}")]
    [DataRow("<strong>a</strong>", "a{b}")]
    [DataRow("<span style=\"font-weight:600\">a</span>", "a{b}")]
    [DataRow("<span style=\"font-weight:bolder\">a</span>", "a{b}")]
    [DataRow("<b>a<span style=\"font-weight:normal\">b</span></b>", "a{b}b{b=0}")]
    [DataRow("<b>a<span style=\"font-weight:500\">b</span></b>", "a{b}b{b=0}")]
    [Requirement("SR-IMP-060")]
    public void Weight(string html, string expected)
    {
        Assert.AreEqual(expected, HtmlDeck.Runs(html));
    }

    [TestMethod]
    [DataRow("<i>a</i><em>b</em><cite>c</cite><var>d</var><dfn>e</dfn>", "abcde{i}")]
    [DataRow("<span style=\"font-style:oblique\">a</span>", "a{i}")]
    [DataRow("<i>a<span style=\"font-style:normal\">b</span></i>", "a{i}b{i=0}")]
    [Requirement("SR-IMP-061")]
    public void Italic(string html, string expected)
    {
        Assert.AreEqual(expected, HtmlDeck.Runs(html));
    }

    [TestMethod]
    [DataRow("<u>a</u><ins>b</ins>", "ab{u=Single}")]
    [DataRow("<span style=\"text-decoration:underline double\">a</span>", "a{u=Double}")]
    [DataRow("<span style=\"text-decoration:underline dotted\">a</span>", "a{u=Dotted}")]
    [DataRow("<span style=\"text-decoration:underline dashed\">a</span>", "a{u=Dash}")]
    [DataRow("<span style=\"text-decoration:underline wavy\">a</span>", "a{u=Wavy}")]
    [DataRow("<span style=\"text-decoration:underline 2px\">a</span>", "a{u=Heavy}")]
    [DataRow("<span style=\"text-decoration:none\">a</span>", "a{u=None}")]
    [Requirement("SR-IMP-062")]
    public void Underline(string html, string expected)
    {
        Assert.AreEqual(expected, HtmlDeck.Runs(html));
    }

    [TestMethod]
    [DataRow("<s>a</s><strike>b</strike><del>c</del>", "abc{strike=Single}")]
    [DataRow("<span style=\"text-decoration:line-through double\">a</span>", "a{strike=Double}")]
    [Requirement("SR-IMP-063")]
    public void Strike(string html, string expected)
    {
        Assert.AreEqual(expected, HtmlDeck.Runs(html));
    }

    [TestMethod]
    [DataRow("<sup>a</sup>", "a{base=30}")]
    [DataRow("<sub>a</sub>", "a{base=-25}")]
    [DataRow("<span style=\"vertical-align:super\">a</span>", "a{base=30}")]
    [DataRow("<span style=\"vertical-align:9pt\">a</span>", "a{base=50}")]
    [DataRow("<span style=\"vertical-align:-900pt\">a</span>", "a{base=-100}")]
    [DataRow("<span style=\"vertical-align:baseline\">a</span>", "a{base=0}")]
    [Requirement("SR-IMP-064")]
    public void Baseline(string html, string expected)
    {
        Assert.AreEqual(expected, HtmlDeck.Runs(html));
    }

    [TestMethod]
    [DataRow("<span style=\"font-size:20pt\">a</span>", "a{sz=20}")]
    [DataRow("<span style=\"font-size:50%\">a</span>", "a{sz=9}")]
    [DataRow("<span style=\"font-size:1.234em\">a</span>", "a{sz=22.2}")]
    [DataRow("<span style=\"font-size:0.1pt\">a</span>", "a{sz=1}")]
    [DataRow("<span style=\"font-size:9999pt\">a</span>", "a{sz=4000}")]
    [DataRow("<small>a</small>", "a{sz=15}")]
    [DataRow("<big>a</big>", "a{sz=21.6}")]
    [Requirement("SR-IMP-065")]
    [Requirement("SR-IMP-080")]
    public void Size(string html, string expected)
    {
        Assert.AreEqual(expected, HtmlDeck.Runs(html));
    }

    [TestMethod]
    [DataRow("Verdana, sans-serif", "a", "a{latin=Verdana}")]
    [DataRow("sans-serif", "a", "a{latin=+mn-lt}")]
    [DataRow("system-ui", "a", "a{latin=+mn-lt}")]
    [DataRow("serif", "a", "a{latin=Times New Roman}")]
    [DataRow("monospace", "a", "a{latin=Courier New}")]
    [DataRow("cursive", "a", "a{latin=Comic Sans MS}")]
    [DataRow("fantasy", "a", "a{latin=Impact}")]
    [DataRow("sans-serif, Verdana", "a", "a{latin=Verdana}", DisplayName = "the first one that is not generic")]
    [DataRow("Verdana", "\u4E2D", "\u4E2D{latin=Verdana ea=Verdana}")]
    [DataRow("Verdana", "\u0634", "\u0634{latin=Verdana cs=Verdana}")]
    [Requirement("SR-IMP-066")]
    public void Font(string families, string text, string expected)
    {
        Assert.AreEqual(expected, HtmlDeck.Runs("<span style=\"font-family:" + families + "\">" + text + "</span>"));
    }

    [TestMethod]
    [Requirement("SR-IMP-066")]
    public void Font_IsTheChoiceOfTheCaller()
    {
        IReadOnlyList<string>? asked = null;
        var options = new HtmlImportOptions
        {
            ChooseFontFamily = families =>
            {
                asked = families;
                return "Georgia";
            },
        };
        Assert.AreEqual("a{latin=Georgia}", HtmlDeck.Runs("<span style=\"font-family:'My Font', serif\">a</span>", options));
        Assert.IsTrue(asked!.SequenceEqual(["My Font", "serif"]), string.Join(',', asked!));
        Assert.AreEqual("a{latin=My Font}", HtmlDeck.Runs("<span style=\"font-family:'My Font', serif\">a</span>", new HtmlImportOptions { ChooseFontFamily = static _ => null }));
    }

    [TestMethod]
    [DataRow("color:#123456", "a{fill=#123456}")]
    [DataRow("color:rgb(255 0 0 / 50%)", "a{fill=#FF0000 alpha 50%}")]
    [DataRow("color:transparent", "a{fill=#000000 alpha 0%}")]
    [Requirement("SR-IMP-067")]
    public void Color(string style, string expected)
    {
        Assert.AreEqual(expected, HtmlDeck.Runs("<span style=\"" + style + "\">a</span>"));
    }

    [TestMethod]
    [Requirement("SR-IMP-068")]
    [Requirement("SR-IMP-080")]
    public void Background()
    {
        Assert.AreEqual("a{hl=#00FF00}", HtmlDeck.Runs("<span style=\"background-color:#0f0\">a</span>"));
        Assert.AreEqual("a{fill=#000000 hl=#FFFF00}", HtmlDeck.Runs("<mark>a</mark>"));
        Assert.AreEqual("a", HtmlDeck.Runs("<p style=\"background-color:#0f0\">a</p>"));
        Assert.AreEqual("PS3131(background-color)", HtmlDeck.Codes("<p style=\"background-color:#0f0\">a</p><p style=\"background-color:red\">b</p>"));
    }

    [TestMethod]
    [DataRow("letter-spacing:2pt", "Ab c{spc=2}")]
    [DataRow("letter-spacing:normal", "Ab c{spc=0}")]
    [DataRow("text-transform:uppercase", "Ab c{cap=All}")]
    [DataRow("font-variant:small-caps", "Ab c{cap=Small}")]
    [DataRow("font-variant-caps:all-small-caps", "Ab c{cap=Small}")]
    [DataRow("text-transform:lowercase", "ab c{cap=None}")]
    [DataRow("text-transform:capitalize", "Ab C{cap=None}")]
    [Requirement("SR-IMP-069")]
    [Requirement("SR-IMP-070")]
    public void SpacingAndCase(string style, string expected)
    {
        Assert.AreEqual(expected, HtmlDeck.Runs("<span style=\"" + style + "\">Ab c</span>"));
    }

    [TestMethod]
    [DataRow("text-align:left", "a{algn=Left}")]
    [DataRow("text-align:start", "a{algn=Left}")]
    [DataRow("text-align:end", "a{algn=Right}")]
    [DataRow("text-align:center", "a{algn=Center}")]
    [DataRow("text-align:justify", "a{algn=Justify}")]
    [DataRow("direction:rtl;text-align:start", "a{algn=Right rtl}")]
    [DataRow("direction:rtl;text-align:end", "a{algn=Left rtl}")]
    [Requirement("SR-IMP-071")]
    [Requirement("SR-IMP-075")]
    public void Alignment(string style, string expected)
    {
        Assert.AreEqual(expected, HtmlDeck.Paragraphs("<p style=\"" + style + "\">a</p>"));
    }

    [TestMethod]
    [DataRow("line-height:1.8", "a{line=150%}")]
    [DataRow("line-height:120%", "a{line=100%}")]
    [DataRow("line-height:20pt", "a{line=20}")]
    [DataRow("line-height:normal", "a")]
    [DataRow("margin:6pt 0", "a{marL=0 before=6 after=6}")]
    [DataRow("margin-top:4pt;padding-top:3pt", "a{before=7}")]
    [DataRow("margin-left:20px", "a{marL=190500}")]
    [DataRow("margin-left:10pt;padding-left:10pt", "a{marL=254000}")]
    [DataRow("text-indent:-10pt", "a{indent=-127000}")]
    [Requirement("SR-IMP-072")]
    [Requirement("SR-IMP-073")]
    [Requirement("SR-IMP-074")]
    public void SpacingOfParagraphs(string style, string expected)
    {
        Assert.AreEqual(expected, HtmlDeck.Paragraphs("<p style=\"" + style + "\">a</p>"));
    }

    [TestMethod]
    [DataRow("<p style=\"margin-bottom:6pt\">a</p><p style=\"margin-top:10pt\">b</p>", "a{after=0}|b{before=10}")]
    [DataRow("<p style=\"margin-bottom:10pt\">a</p><p style=\"margin-top:6pt\">b</p>", "a{after=10}|b{before=0}")]
    [DataRow("<div style=\"margin-top:12pt\"><p style=\"margin-top:5pt\">a</p></div>", "a{before=12}", DisplayName = "the margin of the first child")]
    [DataRow("<div style=\"margin-left:10pt\"><div style=\"margin-left:10pt\">a</div>b</div>", "a{marL=254000}|b{marL=127000}")]
    [Requirement("SR-IMP-073")]
    public void Margins_CollapseAndAddUp(string html, string expected)
    {
        Assert.AreEqual(expected, HtmlDeck.Paragraphs(html));
    }

    [TestMethod]
    [Requirement("SR-IMP-077")]
    public void Headings()
    {
        Assert.AreEqual("a{b sz=36}|b{b sz=27}|c{b sz=21.1}|d{b sz=18}|e{b sz=14.9}|f{b sz=12.1}", HtmlDeck.Runs("<h1>a</h1><h2>b</h2><h3>c</h3><h4>d</h4><h5>e</h5><h6>f</h6>"));
        Assert.AreEqual("a{before=24.12 after=24.12}", HtmlDeck.Paragraphs("<h1>a</h1>"));
        Assert.AreEqual("a{before=28.1 after=28.1}", HtmlDeck.Paragraphs("<h6>a</h6>"));
    }

    [TestMethod]
    [Requirement("SR-IMP-079")]
    public void Quotes_AreIndented()
    {
        Assert.AreEqual("a{marL=381000}|b{marL=762000}|c{marL=381000}", HtmlDeck.Paragraphs("<blockquote>a<blockquote>b</blockquote></blockquote><dl><dd>c</dl>").Replace(" before=0", string.Empty, StringComparison.Ordinal).Replace(" after=0", string.Empty, StringComparison.Ordinal));
    }

    [TestMethod]
    [Requirement("FR-IMP-369")]
    public void WithoutInheritance_EverythingIsWritten()
    {
        var options = new HtmlImportOptions { InheritTargetFormatting = false };
        Assert.AreEqual("a", HtmlDeck.Runs("<p>a</p>"));
        Assert.AreEqual("a", HtmlDeck.Paragraphs("<p>a</p>"));
        string run = HtmlDeck.Runs("<p>a</p>", options);
        foreach (string part in new[] { "b=0", "i=0", "u=None", "sz=18", "spc=0", "cap=None", "latin=", "fill=#000000" })
        {
            Assert.Contains(part, run);
        }

        string paragraph = HtmlDeck.Paragraphs("<p>a</p>", options);
        foreach (string part in new[] { "bu=none", "algn=Left", "rtl=0", "marL=0", "indent=0", "before=18", "after=18" })
        {
            Assert.Contains(part, paragraph);
        }
    }

    [TestMethod]
    [Requirement("FR-IMP-370")]
    public void RelativeSizes_StartFromTheTarget()
    {
        using var deck = new HtmlDeck();
        deck.Body.Paragraphs[0].AppendRun("x");
        deck.Body.Paragraphs[0].Properties.DefaultRunProperties.Size = Length.FromPoints(40);
        string found = string.Join('|', deck.Import("<span style=\"font-size:50%\">a</span>").Select(static paragraph => HtmlDeck.Describe(paragraph.Runs.First().Properties)));
        Assert.AreEqual("{sz=" + HtmlDeck.Number(deck.Body.Paragraphs[0].GetEffective().DefaultRun.Size.ToPoints() / 2) + "}", found);
        Assert.AreEqual("a{sz=5}", HtmlDeck.Runs("<span style=\"font-size:50%\">a</span>", new HtmlImportOptions { BaseFontSize = Length.FromPoints(10) }));
    }

    [TestMethod]
    public void StyleElements_ApplyUnlessTurnedOff()
    {
        const string Html = "<style>.x { color: #ff0000 }</style><p class=x>a";
        Assert.AreEqual("a{fill=#FF0000}", HtmlDeck.Runs(Html));
        Assert.AreEqual("a", HtmlDeck.Runs(Html, new HtmlImportOptions { ApplyStyleElements = false }));
    }

    [TestMethod]
    [Requirement("TR-IMP-016")]
    public void TooMuchStyle_IsCutAndReported()
    {
        using var deck = new HtmlDeck();
        string sheet = "p{color:#ff0000}" + string.Concat(Enumerable.Repeat("i{color:#00ff00}", 100));
        IReadOnlyList<PowerSharp.RichText.Paragraph> made = deck.Import("<style>" + sheet + "</style><p>a", new HtmlImportOptions { Limits = new HtmlImportLimits { MaxStyleBytes = 40 } });
        Assert.AreEqual("{fill=#FF0000}", HtmlDeck.Describe(made[0].Runs.First().Properties));
        deck.Sink.AssertCount("PS3131", 1);
    }
}
