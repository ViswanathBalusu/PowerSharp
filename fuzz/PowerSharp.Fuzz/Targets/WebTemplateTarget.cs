// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using System.Text;
using PowerSharp.Export.Web.Templating;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// The template language of the web exports (spec 30 section 6.9, T30.12.01, T30.12.02): <see cref="TemplateParser"/>, the
/// <see cref="TemplateLexer"/> under it and the <see cref="HtmlContextAnalyzer"/> over the tree, which never throw for text. A template that
/// parses must write a canonical text that parses to the same canonical text, and the analysis of the canonical tree must agree with the
/// analysis of the original (tags render nothing, so the HTML and every value's context are the same); a disagreement is an
/// <see cref="InvalidOperationException"/>, which the oracle reports as a finding. The result counts the nodes of the tree.
/// </summary>
internal sealed class WebTemplateTarget : IFuzzTarget
{
    // The outcome of a template that parses but whose values stand where no escaping is safe (PS3015 from the analyzer).
    private const string ContextError = "context-error";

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
            string outcome = contextError.IsLimitExceeded ? TextInput.LimitExceeded : ContextError + "@" + Engine.Bucket(contextError.Position.Offset).ToString(System.Globalization.CultureInfo.InvariantCulture);
            return new FuzzRunResult(nodes, outcome, digest + "\n" + contextError);
        }

        return new FuzzRunResult(nodes, TextInput.Ok, digest);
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
