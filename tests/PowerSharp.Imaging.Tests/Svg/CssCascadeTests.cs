// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Text;
using PowerSharp.Imaging.Svg;
using PowerSharp.Imaging.Svg.Css;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Progress;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Svg;

/// <summary>
/// Tests of the CSS subset and cascade of SVG (T14.06.02): selectors and specificity, cascade order with presentation attributes,
/// <c>style</c> attributes and <c>!important</c>, inheritance and the CSS-wide keywords, the reading of style sheets with CSS error
/// recovery, and colours and paints in CSS Color 4 syntax (FR-IMG-503, FR-IMG-510, spec 14 section 6.9.2).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-503")]
[Requirement("FR-IMG-510")]
public sealed class CssCascadeTests
{
    private const string Ns = "http://www.w3.org/2000/svg";

    private const float Tolerance = 1e-4f;

    private static SvgDocument Load(string body)
    {
        string xml = $"<svg xmlns=\"{Ns}\">{body}</svg>";
        return SvgDocument.Load(Encoding.UTF8.GetBytes(xml), new SvgLoadOptions());
    }

    private static Cascade CreateCascade(SvgDocument document, DiagnosticsReporter? reporter = null)
    {
        return Cascade.Create(document, reporter, new CancellationCheckpoint(CancellationToken.None));
    }

    private static SvgStyle StyleOf(string body, string id = "r")
    {
        SvgDocument document = Load(body);
        Cascade cascade = CreateCascade(document);
        return cascade.GetStyle(document.GetElementById(id) ?? throw new AssertFailedException($"No element '{id}'."));
    }

    private static string Value(string body, CssProperty property, string id = "r")
    {
        return StyleOf(body, id).GetValue(property);
    }

    private static CssProperty Property(string name)
    {
        return Enum.Parse<CssProperty>(name);
    }

    private static CssSelector Selector(string text)
    {
        var tokenizer = new CssTokenizer(text);
        List<CssToken> tokens = [];
        for (CssToken token = tokenizer.Next(); token.Type != CssTokenType.Eof; token = tokenizer.Next())
        {
            tokens.Add(token);
        }

        CssSelector[]? selectors = CssSelectorReader.ReadSelectorList(tokens);
        Assert.IsNotNull(selectors, text);
        Assert.HasCount(1, selectors);
        return selectors[0];
    }

    private static CssSelector[]? Selectors(string text)
    {
        var tokenizer = new CssTokenizer(text);
        List<CssToken> tokens = [];
        for (CssToken token = tokenizer.Next(); token.Type != CssTokenType.Eof; token = tokenizer.Next())
        {
            tokens.Add(token);
        }

        return CssSelectorReader.ReadSelectorList(tokens);
    }

    private static void AssertColor(float r, float g, float b, float a, ColorF actual, string message)
    {
        Assert.AreEqual(r, actual.R, Tolerance, message + " R");
        Assert.AreEqual(g, actual.G, Tolerance, message + " G");
        Assert.AreEqual(b, actual.B, Tolerance, message + " B");
        Assert.AreEqual(a, actual.A, Tolerance, message + " A");
    }

    // ---- Specificity (CSS 2.1 section 6.4.3) ----

    [TestMethod]
    [DataRow("*", 0, 0, 0)]
    [DataRow("rect", 0, 0, 1)]
    [DataRow("g rect", 0, 0, 2)]
    [DataRow(".a", 0, 1, 0)]
    [DataRow("rect.a.b", 0, 2, 1)]
    [DataRow("*.a", 0, 1, 0)]
    [DataRow("#x", 1, 0, 0)]
    [DataRow("#x#y", 2, 0, 0)]
    [DataRow("#x rect.a[fill]", 1, 2, 1)]
    [DataRow("g > rect:first-child", 0, 1, 2)]
    [DataRow("[a=b]", 0, 1, 0)]
    [DataRow("svg g + rect ~ circle", 0, 0, 4)]
    [DataRow("svg>g>rect", 0, 0, 3)]
    public void Specificity_Selector_CountsIdsClassesAndTypes(string text, int ids, int classes, int types)
    {
        CssSelector selector = Selector(text);

        Assert.AreEqual((ids, classes, types), selector.SpecificityCounts, text);
    }

    [TestMethod]
    [DataRow("rect:hover")]
    [DataRow("rect::before")]
    [DataRow("rect:not(.a)")]
    [DataRow("rect:nth-child(2)")]
    [DataRow("svg|rect")]
    [DataRow("*|rect")]
    [DataRow("[svg|fill]")]
    [DataRow("rect >")]
    [DataRow("> rect")]
    [DataRow("rect,,g")]
    [DataRow("")]
    [DataRow("#1a")]
    [DataRow(". a")]
    [DataRow("[fill=]")]
    [DataRow("[fill=red x]")]
    [DataRow("rect, a::before")]
    public void ReadSelectorList_OutsideTheSubsetOrInvalid_IsRejectedAsAWhole(string text)
    {
        Assert.IsNull(Selectors(text), text);
    }

    // ---- Selector matching ----

    [TestMethod]
    [DataRow("rect", true)]
    [DataRow("RECT", false)]
    [DataRow("*", true)]
    [DataRow("#r", true)]
    [DataRow("#R", false)]
    [DataRow(".b", true)]
    [DataRow(".a.b.c", true)]
    [DataRow(".a.x", false)]
    [DataRow("rect.c#r", true)]
    [DataRow("g rect", true)]
    [DataRow("svg rect", true)]
    [DataRow("svg > rect", false)]
    [DataRow("g > rect", true)]
    [DataRow("svg > g > rect", true)]
    [DataRow("circle + rect", true)]
    [DataRow("line + rect", false)]
    [DataRow("line ~ rect", true)]
    [DataRow("path ~ rect", false)]
    [DataRow("rect:first-child", false)]
    [DataRow("line:first-child ~ rect", true)]
    [DataRow("g:first-child rect", true)]
    [DataRow("svg:first-child", false)]
    [DataRow("[data-k]", true)]
    [DataRow("[data-k=one-two]", true)]
    [DataRow("[data-k='one-two']", true)]
    [DataRow("[data-k=one]", false)]
    [DataRow("[data-k|=one]", true)]
    [DataRow("[data-k|=on]", false)]
    [DataRow("[data-w~=beta]", true)]
    [DataRow("[data-w~=bet]", false)]
    [DataRow("[data-w~='']", false)]
    [DataRow("[data-w^=alp]", true)]
    [DataRow("[data-w^='']", false)]
    [DataRow("[data-w$=gamma]", true)]
    [DataRow("[data-w*='ha be']", true)]
    [DataRow("[data-w*=delta]", false)]
    [DataRow("[data-k=ONE-TWO]", false)]
    [DataRow("[data-k=ONE-TWO i]", true)]
    [DataRow("[data-k=one-two s]", true)]
    [DataRow("g rect, path", true)]
    public void Matches_SelectorsOfTheSubset_MatchAsSelectorsLevel4Says(string selectorText, bool expected)
    {
        SvgDocument document = Load(
            "<g><line/><circle/><rect id=\"r\" class=\" a\tb  c \" data-k=\"one-two\" data-w=\"alpha beta gamma\"/><path/></g>");
        SvgElement rect = document.GetElementById("r")!;
        var matcher = new SelectorMatcher();

        CssSelector[]? selectors = Selectors(selectorText);
        Assert.IsNotNull(selectors, selectorText);
        bool matched = selectors.Any(selector => matcher.Matches(selector, rect));

        Assert.AreEqual(expected, matched, selectorText);
    }

    [TestMethod]
    public void Matches_FirstChild_SkipsTextAndMatchesTheRoot()
    {
        SvgDocument document = Load("<text id=\"t\">x<tspan id=\"a\">1</tspan><tspan id=\"b\">2</tspan></text>");
        var matcher = new SelectorMatcher();
        CssSelector selector = Selector(":first-child");

        Assert.IsTrue(matcher.Matches(selector, document.GetElementById("a")!));
        Assert.IsFalse(matcher.Matches(selector, document.GetElementById("b")!));
        Assert.IsTrue(matcher.Matches(selector, document.GetElementById("t")!));
        Assert.IsTrue(matcher.Matches(selector, document.Root), "Selectors 4: the root element is a first child.");
    }

    [TestMethod]
    public void Matches_ManyDescendantCombinatorsOnADeepTree_FinishesInLinearTime()
    {
        // 200 nested groups and a selector of 40 descendant combinators whose leftmost compound never matches: backtracking without the
        // "restart" results would try every choice of 40 ancestors out of 200.
        const int Depth = 200;
        string body = string.Concat(Enumerable.Repeat("<g>", Depth)) + "<rect id=\"r\"/>" + string.Concat(Enumerable.Repeat("</g>", Depth));
        SvgDocument document = Load(body);
        var matcher = new SelectorMatcher();
        CssSelector selector = Selector("circle " + string.Concat(Enumerable.Repeat("g ", 40)) + "rect");
        var watch = Stopwatch.StartNew();

        bool matched = matcher.Matches(selector, document.GetElementById("r")!);

        Assert.IsFalse(matched);
        Assert.IsLessThan(5_000, watch.ElapsedMilliseconds, "Matching must not backtrack exponentially.");
        Assert.IsTrue(matcher.Matches(Selector(string.Concat(Enumerable.Repeat("g ", 40)) + "rect"), document.GetElementById("r")!));
    }

    // ---- Cascade order (spec 14 section 6.9.2) ----

    [TestMethod]
    [DataRow("* { fill: blue }", "fill=\"red\"", "", "blue", "an author rule of specificity zero beats a presentation attribute")]
    [DataRow("rect { fill: red } rect { fill: blue }", "", "", "blue", "the later of two rules of equal specificity wins")]
    [DataRow(".a { fill: red } rect { fill: blue }", "", "", "red", "higher specificity beats source order")]
    [DataRow("#r { fill: green } .a.a.a.a { fill: red }", "", "", "green", "an ID beats any number of classes")]
    [DataRow("#r { fill: green }", "", "fill: yellow", "yellow", "the style attribute beats every normal rule")]
    [DataRow("rect { fill: red !important }", "", "fill: yellow", "red", "an important rule beats the style attribute")]
    [DataRow("#r { fill: red !important }", "", "fill: yellow !important", "yellow", "an important style attribute beats an important rule")]
    [DataRow("rect { fill: red!important } #r { fill: blue }", "", "", "red", "an important rule of low specificity beats a normal rule of high specificity")]
    [DataRow("#r { fill: red !important } rect { fill: blue !important }", "", "", "red", "important rules order by specificity")]
    [DataRow("rect { fill: red } #r { fill: notacolor }", "", "", "red", "an invalid value does not take part in the cascade")]
    [DataRow("rect { fill: red; fill: blue }", "", "", "blue", "the later declaration of a rule wins")]
    [DataRow("", "fill=\"red\"", "fill: blue; fill: lime", "lime", "the later declaration of the style attribute wins")]
    [DataRow("rect:hover { fill: red }", "fill=\"green\"", "", "green", "a rule with another pseudo-class is skipped")]
    [DataRow("rect, a::before { fill: red }", "fill=\"green\"", "", "green", "an invalid selector skips the whole group")]
    [DataRow("@media screen { rect { fill: blue } }", "fill=\"green\"", "", "blue", "@media screen applies")]
    [DataRow("@media only screen, print { rect { fill: blue } }", "fill=\"green\"", "", "blue", "a list with 'only screen' applies")]
    [DataRow("@media ALL { rect { fill: blue } }", "fill=\"green\"", "", "blue", "media types ignore case")]
    [DataRow("@media { rect { fill: blue } }", "fill=\"green\"", "", "blue", "an empty media list applies")]
    [DataRow("@media print { rect { fill: blue } }", "fill=\"green\"", "", "green", "@media print does not apply")]
    [DataRow("@media (min-width: 0) { rect { fill: blue } }", "fill=\"green\"", "", "green", "a query with a condition does not apply")]
    [DataRow("@media screen and (color) { rect { fill: blue } }", "fill=\"green\"", "", "green", "a type with a condition does not apply")]
    [DataRow("@media not print { rect { fill: blue } }", "fill=\"green\"", "", "green", "a negated query does not apply")]
    [DataRow("@media print { rect { fill: blue } } rect { stroke: red }", "fill=\"green\"", "", "green", "a skipped @media block ends at its brace")]
    [DataRow("@media screen { @media all { rect { fill: blue } } }", "fill=\"green\"", "", "blue", "@media blocks nest")]
    [DataRow("@import url(x.css); rect { fill: blue }", "", "", "blue", "@import is ignored and the rules after it apply")]
    [DataRow("@font-face { font-family: x; src: url(x) } rect { fill: blue }", "", "", "blue", "@font-face is ignored")]
    [DataRow("<!-- rect { fill: blue } -->", "", "", "blue", "CDO and CDC around a style sheet are ignored")]
    [DataRow("/* rect { fill: red } */ rect { fill: /* c */ blue }", "", "", "blue", "comments are ignored")]
    [DataRow("rect { ;; fill red; fill: blue; }", "", "", "blue", "a malformed declaration is skipped up to the next semicolon")]
    [DataRow("rect { fill: {x}; stroke: red } rect { fill: blue }", "", "", "blue", "a block in a value invalidates the declaration only")]
    [DataRow("rect { fill: blue", "", "", "blue", "the end of the style sheet closes an open block")]
    [DataRow("rect { FILL: Blue }", "", "", "Blue", "property names ignore case")]
    [DataRow("rect { fill: r\\65 d }", "", "", "red", "escapes are resolved")]
    [DataRow("rect { fill: red } } rect { fill: blue }", "", "", "red", "a stray brace starts a rule that swallows the next one")]
    public void Cascade_Fill_FollowsTheCascadeOrder(string css, string attributes, string style, string expected, string reason)
    {
        string styleAttribute = style.Length > 0 ? $" style=\"{style}\"" : string.Empty;
        string body = $"<style><![CDATA[{css}]]></style><g><rect id=\"r\" class=\"a\" {attributes}{styleAttribute}/></g>";

        Assert.AreEqual(expected, Value(body, CssProperty.Fill), reason);
    }

    [TestMethod]
    public void Cascade_StyleElements_ApplyInDocumentOrderWhereverTheyAre()
    {
        string body = "<style>rect { fill: red }</style><defs><style>rect { fill: blue }</style></defs><rect id=\"r\"/><style>rect { stroke: lime }</style>";

        SvgStyle style = StyleOf(body);

        Assert.AreEqual("blue", style.GetValue(CssProperty.Fill));
        Assert.AreEqual("lime", style.GetValue(CssProperty.Stroke), "A style sheet after the element applies too.");
    }

    [TestMethod]
    [DataRow("type=\"text/css\"", "blue")]
    [DataRow("type=\"TEXT/CSS\"", "blue")]
    [DataRow("type=\"\"", "blue")]
    [DataRow("type=\"text/xsl\"", "black")]
    [DataRow("media=\"screen\"", "blue")]
    [DataRow("media=\"print\"", "black")]
    public void Cascade_StyleElementTypeAndMedia_DecideWhetherItApplies(string attributes, string expected)
    {
        Assert.AreEqual(expected, Value($"<style {attributes}>rect {{ fill: blue }}</style><rect id=\"r\"/>", CssProperty.Fill));
    }

    [TestMethod]
    [DataRow("fill=\"bogus\"", "red", "an invalid presentation attribute is ignored and the value inherits")]
    [DataRow("fill=\"blue !important\"", "red", "!important is not allowed in a presentation attribute")]
    [DataRow("fill=\" blue \"", "blue", "whitespace around a presentation attribute is trimmed")]
    [DataRow("fill=\"inherit\"", "red", "inherit is allowed in a presentation attribute")]
    [DataRow("fill=\"initial\"", "red", "initial is not allowed in a presentation attribute")]
    [DataRow("FILL=\"blue\"", "red", "presentation attribute names are case-sensitive")]
    [DataRow("style=\"fill:\"", "red", "an empty value is invalid")]
    [DataRow("style=\"fill: initial\"", "black", "initial takes the initial value")]
    [DataRow("style=\"fill: INHERIT\"", "red", "CSS-wide keywords ignore case")]
    [DataRow("style=\"fill: unset\"", "red", "unset inherits an inherited property")]
    public void Cascade_PresentationAttributesAndKeywords_FollowSvgRules(string attributes, string expected, string reason)
    {
        Assert.AreEqual(expected, Value($"<g fill=\"red\"><rect id=\"r\" {attributes}/></g>", CssProperty.Fill), reason);
    }

    [TestMethod]
    public void Cascade_UserAgentStyleSheet_HidesOverflowOfViewportElements()
    {
        SvgDocument document = Load("<svg id=\"inner\"/><svg id=\"visible\" overflow=\"visible\"/><g id=\"g\"/><symbol id=\"s\"/><pattern id=\"p\" style=\"overflow:auto\"/>");
        Cascade cascade = CreateCascade(document);

        Assert.AreEqual("hidden", cascade.GetStyle(document.GetElementById("inner")!).GetValue(CssProperty.Overflow));
        Assert.AreEqual("visible", cascade.GetStyle(document.GetElementById("visible")!).GetValue(CssProperty.Overflow));
        Assert.AreEqual("visible", cascade.GetStyle(document.GetElementById("g")!).GetValue(CssProperty.Overflow));
        Assert.AreEqual("hidden", cascade.GetStyle(document.GetElementById("s")!).GetValue(CssProperty.Overflow));
        Assert.AreEqual("auto", cascade.GetStyle(document.GetElementById("p")!).GetValue(CssProperty.Overflow));
    }

    // ---- Inheritance (SVG 1.1 property index) ----

    [TestMethod]
    [DataRow("Fill", "fill=\"red\"", "red")]
    [DataRow("Stroke", "stroke=\"red\"", "red")]
    [DataRow("StrokeWidth", "stroke-width=\"3\"", "3")]
    [DataRow("FontFamily", "font-family=\"Arial\"", "Arial")]
    [DataRow("Visibility", "visibility=\"hidden\"", "hidden")]
    [DataRow("ClipRule", "clip-rule=\"evenodd\"", "evenodd")]
    [DataRow("Color", "color=\"red\"", "red")]
    [DataRow("PaintOrder", "paint-order=\"stroke\"", "stroke")]
    [DataRow("MarkerStart", "marker-start=\"url(#m)\"", "url(#m)")]
    [DataRow("Opacity", "opacity=\"0.5\"", "1")]
    [DataRow("Display", "display=\"none\"", "inline")]
    [DataRow("ClipPath", "clip-path=\"url(#c)\"", "none")]
    [DataRow("StopColor", "stop-color=\"red\"", "black")]
    [DataRow("Filter", "filter=\"url(#f)\"", "none")]
    [DataRow("Mask", "mask=\"url(#m)\"", "none")]
    [DataRow("TextDecoration", "text-decoration=\"underline\"", "none")]
    [DataRow("TransformOrigin", "transform-origin=\"50% 50%\"", "0 0")]
    [DataRow("VectorEffect", "vector-effect=\"non-scaling-stroke\"", "none")]
    public void Inheritance_ParentDeclaration_InheritsOnlyInheritedProperties(string propertyName, string parentAttribute, string expected)
    {
        CssProperty property = Property(propertyName);

        Assert.AreEqual(expected, Value($"<g {parentAttribute}><rect id=\"r\"/></g>", property), CssProperties.GetName(property));
    }

    [TestMethod]
    [DataRow("Fill", "black")]
    [DataRow("FillOpacity", "1")]
    [DataRow("FillRule", "nonzero")]
    [DataRow("Stroke", "none")]
    [DataRow("StrokeWidth", "1")]
    [DataRow("StrokeLinecap", "butt")]
    [DataRow("StrokeLinejoin", "miter")]
    [DataRow("StrokeMiterlimit", "4")]
    [DataRow("StrokeDasharray", "none")]
    [DataRow("StrokeDashoffset", "0")]
    [DataRow("Opacity", "1")]
    [DataRow("Visibility", "visible")]
    [DataRow("Display", "inline")]
    [DataRow("Color", "black")]
    [DataRow("StopOpacity", "1")]
    [DataRow("FloodColor", "black")]
    [DataRow("LightingColor", "white")]
    [DataRow("ColorInterpolation", "srgb")]
    [DataRow("ColorInterpolationFilters", "linearrgb")]
    [DataRow("MaskType", "luminance")]
    [DataRow("MixBlendMode", "normal")]
    [DataRow("Isolation", "auto")]
    [DataRow("PaintOrder", "normal")]
    [DataRow("TextAnchor", "start")]
    [DataRow("FontSize", "medium")]
    [DataRow("FontWeight", "normal")]
    public void Inheritance_UndeclaredProperty_TakesTheSvg11InitialValue(string propertyName, string expected)
    {
        CssProperty property = Property(propertyName);
        SvgPropertyValue value = StyleOf("<g><rect id=\"r\"/></g>").Resolve(property);

        Assert.AreEqual(expected, value.Value, CssProperties.GetName(property));
        Assert.IsTrue(value.IsInitial);
    }

    [TestMethod]
    [DataRow("opacity=\"inherit\"", "Opacity", "0.5", "inherit takes the parent's value of a property that is not inherited")]
    [DataRow("style=\"opacity: unset\"", "Opacity", "1", "unset is initial for a property that is not inherited")]
    [DataRow("style=\"stroke-width: initial\"", "StrokeWidth", "1", "initial does not inherit")]
    [DataRow("style=\"display: inherit\"", "Display", "none", "inherit copies display")]
    public void Inheritance_WideKeywords_FollowCssCascade(string attributes, string propertyName, string expected, string reason)
    {
        CssProperty property = Property(propertyName);
        string body = $"<g opacity=\"0.5\" stroke-width=\"7\" display=\"none\"><rect id=\"r\" {attributes}/></g>";

        Assert.AreEqual(expected, Value(body, property), reason);
    }

    [TestMethod]
    public void Inheritance_InheritChain_ReachesTheDeclaringAncestor()
    {
        SvgDocument document = Load("<g id=\"a\" stroke-width=\"2em\"><g id=\"b\"><rect id=\"r\" stroke-width=\"inherit\"/></g></g>");
        Cascade cascade = CreateCascade(document);

        SvgPropertyValue value = cascade.GetStyle(document.GetElementById("r")!).Resolve(CssProperty.StrokeWidth);

        Assert.AreEqual("2em", value.Value);
        Assert.AreSame(document.GetElementById("a"), value.Source!.Element, "The source tells where a relative value must be resolved.");
    }

    [TestMethod]
    public void Inheritance_ComputeStyleWithAnotherParent_InheritsFromThatParent()
    {
        // T14.06.08: an element that 'use' instantiates keeps its own matched declarations and inherits from the 'use' element.
        SvgDocument document = Load("<style>.s { stroke: blue }</style><defs><rect id=\"r\" class=\"s\"/></defs><use id=\"u\" fill=\"red\"/>");
        Cascade cascade = CreateCascade(document);
        SvgStyle use = cascade.GetStyle(document.GetElementById("u")!);

        SvgStyle instance = cascade.ComputeStyle(document.GetElementById("r")!, use);

        Assert.AreEqual("red", instance.GetValue(CssProperty.Fill));
        Assert.AreEqual("blue", instance.GetValue(CssProperty.Stroke));
        Assert.AreSame(use, instance.Parent);
        Assert.AreEqual("black", cascade.GetStyle(document.GetElementById("r")!).GetValue(CssProperty.Fill), "The cached tree style is not affected.");
    }

    [TestMethod]
    public void Inheritance_DeepTree_DoesNotRecurse()
    {
        const int Depth = 250;
        string body = "<g fill=\"red\">" + string.Concat(Enumerable.Repeat("<g>", Depth)) + "<rect id=\"r\"/>" + string.Concat(Enumerable.Repeat("</g>", Depth)) + "</g>";

        Assert.AreEqual("red", Value(body, CssProperty.Fill));
    }

    // ---- currentColor (CSS Color 4 section 4.4) ----

    [TestMethod]
    public void CurrentColor_InheritedAsKeyword_ResolvesAgainstTheUsingElement()
    {
        SvgStyle style = StyleOf("<g color=\"red\" fill=\"currentColor\"><rect id=\"r\" color=\"blue\"/></g>");

        Assert.AreEqual("currentColor", style.GetValue(CssProperty.Fill));
        CssPaint paint = style.GetPaint(CssProperty.Fill);
        Assert.AreEqual(CssPaintKind.Color, paint.Kind);
        AssertColor(0, 0, 1, 1, paint.Color.Value, "fill");
    }

    [TestMethod]
    public void CurrentColor_InColor_MeansInherit()
    {
        SvgStyle style = StyleOf("<g color=\"lime\"><g color=\"currentColor\"><rect id=\"r\" stop-color=\"currentColor\" style=\"stroke: url(#x) currentColor\"/></g></g>");

        AssertColor(0, 1, 0, 1, style.GetCurrentColor(), "color");
        AssertColor(0, 1, 0, 1, style.GetColor(CssProperty.StopColor), "stop-color");
        CssPaint stroke = style.GetPaint(CssProperty.Stroke);
        Assert.AreEqual(CssPaintKind.Reference, stroke.Kind);
        Assert.AreEqual("#x", stroke.Reference);
        AssertColor(0, 1, 0, 1, stroke.Color.Value, "stroke fallback");
    }

    [TestMethod]
    public void CurrentColor_WithoutColor_IsBlack()
    {
        AssertColor(0, 0, 0, 1, StyleOf("<rect id=\"r\" fill=\"currentColor\"/>").GetPaint(CssProperty.Fill).Color.Value, "fill");
    }

    // ---- Declarations and shorthands ----

    [TestMethod]
    [DataRow("stroke-linecap: ROUND", "StrokeLinecap", "round")]
    [DataRow("stroke-linecap: rounded", "StrokeLinecap", "butt")]
    [DataRow("fill-rule: EvenOdd", "FillRule", "evenodd")]
    [DataRow("color-interpolation-filters: sRGB", "ColorInterpolationFilters", "srgb")]
    [DataRow("stroke-dasharray:  1 ,   2  ", "StrokeDasharray", "1 , 2")]
    [DataRow("stroke-width: +.5E1px", "StrokeWidth", "+.5E1px")]
    [DataRow("font-family: 'Myriad Pro', \\\"x\\\", sans-serif", "FontFamily", "\"Myriad Pro\", \"x\", sans-serif")]
    [DataRow("paint-order: markers stroke", "PaintOrder", "markers stroke")]
    [DataRow("paint-order: stroke stroke", "PaintOrder", "normal")]
    [DataRow("mix-blend-mode: Multiply", "MixBlendMode", "multiply")]
    [DataRow("vector-effect: non-rotation", "VectorEffect", "none")]
    [DataRow("visibility: collapse", "Visibility", "collapse")]
    [DataRow("fill: url(#g) none", "Fill", "url(#g) none")]
    [DataRow("fill: url( \"#g\" ) red", "Fill", "url(\"#g\") red")]
    [DataRow("fill: context-fill", "Fill", "black")]
    [DataRow("stop-color: rgb(1 2 3 / 50%)", "StopColor", "rgb(1 2 3 / 50%)")]
    [DataRow("stop-color: none", "StopColor", "black")]
    [DataRow("-inkscape-font-specification: x; fill: blue", "Fill", "blue")]
    public void Declarations_Values_AreCheckedAndNormalized(string declarations, string propertyName, string expected)
    {
        CssProperty property = Property(propertyName);
        string escaped = declarations.Replace("\"", "&quot;", StringComparison.Ordinal);

        Assert.AreEqual(expected, Value($"<rect id=\"r\" style=\"{escaped}\"/>", property), declarations);
    }

    [TestMethod]
    public void Declarations_MarkerShorthand_SetsTheThreeLonghands()
    {
        SvgStyle style = StyleOf("<style>rect { marker: url(#m) }</style><rect id=\"r\" style=\"marker-mid: none\"/>");

        Assert.AreEqual("url(#m)", style.GetValue(CssProperty.MarkerStart));
        Assert.AreEqual("none", style.GetValue(CssProperty.MarkerMid));
        Assert.AreEqual("url(#m)", style.GetValue(CssProperty.MarkerEnd));
    }

    [TestMethod]
    public void Declarations_MarkerAndFontAttributes_AreNotPresentationAttributes()
    {
        SvgStyle style = StyleOf("<rect id=\"r\" marker=\"url(#m)\" font=\"12px serif\" mix-blend-mode=\"multiply\" isolation=\"isolate\"/>");

        Assert.AreEqual("none", style.GetValue(CssProperty.MarkerStart));
        Assert.AreEqual("medium", style.GetValue(CssProperty.FontSize));
        Assert.AreEqual("normal", style.GetValue(CssProperty.MixBlendMode));
        Assert.AreEqual("auto", style.GetValue(CssProperty.Isolation));
    }

    [TestMethod]
    [DataRow("italic bold 12px/30px Georgia, serif", "italic", "normal", "bold", "12px", "Georgia, serif")]
    [DataRow("700 10pt 'My Font'", "normal", "normal", "700", "10pt", "\"My Font\"")]
    [DataRow("normal small-caps 120% sans-serif", "normal", "small-caps", "normal", "120%", "sans-serif")]
    [DataRow("x-large monospace", "normal", "normal", "normal", "x-large", "monospace")]
    [DataRow("12 Arial", "normal", "normal", "normal", "12", "Arial")]
    public void Declarations_FontShorthand_ExpandsIntoLonghands(string font, string style, string variant, string weight, string size, string family)
    {
        SvgStyle computed = StyleOf($"<g font-stretch=\"condensed\" font-size-adjust=\"0.5\"><rect id=\"r\" style=\"font: {font.Replace("'", "&apos;", StringComparison.Ordinal)}\"/></g>");

        Assert.AreEqual(style, computed.GetValue(CssProperty.FontStyle), "font-style");
        Assert.AreEqual(variant, computed.GetValue(CssProperty.FontVariant), "font-variant");
        Assert.AreEqual(weight, computed.GetValue(CssProperty.FontWeight), "font-weight");
        Assert.AreEqual(size, computed.GetValue(CssProperty.FontSize), "font-size");
        Assert.AreEqual(family, computed.GetValue(CssProperty.FontFamily), "font-family");
        Assert.AreEqual("normal", computed.GetValue(CssProperty.FontStretch), "font-stretch is reset");
        Assert.AreEqual("none", computed.GetValue(CssProperty.FontSizeAdjust), "font-size-adjust is reset");
    }

    [TestMethod]
    [DataRow("menu")]
    [DataRow("bold")]
    [DataRow("12px")]
    [DataRow("Arial 12px")]
    [DataRow("12px/")]
    public void Declarations_InvalidFontShorthand_IsDropped(string font)
    {
        Assert.AreEqual("16px", Value($"<g font-size=\"16px\"><rect id=\"r\" style=\"font: {font}\"/></g>", CssProperty.FontSize), font);
    }

    // ---- Diagnostics and cancellation ----

    [TestMethod]
    public void Diagnostics_IgnoredCssFeatures_ReportPs1410OncePerFeature()
    {
        SvgDocument document = Load("<style>@import url(a.css); @import url(b.css); rect:hover { fill: red } a::after { fill: red } @charset \"x\"; @keyframes k { } rect { fill: blue }</style><rect id=\"r\"/>");
        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink);

        Cascade cascade = CreateCascade(document, reporter);
        reporter.Complete();

        Assert.AreEqual("blue", cascade.GetStyle(document.GetElementById("r")!).GetValue(CssProperty.Fill));
        Assert.AreEqual(1, cascade.RuleCount);
        string[] codes = [.. sink.Diagnostics.Select(static diagnostic => diagnostic.Code.Value)];
        Assert.AreEqual("PS1410,PS1410,PS1410", string.Join(',', codes), "@import, the skipped selectors and @keyframes; @charset is silent.");
    }

    [TestMethod]
    public void Create_CancelledToken_Throws()
    {
        SvgDocument document = Load("<style>rect { fill: blue }</style><rect id=\"r\"/>");
        using var source = new CancellationTokenSource();
        source.Cancel();

        Assert.ThrowsExactly<OperationCanceledException>(() => Cascade.Create(document, null, new CancellationCheckpoint(source.Token, 1)));
    }

    // ---- Colours (CSS Color 4) ----

    [TestMethod]
    [DataRow("red", 1f, 0f, 0f, 1f)]
    [DataRow("RED", 1f, 0f, 0f, 1f)]
    [DataRow(" Lime ", 0f, 1f, 0f, 1f)]
    [DataRow("RebeccaPurple", 0x66 / 255f, 0x33 / 255f, 0x99 / 255f, 1f)]
    [DataRow("transparent", 0f, 0f, 0f, 0f)]
    [DataRow("#f00", 1f, 0f, 0f, 1f)]
    [DataRow("#F008", 1f, 0f, 0f, 0x88 / 255f)]
    [DataRow("#ff0000", 1f, 0f, 0f, 1f)]
    [DataRow("#12aBcD", 0x12 / 255f, 0xAB / 255f, 0xCD / 255f, 1f)]
    [DataRow("#ff000080", 1f, 0f, 0f, 128 / 255f)]
    [DataRow("rgb(255, 0, 0)", 1f, 0f, 0f, 1f)]
    [DataRow("RGB(255,128,0)", 1f, 128 / 255f, 0f, 1f)]
    [DataRow("rgb(100%, 50%, 0%)", 1f, 0.5f, 0f, 1f)]
    [DataRow("rgba(255, 0, 0, 0.5)", 1f, 0f, 0f, 0.5f)]
    [DataRow("rgba(255, 0, 0, 25%)", 1f, 0f, 0f, 0.25f)]
    [DataRow("rgb(255, 0, 0, 0.5)", 1f, 0f, 0f, 0.5f)]
    [DataRow("rgba(0 0 255)", 0f, 0f, 1f, 1f)]
    [DataRow("rgb(255 0 0 / 50%)", 1f, 0f, 0f, 0.5f)]
    [DataRow("rgb(100% 0 50% / .25)", 1f, 0f, 127.5f / 255f, 0.25f)]
    [DataRow("rgb(none 255 none)", 0f, 1f, 0f, 1f)]
    [DataRow("rgb(300, -20, 0)", 1f, 0f, 0f, 1f)]
    [DataRow("rgba(0, 0, 0, 2)", 0f, 0f, 0f, 1f)]
    [DataRow("rgb(12.5, 0, 0)", 12.5f / 255f, 0f, 0f, 1f)]
    [DataRow("hsl(120, 100%, 50%)", 0f, 1f, 0f, 1f)]
    [DataRow("hsla(240, 100%, 50%, 0.25)", 0f, 0f, 1f, 0.25f)]
    [DataRow("hsl(30, 50%, 60%)", 0.8f, 0.6f, 0.4f, 1f)]
    [DataRow("hsl(0.5turn 100% 50%)", 0f, 1f, 1f, 1f)]
    [DataRow("hsl(-120deg, 100%, 50%)", 0f, 0f, 1f, 1f)]
    [DataRow("hsl(480, 100%, 50%)", 0f, 1f, 0f, 1f)]
    [DataRow("hsl(200grad 100% 50%)", 0f, 1f, 1f, 1f)]
    [DataRow("hsl(3.14159265rad 100% 50%)", 0f, 1f, 1f, 1f)]
    [DataRow("hsl(120 100 25)", 0f, 0.5f, 0f, 1f)]
    [DataRow("hsl(120 100% 25% / 0.5)", 0f, 0.5f, 0f, 0.5f)]
    [DataRow("hsl(none 0% 50%)", 0.5f, 0.5f, 0.5f, 1f)]
    [DataRow("hsl(0, 150%, 50%)", 1f, 0f, 0f, 1f)]
    [DataRow("#cd853f icc-color(acmecmyk, 0.11, 0.48, 0.83, 0.00)", 0xCD / 255f, 0x85 / 255f, 0x3F / 255f, 1f)]
    [DataRow("/* c */ blue /* d */", 0f, 0f, 1f, 1f)]
    public void Color_ValidSyntax_ParsesToSrgb(string text, float r, float g, float b, float a)
    {
        Assert.IsTrue(CssColor.TryParse(text, out CssColor color), text);

        Assert.IsFalse(color.IsCurrentColor);
        AssertColor(r, g, b, a, color.Value, text);
    }

    [TestMethod]
    [DataRow("currentColor")]
    [DataRow("CURRENTCOLOR")]
    [DataRow("currentcolor")]
    public void Color_CurrentColor_IsTheKeyword(string text)
    {
        Assert.IsTrue(CssColor.TryParse(text, out CssColor color));

        Assert.IsTrue(color.IsCurrentColor);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("notacolor")]
    [DataRow("red blue")]
    [DataRow("#ff")]
    [DataRow("#fffff")]
    [DataRow("#fffffff")]
    [DataRow("#ggg")]
    [DataRow("# fff")]
    [DataRow("rgb(255, 0)")]
    [DataRow("rgb(255, 0%, 0)")]
    [DataRow("rgb(255 0 0 0.5)")]
    [DataRow("rgb(255,0,0 / 1)")]
    [DataRow("rgb(255 0, 0)")]
    [DataRow("rgb(255, 0, 0,)")]
    [DataRow("rgb(,255, 0, 0)")]
    [DataRow("rgb(255, 0, 0, 0.5, 1)")]
    [DataRow("rgb(1 2 3 / 4 / 5)")]
    [DataRow("rgb(none, 0, 0)")]
    [DataRow("rgb(255, 0, 0, none)")]
    [DataRow("rgb(255px, 0, 0)")]
    [DataRow("rgb(255, 0, 0")]
    [DataRow("rgb(calc(1), 0, 0)")]
    [DataRow("hsl(120, 100, 50)")]
    [DataRow("hsl(120px, 100%, 50%)")]
    [DataRow("hsl(none, 100%, 50%)")]
    [DataRow("hwb(0 0% 0%)")]
    [DataRow("lab(50% 40 59)")]
    [DataRow("inherit")]
    [DataRow("none")]
    public void Color_InvalidSyntax_DoesNotParse(string text)
    {
        Assert.IsFalse(CssColor.TryParse(text, out _), text);
    }

    [TestMethod]
    public void Color_NamedColors_AreTheCssColor4Table()
    {
        Assert.AreEqual(148, CssColor.NamedColorCount);

        // The CSS named colours share their values with the X11 names of ECMA-376 ST_PresetColorVal; every CSS name that the preset
        // table has (case-insensitively) must have the same value. rebeccapurple is the only CSS name that ECMA-376 lacks.
        var presets = new Dictionary<string, Rgb24>(StringComparer.OrdinalIgnoreCase);
        foreach (PresetColor preset in Enum.GetValues<PresetColor>())
        {
            if (preset != PresetColor.Unknown)
            {
                presets[PresetColors.GetToken(preset)] = PresetColors.GetRgb(preset);
            }
        }

        List<string> missing = [];
        foreach (string name in CssColor.NamedColorNames)
        {
            Assert.IsTrue(CssColor.TryGetNamed(name, out ColorF color), name);
            if (!presets.TryGetValue(name, out Rgb24 expected))
            {
                missing.Add(name);
                continue;
            }

            AssertColor(expected.R / 255f, expected.G / 255f, expected.B / 255f, 1f, color, name);
        }

        Assert.AreEqual("rebeccapurple", string.Join(',', missing));
    }

    [TestMethod]
    [DataRow("none", "None", null, false, "None")]
    [DataRow("NONE", "None", null, false, "None")]
    [DataRow("red", "Color", null, false, "None")]
    [DataRow("url(#g)", "Reference", "#g", false, "None")]
    [DataRow("URL('#g')", "Reference", "#g", false, "None")]
    [DataRow("url(#g) none", "Reference", "#g", true, "None")]
    [DataRow("url(#g) #00f", "Reference", "#g", true, "Color")]
    [DataRow("url(other.svg#g) currentColor", "Reference", "other.svg#g", true, "Color")]
    public void Paint_ValidSyntax_Parses(string text, string kind, string? reference, bool hasFallback, string fallbackKind)
    {
        Assert.IsTrue(CssPaint.TryParse(text, out CssPaint paint), text);

        Assert.AreEqual(kind, paint.Kind.ToString());
        Assert.AreEqual(reference, paint.Reference);
        Assert.AreEqual(hasFallback, paint.HasFallback);
        Assert.AreEqual(fallbackKind, paint.FallbackKind.ToString());
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("url(#g) red blue")]
    [DataRow("url(#g) url(#h)")]
    [DataRow("none red")]
    [DataRow("red none")]
    [DataRow("context-fill")]
    [DataRow("url(#a b)")]
    public void Paint_InvalidSyntax_DoesNotParse(string text)
    {
        Assert.IsFalse(CssPaint.TryParse(text, out _), text);
    }

    // ---- Tokenizer (CSS Syntax 3 section 4) ----

    [TestMethod]
    [DataRow("a1 -b --c -1 +.5 1e3 10% 3px #id #1 @media 'x' \"y\" url(z) f( <!-- --> : ; , [ ] ( ) { } !",
        "Ident(a1) Ws Ident(-b) Ws Ident(--c) Ws Number(-1) Ws Number(0.5) Ws Number(1000) Ws Percentage(10) Ws Dimension(3px) Ws Hash(id,id) Ws Hash(1) Ws AtKeyword(media) Ws String(x) Ws String(y) Ws Url(z) Ws Function(f) Ws Cdo Ws Cdc Ws Colon Ws Semicolon Ws Comma Ws LeftBracket Ws RightBracket Ws LeftParen Ws RightParen Ws LeftBrace Ws RightBrace Ws Delim(!)")]
    [DataRow("'a\nb'", "BadString Ws Ident(b) String()")]
    [DataRow("url( a b )", "BadUrl")]
    [DataRow("url(a\\)b)", "Url(a)b)")]
    [DataRow("url( 'a' )", "Function(url) Ws String(a) Ws RightParen")]
    [DataRow("\\41 b \\0 x", "Ident(Ab) Ws Ident(\uFFFDx)")]
    [DataRow("a/**/b/* open", "Ident(a) Ident(b)")]
    [DataRow("1e 1e+ 1.", "Dimension(1e) Ws Dimension(1e) Delim(+) Ws Number(1) Delim(.)")]
    [DataRow("\r\n\f\0", "Ws Ident(\uFFFD)")]
    public void Tokenizer_Input_ProducesCssSyntax3Tokens(string text, string expected)
    {
        var tokenizer = new CssTokenizer(text);
        List<string> tokens = [];
        for (CssToken token = tokenizer.Next(); token.Type != CssTokenType.Eof; token = tokenizer.Next())
        {
            tokens.Add(token.Type switch
            {
                CssTokenType.Whitespace => "Ws",
                CssTokenType.Ident or CssTokenType.Function or CssTokenType.AtKeyword or CssTokenType.String or CssTokenType.Url => $"{token.Type}({token.Value})",
                CssTokenType.Hash => token.Flag ? $"Hash({token.Value},id)" : $"Hash({token.Value})",
                CssTokenType.Number or CssTokenType.Percentage => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{token.Type}({token.Number})"),
                CssTokenType.Dimension => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{token.Type}({token.Number}{token.Value})"),
                CssTokenType.Delim => $"Delim({token.Delim})",
                _ => token.Type.ToString(),
            });
        }

        Assert.AreEqual(expected, string.Join(' ', tokens));
    }
}
