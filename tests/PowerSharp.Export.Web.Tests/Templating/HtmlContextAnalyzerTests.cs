// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Export.Web.Templating;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Export.Web.Tests.Templating;

/// <summary>
/// Tests of the compile-time escaping contexts of the template language (T30.12.02, FR-WEB-202, spec 30 sections 6.4 and 6.9): every context, every
/// place where a value is a compile error, the URL scheme rules, foreign content and <c>select</c>, sections and partials, the end of a template, error
/// positions and robustness. Expected contexts are written out by hand from the WHATWG tokenizer states, as <see cref="Expect"/> strings built in the
/// test, not by the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-WEB-202")]
public sealed class HtmlContextAnalyzerTests
{
    private static readonly DiagnosticCode s_ps3015 = DiagnosticCode.Parse("PS3015");

    // ------------------------------------------------------------------ helpers

    private static ParsedTemplate Parse(string text)
    {
        bool ok = TemplateParser.TryParse("page.html", text, out ParsedTemplate? template, out TemplateSyntaxError? error);
        Assert.IsTrue(ok, error?.ToString());
        return template!;
    }

    private static HtmlContextAnalysis Analyze(string text)
    {
        bool ok = HtmlContextAnalyzer.TryAnalyze(Parse(text), out HtmlContextAnalysis? analysis, out TemplateSyntaxError? error);
        Assert.IsTrue(ok, "Expected the template to be accepted: " + text + Environment.NewLine + error);
        Assert.IsNull(error);
        Assert.IsNotNull(analysis);
        return analysis;
    }

    private static string Contexts(string text)
    {
        return string.Join(" | ", Analyze(text).Values.Select(static entry => entry.Context.ToString()));
    }

    private static TemplateSyntaxError Reject(string text)
    {
        bool ok = HtmlContextAnalyzer.TryAnalyze(Parse(text), out HtmlContextAnalysis? analysis, out TemplateSyntaxError? error);
        Assert.IsFalse(ok, "Expected the template to be rejected: " + text);
        Assert.IsNull(analysis);
        Assert.IsNotNull(error);
        Assert.AreEqual(s_ps3015, error.Descriptor.Code, error.ToString());
        Assert.AreEqual("page.html", error.Key);
        return error;
    }

    private static void RejectWith(string text, string messagePart)
    {
        TemplateSyntaxError error = Reject(text);
        StringAssert.Contains(error.Message, messagePart, error.ToString());
    }

    // The expected contexts, built independently of HtmlValueContext.ToString.
    private static class Expect
    {
        public const string Text = "Text";

        public static string Rcdata(string element)
        {
            return "EscapableRawText(" + element + ")";
        }

        public static string Attr(string element, string attribute, char quote = '"')
        {
            return "AttributeValue(" + element + "." + attribute + "," + quote + ")";
        }

        public static string Url(string element, string attribute, string position, char quote = '"')
        {
            return "UrlAttributeValue(" + element + "." + attribute + "," + quote + "," + position + ")";
        }

        public static string StyleAttr(string element, char quote = '"')
        {
            return "StyleAttributeValue(" + element + ".style," + quote + ")";
        }

        public static string Json()
        {
            return "ScriptJson(script)";
        }

        public static string Css()
        {
            return "StyleBody(style)";
        }
    }

    // ------------------------------------------------------------------ text and escapable raw text

    [TestMethod]
    public void Text_ValuesInHtmlText_AreText()
    {
        Assert.AreEqual(Expect.Text, Contexts("<p>{{title}}</p>"));
        Assert.AreEqual(Expect.Text, Contexts("{{title}}"));
        Assert.AreEqual(string.Join(" | ", Enumerable.Repeat(Expect.Text, 5)), Contexts("<p>{{json a}} {{url b}} {{css c}} {{resource d}} {{{svg}}}</p>"));
        Assert.AreEqual(Expect.Text, Contexts("<template><p>{{x}}</p></template>"));
        Assert.AreEqual(Expect.Text, Contexts("a < b {{x}}"), "'<' followed by a space is text");
        Assert.AreEqual(Expect.Text, Contexts("<p>&amp; &{{x}}</p>"), "a character reference does not change the state");
        Assert.AreEqual(Expect.Text, Contexts("<!DOCTYPE html><html><body>{{x}}</body></html>"));
    }

    [TestMethod]
    public void Text_TitleAndTextarea_AreEscapableRawText()
    {
        Assert.AreEqual(Expect.Rcdata("title"), Contexts("<title>{{deck.title}}</title>"));
        Assert.AreEqual(Expect.Rcdata("textarea"), Contexts("<TEXTAREA rows=\"3\">{{notes}}</textarea>"));

        // Markup inside title is text, so the value is text of the title and not an attribute.
        Assert.AreEqual(Expect.Rcdata("title"), Contexts("<title><a href=\"{{x}}\"></title>"));
        Assert.AreEqual(Expect.Rcdata("title") + " | " + Expect.Text, Contexts("<title>a</titlex>{{x}}</title >{{y}}"));
        RejectWith("<title>{{{x}}}</title>", "trusted HTML");
        RejectWith("<title>a<{{x}}</title>", "cannot follow '<'");
        RejectWith("<title>a</{{x}}</title>", "cannot follow '<'");
        RejectWith("<title>a</tit{{x}}</title>", "cannot follow '<'");
    }

    // ------------------------------------------------------------------ attributes

    [TestMethod]
    public void Attribute_QuotedValues_AreAttributeValues()
    {
        Assert.AreEqual(Expect.Attr("p", "title"), Contexts("<p title=\"{{a}}\">"));
        Assert.AreEqual(Expect.Attr("p", "title", '\''), Contexts("<p title='{{a}}'>"));
        Assert.AreEqual(Expect.Attr("p", "class") + " | " + Expect.Attr("p", "class"), Contexts("<P CLASS = \"x {{a}} y {{b}}\">"));
        Assert.AreEqual(Expect.Attr("input", "value") + " | " + Expect.Attr("input", "data-id"), Contexts("<input disabled value=\"{{a}}\" data-id=\"{{b}}\"/>"));
        Assert.AreEqual(Expect.Attr("p", "title"), Contexts("<p title=\"{{json a}}\">"), "every helper is allowed in a plain attribute");
        Assert.AreEqual(Expect.Attr("p", "title") + " | " + Expect.Text, Contexts("<p title=\"{{t}}>b\">{{a}}</p>"));
        Assert.AreEqual(Expect.Attr("meta", "content"), Contexts("<meta name=\"description\" content=\"{{deck.title}}\">"));
    }

    [TestMethod]
    public void Attribute_StyleAttribute_TakesOnlyCss()
    {
        Assert.AreEqual(Expect.StyleAttr("div"), Contexts("<div style=\"color: {{css color}}\"></div>"));
        Assert.AreEqual(Expect.StyleAttr("rect", '\''), Contexts("<svg><rect style='fill:{{css c}}'/></svg>"));
        RejectWith("<div style=\"color: {{color}}\"></div>", "css helper");
        RejectWith("<div style=\"{{url u}}\"></div>", "css helper");
    }

    [TestMethod]
    public void Attribute_ValueWhereANameOrAnUnquotedValueGoes_IsRejected()
    {
        const string Name = "attribute name";
        RejectWith("<p {{x}}>", Name);
        RejectWith("<p {{x}}=\"1\">", Name);
        RejectWith("<p data-{{x}}=\"1\">", Name);
        RejectWith("<p title=\"a\"{{x}}>", Name);
        RejectWith("<p title=\"a\" {{x}}>", Name);
        RejectWith("<br/{{x}}>", Name);
        RejectWith("<p title {{x}}>", Name);

        const string Unquoted = "quoted value";
        RejectWith("<p title={{x}}>", Unquoted);
        RejectWith("<p title= {{x}}>", Unquoted);
        RejectWith("<p title=a{{x}}>", Unquoted);
    }

    [TestMethod]
    public void Attribute_ValueInATagNameOrAfterLessThan_IsRejected()
    {
        RejectWith("<{{x}}>", "name of a tag");
        RejectWith("</{{x}}>", "name of a tag");
        RejectWith("<p{{x}}>", "part of a tag name");
        RejectWith("<h{{x}}>", "part of a tag name");
        RejectWith("</p{{x}}>", "part of a tag name");
        RejectWith("</p title=\"{{x}}\">", "end tag");
    }

    [TestMethod]
    public void Attribute_EventHandlersAndDangerousAttributes_AreRejected()
    {
        RejectWith("<p onclick=\"{{x}}\">", "event handler");
        RejectWith("<p ONMOUSEOVER='{{x}}'>", "event handler");
        RejectWith("<svg onload=\"{{x}}\"></svg>", "event handler");
        RejectWith("<iframe srcdoc=\"{{x}}\"></iframe>", "srcdoc");
        RejectWith("<iframe sandbox=\"{{x}}\"></iframe>", "'sandbox'");
        RejectWith("<p xmlns:x=\"{{x}}\">", "'xmlns:x'");
        RejectWith("<base href=\"{{x}}\">", "<base>");
        RejectWith("<object><param name=\"movie\" value=\"{{x}}\"></object>", "<param>");
        RejectWith("<svg><a><set attributeName=\"href\" to=\"{{x}}\"/></a></svg>", "<set>");
        RejectWith("<svg><animate values=\"{{x}}\"/></svg>", "<animate>");
        RejectWith("<script type=\"{{x}}\"></script>", "<script>");
        RejectWith("<script nonce=\"{{x}}\"></script>", "'nonce'");
        RejectWith("<link rel=\"{{x}}\" href=\"a.css\">", "<link>");
        RejectWith("<p title=\"{{{x}}}\">", "trusted HTML");
    }

    [TestMethod]
    public void Attribute_MetaHttpEquivContent_IsRejectedInEitherOrder()
    {
        RejectWith("<meta http-equiv=\"refresh\" content=\"0;url={{x}}\">", "http-equiv");
        RejectWith("<meta content=\"0;url={{x}}\" http-equiv=\"refresh\">", "http-equiv");
        RejectWith("<meta http-equiv=\"{{x}}\" content=\"1\">", "'http-equiv'");
        RejectWith("<meta charset=\"{{x}}\">", "'charset'");
    }

    // ------------------------------------------------------------------ URL attributes

    [TestMethod]
    public void Url_ValueThatStartsTheUrl_IsStart()
    {
        Assert.AreEqual(Expect.Url("a", "href", "Start"), Contexts("<a href=\"{{link}}\">x</a>"));
        Assert.AreEqual(Expect.Url("a", "href", "Start"), Contexts("<a href=\"  {{url link}}\">x</a>"));
        Assert.AreEqual(Expect.Url("img", "src", "Start", '\''), Contexts("<img src='{{resource image}}'>"));
        Assert.AreEqual(Expect.Url("video", "poster", "Start"), Contexts("<video poster=\"{{p}}\"></video>"));
        Assert.AreEqual(Expect.Url("form", "action", "Start"), Contexts("<form action=\"{{p}}\"></form>"));
        Assert.AreEqual(Expect.Url("button", "formaction", "Start"), Contexts("<button formaction=\"{{p}}\"></button>"));
        Assert.AreEqual(Expect.Url("blockquote", "cite", "Start"), Contexts("<blockquote cite=\"{{p}}\"></blockquote>"));
        Assert.AreEqual(Expect.Url("a", "xlink:href", "Start"), Contexts("<svg><a xlink:href=\"{{p}}\"></a></svg>"));
        Assert.AreEqual(Expect.Url("a", "href", "Start"), Contexts("<a href=\"{{p}}/index.html\">x</a>"));
        Assert.AreEqual(Expect.Url("a", "href", "Start") + " | " + Expect.Url("a", "href", "Part"), Contexts("<a href=\"{{base}}?q={{query}}\">x</a>"));
        Assert.AreEqual(Expect.Url("a", "href", "Start") + " | " + Expect.Url("a", "href", "Part"), Contexts("<a href=\"{{base}}#{{id}}\">x</a>"));
    }

    [TestMethod]
    public void Url_ValueAfterAPrefixThatFixesTheScheme_IsPart()
    {
        Assert.AreEqual(Expect.Url("a", "href", "Part"), Contexts("<a href=\"/slides/{{n}}.html\">x</a>"));
        Assert.AreEqual(Expect.Url("a", "href", "Part"), Contexts("<a href=\"./slide{{n}}.html\">x</a>"));
        Assert.AreEqual(Expect.Url("a", "href", "Part"), Contexts("<a href=\"#{{id}}\">x</a>"));
        Assert.AreEqual(Expect.Url("a", "href", "Part"), Contexts("<a href=\"?page={{n}}\">x</a>"));
        Assert.AreEqual(Expect.Url("a", "href", "Part"), Contexts("<a href=\"page_{{n}}\">x</a>"), "'_' cannot be part of a scheme");
        Assert.AreEqual(Expect.Url("a", "href", "Part") + " | " + Expect.Url("a", "href", "Part"), Contexts("<a href=\"https://{{host}}/{{path}}\">x</a>"));
        Assert.AreEqual(Expect.Url("a", "href", "Part"), Contexts("<a href=\"HTTP://x/{{path}}\">x</a>"));
        Assert.AreEqual(Expect.Url("a", "href", "Part"), Contexts("<a href=\"mailto:{{address}}\">x</a>"));
        Assert.AreEqual(Expect.Url("a", "href", "Part"), Contexts("<a href=\"tel:{{n}}\">x</a>"));
        Assert.AreEqual(Expect.Url("a", "href", "Part"), Contexts("<a href=\"/a?x=1&amp;y={{y}}\">x</a>"));
        Assert.AreEqual(Expect.Url("img", "src", "Part"), Contexts("<img src=\"data:image/png;base64,{{data}}\">"));
    }

    [TestMethod]
    public void Url_ValueThatCouldChangeTheScheme_IsRejected()
    {
        const string Letters = "could become a scheme";
        RejectWith("<a href=\"java{{x}}\">", Letters);
        RejectWith("<a href=\"slide{{n}}.html\">", Letters);
        RejectWith("<a href=\" j{{x}}\">", Letters);

        const string Twice = "Two values";
        RejectWith("<a href=\"{{a}}{{b}}\">", Twice);
        RejectWith("<a href=\"{{a}} {{b}}\">", Twice);
        RejectWith("<a href=\"{{a}}\t{{b}}\">", Twice);

        const string Followed = "cannot be followed";
        RejectWith("<a href=\"{{a}}:alert(1)\">", Followed);
        RejectWith("<a href=\"{{a}}script:x\">", Followed);
        RejectWith("<a href=\"{{a}}\n:x\">", Followed);
        RejectWith("<a href=\"{{a}} :x\">", Followed);
        RejectWith("<a href=\"{{a}}&#58;x\">", Followed);
        RejectWith("<a href=\"{{a}}1\">", Followed);

        const string Policy = "does not allow";
        RejectWith("<a href=\"javascript:{{x}}\">", Policy);
        RejectWith("<a href=\"JavaScript:void({{x}})\">", Policy);
        RejectWith("<a href=\"java\tscript:{{x}}\">", Policy);
        RejectWith("<a href=\"vbscript:{{x}}\">", Policy);
        RejectWith("<a href=\"data:image/png,{{x}}\">", Policy);
        RejectWith("<img src=\"data:text/html,{{x}}\">", Policy);
        RejectWith("<a href=\"abcdefghijklmnopqrstuvwxyz:{{x}}\">", Policy);

        RejectWith("<img src=\"data:{{x}}\">", "after the comma");
        RejectWith("<img src=\"data:image/png{{x}}\">", "after the comma");

        const string Ambiguous = "character reference";
        RejectWith("<a href=\"&#106;avascript:{{x}}\">", Ambiguous);
        RejectWith("<a href=\"java&#09;script:{{x}}\">", Ambiguous);
        RejectWith("<a href=\"java script:{{x}}\">", Ambiguous);
        RejectWith("<a href=\"java\u0001script:{{x}}\">", Ambiguous);
    }

    [TestMethod]
    public void Url_HelpersOtherThanUrlAndResource_AreRejected()
    {
        RejectWith("<a href=\"{{json x}}\">", "json and css");
        RejectWith("<a href=\"/{{css x}}\">", "json and css");
        Assert.AreEqual(Expect.Url("a", "href", "Start") + " | " + Expect.Url("a", "href", "Part"), Contexts("<a href=\"{{url x}}?{{resource y}}\">"));
    }

    [TestMethod]
    public void Url_Srcset_StartsAgainAfterACommaAndEndsAtWhiteSpace()
    {
        Assert.AreEqual(Expect.Url("img", "srcset", "Start") + " | " + Expect.Url("img", "srcset", "Start"), Contexts("<img srcset=\"{{a}} 1x, {{b}} 2x\">"));
        Assert.AreEqual(Expect.Url("img", "srcset", "Part"), Contexts("<img srcset=\"img/{{a}}.png 2x\">"));
        Assert.AreEqual(Expect.Url("source", "srcset", "Start") + " | " + Expect.Url("source", "srcset", "Part"), Contexts("<source srcset=\"{{a}} {{w}}w\">"));
        Assert.AreEqual(Expect.Url("img", "srcset", "Start"), Contexts("<img srcset=\"/a.png 1x,{{b}} 2x\">"), "after a comma the value is read as a new URL, the stricter reading");
        RejectWith("<img srcset=\"{{a}}x\">", "cannot be followed");
    }

    [TestMethod]
    public void Url_ElementsThatLoadCode_TakeOnlyTheResourceHelper()
    {
        Assert.AreEqual(Expect.Url("script", "src", "Start"), Contexts("<script src=\"{{resource assets.js}}\"></script>"));
        Assert.AreEqual(Expect.Url("link", "href", "Start"), Contexts("<link rel=\"stylesheet\" href=\"{{resource assets.css}}\">"));
        Assert.AreEqual(Expect.Url("iframe", "src", "Start") + " | " + Expect.Attr("iframe", "title"), Contexts("<iframe src=\"{{resource page}}\" title=\"{{t}}\"></iframe>"));
        Assert.AreEqual(Expect.Url("object", "data", "Start"), Contexts("<object data=\"{{resource media}}\"></object>"));
        const string Resource = "resource helper";
        RejectWith("<script src=\"{{x}}\"></script>", Resource);
        RejectWith("<script src=\"{{url x}}\"></script>", Resource);
        RejectWith("<link rel=\"stylesheet\" href=\"{{x}}\">", Resource);
        RejectWith("<iframe src=\"{{x}}\"></iframe>", Resource);
        RejectWith("<embed src=\"{{x}}\">", Resource);
        RejectWith("<object data=\"{{x}}\"></object>", Resource);
        RejectWith("<object type=\"{{x}}\"></object>", "'type'");
    }

    // ------------------------------------------------------------------ script and style

    [TestMethod]
    public void Script_JsonDataBlock_TakesOnlyJson()
    {
        Assert.AreEqual(Expect.Json(), Contexts("<script type=\"application/json\">{{json timeline}}</script>"));
        Assert.AreEqual(Expect.Json(), Contexts("<script id=\"t\" type=' Application/JSON '>{\"a\": {{json a}}}</script>"));
        Assert.AreEqual(Expect.Json(), Contexts("<script type=application/ld+json>{{json a}}</script>"));
        Assert.AreEqual(Expect.Json() + " | " + Expect.Text, Contexts("<script type=\"application/json\">{{json a}}</script><p>{{b}}</p>"));
        Assert.AreEqual(Expect.Json() + " | " + Expect.Text, Contexts("<script type=\"application/json\">\"</scriptx>\" < </ {{json a}}</SCRIPT >{{b}}"));
        Assert.AreEqual(Expect.Json(), Contexts("<script type=\"application/json\" type=\"module\">{{json a}}</script>"), "the first type counts");

        const string NotData = "JSON data block";
        RejectWith("<script>{{json a}}</script>", NotData);
        RejectWith("<script type=\"module\">{{json a}}</script>", NotData);
        RejectWith("<script type=\"importmap\">{{json a}}</script>", NotData);
        RejectWith("<script type=\"application/json; charset=utf-8\">{{json a}}</script>", NotData);
        RejectWith("<script type>{{json a}}</script>", NotData);
        RejectWith("<script type=\"module\" type=\"application/json\">{{json a}}</script>", NotData);
        RejectWith("<script type=\"application&#47;json\">{{json a}}</script>", NotData);
        RejectWith("<script>var x = \"{{a}}\";</script>", NotData);

        const string Helper = "json helper";
        RejectWith("<script type=\"application/json\">{{a}}</script>", Helper);
        RejectWith("<script type=\"application/json\">{{{a}}}</script>", Helper);
        RejectWith("<script type=\"application/json\">{{css a}}</script>", Helper);

        RejectWith("<script type=\"application/json\">a<{{json a}}</script>", "cannot follow '<'");
        RejectWith("<script type=\"application/json\"><!--</script>", "'<!--'");
        RejectWith("<script><!-- x --></script>", "'<!--'");
        Assert.AreEqual(Expect.Text, Contexts("<script>if (a <!b) {}</script>{{x}}"), "'<!' without '--' is script text");
    }

    [TestMethod]
    public void Style_Body_TakesOnlyCss()
    {
        Assert.AreEqual(Expect.Css(), Contexts("<style>.a { color: {{css color}}; }</style>"));
        Assert.AreEqual(Expect.Css() + " | " + Expect.Text, Contexts("<style>a:after{content:\"</stylex>\"}{{css c}}</style>{{x}}"));
        RejectWith("<style>.a { color: {{color}}; }</style>", "css helper");
        RejectWith("<style>{{json a}}</style>", "css helper");
        RejectWith("<style>a</{{css x}}</style>", "cannot follow '<'");
    }

    [TestMethod]
    public void RawText_OtherRawTextElements_TakeNoValues()
    {
        const string Raw = "raw text";
        RejectWith("<xmp>{{x}}</xmp>", Raw);
        RejectWith("<iframe>{{x}}</iframe>", Raw);
        RejectWith("<noembed>{{x}}</noembed>", Raw);
        RejectWith("<noframes>{{x}}</noframes>", Raw);
        RejectWith("<noscript><p>{{x}}</p></noscript>", Raw);
        Assert.AreEqual(Expect.Text, Contexts("<noscript><p title=\"</noscript>\">{{x}}"), "noscript is read with scripting on, as raw text");
        RejectWith("<plaintext>", "<plaintext>");
        RejectWith("<frameset></frameset>", "<frameset>");
    }

    // ------------------------------------------------------------------ comments and declarations

    [TestMethod]
    public void Comments_ValuesInside_AreRejected()
    {
        const string Comment = "comment";
        RejectWith("<!-- {{x}} -->", Comment);
        RejectWith("<!--{{x}}-->", Comment);
        RejectWith("<!-- a -- {{x}} -->", Comment);
        RejectWith("<!-- a --!{{x}}-->", Comment);
        RejectWith("<!-{{x}}->", Comment);
        RejectWith("<!{{x}}>", Comment);
        RejectWith("<!DOCTYPE {{x}}>", Comment);
        RejectWith("<!doctype html {{x}}>", Comment);
        RejectWith("<?xml {{x}}?>", Comment);
        RejectWith("</ {{x}}>", Comment);
        RejectWith("<!-- <!-- {{x}} -->", Comment);
    }

    [TestMethod]
    public void Comments_EveryWayOfEnding_ReturnsToText()
    {
        Assert.AreEqual(Expect.Text, Contexts("<!-- a -->{{x}}"));
        Assert.AreEqual(Expect.Text, Contexts("<!-->{{x}}"));
        Assert.AreEqual(Expect.Text, Contexts("<!--->{{x}}"));
        Assert.AreEqual(Expect.Text, Contexts("<!-- a --!>{{x}}"));
        Assert.AreEqual(Expect.Text, Contexts("<!-- a <!-->{{x}}"));
        Assert.AreEqual(Expect.Text, Contexts("<!-- a --->{{x}}"));
        Assert.AreEqual(Expect.Text, Contexts("<!---->{{x}}"));
        Assert.AreEqual(Expect.Text, Contexts("<!x>{{x}}"));
        Assert.AreEqual(Expect.Text, Contexts("<?x>{{x}}"));
        Assert.AreEqual(Expect.Text, Contexts("</ x>{{x}}"));
        Assert.AreEqual(Expect.Text, Contexts("</>{{x}}"));
        Assert.AreEqual(Expect.Text, Contexts("<!DOCTYPE html PUBLIC \"a\">{{x}}"));
    }

    [TestMethod]
    public void Comments_CdataSection_IsRejected()
    {
        RejectWith("<svg><![CDATA[ x ]]></svg>", "CDATA");
        RejectWith("<p><![CDATA[ x ]]></p>", "CDATA");
        Assert.AreEqual(Expect.Text, Contexts("<![cdata[ x ]>{{x}}"), "only the exact '[CDATA[' is a CDATA section; this is a bogus comment");
    }

    [TestMethod]
    public void Comments_TemplateCommentTags_AreTransparent()
    {
        Assert.AreEqual(Expect.Json(), Contexts("<scr{{! split }}ipt type=\"application/json\">{{json x}}</script>"));
        Assert.AreEqual(Expect.Attr("p", "title"), Contexts("<p title=\"a{{! c }}{{x}}\">"));
        RejectWith("<!{{! c }}-- {{x}} -->", "comment");
    }

    // ------------------------------------------------------------------ foreign content and select

    [TestMethod]
    public void Foreign_RawTextElementsInsideSvg_HoldOnlyText()
    {
        Assert.AreEqual(Expect.Rcdata("title"), Contexts("<svg><title>{{t}}</title></svg>"));
        Assert.AreEqual(Expect.Css(), Contexts("<svg><style>.a{fill:{{css c}}}</style></svg>"));
        Assert.AreEqual(Expect.Json(), Contexts("<math><mi><script type=\"application/json\">{{json a}}</script></mi></math>"));
        Assert.AreEqual(Expect.Url("a", "href", "Start"), Contexts("<svg><a href=\"{{u}}\"><text>x</text></a></svg>"));
        Assert.AreEqual(Expect.Text, Contexts("<svg><text>{{t}}</text></svg>"));

        const string Strict = "foreign or HTML";
        RejectWith("<svg><title><a href=\"{{x}}\"></a></title></svg>", Strict);
        RejectWith("<svg><title>a</b></title></svg>", Strict);
        RejectWith("<svg><style>a<b</style></svg>", Strict);
        RejectWith("<svg><style>a</ b</style></svg>", Strict);
        RejectWith("<svg><desc></desc><textarea>a<br></textarea></svg>", Strict);
        RejectWith("<math><svg></svg><title><i></title></math>", Strict);

        // A self-closing <svg/> is not entered, and </svg> leaves it.
        Assert.AreEqual(Expect.Rcdata("title"), Contexts("<svg/><title><b>{{t}}</b></title>"));
        Assert.AreEqual(Expect.Rcdata("title"), Contexts("<svg></svg><title><b>{{t}}</b></title>"));
    }

    [TestMethod]
    public void Select_RawTextElementsInside_AreRejected()
    {
        Assert.AreEqual(Expect.Text, Contexts("<select><option>{{x}}</option></select>"));
        Assert.AreEqual(Expect.Json(), Contexts("<select><script type=\"application/json\">{{json x}}</script></select>"));
        RejectWith("<select><style></style></select>", "<select>");
        RejectWith("<select><title>a</title></select>", "<select>");
        Assert.AreEqual(Expect.Css(), Contexts("<select></select><style>{{css x}}</style>"));
    }

    // ------------------------------------------------------------------ sections

    [TestMethod]
    public void Sections_SameContextOnEveryPath_IsAccepted()
    {
        Assert.AreEqual(
            Expect.Attr("li", "title") + " | " + Expect.Text,
            Contexts("<ul>{{#each items}}<li title=\"{{t}}\">{{n}}</li>{{/each}}</ul>"));
        Assert.AreEqual(Expect.Text, Contexts("<input type=\"checkbox\" {{#if c}}checked{{/if}}>{{x}}"));
        Assert.AreEqual(Expect.Attr("div", "class"), Contexts("<div class=\"{{#each c}}{{this}} {{/each}}\"></div>"));
        Assert.AreEqual(Expect.Text + " | " + Expect.Text, Contexts("{{#if a}}<b>{{x}}{{else}}<i>{{y}}{{/if}}</b>"));
        Assert.AreEqual(Expect.Url("a", "href", "Part"), Contexts("<a href=\"/{{#each p}}{{this}}/{{/each}}\">x</a>"));
        Assert.AreEqual(Expect.Text, Contexts("{{^items}}<p>{{x}}</p>{{/if}}{{#with deck}}{{/with}}"));
        Assert.AreEqual(Expect.Url("a", "href", "Start"), Contexts("<a {{#if b}}target=\"_blank\" {{/if}}href=\"{{u}}\">x</a>"));
        Assert.AreEqual(Expect.Attr("p", "title"), Contexts("{{#each x}}<p title=\"{{y}}\" {{/each}}>"));
    }

    [TestMethod]
    public void Sections_DifferentContextOnTwoPaths_IsRejected()
    {
        const string Diverging = "different HTML context";
        RejectWith("<a {{#if c}}href{{else}}title{{/if}}=\"{{x}}\">", Diverging);
        RejectWith("{{#if c}}<p title=\"{{/if}}{{x}}", Diverging);
        RejectWith("<a href=\"{{#each p}}{{this}}/{{/each}}\">x</a>", Diverging);
        RejectWith("<a href=\"{{#if c}}/a/{{/if}}{{x}}\">x</a>", Diverging);
        RejectWith("{{#if a}}<script type=\"application/json\">{{else}}<script>{{/if}}{{json x}}</script>", "JSON data block");
        RejectWith("{{#if a}}<style>{{/if}}{{css x}}</style>", Diverging);
    }

    [TestMethod]
    public void Sections_EachBodyThatNeverSettles_IsRejected()
    {
        RejectWith("{{#each x}}<a{{/each}}>", "each time it repeats");
        TemplateSyntaxError error = Reject("<p>\n  {{#each x}}<a{{/each}}></p>");
        Assert.AreEqual(2, error.Line);
        Assert.AreEqual(3, error.Column);
    }

    [TestMethod]
    public void Sections_EndingInsideATag_IsRejectedAtTheEnd()
    {
        RejectWith("{{#if a}}<p title=\"x{{/if}}", "ends inside a tag");
        RejectWith("{{#each a}}<!--{{/each}}", "ends inside a comment");
    }

    [TestMethod]
    public void Sections_DeepNesting_IsAnalyzed()
    {
        var text = new StringBuilder();
        for (int i = 0; i < 64; i++)
        {
            text.Append(i % 2 == 0 ? "{{#if a}}<div title=\"{{t}}\">" : "{{#each b}}<span>{{x}}");
        }

        for (int i = 63; i >= 0; i--)
        {
            text.Append(i % 2 == 0 ? "</div>{{/if}}" : "</span>{{/each}}");
        }

        HtmlContextAnalysis analysis = Analyze(text.ToString());
        Assert.HasCount(64, analysis.Values);
    }

    // ------------------------------------------------------------------ partials and the end of a template

    [TestMethod]
    public void Partials_OnlyInHtmlText()
    {
        Assert.AreEqual(Expect.Text, Contexts("<p>{{> header}}{{x}}</p>{{#each a}}{{> item}}{{/each}}"));
        const string Partial = "partial";
        RejectWith("<p title=\"{{> x}}\">", Partial);
        RejectWith("<p {{> x}}>", Partial);
        RejectWith("<script type=\"application/json\">{{> x}}</script>", Partial);
        RejectWith("<title>{{> x}}</title>", Partial);
        RejectWith("<!-- {{> x}} -->", Partial);
        RejectWith("<svg>{{> x}}</svg>", Partial);
        RejectWith("<select>{{> x}}</select>", Partial);
        RejectWith("{{#if a}}<p title=\"{{/if}}{{> x}}", Partial);
    }

    [TestMethod]
    public void End_TemplateMustEndInHtmlText()
    {
        Assert.AreEqual(string.Empty, Contexts("<div><p>open elements are fine"));
        Assert.AreEqual(string.Empty, Contexts(string.Empty));

        TemplateSyntaxError tag = Reject("<p>a</p>\n  <p title=\"x");
        StringAssert.Contains(tag.Message, "inside a tag");
        Assert.AreEqual((2, 3), (tag.Line, tag.Column));

        TemplateSyntaxError raw = Reject("x <script type=\"application/json\">{}");
        StringAssert.Contains(raw.Message, "<script>");
        Assert.AreEqual((1, 3), (raw.Line, raw.Column));

        TemplateSyntaxError svg = Reject("<div>\r\n<svg><svg></svg>");
        StringAssert.Contains(svg.Message, "<svg>");
        Assert.AreEqual((2, 1), (svg.Line, svg.Column));

        TemplateSyntaxError select = Reject("\n\n\t<select>");
        StringAssert.Contains(select.Message, "<select>");
        Assert.AreEqual((3, 2), (select.Line, select.Column));

        RejectWith("<!-- open", "comment");
        RejectWith("<", "inside a tag");
        RejectWith("<textarea>", "<textarea>");
    }

    // ------------------------------------------------------------------ positions, order and robustness

    [TestMethod]
    public void Errors_CarryTheLineAndColumnOfTheValueOrTheCharacter()
    {
        TemplateSyntaxError value = Reject("<p>\r\n  <a onclick=\"{{x}}\">");
        Assert.AreEqual(2, value.Line);
        Assert.AreEqual(15, value.Column);
        Assert.AreEqual(19, value.Position.Offset);

        TemplateSyntaxError cdata = Reject("a\nb\r\ncdef<![CDATA[");
        Assert.AreEqual(3, cdata.Line);
        Assert.AreEqual(5, cdata.Column);

        TemplateSyntaxError following = Reject("{{x}}\n<a href=\"{{a}}b\">");
        Assert.AreEqual(2, following.Line);
        Assert.AreEqual(15, following.Column);

        TemplateSyntaxError meta = Reject("<meta content=\"{{x}}\" http-equiv=\"refresh\">");
        Assert.AreEqual(43, meta.Column);

        StringAssert.StartsWith(value.ToString(), "PS3015: template 'page.html', line 2, column 15: ");
    }

    [TestMethod]
    public void Analysis_ListsEveryValueOnceInTemplateOrder()
    {
        ParsedTemplate template = Parse("<a href=\"{{a}}\">{{b}}</a>{{#each c}}<p title=\"{{d}}\">{{e}}</p>{{/each}}<script type=\"application/json\">{{json f}}</script>");
        Assert.IsTrue(HtmlContextAnalyzer.TryAnalyze(template, out HtmlContextAnalysis? analysis, out _));
        Assert.AreEqual("page.html", analysis.Key);
        Assert.AreEqual("a,b,d,e,f", string.Join(',', analysis.Values.Select(static entry => entry.Node.Path.ToString())));

        var section = (SectionNode)template.Nodes[5];
        var d = (ValueNode)section.Body[1];
        Assert.IsTrue(analysis.TryGetContext(d, out HtmlValueContext context));
        Assert.AreEqual(new HtmlValueContext(HtmlValueContextKind.AttributeValue, "p", "title", '"', UrlValuePosition.None), context);

        ParsedTemplate other = Parse("{{d}}");
        Assert.IsFalse(analysis.TryGetContext((ValueNode)other.Nodes[0], out _));
    }

    [TestMethod]
    public void Robustness_EveryShortCombinationOfPiecesAnalyzesWithoutThrowing()
    {
        string[] pieces =
        [
            "<", ">", "/", "!", "-", "\"", "'", "=", " ", "a", "p", "script", "style", "title", "svg", "select", "href", "on", "&", ":", "[CDATA[",
            "{{x}}", "{{json x}}", "{{css x}}", "{{{x}}}", "{{> p}}", "{{#if a}}", "{{else}}", "{{/if}}", "{{#each b}}", "{{/each}}", "{{! c }}",
        ];

        int accepted = 0;
        int rejected = 0;
        var random = new Random(30_12_02);
        for (int run = 0; run < 20_000; run++)
        {
            var text = new StringBuilder();
            int count = random.Next(1, 12);
            for (int i = 0; i < count; i++)
            {
                text.Append(pieces[random.Next(pieces.Length)]);
            }

            if (!TemplateParser.TryParse("fuzz", text.ToString(), out ParsedTemplate? template, out _))
            {
                continue;
            }

            if (HtmlContextAnalyzer.TryAnalyze(template, out HtmlContextAnalysis? analysis, out TemplateSyntaxError? error))
            {
                accepted++;
                Assert.IsNotNull(analysis);
            }
            else
            {
                rejected++;
                Assert.IsNotNull(error);
                Assert.IsGreaterThanOrEqualTo(1, error.Line);
                Assert.IsGreaterThanOrEqualTo(1, error.Column);
            }
        }

        Assert.IsGreaterThan(100, accepted);
        Assert.IsGreaterThan(100, rejected);
    }

    [TestMethod]
    public void Robustness_LargeTemplate_IsAnalyzedInLinearWork()
    {
        var text = new StringBuilder();
        for (int i = 0; i < 10_000; i++)
        {
            text.Append("<p title=\"{{t}}\">{{#if a}}<b>{{x}}</b>{{/if}}</p>\n");
        }

        HtmlContextAnalysis analysis = Analyze(text.ToString());
        Assert.HasCount(20_000, analysis.Values);
    }

    [TestMethod]
    public void Robustness_LongNamesAndSchemes_AreCut()
    {
        string longName = new('a', 500);
        Assert.AreEqual(Expect.Attr(new string('x', 64), new string('a', 64)), Contexts("<" + new string('x', 500) + " " + longName + "=\"{{v}}\">"));
        Assert.AreEqual(Expect.Text, Contexts("<script type=\"application/json" + new string(' ', 200) + "x\"></script>{{v}}"));
        RejectWith("<script type=\"application/json" + new string(' ', 200) + "x\">{{json v}}</script>", "JSON data block");
    }
}
