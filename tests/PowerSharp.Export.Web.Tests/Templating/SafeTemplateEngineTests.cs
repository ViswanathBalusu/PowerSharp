// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Export.Web.Templating;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Export;
using PowerSharp.Testing;

namespace PowerSharp.Export.Web.Tests.Templating;

/// <summary>
/// Tests of the renderer of the safe template engine (T30.12.03, FR-WEB-201, FR-WEB-204, FR-WEB-205, spec 30 sections 6.9 and 8): paths, sections,
/// partials, the truthiness table, the helpers, trusted HTML, strict mode, the limits, and an XSS corpus in every escaping context. Every expected
/// output is written out by hand from the escaping rules of HTML, URLs, CSS and JSON; none is produced by the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-WEB-201")]
[Requirement("FR-WEB-204")]
[Requirement("FR-WEB-205")]
public sealed class SafeTemplateEngineTests
{
    private static readonly DiagnosticCode s_ps3014 = DiagnosticCode.Parse("PS3014");

    private static readonly DiagnosticCode s_ps3016 = DiagnosticCode.Parse("PS3016");

    private static readonly DiagnosticCode s_ps3002 = DiagnosticCode.Parse("PS3002");

    // ------------------------------------------------------------------ helpers

    private static WebValue S(string text)
    {
        return WebValue.From(text);
    }

    private static WebValue N(double number)
    {
        return WebValue.From(number);
    }

    private static WebValue Arr(params WebValue[] items)
    {
        return WebValue.Array(items);
    }

    private static WebValue Obj(params (string Name, WebValue Value)[] members)
    {
        return WebValue.Object(members.Select(static m => new KeyValuePair<string, WebValue>(m.Name, m.Value)));
    }

    private static WebValue Trusted(string html)
    {
        return WebValue.Trusted(new TrustedHtml(html));
    }

    private static SafeTemplate Compile(string text, string key = "page.html")
    {
        bool ok = SafeTemplateEngine.TryCompile(key, text, out SafeTemplate? template, out TemplateSyntaxError? error);
        Assert.IsTrue(ok, error?.ToString());
        return template!;
    }

    private static string Render(string text, WebValue model)
    {
        return Render(Compile(text), new TemplateRenderInput(model));
    }

    private static string Render(SafeTemplate template, TemplateRenderInput input)
    {
        bool ok = template.TryRender(input, out string? output, out TemplateRenderError? error);
        Assert.IsTrue(ok, error?.ToString());
        Assert.IsNull(error);
        return output!;
    }

    private static TemplateRenderError Fail(SafeTemplate template, TemplateRenderInput input, DiagnosticCode code)
    {
        bool ok = template.TryRender(input, out string? output, out TemplateRenderError? error);
        Assert.IsFalse(ok, "Expected the render to fail, but it wrote: " + output);
        Assert.IsNull(output);
        Assert.IsNotNull(error);
        Assert.AreEqual(code, error.Descriptor.Code, error.ToString());
        return error;
    }

    private static TemplateRenderInput Strict(WebValue model)
    {
        return new TemplateRenderInput(model) { Strict = true };
    }

    // ------------------------------------------------------------------ paths

    [TestMethod]
    public void Paths_DotAndThis_ResolveOverTheModel()
    {
        WebValue model = Obj(("deck", Obj(("title", S("Deck")), ("author", Obj(("name", S("Ann")))))), ("items", Arr(S("a"), S("b"))));

        Assert.AreEqual("Deck|Ann|Deck", Render("{{deck.title}}|{{deck.author.name}}|{{this.deck.title}}", model));
        Assert.AreEqual("[]", Render("[{{items.length}}{{deck.title.x}}{{nothing}}{{deck.nothing.deeper}}]", model), "Misses render as nothing; arrays have no members.");
    }

    [TestMethod]
    public void Each_SetsThisIndexFirstAndLast()
    {
        WebValue model = Obj(("items", Arr(S("a"), S("b"), S("c"))));

        Assert.AreEqual("0:aF;1:b;2:cL;", Render("{{#each items}}{{@index}}:{{this}}{{#if @first}}F{{/if}}{{#if @last}}L{{/if}};{{/each}}", model));
        Assert.AreEqual("true", Render("{{#each items}}{{#if @first}}{{@first}}{{/if}}{{/each}}", model));
    }

    [TestMethod]
    public void Parent_IsTheValueOutsideTheInnermostEachOrWith_AndIfKeepsTheValue()
    {
        WebValue model = Obj(
            ("title", S("T")),
            ("items", Arr(Obj(("name", S("x")), ("flag", WebValue.True)), Obj(("name", S("y")), ("flag", WebValue.True)))),
            ("deck", Obj(("title", S("D")))));

        Assert.AreEqual("T-x;T-y;", Render("{{#each items}}{{../title}}-{{name}};{{/each}}", model));
        Assert.AreEqual("T-x;T-y;", Render("{{#each items}}{{#if flag}}{{../title}}-{{name}};{{/if}}{{/each}}", model));
        Assert.AreEqual("D/T", Render("{{#with deck}}{{title}}/{{../title}}{{/with}}", model));
        Assert.AreEqual("[]", Render("[{{../title}}]", model), "At the top there is no outer value.");
    }

    [TestMethod]
    public void Index_ReadsTheInnermostEach_ThroughWith()
    {
        WebValue model = Obj(("rows", Arr(Obj(("cells", Arr(S("a"), S("b")))), Obj(("cells", Arr(S("c")))))));

        Assert.AreEqual("0,1,|0,|", Render("{{#each rows}}{{#each cells}}{{@index}},{{/each}}|{{/each}}", model));
        Assert.AreEqual("01", Render("{{#each rows}}{{#with this}}{{@index}}{{/with}}{{/each}}", model));
        Assert.AreEqual("[]", Render("[{{@index}}{{@first}}{{@last}}]", model), "Outside #each they are misses.");
    }

    [TestMethod]
    public void Storage_GlobalAndLocal_AreRead()
    {
        SafeTemplate template = Compile("{{@global.color}}/{{@local.n}}/{{@local.missing}}");
        var input = new TemplateRenderInput(WebValue.Null)
        {
            Global = new Dictionary<string, WebValue> { ["color"] = S("red") },
            Local = new Dictionary<string, WebValue> { ["n"] = N(3) },
        };

        Assert.AreEqual("red/3/", Render(template, input));
        Assert.AreEqual("//", Render(template, new TemplateRenderInput(WebValue.Null)), "No storage is no value.");
    }

    // ------------------------------------------------------------------ sections and truthiness

    public static IEnumerable<object[]> TruthinessTable()
    {
        yield return ["null", WebValue.Null, false];
        yield return ["empty text", S(string.Empty), false];
        yield return ["text", S("x"), true];
        yield return ["text 0", S("0"), true];
        yield return ["zero", N(0), false];
        yield return ["negative zero", N(-0.0), false];
        yield return ["one", N(1), true];
        yield return ["fraction", N(0.5), true];
        yield return ["false", WebValue.False, false];
        yield return ["true", WebValue.True, true];
        yield return ["empty array", Arr(), false];
        yield return ["array", Arr(WebValue.Null), true];
        yield return ["empty object", Obj(), true];
        yield return ["empty trusted HTML", Trusted(string.Empty), false];
        yield return ["trusted HTML", Trusted("<b>"), true];
        yield return ["JSON false", WebValue.Json(Encoding.UTF8.GetBytes("false")), true];
    }

    [TestMethod]
    [DynamicData(nameof(TruthinessTable))]
    public void Truthiness_FollowsTheTableOfSection69(string name, WebValue value, bool truthy)
    {
        string output = Render("{{#if v}}T{{else}}F{{/if}}{{^v}}I{{/if}}{{#with v}}W{{/with}}", Obj(("v", value)));

        Assert.AreEqual(truthy ? "TW" : "FI", output, name);
        Assert.AreEqual(truthy, value.IsTruthy, name);
    }

    [TestMethod]
    public void Missing_IsFalsy()
    {
        Assert.AreEqual("FI", Render("{{#if v}}T{{else}}F{{/if}}{{^v}}I{{/if}}{{#with v}}W{{/with}}{{#each v}}E{{/each}}", Obj()));
    }

    [TestMethod]
    public void Each_OverEmptyOrNonArray_RendersNothing()
    {
        Assert.AreEqual("[]", Render("[{{#each v}}x{{/each}}]", Obj(("v", Arr()))));
        Assert.AreEqual("[]", Render("[{{#each v}}x{{/each}}]", Obj(("v", S("abc")))));
        Assert.AreEqual("[]", Render("[{{#each v}}x{{/each}}]", Obj(("v", Obj(("a", S("b")))))));
    }

    [TestMethod]
    public void Sections_NestDeeply()
    {
        WebValue model = Obj(("a", WebValue.True), ("b", Arr(Obj(("c", Obj(("x", S("1"))))), Obj(("c", Obj(("x", S("2"))))))));

        Assert.AreEqual("12", Render("{{#if a}}{{#each b}}{{#with c}}{{x}}{{/with}}{{/each}}{{/if}}", model));
    }

    // ------------------------------------------------------------------ partials

    [TestMethod]
    public void Partial_RendersWithTheCurrentValueAndScope()
    {
        SafeTemplate page = Compile("<main>{{#each items}}{{> item}}{{/each}}</main>");
        SafeTemplate item = Compile("<p>{{@index}} {{name}} {{../title}}</p>", "item");
        var input = new TemplateRenderInput(Obj(("title", S("T")), ("items", Arr(Obj(("name", S("a"))), Obj(("name", S("b")))))))
        {
            Partials = name => name == "item" ? item : null,
        };

        Assert.AreEqual("<main><p>0 a T</p><p>1 b T</p></main>", Render(page, input));
    }

    [TestMethod]
    public void Partial_Missing_FailsWithPS3014()
    {
        SafeTemplate page = Compile("a\n{{> nowhere}}");

        TemplateRenderError error = Fail(page, new TemplateRenderInput(WebValue.Null), s_ps3014);
        Assert.AreEqual("page.html", error.Key);
        Assert.AreEqual(2, error.Line);
        Assert.AreEqual(1, error.Column);
        StringAssert.Contains(error.Message, "nowhere");
    }

    [TestMethod]
    public void Partial_RecursionStopsAtTheDepthLimit()
    {
        SafeTemplate self = Compile("x{{> self}}", "self");
        var input = new TemplateRenderInput(WebValue.Null) { Partials = _ => self };

        TemplateRenderError error = Fail(self, input, s_ps3016);
        Assert.AreEqual("self", error.Key);
        StringAssert.Contains(error.Message, "16");

        // Depth 2 allows a partial inside a partial, and no deeper.
        SafeTemplate page = Compile("p{{> a}}");
        SafeTemplate a = Compile("a{{> b}}", "a");
        SafeTemplate b = Compile("b", "b");
        SafeTemplate c = Compile("c{{> b}}", "c");
        Func<string, SafeTemplate?> lookup = name => name switch { "a" => a, "b" => b, _ => c };
        TemplateRenderLimits limits = TemplateRenderLimits.Default with { MaxPartialDepth = 2 };
        Assert.AreEqual("pab", Render(page, new TemplateRenderInput(WebValue.Null) { Partials = lookup, Limits = limits }));
        Assert.AreEqual("pab", Render(page, new TemplateRenderInput(WebValue.Null) { Partials = lookup, Limits = limits with { MaxPartialDepth = 3 } }));
        Fail(Compile("p{{> c}}{{> c}}"), new TemplateRenderInput(WebValue.Null) { Partials = lookup, Limits = limits with { MaxPartialDepth = 1 } }, s_ps3016);
    }

    // ------------------------------------------------------------------ trusted HTML

    [TestMethod]
    public void TripleBraces_WriteTrustedHtmlVerbatim()
    {
        Assert.AreEqual("<div><svg><g/></svg>&lt;svg&gt;&lt;g/&gt;&lt;/svg&gt;</div>", Render("<div>{{{svg}}}{{svg}}</div>", Obj(("svg", Trusted("<svg><g/></svg>")))));
        Assert.AreEqual("<div></div>", Render("<div>{{{svg}}}{{{missing}}}</div>", Obj(("svg", WebValue.Null))));
    }

    [TestMethod]
    [DataRow("text")]
    [DataRow("number")]
    [DataRow("json")]
    [DataRow("array")]
    public void TripleBraces_RejectEveryOtherValue_WithPS3014(string kind)
    {
        WebValue value = kind switch
        {
            "text" => S("<script>alert(1)</script>"),
            "number" => N(1),
            "json" => WebValue.Json(Encoding.UTF8.GetBytes("{}")),
            _ => Arr(),
        };
        SafeTemplate template = Compile("<div>\n  {{{v}}}</div>");

        TemplateRenderError error = Fail(template, new TemplateRenderInput(Obj(("v", value))), s_ps3014);
        Assert.AreEqual(2, error.Line);
        Assert.AreEqual(3, error.Column);
        Assert.DoesNotContain("alert", error.Message, "Model values stay out of messages.");
    }

    // ------------------------------------------------------------------ strict mode

    [TestMethod]
    public void Strict_ReportsMissesWithKeyLineAndColumn()
    {
        SafeTemplate template = Compile("a\n  {{deck.missing}}");

        Assert.AreEqual("a\n  ", Render(template, new TemplateRenderInput(Obj(("deck", Obj())))));
        TemplateRenderError error = Fail(template, Strict(Obj(("deck", Obj()))), s_ps3014);
        Assert.AreEqual("page.html", error.Key);
        Assert.AreEqual(2, error.Line);
        Assert.AreEqual(3, error.Column);
        StringAssert.Contains(error.Message, "deck.missing");
        StringAssert.StartsWith(error.ToString(), "PS3014: template 'page.html', line 2, column 3: ");
    }

    [TestMethod]
    [DataRow("{{#if x}}a{{/if}}")]
    [DataRow("{{^x}}a{{/if}}")]
    [DataRow("{{#each x}}a{{/each}}")]
    [DataRow("{{#with x}}a{{/with}}")]
    [DataRow("{{json x}}")]
    [DataRow("{{url x}}")]
    [DataRow("{{css x}}")]
    [DataRow("{{resource x}}")]
    [DataRow("{{{x}}}")]
    [DataRow("{{@index}}")]
    [DataRow("{{../x}}")]
    [DataRow("{{@global.x}}")]
    public void Strict_ReportsAMissInEveryConstruct(string text)
    {
        SafeTemplate template = Compile(text);

        _ = Render(template, new TemplateRenderInput(Obj()));
        Fail(template, Strict(Obj()), s_ps3014);
    }

    [TestMethod]
    public void Strict_ReportsArraysWhereTextIsWritten_AndNonArraysInEach()
    {
        WebValue model = Obj(("o", Obj()), ("a", Arr()), ("s", S("x")), ("z", WebValue.Null));

        Assert.AreEqual("[][]", Render("[{{o}}][{{a}}]", model));
        Fail(Compile("{{o}}"), Strict(model), s_ps3014);
        Fail(Compile("{{a}}"), Strict(model), s_ps3014);
        Fail(Compile("{{#each s}}x{{/each}}"), Strict(model), s_ps3014);
        Assert.AreEqual("[]", Render(Compile("[{{#each z}}x{{/each}}{{z}}{{{z}}}]"), Strict(model)), "Null is a value, not a miss.");
    }

    [TestMethod]
    public void Strict_InAPartial_NamesThePartial()
    {
        SafeTemplate item = Compile("\n{{gone}}", "item");
        var input = new TemplateRenderInput(Obj()) { Strict = true, Partials = _ => item };

        TemplateRenderError error = Fail(Compile("{{> item}}"), input, s_ps3014);
        Assert.AreEqual("item", error.Key);
        Assert.AreEqual(2, error.Line);
    }

    // ------------------------------------------------------------------ scalars and numbers

    [TestMethod]
    public void Scalars_HaveInvariantTextForms()
    {
        // The test hosts run in globalization-invariant mode, so the forms are checked against the invariant rules written out here.
        WebValue model = Obj(("a", N(1.5)), ("b", N(3)), ("c", N(-0.25)), ("d", N(1e21)), ("e", WebValue.True), ("f", WebValue.False), ("g", WebValue.Null));

        Assert.AreEqual("1.5 3 -0.25 1E+21 true false ", Render("{{a}} {{b}} {{c}} {{d}} {{e}} {{f}} {{g}}", model));
    }

    // ------------------------------------------------------------------ XSS corpus per context

    [TestMethod]
    [DataRow("<script>alert(1)</script>", "&lt;script&gt;alert(1)&lt;/script&gt;")]
    [DataRow("<img src=x onerror=alert(1)>", "&lt;img src=x onerror=alert(1)&gt;")]
    [DataRow("&lt;script&gt;", "&amp;lt;script&amp;gt;")]
    [DataRow("\"'`", "\"'`")]
    [DataRow("a\u0000b\r\nc", "a\uFFFDb\nc")]
    public void Xss_Text(string value, string expected)
    {
        Assert.AreEqual("<p>" + expected + "</p>", Render("<p>{{v}}</p>", Obj(("v", S(value)))));
    }

    [TestMethod]
    public void Xss_TitleAndTextarea_CannotEndTheElement()
    {
        WebValue model = Obj(("v", S("</title><script>alert(1)</script>")));

        Assert.AreEqual("<title>&lt;/title&gt;&lt;script&gt;alert(1)&lt;/script&gt;</title>", Render("<title>{{v}}</title>", model));
        Assert.AreEqual("<textarea>&lt;/title&gt;&lt;script&gt;alert(1)&lt;/script&gt;</textarea>", Render("<textarea>{{v}}</textarea>", model));
    }

    [TestMethod]
    public void Xss_DoubleQuotedAttribute()
    {
        WebValue model = Obj(("v", S("\" onmouseover=\"alert(1)\" x='<&>")));

        Assert.AreEqual("<p title=\"&quot; onmouseover=&quot;alert(1)&quot; x='&lt;&amp;&gt;\"></p>", Render("<p title=\"{{v}}\"></p>", model));
    }

    [TestMethod]
    public void Xss_SingleQuotedAttribute_EscapesTheQuote()
    {
        WebValue model = Obj(("v", S("' onmouseover='alert(1)' x=\"")));

        Assert.AreEqual("<p title='&#39; onmouseover=&#39;alert(1)&#39; x=&quot;'></p>", Render("<p title='{{v}}'></p>", model));
    }

    [TestMethod]
    [DataRow("javascript:alert(1)", "")]
    [DataRow("  JaVaScRiPt:alert(1)", "")]
    [DataRow("java\tscript:alert(1)", "")]
    [DataRow("vbscript:msgbox(1)", "")]
    [DataRow("data:text/html,<script>alert(1)</script>", "")]
    [DataRow("data:image/png;base64,AAAA", "")]
    [DataRow("&#106;avascript:alert(1)", "")]
    [DataRow("https://example.com/a b?x=1&y=\"2\"", "https://example.com/a%20b?x=1&amp;y=%222%22")]
    [DataRow("/page?q=<script>", "/page?q=%3Cscript%3E")]
    [DataRow("#top", "#top")]
    [DataRow("mailto:a@example.com", "mailto:a@example.com")]
    public void Xss_UrlAttributeStart_PassesTheUrlPolicy(string value, string expected)
    {
        Assert.AreEqual("<a href=\"" + expected + "\">x</a>", Render("<a href=\"{{v}}\">x</a>", Obj(("v", S(value)))));
    }

    [TestMethod]
    public void Xss_UrlAttributeStart_ReportsTheDroppedUrl()
    {
        var sink = new CollectingDiagnosticsSink();
        var input = new TemplateRenderInput(Obj(("v", S("javascript:alert(1)")))) { Reporter = new DiagnosticsReporter(sink) };

        Assert.AreEqual("<a href=\"\">x</a>", Render(Compile("<a href=\"{{v}}\">x</a>"), input));
        Assert.HasCount(1, sink.Diagnostics);
        Assert.AreEqual(s_ps3002, sink.Diagnostics[0].Code);
        Assert.DoesNotContain("alert", sink.Diagnostics[0].Message);
    }

    [TestMethod]
    public void Xss_ResourceAttribute_AllowsImageDataButNotHtmlData()
    {
        Assert.AreEqual("<img src=\"data:image/png;base64,AAAA\">", Render("<img src=\"{{v}}\">", Obj(("v", S("data:image/png;base64,AAAA")))));
        Assert.AreEqual("<img src=\"\">", Render("<img src=\"{{v}}\">", Obj(("v", S("data:text/html;base64,AAAA")))));
    }

    [TestMethod]
    [DataRow("javascript:alert(1)", "javascript:alert(1)")]
    [DataRow("\"><script>alert(1)</script>", "%22%3E%3Cscript%3Ealert(1)%3C/script%3E")]
    [DataRow("a b&c", "a%20b&amp;c")]
    public void Xss_UrlAttributePart_IsPercentEncoded(string value, string expected)
    {
        Assert.AreEqual("<a href=\"/search?q=" + expected + "\">x</a>", Render("<a href=\"/search?q={{v}}\">x</a>", Obj(("v", S(value)))));
    }

    [TestMethod]
    public void Xss_SingleQuotedUrl_EscapesTheQuote()
    {
        Assert.AreEqual("<a href='/a&#39;b'>x</a>", Render("<a href='{{v}}'>x</a>", Obj(("v", S("/a'b")))));
    }

    [TestMethod]
    public void Xss_Srcset_ValueStaysOneUrl()
    {
        WebValue model = Obj(("a", S("/x.png 2x, javascript:alert(1)")), ("b", S("y,z w")));

        Assert.AreEqual(
            "<img srcset=\"/x.png%202x%2C%20javascript:alert(1) 1x, /i/y%2Cz%20w.png 2x\">",
            Render("<img srcset=\"{{a}} 1x, /i/{{b}}.png 2x\">", model));
    }

    [TestMethod]
    public void Xss_StyleAttribute_CssIsAQuotedString()
    {
        WebValue model = Obj(("v", S("a\"}<")));

        Assert.AreEqual("<p style=\"font-family: &quot;a\\22 \\7d \\3c &quot;\"></p>", Render("<p style=\"font-family: {{css v}}\"></p>", model));
        Assert.AreEqual("<p style='font-family: &quot;a\\22 \\7d \\3c &quot;'></p>", Render("<p style='font-family: {{css v}}'></p>", model));
    }

    [TestMethod]
    public void Xss_StyleBody_CssCannotCloseTheElement()
    {
        WebValue model = Obj(("v", S("</style><script>")));

        Assert.AreEqual("<style>.a{font-family:\"\\3c \\2f style\\3e \\3c script\\3e \";}</style>", Render("<style>.a{font-family:{{css v}};}</style>", model));
    }

    [TestMethod]
    [DataRow("javascript:alert(1)")]
    [DataRow("data:text/css,*{}")]
    [DataRow("VBScript:x")]
    public void Xss_Css_StringsThatTheUrlPolicyRefusesAreDropped(string value)
    {
        var sink = new CollectingDiagnosticsSink();
        var input = new TemplateRenderInput(Obj(("v", S(value)))) { Reporter = new DiagnosticsReporter(sink) };

        Assert.AreEqual("<style>.a{background:url();}</style>", Render(Compile("<style>.a{background:url({{css v}});}</style>"), input));
        Assert.HasCount(1, sink.Diagnostics);
        Assert.AreEqual(s_ps3002, sink.Diagnostics[0].Code);
    }

    [TestMethod]
    public void Css_NumbersAndBoundResources()
    {
        WebValue image = Obj(("name", S("a b")));
        var input = new TemplateRenderInput(Obj(("w", N(12.5)), ("img", image), ("t", WebValue.True)))
        {
            ResourcePath = value => ReferenceEquals(value, image) ? "images/a b.png" : null,
            OutputPath = "slides/s1.html",
        };

        Assert.AreEqual(
            "<p style=\"width:12.5px;background:url(&quot;../images/a%20b.png&quot;);content:&quot;true&quot;\"></p>",
            Render(Compile("<p style=\"width:{{css w}}px;background:{{css img}};content:{{css t}}\"></p>"), input));
    }

    [TestMethod]
    public void Xss_ScriptJson_CannotCloseTheScriptOrOpenAComment()
    {
        WebValue model = Obj(("d", Obj(("s", S("</script><!--x-->")), ("n", N(1)), ("b", WebValue.True), ("a", Arr(WebValue.Null, S("\u2028\u2029&"))), ("e", Obj()))));

        Assert.AreEqual(
            "<script type=\"application/json\">{\"s\":\"\\u003c/script\\u003e\\u003c!--x--\\u003e\",\"n\":1,\"b\":true,\"a\":[null,\"\\u2028\\u2029\\u0026\"],\"e\":{}}</script>",
            Render("<script type=\"application/json\">{{json d}}</script>", model));
    }

    [TestMethod]
    public void Json_WritesJsonValuesHardenedAndTrustedHtmlAsAString()
    {
        WebValue model = Obj(
            ("j", WebValue.Json(Encoding.UTF8.GetBytes("{\"a\":\"</script>\",\"b\":[1,2]}"))),
            ("t", Trusted("<b>x</b>")));

        Assert.AreEqual(
            "<script type=\"application/json\">[{\"a\":\"\\u003c/script\\u003e\",\"b\":[1,2]},\"\\u003cb\\u003ex\\u003c/b\\u003e\",null]</script>",
            Render("<script type=\"application/json\">[{{json j}},{{json t}},{{json missing}}]</script>", model));
    }

    [TestMethod]
    public void Json_InTextAndAttributes_IsEscapedForTheContext()
    {
        WebValue model = Obj(("v", S("a<b\"c")));

        Assert.AreEqual("<p data-x=\"&quot;a\\u003cb\\&quot;c&quot;\">\"a\\u003cb\\\"c\"</p>", Render("<p data-x=\"{{json v}}\">{{json v}}</p>", model));
    }

    [TestMethod]
    public void Url_HelperChecksTheValueInAnyContext()
    {
        WebValue model = Obj(("bad", S("javascript:alert(1)")), ("good", S("https://a.example/c d")));

        Assert.AreEqual("<p data-u=\"\">[] https://a.example/c%20d</p>", Render("<p data-u=\"{{url bad}}\">[{{url bad}}] {{url good}}</p>", model));
        Assert.AreEqual("<a href=\"/x/javascript:alert(1)\">x</a>", Render("<a href=\"/x/{{bad}}\">x</a>", model), "A plain value after a path cannot change the scheme.");
        Assert.AreEqual("<a href=\"/x/\">x</a>", Render("<a href=\"/x/{{url bad}}\">x</a>", model), "The url helper always applies the policy.");
    }

    [TestMethod]
    public void Resource_WritesTheRelativeUrlOfTheBoundFile()
    {
        WebValue script = Obj(("kind", S("js")));
        WebValue image = Obj(("kind", S("png")));
        SafeTemplate template = Compile("<script src=\"{{resource js}}\"></script><img src=\"{{resource img}}\" alt=\"{{resource img}}\">{{resource other}}");
        var input = new TemplateRenderInput(Obj(("js", script), ("img", image), ("other", S("x"))))
        {
            ResourcePath = value => ReferenceEquals(value, script) ? "assets/player 1.js" : ReferenceEquals(value, image) ? "slides/img/a%.png" : null,
            OutputPath = "slides/s1.html",
        };

        Assert.AreEqual("<script src=\"../assets/player%201.js\"></script><img src=\"img/a%25.png\" alt=\"img/a%25.png\">", Render(template, input));
        Fail(template, new TemplateRenderInput(input.Model) { Strict = true, ResourcePath = input.ResourcePath }, s_ps3014);
    }

    // ------------------------------------------------------------------ limits

    [TestMethod]
    public void Limit_OutputBytes_CountsUtf8()
    {
        SafeTemplate template = Compile("{{v}}");
        TemplateRenderLimits limits = TemplateRenderLimits.Default with { MaxOutputBytes = 10 };

        Assert.AreEqual("ééééé", Render(template, new TemplateRenderInput(Obj(("v", S("ééééé")))) { Limits = limits }));
        TemplateRenderError error = Fail(template, new TemplateRenderInput(Obj(("v", S("éééééé")))) { Limits = limits }, s_ps3016);
        StringAssert.Contains(error.Message, "10 bytes");

        var writer = new StringWriter(CultureInfo.InvariantCulture);
        Assert.IsFalse(Compile("0123456789A").TryRender(new TemplateRenderInput(WebValue.Null) { Limits = limits }, writer, out _));
        Assert.AreEqual(string.Empty, writer.ToString(), "Nothing is written past the limit.");
    }

    [TestMethod]
    public void Limit_OutputBytes_StopsAJsonDagEarly()
    {
        // Each level doubles the JSON: 2^40 leaves would never fit, and the writer must stop at the budget instead of building it.
        WebValue value = S("x");
        for (int i = 0; i < 40; i++)
        {
            value = Arr(value, value);
        }

        var input = new TemplateRenderInput(Obj(("v", value))) { Limits = TemplateRenderLimits.Default with { MaxOutputBytes = 1 << 20 } };
        Fail(Compile("<script type=\"application/json\">{{json v}}</script>"), input, s_ps3016);
    }

    [TestMethod]
    public void Limit_Iterations_CountEveryEachItem()
    {
        WebValue items = Arr(S("a"), S("b"), S("c"));
        SafeTemplate template = Compile("{{#each items}}{{#each ../items}}x{{/each}}{{/each}}");
        WebValue model = Obj(("items", items));

        Assert.AreEqual("xxxxxxxxx", Render(template, new TemplateRenderInput(model) { Limits = TemplateRenderLimits.Default with { MaxIterations = 12 } }));
        Fail(template, new TemplateRenderInput(model) { Limits = TemplateRenderLimits.Default with { MaxIterations = 11 } }, s_ps3016);
    }

    [TestMethod]
    public void Limit_Steps_BoundPartialsThatRenderNothing()
    {
        // f0 calls f1 four times, f1 calls f2 four times, and so on to f10, which is empty: 4^10 partial calls within the depth limit, and no output.
        var partials = new Dictionary<string, SafeTemplate>();
        for (int i = 0; i < 10; i++)
        {
            string next = "{{> f" + (i + 1).ToString(CultureInfo.InvariantCulture) + "}}";
            partials["f" + i.ToString(CultureInfo.InvariantCulture)] = Compile(next + next + next + next, "f" + i.ToString(CultureInfo.InvariantCulture));
        }

        partials["f10"] = Compile(string.Empty, "f10");
        var input = new TemplateRenderInput(WebValue.Null) { Partials = name => partials.GetValueOrDefault(name), Limits = TemplateRenderLimits.Default with { MaxSteps = 100_000 } };

        TemplateRenderError error = Fail(partials["f0"], input, s_ps3016);
        StringAssert.Contains(error.Message, "100000");
    }

    [TestMethod]
    public void Limits_OutOfRange_Throw()
    {
        SafeTemplate template = Compile("x");

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => template.TryRender(new TemplateRenderInput(WebValue.Null) { Limits = default }, out string? _, out _));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => template.TryRender(new TemplateRenderInput(WebValue.Null) { Limits = TemplateRenderLimits.Default with { MaxPartialDepth = -1 } }, out string? _, out _));
    }

    [TestMethod]
    public void Cancellation_StopsALongRender()
    {
        using var source = new CancellationTokenSource();
        source.Cancel();
        var items = WebValue.Array(Enumerable.Repeat(S("x"), 10_000));
        var input = new TemplateRenderInput(Obj(("items", items))) { CancellationToken = source.Token };

        Assert.ThrowsExactly<OperationCanceledException>(() => Compile("{{#each items}}{{this}}{{/each}}").TryRender(input, out string? _, out _));
    }

    // ------------------------------------------------------------------ compile and determinism

    [TestMethod]
    public void Compile_ReportsParseAndContextErrors()
    {
        Assert.IsFalse(SafeTemplateEngine.TryCompile("k", "{{#if a}}", out SafeTemplate? template, out TemplateSyntaxError? error));
        Assert.IsNull(template);
        Assert.AreEqual(DiagnosticCode.Parse("PS3015"), error!.Descriptor.Code);

        Assert.IsFalse(SafeTemplateEngine.TryCompile("k", "<p onclick=\"{{x}}\"></p>", out _, out error));
        Assert.AreEqual(DiagnosticCode.Parse("PS3015"), error!.Descriptor.Code);
    }

    [TestMethod]
    public void Render_IsDeterministic()
    {
        SafeTemplate template = Compile("<a href=\"{{u}}\" title='{{t}}'>{{#each xs}}{{this}}{{/each}}</a><script type=\"application/json\">{{json this}}</script>");
        WebValue model = Obj(("u", S("https://x.example/ü")), ("t", S("it's")), ("xs", Arr(N(1), N(2.5))));

        string first = Render(template, new TemplateRenderInput(model));
        Assert.AreEqual(first, Render(template, new TemplateRenderInput(model)));
        Assert.AreEqual(
            "<a href=\"https://x.example/%C3%BC\" title='it&#39;s'>12.5</a><script type=\"application/json\">{\"u\":\"https://x.example/ü\",\"t\":\"it's\",\"xs\":[1,2.5]}</script>",
            first);
    }

    // ------------------------------------------------------------------ WebValue and TrustedHtml

    [TestMethod]
    public void WebValue_RejectsNonFiniteNumbersDuplicateMembersAndBadJson()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => WebValue.From(double.NaN));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => WebValue.From(double.PositiveInfinity));
        Assert.ThrowsExactly<ArgumentException>(() => Obj(("a", S("1")), ("a", S("2"))));
        Assert.ThrowsExactly<ArgumentException>(() => WebValue.Json(Encoding.UTF8.GetBytes("{")));
        Assert.ThrowsExactly<ArgumentException>(() => WebValue.Json(Encoding.UTF8.GetBytes("1 2")));
        Assert.ThrowsExactly<ArgumentException>(() => WebValue.Json(ReadOnlyMemory<byte>.Empty));
        Assert.ThrowsExactly<ArgumentException>(() => WebValue.Json(new byte[] { 0x22, 0xC3, 0x22 }));
        Assert.ThrowsExactly<ArgumentNullException>(() => new TrustedHtml(null!));
    }

    [TestMethod]
    public void WebValue_ExposesItsContent()
    {
        byte[] json = Encoding.UTF8.GetBytes("[1]");
        WebValue obj = Obj(("b", S("2")), ("a", N(1)));

        Assert.AreEqual(WebValueKind.Object, obj.Kind);
        Assert.AreEqual("b,a", string.Join(",", obj.Members.Select(static m => m.Key)), "Members keep their order.");
        Assert.IsTrue(obj.TryGetMember("a", out WebValue a));
        Assert.IsTrue(a.TryGetNumber(out double number));
        Assert.AreEqual(1d, number);
        Assert.IsFalse(obj.TryGetMember("c", out WebValue c));
        Assert.AreSame(WebValue.Null, c);
        Assert.AreSame(WebValue.Null, WebValue.From((string?)null));
        Assert.AreSame(WebValue.Null, WebValue.Array([null]).Items[0]);
        Assert.IsTrue(S("t").TryGetText(out string text));
        Assert.AreEqual("t", text);
        Assert.IsTrue(WebValue.From(true).TryGetBoolean(out bool flag));
        Assert.IsTrue(flag);
        Assert.IsTrue(Trusted("<i>").TryGetTrustedHtml(out TrustedHtml html));
        Assert.AreEqual("<i>", html.Html);
        CollectionAssert.AreEqual(json, WebValue.Json(json).Utf8Json.ToArray());
        Assert.AreEqual(WebValueKind.Json, WebValue.Json(json).Kind);
        Assert.IsEmpty(S("x").Items);
        Assert.IsEmpty(S("x").Members);
    }
}
