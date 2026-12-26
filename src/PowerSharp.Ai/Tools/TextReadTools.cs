// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Reads;
using PowerSharp.Rendering;

namespace PowerSharp.Ai;

/// <summary><c>explain_text_layout</c>, <c>measure_text</c> and <c>explain_formatting</c>: the reads of chapters 11 and 12 about one text.</summary>
internal sealed class TextReadTool : Tool<TargetArguments>
{
    private const string TargetProperty = """
        "target": { "type": "string", "description": "Ref of a shape, a table cell or a text, such as slide:256/shape:4." }
        """;

    private static readonly Lazy<ToolDefinition> s_layout = new(static () => new ToolDefinition(
        "explain_text_layout",
        "Explain text layout",
        "Tells how a text is laid out: its lines, what does not fit, the autofit and the fonts used. Use it when text overflows. Example: {\"target\":\"slide:256/shape:4\"}",
        ToolSchemas.Input(ToolSchemas.DeckProperty + "," + TargetProperty, "\"target\""),
        ToolSchemas.Output("\"ref\": { \"type\": \"string\", \"description\": \"Ref of the text.\" }", string.Empty),
        ToolAnnotations.Reads));

    private static readonly Lazy<ToolDefinition> s_measure = new(static () => new ToolDefinition(
        "measure_text",
        "Measure text",
        "Measures where a text is on the slide, in points, and whether it fits its shape. Example: {\"target\":\"slide:256/shape:4\"}",
        ToolSchemas.Input(ToolSchemas.DeckProperty + "," + TargetProperty, "\"target\""),
        ToolSchemas.Output(
            """
            "ref": { "type": "string", "description": "Ref of the text." },
            "fits": { "type": "boolean", "description": "Whether the text fits its shape." },
            "overflowPt": { "type": "number", "description": "How much higher than the shape the text is, in points." },
            "bounds": { "type": "array", "items": { "type": "number" }, "description": "x, y, width and height in points." },
            "paragraphs": { "type": "array", "items": { "type": "object" }, "description": "The paragraphs with their lines, runs and bounds." }
            """,
            "\"ref\",\"fits\""),
        ToolAnnotations.Reads));

    private static readonly Lazy<ToolDefinition> s_formatting = new(static () => new ToolDefinition(
        "explain_formatting",
        "Explain formatting",
        "Tells for each formatting value of a run, a paragraph or a text where it comes from: the run, the shape, the layout, the master or the theme. Example: {\"target\":\"slide:256/shape:4/text/para:0/run:0\"}",
        ToolSchemas.Input(
            ToolSchemas.DeckProperty + ",\"target\": { \"type\": \"string\", \"description\": \"Ref of a run, a paragraph or a text, such as slide:256/shape:4/text/para:0.\" }",
            "\"target\""),
        ToolSchemas.Output(
            """
            "ref": { "type": "string", "description": "Ref of the run, paragraph or text." },
            "properties": { "type": "array", "items": { "type": "object" }, "description": "The effective values with their sources." }
            """,
            "\"ref\",\"properties\""),
        ToolAnnotations.Reads));

    private readonly Func<Presentation, string, int, CancellationToken, string> _read;
    private readonly TrimmableList[] _lists;

    private TextReadTool(ToolDefinition definition, ToolsetOptions options, Func<Presentation, string, int, CancellationToken, string> read, params TrimmableList[] lists)
        : base(definition, options, ToolJsonContext.Default.TargetArguments)
    {
        _read = read;
        _lists = lists;
    }

    internal static TextReadTool Layout(ToolsetOptions options)
    {
        return new TextReadTool(
            s_layout.Value,
            options,
            static (presentation, target, maxTokens, cancellationToken) => TextLayoutReads.ExplainTextLayout(presentation, target, null, maxTokens, cancellationToken));
    }

    internal static TextReadTool Measure(ToolsetOptions options)
    {
        return new TextReadTool(
            s_measure.Value,
            options,
            static (presentation, target, _, cancellationToken) => TextLayoutReads.MeasureText(presentation, target, null, cancellationToken),
            TrimmableList.Plain("paragraphs"));
    }

    internal static TextReadTool Formatting(ToolsetOptions options)
    {
        return new TextReadTool(
            s_formatting.Value,
            options,
            static (presentation, target, _, _) => presentation.ExplainFormatting(ResolveRef(presentation, target, "/target").Ref),
            TrimmableList.Plain("properties"));
    }

    private protected override async ValueTask<ToolOutcome> RunAsync(TargetArguments arguments, JsonElement json, CancellationToken cancellationToken)
    {
        var budget = new ResultBudget(Options.MaxResultTokens, Options.Tokens);
        string result = await Session.UseAsync(
            ResolveDeck(arguments.Deck),
            deck =>
            {
                string target = ResolveRef(deck.Presentation, arguments.Target, "/target").Ref.ToString();
                try
                {
                    return _read(deck.Presentation, target, budget.MaxTokens, cancellationToken);
                }
                catch (Exception exception) when (exception is ArgumentException or InvalidOperationException and not ObjectDisposedException)
                {
                    // The ref leads to something that the read does not take; its message says what it takes.
                    throw new ToolFailureException(ToolError.Of(PsaCodes.WrongTargetKind, WithoutParameter(exception.Message)) with
                    {
                        Pointer = "/target",
                        Target = target,
                        Hint = "Use the ref of a shape with text, or of a part of its text.",
                    });
                }
            },
            cancellationToken).ConfigureAwait(false);
        return new ToolOutcome(budget.Fit(result, _lists));
    }

    // An ArgumentException adds the name of the .NET parameter in parentheses.
    private static string WithoutParameter(string message)
    {
        int at = message.LastIndexOf(" (Parameter '", StringComparison.Ordinal);
        return at < 0 ? message : message[..at];
    }
}
