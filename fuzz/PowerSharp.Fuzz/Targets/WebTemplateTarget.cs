// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using PowerSharp.Export.Web.Templating;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// The template language of the web exports (spec 30 section 6.9, T30.12.01): <see cref="TemplateParser"/> and the <see cref="TemplateLexer"/>
/// under it, which never throw for text. A template that parses must write a canonical text that parses to the same canonical text; a
/// disagreement is an <see cref="InvalidOperationException"/>, which the oracle reports as a finding. The result counts the nodes of the tree.
/// </summary>
internal sealed class WebTemplateTarget : IFuzzTarget
{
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
        "{{{x}} {{@global}} {{../../a}} {{a..b}} {{! open");

    public IReadOnlyList<string> Dictionary { get; } =
    [
        "{{", "}}", "{{{", "}}}", "{{#each ", "{{#if ", "{{#with ", "{{/each}}", "{{/if}}", "{{/with}}", "{{else}}", "{{^", "{{> ", "{{!", "json ",
        "url ", "css ", "resource ", "this", "../", "@index", "@first", "@last", "@global.", "@local.", ".", "-", "_", " ", "\n", "\r\n", "<",
        ">", "\"", "=", "<script>", "</script>", "<style>", "a", "x", "0",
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

        return new FuzzRunResult(CountNodes(template.Nodes), TextInput.Ok, canonical);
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
