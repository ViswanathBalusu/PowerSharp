// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using PowerSharp.Export.Web.Templating;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// The template language of the web exports (spec 30 section 6.9, T30.12.01 to T30.12.03): <see cref="TemplateParser"/>, the
/// <see cref="TemplateLexer"/> under it, the <see cref="HtmlContextAnalyzer"/> over the tree and the renderer of <see cref="SafeTemplate"/>, which
/// never throw for text. A template that parses must write a canonical text that parses to the same canonical text, and the analysis of the
/// canonical tree must agree with the analysis of the original (tags render nothing, so the HTML and every value's context are the same). A template
/// that compiles is rendered, with small limits and with itself as every partial, over a model whose texts carry markup (<c>&lt;x-pwn</c>), and
/// rendered again in strict mode: the output must never hold <c>&lt;x-pwn</c> unless the template text itself does, because model texts are always
/// escaped. The same renders run over a second model that is built from the words of the template itself (so its paths resolve: text, numbers,
/// Booleans, null, trusted HTML, JSON, nested objects, arrays and a wide array of 40 texts), and the limits of <see cref="WebTemplateLimits"/> are
/// held to what FR-WEB-206 says: a template over a tight size or nesting limit fails with <c>PS3016</c> exactly when it is over, a render over a tight
/// output limit fails with <c>PS3016</c> exactly when its output is longer, no render writes more than its output limit, and a render fails only with
/// <c>PS3014</c> or <c>PS3016</c>. A broken rule, or an exception of any kind, is a finding. The result counts the nodes of the tree.
/// </summary>
internal sealed class WebTemplateTarget : IFuzzTarget
{
    // The outcome of a template that parses but whose values stand where no escaping is safe (PS3015 from the analyzer).
    private const string ContextError = "context-error";

    // Markup that model texts carry; escaped output never holds it.
    private const string Marker = "<x-pwn";

    // Tight limits for the metamorphic checks: a template over 96 bytes or nested over 3 sections, and an output over 64 bytes, exceed them.
    private const int TightTemplateBytes = 96;

    private const int TightNesting = 3;

    private const long TightOutputBytes = 64;

    private const string Payload = "\"'><x-pwn onload=alert(1)>javascript:alert(1)</script></style></title><!--&lt;x-pwn&gt;\u2028";

    private static readonly WebValue s_image = Obj(("name", WebValue.From("<x-pwn>.png")));

    private static readonly WebValue s_model = BuildModel();

    private static readonly IReadOnlyDictionary<string, WebValue> s_global = new Dictionary<string, WebValue>(StringComparer.Ordinal)
    {
        ["color"] = WebValue.From("red;}</style><x-pwn>"),
        ["options"] = Obj(("a", WebValue.True)),
        ["x"] = WebValue.From(Payload),
    };

    private static readonly IReadOnlyDictionary<string, WebValue> s_local = new Dictionary<string, WebValue>(StringComparer.Ordinal)
    {
        ["image"] = s_image,
        ["x"] = WebValue.From("javascript:<x-pwn>"),
    };

    // The limits of a render, set through the public WebTemplateLimits record: small enough that a render of any template ends in milliseconds.
    private static readonly WebTemplateLimits s_webLimits = new()
    {
        MaxPartialDepth = 4,
        MaxOutputBytes = 1 << 20,
        MaxLoopIterations = 10_000,
        MaxSteps = 200_000,
    };

    private static readonly TemplateRenderLimits s_limits = s_webLimits.ToRenderLimits();


    private static readonly TemplateParseLimits s_tightParse = new WebTemplateLimits { MaxTemplateBytes = TightTemplateBytes, MaxNestingDepth = TightNesting }.ToParseLimits();

    public string Name => "web-template";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Text;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } = TextInput.Seeds(
        "<h1>{{deck.title}}</h1>",
        "{{#each slides}}<section id=\"s{{@index}}\">{{{svg}}}</section>{{/each}}",
        "{{#if notes}}{{{notes}}}{{else}}none{{/if}}{{^slides}}empty{{/if}}",
        "{{#with ../deck}}{{> header}}{{/with}}{{! a comment }}",
        "<a href=\"{{url link}}\">{{json this}} {{css @global.color}} {{resource @local.image}}</a>",
        "{{#if a}}{{#each b}}{{#with c}}{{x}}{{/with}}{{/each}}{{/if}}",
        "{{#if a}}{{else}}{{else}}{{/if}}",
        "{{{x}} {{@global}} {{../../a}} {{a..b}} {{! open",
        "<title>{{t}}</title><img srcset=\"{{a}} 1x, /i/{{b}}.png 2x\" style='color:{{css c}}'>",
        "<script type=\"application/json\">{{json timeline}}</script><style>.a{color:{{css c}}}</style>",
        "<svg><title>{{t}}</title><a xlink:href=\"https://x/{{p}}\"></a></svg><!-- {{bad}} -->",
        "<a {{#if c}}href{{else}}title{{/if}}=\"{{x}}\"><p onclick=\"{{y}}\" {{z}}>");

    public IReadOnlyList<string> Dictionary { get; } =
    [
        "{{", "}}", "{{{", "}}}", "{{#each ", "{{#if ", "{{#with ", "{{/each}}", "{{/if}}", "{{/with}}", "{{else}}", "{{^", "{{> ", "{{!", "json ",
        "url ", "css ", "resource ", "this", "../", "@index", "@first", "@last", "@global.", "@local.", ".", "-", "_", " ", "\n", "\r\n", "<",
        ">", "\"", "=", "<script>", "</script>", "<style>", "a", "x", "0", "'", "</", "<!--", "-->", "<!DOCTYPE ", "<![CDATA[", "<title>",
        "</title>", "<textarea>", "<svg>", "</svg>", "<math>", "<select>", "<noscript>", " href=\"", " src=\"", " srcset=\"", " style=\"",
        " onclick=\"", " type=\"application/json\"", "javascript:", "https://", "data:image/png,", "&#", ":", "/", "?", "#", ",",
    ];

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        string text = TextInput.Decode(input);
        bool tightParsed = TemplateParser.TryParse("fuzz", text, s_tightParse, out ParsedTemplate? tightTemplate, out TemplateSyntaxError? tightError);
        if (!TemplateParser.TryParse("fuzz", text, out ParsedTemplate? template, out TemplateSyntaxError? error))
        {
            if (tightParsed)
            {
                throw new InvalidOperationException("A template that parses under tight limits is rejected under the default limits: " + error.Message);
            }

            CheckError(error);
            CheckError(tightError!);
            return new FuzzRunResult(0, error.IsLimitExceeded ? TextInput.LimitExceeded : TextInput.SyntaxErrorAt(error.Position.Offset));
        }

        CheckTightParse(text, template, tightParsed, tightTemplate, tightError);

        string canonical = template.ToCanonicalString();
        if (!TemplateParser.TryParse("fuzz", canonical, out ParsedTemplate? again, out TemplateSyntaxError? againError))
        {
            throw new InvalidOperationException("The canonical text of a parsed template does not parse: " + againError.Message);
        }

        if (!string.Equals(canonical, again.ToCanonicalString(), StringComparison.Ordinal))
        {
            throw new InvalidOperationException("The canonical text of a template does not parse back to itself.");
        }

        string contexts = Analyze(template, out TemplateSyntaxError? contextError);
        if (!string.Equals(contexts, Analyze(again, out _), StringComparison.Ordinal))
        {
            throw new InvalidOperationException("The HTML contexts of a template and of its canonical text differ.");
        }

        int nodes = CountNodes(template.Nodes);
        string digest = canonical + "\n" + contexts;
        if (contextError is not null)
        {
            string outcome = contextError.IsLimitExceeded ? TextInput.LimitExceeded : ContextError + "@" + Engine.Bucket(contextError.Position.Offset).ToString(CultureInfo.InvariantCulture);
            return new FuzzRunResult(nodes, outcome, digest + "\n" + contextError);
        }

        if (!HtmlContextAnalyzer.TryAnalyze(template, out HtmlContextAnalysis? analysis, out _))
        {
            throw new InvalidOperationException("A template that was analyzed once is rejected the second time.");
        }

        var compiled = new SafeTemplate(template, analysis);
        bool markerInTemplate = text.Contains("x-pwn", StringComparison.OrdinalIgnoreCase);
        WebValue textModel = BuildTextModel(text);
        string loose = Render(compiled, s_model, strict: false, markerInTemplate, s_limits);
        string strict = Render(compiled, s_model, strict: true, markerInTemplate, s_limits);
        string looseText = Render(compiled, textModel, strict: false, markerInTemplate, s_limits);
        string strictText = Render(compiled, textModel, strict: true, markerInTemplate, s_limits);
        CheckTightOutput(compiled, s_model, markerInTemplate);
        CheckTightOutput(compiled, textModel, markerInTemplate);
        return new FuzzRunResult(
            nodes,
            string.Concat(TextInput.Ok, "-", loose.AsSpan(0, loose.IndexOf(':', StringComparison.Ordinal))),
            digest + "\n" + loose + "\n" + strict + "\n" + looseText + "\n" + strictText);
    }

    // Every template error is PS3015 or, for a limit, PS3016, with a position inside the text.
    private static void CheckError(TemplateSyntaxError error)
    {
        string code = error.Descriptor.Code.ToString();
        if (!string.Equals(code, error.IsLimitExceeded ? "PS3016" : "PS3015", StringComparison.Ordinal) || error.Line < 1 || error.Column < 1)
        {
            throw new InvalidOperationException("A template error has the wrong code or position: " + error);
        }
    }

    // The template size and nesting limits (FR-WEB-206) fail with PS3016 exactly when the template is over them: the template parsed under the default
    // limits, so it is over the tight ones if and only if it is longer than TightTemplateBytes bytes of UTF-8 or nested deeper than TightNesting.
    private static void CheckTightParse(string text, ParsedTemplate template, bool tightParsed, ParsedTemplate? tightTemplate, TemplateSyntaxError? tightError)
    {
        bool over = Encoding.UTF8.GetByteCount(text) > TightTemplateBytes || NestingDepth(template.Nodes) > TightNesting;
        if (tightParsed == over)
        {
            throw new InvalidOperationException(over
                ? "A template over the tight size or nesting limit is accepted."
                : "A template within the tight limits is rejected: " + tightError);
        }

        if (tightParsed)
        {
            if (!string.Equals(tightTemplate!.ToCanonicalString(), template.ToCanonicalString(), StringComparison.Ordinal))
            {
                throw new InvalidOperationException("The limits of a parse change its result.");
            }

            return;
        }

        CheckError(tightError!);
        if (!tightError!.IsLimitExceeded)
        {
            throw new InvalidOperationException("A template over a limit is not reported as PS3016: " + tightError);
        }
    }

    // Renders the template with itself as every partial; returns the outcome and a hash of the output. Throws when model markup reaches the output.
    private static string Render(SafeTemplate template, WebValue model, bool strict, bool markerInTemplate, TemplateRenderLimits limits)
    {
        using var writer = new StringWriter(CultureInfo.InvariantCulture);
        bool ok = RenderTo(template, model, strict, limits, writer, out TemplateRenderError? error);
        string output = writer.ToString();
        if (!markerInTemplate && output.Contains(Marker, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Markup of a model value reached the output unescaped" + (strict ? " in strict mode." : "."));
        }

        string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(output)));
        if (ok || error is null)
        {
            return "rendered:" + hash;
        }

        string kind = error.IsLimitExceeded ? "render-limit" : "render-error";
        return string.Concat(kind, ":", error.ToString(), ":", hash);
    }

    private static bool RenderTo(SafeTemplate template, WebValue model, bool strict, TemplateRenderLimits limits, StringWriter writer, out TemplateRenderError? error)
    {
        var input = new TemplateRenderInput(model)
        {
            Global = s_global,
            Local = s_local,
            Partials = _ => template,
            ResourcePath = static value => ReferenceEquals(value, s_image) ? "images/<x-pwn> a.png" : null,
            OutputPath = "slides/slide-1.html",
            Strict = strict,
            Limits = limits,
        };

        bool ok = template.TryRender(input, writer, out error);
        if (ok != (error is null))
        {
            throw new InvalidOperationException("A render reports success and an error together, or neither.");
        }

        if (error is not null)
        {
            string code = error.Descriptor.Code.ToString();
            if (!string.Equals(code, error.IsLimitExceeded ? "PS3016" : "PS3014", StringComparison.Ordinal) || error.Line < 1 || error.Column < 1)
            {
                throw new InvalidOperationException("A render error has the wrong code or position: " + error);
            }
        }

        if (Encoding.UTF8.GetByteCount(writer.ToString()) > limits.MaxOutputBytes)
        {
            throw new InvalidOperationException("A render wrote more than its output limit.");
        }

        return ok;
    }

    // The output limit (FR-WEB-206) fails with PS3016 exactly when the output is longer: the same render under a limit of TightOutputBytes either gives the
    // same output (when that is no longer than the limit) or fails with PS3016 after writing at most the limit. Renders that fail for another reason
    // before the limit is reached have no output to compare and are skipped.
    private static void CheckTightOutput(SafeTemplate template, WebValue model, bool markerInTemplate)
    {
        using var full = new StringWriter(CultureInfo.InvariantCulture);
        if (!RenderTo(template, model, strict: false, s_limits, full, out _))
        {
            return;
        }

        TemplateRenderLimits tight = s_limits with { MaxOutputBytes = TightOutputBytes };
        using var cut = new StringWriter(CultureInfo.InvariantCulture);
        bool ok = RenderTo(template, model, strict: false, tight, cut, out TemplateRenderError? error);
        string output = full.ToString();
        if (!markerInTemplate && cut.ToString().Contains(Marker, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Markup of a model value reached a limited output unescaped.");
        }

        if (Encoding.UTF8.GetByteCount(output) <= TightOutputBytes)
        {
            if (!ok || !string.Equals(output, cut.ToString(), StringComparison.Ordinal))
            {
                throw new InvalidOperationException("A render within the output limit fails or changes: " + error);
            }
        }
        else if (ok || !error!.IsLimitExceeded || !output.StartsWith(cut.ToString(), StringComparison.Ordinal))
        {
            throw new InvalidOperationException("A render over the output limit does not fail with PS3016 after a prefix of its output: " + error);
        }
    }

    // The deepest nesting of sections in a tree (the body and the else part of a section are one level down).
    private static int NestingDepth(ImmutableArray<TemplateNode> nodes)
    {
        int deepest = 0;
        var pending = new Stack<(ImmutableArray<TemplateNode> Nodes, int Depth)>();
        pending.Push((nodes, 0));
        while (pending.Count > 0)
        {
            (ImmutableArray<TemplateNode> level, int depth) = pending.Pop();
            deepest = Math.Max(deepest, depth);
            foreach (TemplateNode node in level)
            {
                if (node is SectionNode section)
                {
                    pending.Push((section.Body, depth + 1));
                    if (section.HasElse)
                    {
                        pending.Push((section.ElseBody, depth + 1));
                    }
                }
            }
        }

        return deepest;
    }

    // A model built from the words of the template, so that its paths resolve: each of up to 8 names that the text mentions holds a text with markup, a
    // number, a Boolean, null, trusted HTML, JSON, an object of the same names, an array of such objects, or a wide array of 40 texts. The shape comes from
    // a hash of the text, so the same input always gives the same model.
    private static WebValue BuildTextModel(string text)
    {
        var names = new List<string>();
        for (int i = 0; i < text.Length && names.Count < 8; i++)
        {
            if (!char.IsAsciiLetter(text[i]))
            {
                continue;
            }

            int start = i;
            while (i + 1 < text.Length && (char.IsAsciiLetterOrDigit(text[i + 1]) || text[i + 1] == '_'))
            {
                i++;
            }

            string name = text.Substring(start, Math.Min(i - start + 1, 24));
            if (!names.Contains(name))
            {
                names.Add(name);
            }
        }

        if (names.Count == 0)
        {
            names.Add("a");
        }

        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(text));
        return TextModelObject(names, hash, 2);
    }

    private static WebValue TextModelObject(List<string> names, byte[] hash, int depth)
    {
        var members = new List<KeyValuePair<string, WebValue>>(names.Count);
        for (int i = 0; i < names.Count; i++)
        {
            members.Add(new KeyValuePair<string, WebValue>(names[i], TextModelValue(names, hash, i + depth * 8, names[i], depth)));
        }

        return WebValue.Object(members);
    }

    private static WebValue TextModelValue(List<string> names, byte[] hash, int slot, string name, int depth)
    {
        switch (hash[slot % hash.Length] % 9)
        {
            case 0:
                return WebValue.From(Payload + name);
            case 1:
                return WebValue.From((hash[(slot + 1) % hash.Length] - 128) / 8.0);
            case 2:
                return WebValue.From((hash[(slot + 1) % hash.Length] & 1) == 0);
            case 3:
                return WebValue.Null;
            case 4:
                return WebValue.Trusted(new TrustedHtml("<i>" + name + "</i>"));
            case 5:
                return WebValue.Json(Encoding.UTF8.GetBytes("{\"s\":\"</script><x-pwn>\",\"n\":[1,2.5,null,true]}"));
            case 6 when depth > 0:
                return TextModelObject(names, hash, depth - 1);
            case 7 when depth > 0:
                return WebValue.Array([TextModelObject(names, hash, depth - 1), WebValue.From(Payload), TextModelObject(names, hash, depth - 1)]);
            case 8:
                return WebValue.Array(Enumerable.Range(0, 40).Select(static i => WebValue.From(Payload + i.ToString(CultureInfo.InvariantCulture))));
            default:
                return WebValue.From(name);
        }
    }

    private static WebValue Obj(params (string Name, WebValue Value)[] members)
    {
        return WebValue.Object(members.Select(static m => new KeyValuePair<string, WebValue>(m.Name, m.Value)));
    }

    private static WebValue BuildModel()
    {
        var payload = WebValue.From(Payload);
        WebValue Slide(int number)
        {
            return Obj(
                ("number", WebValue.From(number)),
                ("title", payload),
                ("svg", WebValue.Trusted(new TrustedHtml("<svg><title>trusted</title></svg>"))),
                ("notes", WebValue.Trusted(TrustedHtml.Empty)),
                ("link", WebValue.From("javascript:alert('<x-pwn>')")),
                ("image", s_image),
                ("hidden", WebValue.From(number == 2)));
        }

        return Obj(
            ("deck", Obj(("title", payload), ("author", WebValue.From("<x-pwn author>")), ("slideCount", WebValue.From(2)))),
            ("slides", WebValue.Array([Slide(1), Slide(2)])),
            ("items", WebValue.Array([payload, WebValue.From(0), WebValue.Null, WebValue.Array([payload])])),
            ("timeline", WebValue.Json(Encoding.UTF8.GetBytes("{\"s\":\"</script><x-pwn>\",\"n\":[1,2.5,null,true]}"))),
            ("link", WebValue.From("javascript:<x-pwn>")),
            ("svg", WebValue.Trusted(new TrustedHtml("<b>trusted</b>"))),
            ("notes", WebValue.From("<x-pwn notes>")),
            ("image", s_image),
            ("a", payload),
            ("b", WebValue.From(" data:text/html,<x-pwn>")),
            ("c", WebValue.From("expression(<x-pwn>)")),
            ("p", WebValue.From("../<x-pwn>?a=1&b=2, x 2x")),
            ("t", payload),
            ("x", payload),
            ("y", WebValue.From("' onmouseover='<x-pwn>")),
            ("z", WebValue.Array([])));
    }

    // The contexts of the values in template order, or the error without its position (positions differ between a text and its canonical form).
    private static string Analyze(ParsedTemplate template, out TemplateSyntaxError? error)
    {
        if (!HtmlContextAnalyzer.TryAnalyze(template, out HtmlContextAnalysis? analysis, out error))
        {
            return "error: " + error.Message;
        }

        var sb = new StringBuilder();
        foreach (HtmlValueContextEntry entry in analysis.Values)
        {
            sb.Append(entry.Node.Path).Append(' ').Append(entry.Context).Append('\n');
        }

        return sb.ToString();
    }

    private static int CountNodes(ImmutableArray<TemplateNode> nodes)
    {
        int count = 0;
        var pending = new Stack<ImmutableArray<TemplateNode>>();
        pending.Push(nodes);
        while (pending.Count > 0)
        {
            foreach (TemplateNode node in pending.Pop())
            {
                count++;
                if (node is SectionNode section)
                {
                    pending.Push(section.Body);
                    if (section.HasElse)
                    {
                        pending.Push(section.ElseBody);
                    }
                }
            }
        }

        return count;
    }
}
