// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Formats;
using PowerSharp.Import.Html.Diagnostics;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Import.Html.Tests.Css;

/// <summary>
/// Tests of <see cref="Cascade"/>, <see cref="UserAgentStyles"/>, <see cref="PresentationalHints"/>, the selectors and the media queries (T31.24.07, FR-IMP-352,
/// FR-IMP-354, FR-IMP-358). The expected values were worked out by hand from the specifications: the sizes of the headings from the em factors of the HTML Living
/// Standard rendering section (SR-IMP-077) and a base size of 12 pt, 1 px = 0.75 pt, the precedence from the cascade order of CSS Cascading and Inheritance
/// Level 4 section 6 (origin and importance, then specificity of Selectors Level 4 section 17, then order), and the inheritance from FR-IMP-354.
/// </summary>
/// <remarks>
/// Every test uses a base font size of 12 pt, so 16 px is 12 pt, unless it says otherwise. Colors are written as hexadecimal triples.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-352")]
[Requirement("FR-IMP-354")]
[Requirement("FR-IMP-358")]
public sealed class CascadeTests
{
    private const double Delta = 1e-9;

    private sealed record Run(HtmlDocument Document, Cascade Cascade, ComputedStyleMap Styles, ImportDiagnosticAggregator Aggregator)
    {
        public ComputedStyle Style(string id)
        {
            return Styles.GetStyle(Find(id));
        }

        public HtmlNode Find(string id)
        {
            return Document.Root.Descendants().First(node => node.Kind == HtmlNodeKind.Element && node.GetAttribute("id") == id);
        }

        public int Ignored => Aggregator.GetCount(DiagnosticDescriptors.HtmlCssIgnored.Code);

        public int Invalid => Aggregator.GetCount(DiagnosticDescriptors.HtmlCssValueInvalid.Code);
    }

    private static Run Compute(string html, CascadeOptions? options = null, HtmlImportLimits? limits = null)
    {
        limits ??= HtmlImportLimits.Default;
        var reporter = new DiagnosticsReporter(new CollectingDiagnosticsSink());
        var aggregator = new ImportDiagnosticAggregator(reporter, "html");
        var guard = new LimitGuard(reporter, CancellationToken.None) { Aggregator = aggregator };
        HtmlDocument document = HtmlTreeBuilder.Build(html, limits, guard, aggregator);
        var cascade = Cascade.Create(document.Root, limits, guard, aggregator, options ?? new CascadeOptions { BaseFontSizePoints = 12 });
        return new Run(document, cascade, cascade.ComputeAll(document.Root), aggregator);
    }

    private static string Hex(CssColor color)
    {
        return color.Rgb.R.ToString("x2", CultureInfo.InvariantCulture) + color.Rgb.G.ToString("x2", CultureInfo.InvariantCulture) + color.Rgb.B.ToString("x2", CultureInfo.InvariantCulture);
    }

    private static string ColorOf(string html, string id)
    {
        return Hex(Compute(html).Style(id).Color);
    }

    private static string Families(ComputedStyle style)
    {
        return string.Join(",", style.FontFamily.Select(family => family.IsGeneric ? "<" + family.Name + ">" : family.Name));
    }

    // ------------------------------------------------------------------ the UA style sheet (FR-IMP-358)

    [TestMethod]
    public void UserAgent_Headings_HaveSizesWeightsAndMargins()
    {
        Run run = Compute("<h1 id=a>x</h1><h2 id=b>x</h2><h3 id=c>x</h3><h4 id=d>x</h4><h5 id=e>x</h5><h6 id=f>x</h6>");

        // Font sizes: 2, 1.5, 1.17, 1, 0.83 and 0.67 em of 12 pt. Margins: 0.67, 0.83, 1, 1.33, 1.67 and 2.33 em of the heading's own size.
        double[] sizes = [24.0, 18.0, 14.04, 12.0, 9.96, 8.04];
        double[] margins = [16.08, 14.94, 14.04, 15.96, 16.6332, 18.7332];
        for (int i = 0; i < 6; i++)
        {
            ComputedStyle style = run.Style(((char)('a' + i)).ToString());
            Assert.AreEqual(sizes[i], style.FontSizePoints, Delta, "size of h" + (i + 1));
            Assert.AreEqual(700, style.FontWeight);
            Assert.AreEqual(margins[i], style.MarginPoints(BoxSide.Top), Delta, "margin of h" + (i + 1));
            Assert.AreEqual(margins[i], style.MarginPoints(BoxSide.Bottom), Delta);
            Assert.AreEqual(DisplayKind.Block, style.Display);
            Assert.IsTrue(style.IsDeclared(CssProperty.FontSize));
            Assert.IsTrue(style.IsDeclared(CssProperty.FontWeight));
            Assert.IsTrue(style.IsDeclared(CssProperty.MarginTop));
            Assert.IsFalse(style.IsDeclared(CssProperty.Display));
        }
    }

    [TestMethod]
    public void UserAgent_InlineSemantics_SetWeightStyleDecorationAndSize()
    {
        Run run = Compute(
            "<p><b id=b>x</b><strong id=strong>x</strong><b><b id=bb>x</b></b><i id=i>x</i><em id=em>x</em><cite id=cite>x</cite><var id=var>x</var><dfn id=dfn>x</dfn>"
            + "<u id=u>x</u><ins id=ins>x</ins><s id=s>x</s><strike id=strike>x</strike><del id=del>x</del>"
            + "<sub id=sub>x</sub><sup id=sup>x</sup><small id=small>x</small><big id=big>x</big><small><small id=ss>x</small></small></p>");

        Assert.AreEqual(700, run.Style("b").FontWeight);
        Assert.AreEqual(700, run.Style("strong").FontWeight);
        Assert.AreEqual(900, run.Style("bb").FontWeight, "bolder of 700");
        foreach (string id in new[] { "i", "em", "cite", "var", "dfn" })
        {
            Assert.AreEqual(FontStyleKind.Italic, run.Style(id).FontStyle, id);
            Assert.IsTrue(run.Style(id).IsDeclared(CssProperty.FontStyle));
        }

        foreach (string id in new[] { "u", "ins" })
        {
            Assert.AreEqual(TextDecorationLines.Underline, run.Style(id).TextDecorationLine, id);
        }

        foreach (string id in new[] { "s", "strike", "del" })
        {
            Assert.AreEqual(TextDecorationLines.LineThrough, run.Style(id).TextDecorationLine, id);
        }

        Assert.AreEqual(VerticalAlignKind.Sub, run.Style("sub").VerticalAlign.Kind);
        Assert.AreEqual(VerticalAlignKind.Super, run.Style("sup").VerticalAlign.Kind);
        Assert.AreEqual(10.0, run.Style("sub").FontSizePoints, Delta);
        Assert.AreEqual(10.0, run.Style("sup").FontSizePoints, Delta);
        Assert.AreEqual(10.0, run.Style("small").FontSizePoints, Delta);
        Assert.AreEqual(14.4, run.Style("big").FontSizePoints, Delta);
        Assert.AreEqual(12.0 / 1.44, run.Style("ss").FontSizePoints, Delta);
    }

    [TestMethod]
    public void UserAgent_Mark_IsYellowWithBlackText()
    {
        ComputedStyle style = Compute("<p><mark id=m>x</mark></p>").Style("m");

        Assert.AreEqual("ffff00", Hex(style.BackgroundColor));
        Assert.AreEqual("000000", Hex(style.Color));
        Assert.IsTrue(style.IsDeclared(CssProperty.BackgroundColor));
        Assert.IsTrue(style.IsDeclared(CssProperty.Color));
    }

    [TestMethod]
    public void UserAgent_Anchor_IsNeitherColoredNorUnderlined()
    {
        ComputedStyle style = Compute("<p><a id=a href=x>x</a></p>").Style("a");

        Assert.AreEqual("000000", Hex(style.Color));
        Assert.AreEqual(StyleOrigin.Initial, style.OriginOf(CssProperty.Color));
        Assert.AreEqual(TextDecorationLines.None, style.EffectiveTextDecoration);
        Assert.AreEqual(DisplayKind.Inline, style.Display);
    }

    [TestMethod]
    public void UserAgent_Monospace_AppliesToCodeLikeElementsAndPre()
    {
        Run run = Compute("<p><code id=code>x</code><kbd id=kbd>x</kbd><samp id=samp>x</samp><tt id=tt>x</tt></p><pre id=pre>x</pre>");

        foreach (string id in new[] { "code", "kbd", "samp", "tt", "pre" })
        {
            Assert.AreEqual("<monospace>", Families(run.Style(id)), id);
            Assert.IsTrue(run.Style(id).IsDeclared(CssProperty.FontFamily));
        }

        Assert.AreEqual(WhiteSpaceKind.Pre, run.Style("pre").WhiteSpace);
    }

    [TestMethod]
    public void UserAgent_Center_AlignsItsContent()
    {
        ComputedStyle style = Compute("<center id=c><p id=p>x</p></center>").Style("p");

        Assert.AreEqual(TextAlignKind.Center, style.TextAlign, "text-align inherits from center");
        Assert.AreEqual(DisplayKind.Block, Compute("<center id=c>x</center>").Style("c").Display);
    }

    [TestMethod]
    public void UserAgent_Lists_IndentAndCycleTheMarkers()
    {
        Run run = Compute(
            "<ul id=u1><li id=l1><ul id=u2><li id=l2><ul id=u3><li id=l3>x</li></ul></li></ul></li></ul>"
            + "<ol id=o1><li><ul id=ou>x</ul></li></ol><ul id=uo><li><ol id=ol2>x</ol></li></ul>");

        ComputedStyle u1 = run.Style("u1");
        Assert.AreEqual(30.0, u1.PaddingPoints(BoxSide.Left), Delta, "40 px of list indentation");
        Assert.IsTrue(u1.IsDeclared(CssProperty.PaddingLeft));
        Assert.AreEqual(12.0, u1.MarginPoints(BoxSide.Top), Delta, "1em margin of a list");
        Assert.IsFalse(u1.IsDeclared(CssProperty.MarginTop), "UA margins of lists are never declared");
        Assert.AreEqual(0.0, run.Style("u2").MarginPoints(BoxSide.Top), Delta, "no margin inside another list");
        Assert.AreEqual("disc", u1.ListStyleType);
        Assert.AreEqual("circle", run.Style("u2").ListStyleType);
        Assert.AreEqual("square", run.Style("u3").ListStyleType);
        Assert.AreEqual("square", run.Style("l3").ListStyleType, "list items inherit the marker");
        Assert.AreEqual(DisplayKind.ListItem, run.Style("l1").Display);
        Assert.AreEqual("decimal", run.Style("o1").ListStyleType);
        Assert.AreEqual("circle", run.Style("ou").ListStyleType, "an unordered list inside an ordered one");
        Assert.AreEqual("decimal", run.Style("ol2").ListStyleType, "an ordered list is decimal at any depth");
    }

    [TestMethod]
    public void UserAgent_BlockquoteAndDefinitions_IndentBy40Pixels()
    {
        Run run = Compute("<blockquote id=q><blockquote id=q2>x</blockquote></blockquote><dl><dd id=d>x</dd></dl>");

        Assert.AreEqual(30.0, run.Style("q").MarginPoints(BoxSide.Left), Delta);
        Assert.AreEqual(30.0, run.Style("q").MarginPoints(BoxSide.Right), Delta);
        Assert.AreEqual(30.0, run.Style("q2").MarginPoints(BoxSide.Left), Delta, "nesting adds by the converter, not the cascade");
        Assert.AreEqual(30.0, run.Style("d").MarginPoints(BoxSide.Left), Delta);
        Assert.IsTrue(run.Style("q").IsDeclared(CssProperty.MarginLeft));
        Assert.IsFalse(run.Style("q").IsDeclared(CssProperty.MarginTop));
    }

    [TestMethod]
    public void UserAgent_ParagraphMargins_AreStructural()
    {
        ComputedStyle style = Compute("<p id=p>x</p>").Style("p");

        Assert.AreEqual(12.0, style.MarginPoints(BoxSide.Top), Delta);
        Assert.AreEqual(12.0, style.MarginPoints(BoxSide.Bottom), Delta);
        Assert.AreEqual(StyleOrigin.UserAgent, style.OriginOf(CssProperty.MarginTop));
        Assert.IsFalse(style.IsDeclared(CssProperty.MarginBottom));
    }

    [TestMethod]
    public void UserAgent_ElementsThatAreNotRendered_AreDisplayNone()
    {
        Run run = Compute("<title>t</title><style id=s>p{}</style><script id=sc>1</script><div id=h hidden>x</div><div id=v>x</div>");

        Assert.AreEqual(DisplayKind.None, run.Style("s").Display);
        Assert.AreEqual(DisplayKind.None, run.Style("sc").Display);
        Assert.AreEqual(DisplayKind.None, run.Styles.GetStyle(run.Document.Head).Display);
        Assert.AreEqual(DisplayKind.None, run.Style("h").Display, "the hidden attribute");
        Assert.AreEqual(DisplayKind.Block, run.Style("v").Display);
    }

    [TestMethod]
    public void UserAgent_Tables_HaveCellsPaddingAndBoldHeaders()
    {
        Run run = Compute("<table id=t><tr id=r><th id=h>x</th><td id=d>y</td></tr></table>");

        Assert.AreEqual(DisplayKind.Table, run.Style("t").Display);
        Assert.AreEqual(DisplayKind.TableRow, run.Style("r").Display);
        Assert.AreEqual(DisplayKind.TableCell, run.Style("d").Display);
        Assert.AreEqual(700, run.Style("h").FontWeight);
        Assert.AreEqual(400, run.Style("d").FontWeight);
        Assert.AreEqual(TextAlignKind.Center, run.Style("h").TextAlign);
        Assert.AreEqual(0.75, run.Style("d").PaddingPoints(BoxSide.Top), Delta);
        Assert.AreEqual(VerticalAlignKind.Middle, run.Style("d").VerticalAlign.Kind, "the cell inherits it from the row group");
    }

    // ------------------------------------------------------------------ selectors, specificity and order (FR-IMP-352)

    [TestMethod]
    public void Selectors_TypeClassIdAndUniversal_Match()
    {
        const string Sheet = "<style>* {color:#111111} p {color:#222222} .a {color:#333333} #x {color:#444444}</style>";

        Assert.AreEqual("111111", ColorOf(Sheet + "<div id=d>x</div>", "d"));
        Assert.AreEqual("222222", ColorOf(Sheet + "<p id=d>x</p>", "d"));
        Assert.AreEqual("333333", ColorOf(Sheet + "<p id=d class='b a c'>x</p>", "d"));
        Assert.AreEqual("444444", ColorOf(Sheet + "<p id=x class=a>x</p>", "x"));
        Assert.AreEqual("222222", ColorOf(Sheet + "<p id=d class=ab>x</p>", "d"), "a class matches a whole word");
        Assert.AreEqual("222222", ColorOf(Sheet + "<p id=d class=A>x</p>", "d"), "classes are case-sensitive");
        Assert.AreEqual("222222", ColorOf("<style>P {color:#222222}</style><p id=d>x</p>", "d"), "type selectors ignore case");
        Assert.AreEqual("222222", ColorOf("<style>#X {color:#444444} p {color:#222222}</style><p id=x>x</p>", "x"), "IDs are case-sensitive");
    }

    [TestMethod]
    public void Selectors_Compounds_NeedEveryPart()
    {
        const string Sheet = "<style>div.a.b {color:#111111} p#x.c {color:#222222}</style>";

        Assert.AreEqual("111111", ColorOf(Sheet + "<div id=d class='a b'>x</div>", "d"));
        Assert.AreEqual("000000", ColorOf(Sheet + "<div id=d class='a'>x</div>", "d"));
        Assert.AreEqual("000000", ColorOf(Sheet + "<p id=d class='a b'>x</p>", "d"));
        Assert.AreEqual("222222", ColorOf(Sheet + "<p id=x class='c'>x</p>", "x"));
        Assert.AreEqual("000000", ColorOf(Sheet + "<div id=x class='c'>x</div>", "x"));
    }

    [TestMethod]
    public void Selectors_Lists_ApplyToEachSelector()
    {
        const string Sheet = "<style>h1, h2 ,.k {color:#123456}</style>";

        Assert.AreEqual("123456", ColorOf(Sheet + "<h1 id=a>x</h1>", "a"));
        Assert.AreEqual("123456", ColorOf(Sheet + "<h2 id=a>x</h2>", "a"));
        Assert.AreEqual("123456", ColorOf(Sheet + "<h3 id=a class=k>x</h3>", "a"));
        Assert.AreEqual("000000", ColorOf(Sheet + "<h3 id=a>x</h3>", "a"));
    }

    [TestMethod]
    public void Selectors_Combinators_FollowTheAncestors()
    {
        const string Descendant = "<style>div p {color:#111111}</style>";
        const string Child = "<style>div > p {color:#111111}</style>";
        const string Tight = "<style>div>p{color:#111111}</style>";
        const string Html = "<div><p id=a>x</p><section><p id=b>y</p></section></div><p id=c>z</p>";

        Assert.AreEqual("111111", ColorOf(Descendant + Html, "a"));
        Assert.AreEqual("111111", ColorOf(Descendant + Html, "b"));
        Assert.AreEqual("000000", ColorOf(Descendant + Html, "c"));
        Assert.AreEqual("111111", ColorOf(Child + Html, "a"));
        Assert.AreEqual("000000", ColorOf(Child + Html, "b"), "section is in the way");
        Assert.AreEqual("111111", ColorOf(Tight + Html, "a"));
        Assert.AreEqual("000000", ColorOf(Tight + Html, "c"));
    }

    [TestMethod]
    public void Selectors_MixedCombinators_BacktrackOverTheAncestors()
    {
        // "section > div span": the nearest div above the span is not a child of the section, but the outer one is.
        const string Sheet = "<style>section > div span {color:#111111}</style>";

        Assert.AreEqual("111111", ColorOf(Sheet + "<section><div><div><span id=s>x</span></div></div></section>", "s"));
        Assert.AreEqual("000000", ColorOf(Sheet + "<section><b><div><span id=s>x</span></div></b></section>", "s"), "no div is a child of the section");
        Assert.AreEqual("111111", ColorOf("<style>div div > span {color:#111111}</style><div><div><div><span id=s>x</span></div></div></div>", "s"));
        Assert.AreEqual("000000", ColorOf("<style>div div > span {color:#111111}</style><div><span id=s>x</span></div>", "s"), "needs two divs");
        Assert.AreEqual("111111", ColorOf("<style>body > div span {color:#111111}</style><div><b><span id=s>x</span></b></div>", "s"));
    }

    [TestMethod]
    public void Cascade_Specificity_BeatsOrder()
    {
        Assert.AreEqual("111111", ColorOf("<style>.a {color:#111111} p {color:#222222}</style><p id=x class=a>t</p>", "x"), "class over type, whatever the order");
        Assert.AreEqual("333333", ColorOf("<style>p.a {color:#333333} .a {color:#111111}</style><p id=x class=a>t</p>", "x"));
        Assert.AreEqual("222222", ColorOf("<style>#y {color:#111111} #x {color:#222222}</style><p id=x>t</p>", "x"), "only the matching ID counts");
        Assert.AreEqual("444444", ColorOf("<style>.a.b.c.d.e.f.g.h.i.j.k {color:#333333} #x {color:#444444}</style><p id=x class='a b c d e f g h i j k'>t</p>", "x"), "an ID outweighs any number of classes");
        Assert.AreEqual("555555", ColorOf("<style>div p span {color:#444444} .a {color:#555555}</style><div><p><span id=x class=a>t</span></p></div>", "x"), "a class outweighs any number of types");
        Assert.AreEqual("666666", ColorOf("<style>.a {color:#555555} div p span {color:#666666}</style><div><p><span id=x>t</span></p></div>", "x"));
    }

    [TestMethod]
    public void Cascade_EqualSpecificity_TheLaterRuleWins()
    {
        Assert.AreEqual("222222", ColorOf("<style>.a {color:#111111} .a {color:#222222}</style><p id=x class=a>t</p>", "x"));
        Assert.AreEqual("222222", ColorOf("<style>.a {color:#111111}</style><style>.a {color:#222222}</style><p id=x class=a>t</p>", "x"), "across <style> elements");
        Assert.AreEqual("111111", ColorOf("<style>p {color:#222222} p {color:#111111; color:#111111}</style><p id=x>t</p>", "x"));
        Assert.AreEqual("333333", ColorOf("<style>p {color:#111111; color:#222222; color:#333333}</style><p id=x>t</p>", "x"));
    }

    [TestMethod]
    public void Cascade_AuthorRules_BeatTheUserAgentSheet()
    {
        ComputedStyle style = Compute("<style>h1 {font-size: 10px; font-weight: normal} p {margin-top: 0}</style><h1 id=h>x</h1><p id=p>y</p>").Style("h");

        Assert.AreEqual(7.5, style.FontSizePoints, Delta);
        Assert.AreEqual(400, style.FontWeight);
        Assert.AreEqual(StyleOrigin.Author, style.OriginOf(CssProperty.FontSize));
        Assert.AreEqual(0.0, Compute("<style>p {margin-top: 0}</style><p id=p>y</p>").Style("p").MarginPoints(BoxSide.Top), Delta);
    }

    [TestMethod]
    public void Cascade_Important_BeatsSpecificityAndTheInlineStyle()
    {
        Assert.AreEqual("111111", ColorOf("<style>p {color:#111111 !important} #x {color:#222222}</style><p id=x>t</p>", "x"));
        Assert.AreEqual("333333", ColorOf("<style>#x {color:#222222}</style><p id=x style='color:#333333'>t</p>", "x"), "a style attribute beats an ID");
        Assert.AreEqual("222222", ColorOf("<style>#x {color:#222222 !important}</style><p id=x style='color:#333333'>t</p>", "x"), "important beats a style attribute");
        Assert.AreEqual("444444", ColorOf("<style>#x {color:#222222 !important}</style><p id=x style='color:#444444 !important'>t</p>", "x"), "both important: the style attribute wins");
        Assert.AreEqual("222222", ColorOf("<p id=x style='color:#111111; color:#222222 !important; color:#333333'>t</p>", "x"), "within one block");
    }

    [TestMethod]
    public void Cascade_StyleAttribute_AppliesWithoutStyleElements()
    {
        var options = new CascadeOptions { BaseFontSizePoints = 12, ApplyStyleElements = false };
        Run run = Compute("<style>p {color:#111111}</style><p id=x style='font-weight:bold'>t</p>", options);

        Assert.AreEqual("000000", Hex(run.Style("x").Color), "<style> is ignored");
        Assert.AreEqual(700, run.Style("x").FontWeight);
        Assert.AreEqual(DisplayKind.None, run.Styles.GetStyle(run.Document.Head.Children[0]).Display, "the UA sheet still applies");
        Assert.AreEqual(0, run.Cascade.AuthorRuleCount);
    }

    [TestMethod]
    public void Cascade_StyleElements_HonourTypeAndMedia()
    {
        Assert.AreEqual("111111", ColorOf("<style type='text/css'>p {color:#111111}</style><p id=x>t</p>", "x"));
        Assert.AreEqual("111111", ColorOf("<style type='TEXT/CSS'>p {color:#111111}</style><p id=x>t</p>", "x"));
        Assert.AreEqual("000000", ColorOf("<style type='text/less'>p {color:#111111}</style><p id=x>t</p>", "x"));
        Assert.AreEqual("111111", ColorOf("<style media='screen'>p {color:#111111}</style><p id=x>t</p>", "x"));
        Assert.AreEqual("111111", ColorOf("<style media='all'>p {color:#111111}</style><p id=x>t</p>", "x"));
        Assert.AreEqual("000000", ColorOf("<style media='print'>p {color:#111111}</style><p id=x>t</p>", "x"));
        Assert.AreEqual("111111", ColorOf("<style media='print, screen'>p {color:#111111}</style><p id=x>t</p>", "x"));
        Assert.AreEqual("111111", ColorOf("<body><style>p {color:#111111}</style><p id=x>t</p>", "x"), "a style element in the body");
    }

    [TestMethod]
    public void Cascade_HtmlCommentMarkers_InsideStyleAreSkipped()
    {
        Assert.AreEqual("111111", ColorOf("<style><!-- p {color:#111111} --></style><p id=x>t</p>", "x"));
        Assert.AreEqual("111111", ColorOf("<style>/* a { } */ p /* x */ { color: #111111 /* y */ }</style><p id=x>t</p>", "x"));
    }

    // ------------------------------------------------------------------ what is not supported

    [TestMethod]
    public void Selectors_Unsupported_DropTheRuleAndAreReportedOncePerConstruct()
    {
        Run run = Compute(
            "<style>p:hover {color:#111111} p:hover {color:#111111} p::first-line {color:#111111} [x] {color:#111111} p + p {color:#111111} p:not(.b) {color:#111111}"
            + " a:hover, p {color:#111111}</style><p id=x>t</p><p id=y>u</p>");

        Assert.AreEqual("000000", Hex(run.Style("x").Color));
        Assert.AreEqual("000000", Hex(run.Style("y").Color));
        Assert.AreEqual(5, run.Ignored, ":hover, ::first-line, [x], + and :not() once each");
        Assert.AreEqual(0, run.Invalid);
    }

    [TestMethod]
    public void Selectors_Malformed_DropTheRuleSilently()
    {
        Run run = Compute("<style>p > {color:#111111} > p {color:#111111} p,,b {color:#111111} p..a {color:#111111} #1 {color:#111111} {color:#111111}</style><p id=x>t</p>");

        Assert.AreEqual("000000", Hex(run.Style("x").Color));
        Assert.AreEqual(0, run.Ignored);
        Assert.AreEqual(0, run.Invalid);
    }

    [TestMethod]
    public void Media_AllAndScreenApply_OthersDoNot()
    {
        const string Rule = "{p{color:#111111}}";

        foreach (string query in new[] { "all", "screen", "ALL", "only screen", "not print", "screen, print", "print, all", " screen ", string.Empty })
        {
            Assert.AreEqual("111111", ColorOf("<style>@media " + query + Rule + "</style><p id=x>t</p>", "x"), "@media " + query);
        }

        foreach (string query in new[] { "print", "speech", "not screen", "not all", "tv", "bogus", "screen and (min-width: 600px)", "(min-width: 600px)", "only print", "print, speech" })
        {
            Assert.AreEqual("000000", ColorOf("<style>@media " + query + Rule + "</style><p id=x>t</p>", "x"), "@media " + query);
        }
    }

    [TestMethod]
    public void Media_Features_AreReportedOncePerName()
    {
        Run run = Compute(
            "<style>@media (min-width: 600px) {p{color:#111111}} @media screen and (min-width: 700px) {p{color:#111111}} @media (max-width: 100px) {p{color:#111111}}"
            + " @media (min-width: 1px) {p{color:#111111}}</style><p id=x>t</p>");

        Assert.AreEqual("000000", Hex(run.Style("x").Color));
        Assert.AreEqual(2, run.Ignored, "@media (min-width) and @media (max-width)");
    }

    [TestMethod]
    public void Media_Nesting_NeedsEveryLevelToApply()
    {
        Assert.AreEqual("111111", ColorOf("<style>@media screen { @media all { p {color:#111111} } }</style><p id=x>t</p>", "x"));
        Assert.AreEqual("000000", ColorOf("<style>@media screen { @media print { p {color:#111111} } }</style><p id=x>t</p>", "x"));
        Assert.AreEqual("000000", ColorOf("<style>@media print { @media all { p {color:#111111} } }</style><p id=x>t</p>", "x"));
        Assert.AreEqual("222222", ColorOf("<style>@media screen { p {color:#111111} } p {color:#222222}</style><p id=x>t</p>", "x"), "the later rule wins after the block closes");
        Assert.AreEqual("111111", ColorOf("<style>@media print { p {color:#222222} } @media screen { p {color:#111111} }</style><p id=x>t</p>", "x"));
    }

    [TestMethod]
    public void Media_RulesOfAnInactiveBlock_ReportNothing()
    {
        Assert.AreEqual(0, Compute("<style>@media print { p {float: left; color: bogus} }</style><p>t</p>").Ignored);
        Assert.AreEqual(0, Compute("<style>@media print { p {float: left; color: bogus} }</style><p>t</p>").Invalid);
        Run run = Compute("<style>@media screen { p {float: left; color: bogus} }</style><p>t</p>");
        Assert.AreEqual(1, run.Ignored);
        Assert.AreEqual(1, run.Invalid);
    }

    [TestMethod]
    public void AtRules_OtherThanMedia_AreSkippedAndReportedOncePerName()
    {
        Run run = Compute(
            "<style>@import url(x.css); @charset \"utf-8\"; @font-face { font-family: X; src: url(a) } @keyframes k { from { color: #111111 } to { color: #222222 } }"
            + " @keyframes j { 0% { color: #111111 } } p {color:#333333} @supports (display: grid) { p { color: #444444 } }</style><p id=x>t</p>");

        Assert.AreEqual("333333", Hex(run.Style("x").Color), "the rules after the skipped at-rules are read");
        Assert.AreEqual(5, run.Ignored, "@import, @charset, @font-face, @keyframes and @supports");
    }

    [TestMethod]
    public void Properties_UnsupportedAndInvalid_AreReportedOncePerName()
    {
        Run run = Compute(
            "<style>p {float: left; color: bogus} p {float: right; color: bogus; font-size: -1px} p {z-index: 3}</style><p id=x style='float: none; color: nope; position: absolute'>t</p>");

        Assert.AreEqual(3, run.Ignored, "float, z-index and position");
        Assert.AreEqual(2, run.Invalid, "color and font-size");
        Assert.AreEqual("000000", Hex(run.Style("x").Color));
    }

    [TestMethod]
    [DataRow("color:#222222 !important !important")]
    [DataRow("color:#222222 !IMPORTANT!important")]
    public void Value_WithASecondImportant_IsInvalid(string declaration)
    {
        // The parser of the declarations takes one "!important" off; no property takes the other one.
        Assert.AreEqual("111111", ColorOf("<style>p {color:#111111}</style><p id=x style='" + declaration + "'>t</p>", "x"));
    }

    [TestMethod]
    public void Declarations_Invalid_NeverBeatAValidOne()
    {
        Assert.AreEqual("111111", ColorOf("<style>p {color:#111111} p {color:bogus} #x {color: 12}</style><p id=x>t</p>", "x"));
        Assert.AreEqual("111111", ColorOf("<style>p {color:#111111 !important} p {color: bogus !important}</style><p id=x style='color: bogus'>t</p>", "x"));
    }

    [TestMethod]
    public void Values_Unsupported_AreDroppedWithTheirReport()
    {
        Run unknownViewport = Compute("<p id=x style='width: 50vw; margin-left: 10%; font-size: calc(1px + 2px)'>t</p>");
        Assert.AreEqual(CssSizeKind.Auto, unknownViewport.Style("x").Width.Kind);
        Assert.AreEqual(0.0, unknownViewport.Style("x").MarginPoints(BoxSide.Left), Delta);
        Assert.AreEqual(12.0, unknownViewport.Style("x").FontSizePoints, Delta);
        Assert.AreEqual(3, unknownViewport.Ignored, "width, margin-left and font-size");

        var options = new CascadeOptions { BaseFontSizePoints = 12, ViewportWidthPoints = 400, ViewportHeightPoints = 300 };
        Run knownViewport = Compute("<p id=x style='width: 50vw; height: 10vh'>t</p>", options);
        Assert.AreEqual(CssSizeKind.Points, knownViewport.Style("x").Width.Kind);
        Assert.AreEqual(200.0, knownViewport.Style("x").Width.Value, Delta);
        Assert.AreEqual(30.0, knownViewport.Style("x").Height.Value, Delta);
        Assert.AreEqual(0, knownViewport.Ignored);
    }

    [TestMethod]
    public void Keywords_Revert_IsNotSupported()
    {
        Run run = Compute("<p id=x style='color: revert; margin: revert-layer'>t</p>");

        Assert.AreEqual(2, run.Ignored);
        Assert.AreEqual(StyleOrigin.Initial, run.Style("x").OriginOf(CssProperty.Color));
    }

    // ------------------------------------------------------------------ inheritance (FR-IMP-354)

    [TestMethod]
    public void Inheritance_InheritedProperties_PassToChildren()
    {
        const string Parent = "color:#123456; font-family: Arial, serif; font-size: 20px; font-style: italic; font-weight: 600; line-height: 1.5; text-align: right;"
            + " text-indent: 10px; letter-spacing: 2px; white-space: pre; direction: rtl; text-transform: uppercase; list-style-type: square; visibility: hidden;"
            + " font-variant-caps: small-caps";
        Run run = Compute("<div id=p style='" + Parent + "'><section><span id=c>x</span></section></div>");

        ComputedStyle child = run.Style("c");
        Assert.AreEqual("123456", Hex(child.Color));
        Assert.AreEqual("Arial,<serif>", Families(child));
        Assert.AreEqual(15.0, child.FontSizePoints, Delta);
        Assert.AreEqual(FontStyleKind.Italic, child.FontStyle);
        Assert.AreEqual(600, child.FontWeight);
        Assert.AreEqual(LineHeightKind.Number, child.LineHeight.Kind);
        Assert.AreEqual(1.5, child.LineHeight.Value, Delta);
        Assert.AreEqual(TextAlignKind.Right, child.TextAlign);
        Assert.AreEqual(7.5, child.TextIndentPoints, Delta);
        Assert.AreEqual(1.5, child.LetterSpacingPoints, Delta);
        Assert.AreEqual(WhiteSpaceKind.Pre, child.WhiteSpace);
        Assert.AreEqual(TextDirection.Rtl, child.Direction);
        Assert.AreEqual(TextTransformKind.Uppercase, child.TextTransform);
        Assert.AreEqual("square", child.ListStyleType);
        Assert.AreEqual(VisibilityKind.Hidden, child.Visibility);
        Assert.AreEqual(FontVariantCapsKind.SmallCaps, child.FontVariantCaps);
        Assert.IsTrue(child.IsDeclared(CssProperty.Color), "an inherited value keeps the origin of where it was set");
        Assert.AreEqual(StyleOrigin.Initial, child.OriginOf(CssProperty.Display));
    }

    [TestMethod]
    public void Inheritance_OtherProperties_DoNotPassToChildren()
    {
        const string Parent = "background-color:#123456; margin: 4px; padding: 4px; border: 2px solid #f00; vertical-align: top; text-decoration: underline; width: 100px; height: 50px; display: block";
        ComputedStyle child = Compute("<div id=p style='" + Parent + "'><span id=c>x</span></div>").Style("c");

        Assert.AreEqual(0.0, child.BackgroundColor.Alpha, Delta);
        Assert.AreEqual(0.0, child.MarginPoints(BoxSide.Top), Delta);
        Assert.AreEqual(0.0, child.PaddingPoints(BoxSide.Left), Delta);
        Assert.AreEqual(0.0, child.Border(BoxSide.Top).WidthPoints, Delta);
        Assert.AreEqual(BorderStyleKind.None, child.Border(BoxSide.Top).Style);
        Assert.AreEqual(VerticalAlignKind.Baseline, child.VerticalAlign.Kind);
        Assert.AreEqual(TextDecorationLines.None, child.TextDecorationLine);
        Assert.AreEqual(CssSizeKind.Auto, child.Width.Kind);
        Assert.AreEqual(CssSizeKind.Auto, child.Height.Kind);
        Assert.AreEqual(DisplayKind.Inline, child.Display);
    }

    [TestMethod]
    public void Inheritance_Keywords_Inherit_Initial_Unset()
    {
        Run run = Compute(
            "<style>#p {color:#ff0000; margin-left: 20px} #c {color: inherit; margin-left: inherit} #u {color: unset; margin-left: unset} #i {color: initial; margin-left: initial}"
            + " #n {font-size: 20px}</style><div id=p><div id=c>x</div><div id=u>x</div><div id=i>x</div><div id=n>x</div></div>");

        Assert.AreEqual("ff0000", Hex(run.Style("c").Color));
        Assert.AreEqual(15.0, run.Style("c").MarginPoints(BoxSide.Left), Delta, "inherit takes the value of the parent for a property that does not inherit");
        Assert.AreEqual("ff0000", Hex(run.Style("u").Color), "unset is inherit for color");
        Assert.AreEqual(0.0, run.Style("u").MarginPoints(BoxSide.Left), Delta, "unset is initial for margin-left");
        Assert.AreEqual("000000", Hex(run.Style("i").Color));
        Assert.AreEqual(StyleOrigin.Author, run.Style("i").OriginOf(CssProperty.Color), "an explicit initial is declared");
        Assert.AreEqual(0.0, run.Style("i").MarginPoints(BoxSide.Left), Delta);
        Assert.AreEqual("ff0000", Hex(run.Style("n").Color));
        Assert.AreEqual(0.0, run.Style("n").MarginPoints(BoxSide.Left), Delta);
    }

    [TestMethod]
    public void Inheritance_InitialFontSize_IsTheBaseSize()
    {
        Run run = Compute("<div style='font-size: 30px'><p id=a style='font-size: initial'>x</p><p id=b style='font-size: inherit'>x</p></div>");

        Assert.AreEqual(12.0, run.Style("a").FontSizePoints, Delta);
        Assert.AreEqual(22.5, run.Style("b").FontSizePoints, Delta);
        Assert.AreEqual(27.0, Compute("<p id=a>x</p>", new CascadeOptions { BaseFontSizePoints = 27 }).Style("a").FontSizePoints, Delta, "no declaration: the base size");
    }

    [TestMethod]
    public void Inheritance_InheritedBackgroundColor_TakesTheParentsValue()
    {
        Run run = Compute("<div style='background-color:#123456'><span id=a style='background-color: inherit'>x</span><span id=b>x</span></div>");

        Assert.AreEqual("123456", Hex(run.Style("a").BackgroundColor));
        Assert.AreEqual(0.0, run.Style("b").BackgroundColor.Alpha, Delta);
    }

    [TestMethod]
    public void Inheritance_TextDecoration_PropagatesButDoesNotInherit()
    {
        Run run = Compute("<u id=u>a<span id=s style='text-decoration: none'>b<b id=b>c</b></span><i id=i style='text-decoration: line-through'>d</i></u>");

        Assert.AreEqual(TextDecorationLines.Underline, run.Style("u").TextDecorationLine);
        Assert.AreEqual(TextDecorationLines.None, run.Style("s").TextDecorationLine);
        Assert.AreEqual(TextDecorationLines.Underline, run.Style("s").EffectiveTextDecoration, "a descendant cannot remove it");
        Assert.AreEqual(TextDecorationLines.None, run.Style("b").TextDecorationLine);
        Assert.AreEqual(TextDecorationLines.Underline, run.Style("b").EffectiveTextDecoration);
        Assert.AreEqual(TextDecorationLines.LineThrough, run.Style("i").TextDecorationLine);
        Assert.AreEqual(TextDecorationLines.Underline | TextDecorationLines.LineThrough, run.Style("i").EffectiveTextDecoration);
        Assert.AreEqual(StyleOrigin.Author, run.Style("s").OriginOf(CssProperty.TextDecorationLine), "so that the converter can write u=none");
    }

    // ------------------------------------------------------------------ computed values

    [TestMethod]
    public void FontSize_Forms_ComputeAgainstTheParentAndTheBase()
    {
        const string Outer = "<div style='font-size: 20px'>";
        Assert.AreEqual(18.0, Compute(Outer + "<p id=a style='font-size: larger'>x</p></div>").Style("a").FontSizePoints, Delta);
        Assert.AreEqual(12.5, Compute(Outer + "<p id=a style='font-size: smaller'>x</p></div>").Style("a").FontSizePoints, Delta);
        Assert.AreEqual(18.0, Compute(Outer + "<p id=a style='font-size: 120%'>x</p></div>").Style("a").FontSizePoints, Delta);
        Assert.AreEqual(30.0, Compute(Outer + "<p id=a style='font-size: 2em'>x</p></div>").Style("a").FontSizePoints, Delta);
        Assert.AreEqual(18.0, Compute(Outer + "<p id=a style='font-size: 1.5rem'>x</p></div>").Style("a").FontSizePoints, Delta, "rem is the base size");
        Assert.AreEqual(18.0, Compute(Outer + "<p id=a style='font-size: x-large'>x</p></div>").Style("a").FontSizePoints, Delta, "keywords scale the base size");
        Assert.AreEqual(7.2, Compute(Outer + "<p id=a style='font-size: xx-small'>x</p></div>").Style("a").FontSizePoints, Delta);
        Assert.AreEqual(36.0, Compute(Outer + "<p id=a style='font-size: xxx-large'>x</p></div>").Style("a").FontSizePoints, Delta);
        Assert.AreEqual(14.0, Compute(Outer + "<p id=a style='font-size: 14pt'>x</p></div>").Style("a").FontSizePoints, Delta);
    }

    [TestMethod]
    public void EmLengths_ReferToTheFontSizeOfTheElement()
    {
        ComputedStyle style = Compute("<div style='font-size: 10px'><p id=a style='font-size: 20px; margin: 1em; padding-left: 2em; text-indent: 0.5em; letter-spacing: 0.1em'>x</p></div>").Style("a");

        Assert.AreEqual(15.0, style.MarginPoints(BoxSide.Top), Delta);
        Assert.AreEqual(30.0, style.PaddingPoints(BoxSide.Left), Delta);
        Assert.AreEqual(7.5, style.TextIndentPoints, Delta);
        Assert.AreEqual(1.5, style.LetterSpacingPoints, Delta);
    }

    [TestMethod]
    public void MarginAndPadding_Shorthands_ExpandLikeCss()
    {
        ComputedStyle four = Compute("<p id=a style='margin: 4px 8px 12px 16px; padding: 4px 8px 12px 16px'>x</p>").Style("a");
        Assert.AreEqual(3.0, four.MarginPoints(BoxSide.Top), Delta);
        Assert.AreEqual(6.0, four.MarginPoints(BoxSide.Right), Delta);
        Assert.AreEqual(9.0, four.MarginPoints(BoxSide.Bottom), Delta);
        Assert.AreEqual(12.0, four.MarginPoints(BoxSide.Left), Delta);
        Assert.AreEqual(3.0, four.PaddingPoints(BoxSide.Top), Delta);
        Assert.AreEqual(12.0, four.PaddingPoints(BoxSide.Left), Delta);

        ComputedStyle three = Compute("<p id=a style='margin: 4px 8px 12px'>x</p>").Style("a");
        Assert.AreEqual(6.0, three.MarginPoints(BoxSide.Left), Delta);
        Assert.AreEqual(6.0, three.MarginPoints(BoxSide.Right), Delta);
        Assert.AreEqual(9.0, three.MarginPoints(BoxSide.Bottom), Delta);

        ComputedStyle two = Compute("<p id=a style='margin: 4px 8px'>x</p>").Style("a");
        Assert.AreEqual(3.0, two.MarginPoints(BoxSide.Bottom), Delta);
        Assert.AreEqual(6.0, two.MarginPoints(BoxSide.Left), Delta);

        ComputedStyle auto = Compute("<p id=a style='margin: 0 auto'>x</p>").Style("a");
        Assert.AreEqual(0.0, auto.MarginPoints(BoxSide.Left), Delta, "auto computes to 0");

        Assert.AreEqual(-6.0, Compute("<p id=a style='margin-left: -8px'>x</p>").Style("a").MarginPoints(BoxSide.Left), Delta, "margins may be negative");
    }

    [TestMethod]
    public void Shorthands_AndLonghands_FollowSourceOrder()
    {
        Assert.AreEqual(0.0, Compute("<p id=a style='margin-left: 8px; margin: 0'>x</p>").Style("a").MarginPoints(BoxSide.Left), Delta);
        Assert.AreEqual(6.0, Compute("<p id=a style='margin: 0; margin-left: 8px'>x</p>").Style("a").MarginPoints(BoxSide.Left), Delta);
        Assert.AreEqual(6.0, Compute("<p id=a style='margin-left: 8px !important; margin: 0'>x</p>").Style("a").MarginPoints(BoxSide.Left), Delta);
        Assert.AreEqual(0.0, Compute("<style>p {margin: 4px 8px 12px 16px} p {margin: 0}</style><p id=a>x</p>").Style("a").MarginPoints(BoxSide.Left), Delta, "the later shorthand sets all four");
    }

    [TestMethod]
    public void Padding_Negative_IsInvalid()
    {
        Run run = Compute("<p id=a style='padding-left: -1px; padding-top: 4px'>x</p>");

        Assert.AreEqual(0.0, run.Style("a").PaddingPoints(BoxSide.Left), Delta);
        Assert.AreEqual(3.0, run.Style("a").PaddingPoints(BoxSide.Top), Delta);
        Assert.AreEqual(1, run.Invalid);
    }

    [TestMethod]
    public void Border_Shorthands_SetWidthStyleAndColor()
    {
        ComputedStyle all = Compute("<p id=a style='border: 4px solid #ff0000'>x</p>").Style("a");
        foreach (BoxSide side in new[] { BoxSide.Top, BoxSide.Right, BoxSide.Bottom, BoxSide.Left })
        {
            Assert.AreEqual(3.0, all.Border(side).WidthPoints, Delta);
            Assert.AreEqual(BorderStyleKind.Solid, all.Border(side).Style);
            Assert.AreEqual("ff0000", Hex(all.BorderColor(side)));
        }

        ComputedStyle one = Compute("<p id=a style='border-top: 2px dashed #00ff00; border-left: thick double'>x</p>").Style("a");
        Assert.AreEqual(1.5, one.Border(BoxSide.Top).WidthPoints, Delta);
        Assert.AreEqual(BorderStyleKind.Dashed, one.Border(BoxSide.Top).Style);
        Assert.AreEqual("00ff00", Hex(one.BorderColor(BoxSide.Top)));
        Assert.AreEqual(3.75, one.Border(BoxSide.Left).WidthPoints, Delta, "thick is 5 px");
        Assert.AreEqual(BorderStyleKind.Double, one.Border(BoxSide.Left).Style);
        Assert.AreEqual(0.0, one.Border(BoxSide.Right).WidthPoints, Delta);

        ComputedStyle parts = Compute("<p id=a style='border-style: solid dotted; border-width: 1px 2px 3px 4px; border-color: #111111 #222222'>x</p>").Style("a");
        Assert.AreEqual(BorderStyleKind.Solid, parts.Border(BoxSide.Top).Style);
        Assert.AreEqual(BorderStyleKind.Dotted, parts.Border(BoxSide.Right).Style);
        Assert.AreEqual(BorderStyleKind.Solid, parts.Border(BoxSide.Bottom).Style);
        Assert.AreEqual(0.75, parts.Border(BoxSide.Top).WidthPoints, Delta);
        Assert.AreEqual(3.0, parts.Border(BoxSide.Left).WidthPoints, Delta);
        Assert.AreEqual("222222", Hex(parts.BorderColor(BoxSide.Left)));
        Assert.AreEqual("111111", Hex(parts.BorderColor(BoxSide.Bottom)));
    }

    [TestMethod]
    public void Border_StyleNone_ZeroesTheComputedWidthAndColorFollowsTheText()
    {
        ComputedStyle none = Compute("<style>p {border: 4px solid #ff0000} p.n {border-style: none}</style><p id=a class=n>x</p>").Style("a");
        Assert.AreEqual(0.0, none.Border(BoxSide.Top).WidthPoints, Delta);
        Assert.AreEqual(3.0, none.Border(BoxSide.Top).SpecifiedWidthPoints, Delta);

        ComputedStyle current = Compute("<p id=a style='color: #0000ff; border: 1px solid'>x</p>").Style("a");
        Assert.IsNull(current.Border(BoxSide.Top).Color);
        Assert.AreEqual("0000ff", Hex(current.BorderColor(BoxSide.Top)));

        ComputedStyle medium = Compute("<p id=a style='border-style: solid'>x</p>").Style("a");
        Assert.AreEqual(2.25, medium.Border(BoxSide.Top).WidthPoints, Delta, "the initial width is medium, 3 px");
    }

    [TestMethod]
    public void Font_Shorthand_SetsItsLonghandsAndResetsTheRest()
    {
        ComputedStyle full = Compute("<p id=a style='font: italic bold 14px/1.5 \"Helvetica Neue\", Arial, sans-serif'>x</p>").Style("a");
        Assert.AreEqual(FontStyleKind.Italic, full.FontStyle);
        Assert.AreEqual(700, full.FontWeight);
        Assert.AreEqual(10.5, full.FontSizePoints, Delta);
        Assert.AreEqual(LineHeightKind.Number, full.LineHeight.Kind);
        Assert.AreEqual(1.5, full.LineHeight.Value, Delta);
        Assert.AreEqual("Helvetica Neue,Arial,<sans-serif>", Families(full));

        ComputedStyle reset = Compute("<style>p {font-weight: bold; font-style: italic; line-height: 2; font: 12px serif}</style><p id=a>x</p>").Style("a");
        Assert.AreEqual(400, reset.FontWeight);
        Assert.AreEqual(FontStyleKind.Normal, reset.FontStyle);
        Assert.AreEqual(LineHeightKind.Normal, reset.LineHeight.Kind);
        Assert.AreEqual("<serif>", Families(reset));
        Assert.AreEqual(StyleOrigin.Author, reset.OriginOf(CssProperty.FontWeight), "the reset is the author's");

        Run invalid = Compute("<p id=a style='font: bold'>x</p><p id=b style='font: caption'>x</p>");
        Assert.AreEqual(1, invalid.Invalid);
        Assert.AreEqual(1, invalid.Ignored);
    }

    [TestMethod]
    public void FontProperties_Values_Compute()
    {
        Assert.AreEqual(300, Compute("<p id=a style='font-weight: 300'>x</p>").Style("a").FontWeight);
        Assert.AreEqual(400, Compute("<p style='font-weight: bold'><b id=b style='font-weight: lighter'>x</b></p>").Style("b").FontWeight);
        Assert.AreEqual(900, Compute("<p style='font-weight: 600'><span id=b style='font-weight: bolder'>x</span></p>").Style("b").FontWeight);
        Assert.AreEqual(FontStyleKind.Oblique, Compute("<p id=a style='font-style: oblique 10deg'>x</p>").Style("a").FontStyle);
        Assert.AreEqual(FontVariantCapsKind.SmallCaps, Compute("<p id=a style='font-variant: small-caps'>x</p>").Style("a").FontVariantCaps);
        Assert.AreEqual(FontVariantCapsKind.Normal, Compute("<p style='font-variant-caps: all-small-caps'><span id=a style='font-variant: normal'>x</span></p>").Style("a").FontVariantCaps);
        Assert.AreEqual(FontVariantCapsKind.AllSmallCaps, Compute("<p id=a style='font-variant-caps: all-small-caps'>x</p>").Style("a").FontVariantCaps);
        Assert.AreEqual("Times New Roman,<monospace>", Families(Compute("<p id=a style='font-family: Times New Roman, monospace'>x</p>").Style("a")));
        Assert.AreEqual("serif,<serif>", Families(Compute("<p id=a style='font-family: \"serif\", serif'>x</p>").Style("a")), "a quoted generic name is a family name");
    }

    [TestMethod]
    public void LineHeight_Forms_Compute()
    {
        ComputedStyle number = Compute("<p id=a style='line-height: 1.5'><span id=b style='font-size: 30px'>x</span></p>").Style("b");
        Assert.AreEqual(LineHeightKind.Number, number.LineHeight.Kind);
        Assert.AreEqual(1.5, number.LineHeight.Value, Delta, "a number is inherited as a number");

        ComputedStyle percent = Compute("<p id=a style='line-height: 150%'>x</p>").Style("a");
        Assert.AreEqual(LineHeightKind.Percentage, percent.LineHeight.Kind);
        Assert.AreEqual(1.5, percent.LineHeight.Value, Delta);

        ComputedStyle length = Compute("<p id=a style='line-height: 20px'>x</p>").Style("a");
        Assert.AreEqual(LineHeightKind.Length, length.LineHeight.Kind);
        Assert.AreEqual(15.0, length.LineHeight.Value, Delta);

        Assert.AreEqual(LineHeightKind.Normal, Compute("<p id=a style='line-height: normal'>x</p>").Style("a").LineHeight.Kind);
        Assert.AreEqual(LineHeightKind.Normal, Compute("<p id=a style='line-height: -1'>x</p>").Style("a").LineHeight.Kind);
    }

    [TestMethod]
    public void TextProperties_Keywords_Compute()
    {
        Assert.AreEqual(TextAlignKind.Center, Compute("<p id=a style='text-align: -webkit-center'>x</p>").Style("a").TextAlign);
        Assert.AreEqual(TextAlignKind.Justify, Compute("<p id=a style='text-align: JUSTIFY'>x</p>").Style("a").TextAlign);
        Assert.AreEqual(TextAlignKind.End, Compute("<p id=a style='text-align: end'>x</p>").Style("a").TextAlign);
        Assert.AreEqual(TextAlignKind.Start, Compute("<p id=a style='text-align: match-parent'>x</p>").Style("a").TextAlign);
        foreach ((string text, WhiteSpaceKind expected) in new[]
        {
            ("normal", WhiteSpaceKind.Normal), ("nowrap", WhiteSpaceKind.Nowrap), ("pre", WhiteSpaceKind.Pre), ("pre-wrap", WhiteSpaceKind.PreWrap),
            ("pre-line", WhiteSpaceKind.PreLine), ("break-spaces", WhiteSpaceKind.BreakSpaces),
        })
        {
            Assert.AreEqual(expected, Compute("<p id=a style='white-space: " + text + "'>x</p>").Style("a").WhiteSpace, text);
        }

        Assert.AreEqual(-1.5, Compute("<p id=a style='letter-spacing: -2px'>x</p>").Style("a").LetterSpacingPoints, Delta);
        Assert.AreEqual(0.0, Compute("<p style='letter-spacing: 2px'><span id=a style='letter-spacing: normal'>x</span></p>").Style("a").LetterSpacingPoints, Delta);
        Assert.AreEqual(-7.5, Compute("<p id=a style='text-indent: -10px'>x</p>").Style("a").TextIndentPoints, Delta);
        Assert.AreEqual(TextTransformKind.Capitalize, Compute("<p id=a style='text-transform: capitalize'>x</p>").Style("a").TextTransform);
        Assert.AreEqual("none", Compute("<ul style='list-style-type: none'><li id=a>x</li></ul>").Style("a").ListStyleType);
    }

    [TestMethod]
    public void VerticalAlignAndSizes_Compute()
    {
        Assert.AreEqual(VerticalAlignKind.Super, Compute("<p id=a style='vertical-align: super'>x</p>").Style("a").VerticalAlign.Kind);
        ComputedStyle length = Compute("<p id=a style='vertical-align: 4px'>x</p>").Style("a");
        Assert.AreEqual(VerticalAlignKind.Length, length.VerticalAlign.Kind);
        Assert.AreEqual(3.0, length.VerticalAlign.Value, Delta);
        ComputedStyle percent = Compute("<p id=a style='vertical-align: 25%'>x</p>").Style("a");
        Assert.AreEqual(VerticalAlignKind.Percentage, percent.VerticalAlign.Kind);
        Assert.AreEqual(0.25, percent.VerticalAlign.Value, Delta);
        ComputedStyle size = Compute("<p id=a style='width: 50%; height: 40px'>x</p>").Style("a");
        Assert.AreEqual(CssSizeKind.Percentage, size.Width.Kind);
        Assert.AreEqual(0.5, size.Width.Value, Delta);
        Assert.AreEqual(30.0, size.Height.Value, Delta);
        Assert.AreEqual(CssSizeKind.Auto, Compute("<p id=a style='width: auto'>x</p>").Style("a").Width.Kind);
    }

    [TestMethod]
    public void Display_Keywords_Compute()
    {
        foreach ((string text, DisplayKind expected) in new[]
        {
            ("none", DisplayKind.None), ("block", DisplayKind.Block), ("inline", DisplayKind.Inline), ("inline-block", DisplayKind.InlineBlock), ("list-item", DisplayKind.ListItem),
            ("table-cell", DisplayKind.TableCell), ("flex", DisplayKind.Block), ("grid", DisplayKind.Block), ("inline-flex", DisplayKind.InlineBlock), ("contents", DisplayKind.Contents),
        })
        {
            Assert.AreEqual(expected, Compute("<span id=a style='display: " + text + "'>x</span>").Style("a").Display, text);
        }

        Run twoKeywords = Compute("<span id=a style='display: block flow'>x</span>");
        Assert.AreEqual(DisplayKind.Inline, twoKeywords.Style("a").Display);
        Assert.AreEqual(1, twoKeywords.Ignored);
    }

    [TestMethod]
    public void TextDecoration_Shorthand_SetsLineStyleAndThickness()
    {
        ComputedStyle style = Compute("<span id=a style='text-decoration: underline overline dotted 2px'>x</span>").Style("a");

        Assert.AreEqual(TextDecorationLines.Underline | TextDecorationLines.Overline, style.TextDecorationLine);
        Assert.AreEqual(TextDecorationStyleKind.Dotted, style.TextDecorationStyle);
        Assert.AreEqual(1.5, style.TextDecorationThicknessPoints!.Value, Delta);

        Run withColor = Compute("<span id=a style='text-decoration: underline wavy #ff0000'>x</span><span id=b style='text-decoration-line: line-through'>x</span>");
        Assert.AreEqual(TextDecorationStyleKind.Wavy, withColor.Style("a").TextDecorationStyle);
        Assert.AreEqual(1, withColor.Ignored, "text-decoration-color");
        Assert.AreEqual(TextDecorationLines.LineThrough, withColor.Style("b").TextDecorationLine);
        Assert.AreEqual(TextDecorationLines.None, Compute("<u><span id=a style='text-decoration: none'>x</span></u>").Style("a").TextDecorationLine);
    }

    [TestMethod]
    public void ListStyleAndBackground_Shorthands_KeepWhatTheImporterModels()
    {
        Assert.AreEqual("none", Compute("<ul id=a style='list-style: none'><li id=b>x</li></ul>").Style("b").ListStyleType);
        Assert.AreEqual("square", Compute("<ul id=a style='list-style: square inside'><li id=b>x</li></ul>").Style("b").ListStyleType);
        Run image = Compute("<ul id=a style='list-style: url(x.png) circle'><li id=b>x</li></ul>");
        Assert.AreEqual("circle", image.Style("b").ListStyleType);
        Assert.AreEqual(1, image.Ignored, "list-style-image");

        Run background = Compute("<p id=a style='background: #ff0000 url(x.png) no-repeat center / cover'>x</p><p id=b style='background: none'>x</p>");
        Assert.AreEqual("ff0000", Hex(background.Style("a").BackgroundColor));
        Assert.AreEqual(0.0, background.Style("b").BackgroundColor.Alpha, Delta);
        Assert.AreEqual(1, background.Ignored, "background-image");
    }

    // ------------------------------------------------------------------ the presentational attributes

    [TestMethod]
    public void Hints_Font_SetsColorFaceAndSize()
    {
        ComputedStyle style = Compute("<p><font id=f color='#ff0000' face='Arial, sans-serif' size='+1'>x</font></p>").Style("f");

        Assert.AreEqual("ff0000", Hex(style.Color));
        Assert.AreEqual("Arial,<sans-serif>", Families(style));
        Assert.AreEqual(14.4, style.FontSizePoints, Delta, "size 4 is large");
        Assert.IsTrue(style.IsDeclared(CssProperty.Color));
        Assert.IsTrue(style.IsDeclared(CssProperty.FontSize));
    }

    [TestMethod]
    public void Hints_FontSize_MapsTheLegacySizes()
    {
        double[] expected = [9.0, 32.0 / 3.0, 12.0, 14.4, 18.0, 24.0, 36.0];
        for (int size = 1; size <= 7; size++)
        {
            Assert.AreEqual(expected[size - 1], Compute("<font id=f size=" + size + ">x</font>").Style("f").FontSizePoints, Delta, "size " + size);
        }

        Assert.AreEqual(36.0, Compute("<font id=f size=9>x</font>").Style("f").FontSizePoints, Delta, "clamped to 7");
        Assert.AreEqual(9.0, Compute("<font id=f size=-5>x</font>").Style("f").FontSizePoints, Delta, "clamped to 1");
        Assert.AreEqual(10.0 + (2.0 / 3.0), Compute("<font id=f size='-1'>x</font>").Style("f").FontSizePoints, Delta, "-1 is 2: small");
        Assert.AreEqual(12.0, Compute("<font id=f size=abc>x</font>").Style("f").FontSizePoints, Delta, "not a number: ignored");
        Assert.AreEqual(14.4, Compute("<font size=3><font id=f size=4>x</font></font>").Style("f").FontSizePoints, Delta, "absolute, not relative to the parent");
    }

    [TestMethod]
    public void Hints_Colors_UseTheLegacyParser()
    {
        Assert.AreEqual("c00000", Hex(Compute("<font id=f color=chucknorris>x</font>").Style("f").Color));
        Assert.AreEqual("ff00aa", Hex(Compute("<font id=f color='#f0a'>x</font>").Style("f").Color));
        Assert.AreEqual("000000", Hex(Compute("<font id=f color=transparent>x</font>").Style("f").Color));
        Assert.AreEqual(StyleOrigin.Initial, Compute("<font id=f color=transparent>x</font>").Style("f").OriginOf(CssProperty.Color), "an error ignores the attribute");

        Run run = Compute("<body bgcolor='#0000ff' text='#ff0000'><p id=p>x</p>");
        Assert.AreEqual("0000ff", Hex(run.Styles.GetStyle(run.Document.Body).BackgroundColor));
        Assert.AreEqual("ff0000", Hex(run.Style("p").Color), "text colors the whole body");
    }

    [TestMethod]
    public void Hints_Tables_AlignAndColorCells()
    {
        Run run = Compute("<table><tr><td id=c bgcolor=yellow align=right valign=top nowrap>x</td><td id=d align=middle>y</td></tr></table>");

        ComputedStyle cell = run.Style("c");
        Assert.AreEqual("ffff00", Hex(cell.BackgroundColor));
        Assert.AreEqual(TextAlignKind.Right, cell.TextAlign);
        Assert.AreEqual(VerticalAlignKind.Top, cell.VerticalAlign.Kind);
        Assert.AreEqual(WhiteSpaceKind.Nowrap, cell.WhiteSpace);
        Assert.AreEqual(TextAlignKind.Center, run.Style("d").TextAlign);
        Assert.AreEqual(VerticalAlignKind.Middle, run.Style("d").VerticalAlign.Kind);
    }

    [TestMethod]
    public void Hints_Blocks_AlignAndSetDirection()
    {
        Run run = Compute("<div id=d align=center>x</div><h1 id=h align=RIGHT>x</h1><p id=p dir=rtl><span id=s>x</span></p><p id=q dir=auto>x</p><p id=r align=bogus>x</p>");

        Assert.AreEqual(TextAlignKind.Center, run.Style("d").TextAlign);
        Assert.AreEqual(TextAlignKind.Right, run.Style("h").TextAlign);
        Assert.AreEqual(TextDirection.Rtl, run.Style("p").Direction);
        Assert.AreEqual(TextDirection.Rtl, run.Style("s").Direction, "direction inherits");
        Assert.AreEqual(TextDirection.Ltr, run.Style("q").Direction);
        Assert.AreEqual(TextAlignKind.Start, run.Style("r").TextAlign);
    }

    [TestMethod]
    public void Hints_LoseToSelectorsAndWinOverTheUserAgentSheet()
    {
        Assert.AreEqual("0000ff", ColorOf("<style>font {color:#0000ff}</style><font id=f color='#ff0000'>x</font>", "f"), "any selector beats a presentational attribute");
        Assert.AreEqual("0000ff", ColorOf("<font id=f color='#ff0000' style='color:#0000ff'>x</font>", "f"));
        Assert.AreEqual(TextAlignKind.Right, Compute("<h1 id=h align=right>x</h1>").Style("h").TextAlign);
    }

    // ------------------------------------------------------------------ limits, sharing and robustness

    [TestMethod]
    public void StyleBytes_Limit_IgnoresTheRemainingRules()
    {
        // The size is counted in characters: "p{color:#f00}" is 13.
        HtmlImportLimits limits = HtmlImportLimits.Default with { MaxStyleBytes = 13 };
        Run run = Compute("<style>p{color:#f00}q{color:#00f}</style><p id=a>x</p><q id=b>y</q>", limits: limits);

        Assert.AreEqual("ff0000", Hex(run.Style("a").Color));
        Assert.AreEqual("000000", Hex(run.Style("b").Color));
        Assert.AreEqual(1, run.Ignored);
    }

    [TestMethod]
    public void StyleBytes_Limit_DropsTheRuleThatTheCutLeftOpen()
    {
        HtmlImportLimits limits = HtmlImportLimits.Default with { MaxStyleBytes = 12 };
        Run run = Compute("<style>p{color:#f00}q{color:#00f}</style><p id=a>x</p>", limits: limits);

        Assert.AreEqual("000000", Hex(run.Style("a").Color), "the cut left the rule open, so it is not used");
        Assert.AreEqual(1, run.Ignored);
    }

    [TestMethod]
    public void Sharing_ElementsWithoutDeclarations_ShareTheStyleOfTheirParent()
    {
        Run run = Compute("<div id=d><span id=a>x</span><span id=b>y<b id=c>z</b></span></div><p id=p>t</p><p id=q>u</p>");

        Assert.AreSame(run.Style("a"), run.Style("b"));
        Assert.AreSame(run.Style("a").Inherited, run.Style("d").Inherited);
        Assert.AreSame(run.Style("a").Box, BoxStyle.Initial);
        Assert.AreNotSame(run.Style("c"), run.Style("a"), "b has declarations");
        Assert.AreSame(run.Style("a").Inherited, run.Style("p").Inherited);
    }

    [TestMethod]
    public void TextNodes_UseTheStyleOfTheirParent()
    {
        Run run = Compute("<p id=p><b id=b>text</b></p>");

        HtmlNode text = run.Find("b").Children[0];
        Assert.AreEqual(HtmlNodeKind.Text, text.Kind);
        Assert.AreSame(run.Style("b"), run.Styles.GetStyle(text));
        Assert.AreSame(run.Styles.Initial, run.Styles.GetStyle(run.Document.Root));
    }

    [TestMethod]
    public void Compute_Element_UsesTheParentStyleGiven()
    {
        Run run = Compute("<style>b {font-size: 2em}</style><p id=p><b id=b>x</b></p>");

        // A clipboard fragment is computed below the styles of its ancestors in the full document (FR-IMP-349).
        ComputedStyle parent = run.Style("p");
        var standalone = Cascade.Create(run.Document.Root, HtmlImportLimits.Default, new LimitGuard(new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None), null, new CascadeOptions { BaseFontSizePoints = 12 });
        Assert.AreEqual(24.0, standalone.Compute(run.Find("b"), parent).FontSizePoints, Delta);
        Assert.AreEqual(24.0, standalone.Compute(run.Find("b"), standalone.InitialStyle).FontSizePoints, Delta);
        Assert.ThrowsExactly<ArgumentException>(() => standalone.Compute(run.Find("b").Children[0], parent));
        Assert.ThrowsExactly<ArgumentNullException>(() => standalone.Compute(null!, parent));
    }

    [TestMethod]
    public void DeepTrees_AreComputedWithoutRecursion()
    {
        const int Depth = 4_000;
        var html = new StringBuilder("<style>div div {color:#ff0000} div > div > div > span {font-weight: bold}</style>");
        for (int i = 0; i < Depth; i++)
        {
            html.Append("<div>");
        }

        html.Append("<span id=s>x</span>");
        HtmlImportLimits limits = HtmlImportLimits.Default with { MaxNestingDepth = 100_000 };
        Run run = Compute(html.ToString(), limits: limits);

        Assert.AreEqual("ff0000", Hex(run.Style("s").Color));
        Assert.AreEqual(700, run.Style("s").FontWeight);
        Assert.IsTrue(run.Styles.Count > Depth);
    }

    [TestMethod]
    public void ManyRules_AreIndexed()
    {
        var sheet = new StringBuilder("<style>");
        for (int i = 0; i < 3_000; i++)
        {
            sheet.Append(".c").Append(i.ToString(CultureInfo.InvariantCulture)).Append(" {color:#00").Append((i % 256).ToString("x2", CultureInfo.InvariantCulture)).Append("00}\n");
        }

        sheet.Append("</style><p id=a class='c5 c299'>x</p>");
        Run run = Compute(sheet.ToString());

        Assert.AreEqual("002b00", Hex(run.Style("a").Color), "c299 is later than c5 with the same specificity");
        Assert.AreEqual(3_000, run.Cascade.AuthorRuleCount);
    }

    [TestMethod]
    public void Options_BaseFontSize_MustBePositive()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new CascadeOptions { BaseFontSizePoints = 0 });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new CascadeOptions { BaseFontSizePoints = double.NaN });
        Assert.AreEqual(18.0, new CascadeOptions().BaseFontSizePoints, Delta, "FR-IMP-370: 18 pt as the last resort");
    }

    // ------------------------------------------------------------------ the legacy colour parser (open question 24)

    [TestMethod]
    [DataRow("chucknorris", "c00000")]
    [DataRow("#0f0", "00ff00")]
    [DataRow("#abcdef12", "abde12")]
    [DataRow("xyz", "000000")]
    [DataRow("   ", "000000")]
    [DataRow("  Red ", "ff0000")]
    [DataRow("#FFF", "ffffff")]
    [DataRow("0f0", "000f00")]
    [DataRow("#12345", "123450")]
    [DataRow("1234567890123", "126712")]
    public void LegacyColors_Parse_FollowsTheHtmlRules(string text, string expected)
    {
        Assert.IsTrue(LegacyColors.TryParse(text, out Rgb24 color));
        Assert.AreEqual(expected, color.R.ToString("x2", CultureInfo.InvariantCulture) + color.G.ToString("x2", CultureInfo.InvariantCulture) + color.B.ToString("x2", CultureInfo.InvariantCulture));
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("transparent")]
    [DataRow("TRANSPARENT")]
    public void LegacyColors_Parse_RejectsEmptyAndTransparent(string text)
    {
        Assert.IsFalse(LegacyColors.TryParse(text, out _));
    }
}
