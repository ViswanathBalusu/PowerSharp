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
/// escaped. A broken rule is an <see cref="InvalidOperationException"/>, which the oracle reports as a finding. The result counts the nodes of the tree.
/// </summary>
internal sealed class WebTemplateTarget : IFuzzTarget
{
    // The outcome of a template that parses but whose values stand where no escaping is safe (PS3015 from the analyzer).
    private const string ContextError = "context-error";

    // Markup that model texts carry; escaped output never holds it.
    private const string Marker = "<x-pwn";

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

    private static readonly TemplateRenderLimits s_limits = new(MaxPartialDepth: 4, MaxOutputBytes: 1 << 20, MaxIterations: 10_000, MaxSteps: 200_000);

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
        if (!TemplateParser.TryParse("fuzz", text, out ParsedTemplate? template, out TemplateSyntaxError? error))
        {
            return new FuzzRunResult(0, error.IsLimitExceeded ? TextInput.LimitExceeded : TextInput.SyntaxErrorAt(error.Position.Offset));
        }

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
        string loose = Render(compiled, strict: false, markerInTemplate);
        string strict = Render(compiled, strict: true, markerInTemplate);
        return new FuzzRunResult(nodes, string.Concat(TextInput.Ok, "-", loose.AsSpan(0, loose.IndexOf(':', StringComparison.Ordinal))), digest + "\n" + loose + "\n" + strict);
    }

    // Renders the template with itself as every partial; returns the outcome and a hash of the output. Throws when model markup reaches the output.
    private static string Render(SafeTemplate template, bool strict, bool markerInTemplate)
    {
        var input = new TemplateRenderInput(s_model)
        {
            Global = s_global,
            Local = s_local,
            Partials = _ => template,
            ResourcePath = static value => ReferenceEquals(value, s_image) ? "images/<x-pwn> a.png" : null,
            OutputPath = "slides/slide-1.html",
            Strict = strict,
            Limits = s_limits,
        };

        using var writer = new StringWriter(CultureInfo.InvariantCulture);
        bool ok = template.TryRender(input, writer, out TemplateRenderError? error);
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
