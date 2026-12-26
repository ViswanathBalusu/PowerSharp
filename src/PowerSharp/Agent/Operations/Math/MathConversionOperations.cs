// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface.Operations.Fonts;
using PowerSharp.AgentInterface.Operations.Text;
using PowerSharp.Equations;
using PowerSharp.RichText;

namespace PowerSharp.AgentInterface.Operations.Equations;

/// <summary>Puts equations in the place of <c>$…$</c> and <c>$$…$$</c> in text (spec 19 section 12.3, FR-MTH-405). Spans that cannot be read stay and are reported.</summary>
public sealed record ConvertLatexTextOperation() : DeckOperation("convertLatexText")
{
    /// <summary>Gets one scope ref; the slides and their notes by default.</summary>
    public string? Target { get; init; }

    /// <summary>Gets the scope refs.</summary>
    public IReadOnlyList<string>? Targets { get; init; }

    /// <summary>Gets whether <c>$…$</c> is converted; <see langword="true"/> by default.</summary>
    public bool? Inline { get; init; }

    /// <summary>Gets whether <c>$$…$$</c> is converted; <see langword="true"/> by default.</summary>
    public bool? Display { get; init; }

    /// <summary>Gets whether shapes whose text is locked are changed.</summary>
    public bool OverrideLocks { get; init; }
}

/// <summary>The notation that <c>convertMathToText</c> writes.</summary>
public enum MathTextFormat
{
    /// <summary>The linear format of UnicodeMath, which reads well as text.</summary>
    UnicodeMath,

    /// <summary>LaTeX without <c>$</c> signs.</summary>
    Latex,
}

/// <summary>Puts text in the place of equations, formatted like them (spec 19 section 12.3, FR-MTH-405).</summary>
public sealed record ConvertMathToTextOperation() : DeckOperation("convertMathToText")
{
    /// <summary>Gets one ref: an equation, or a scope for all equations in it; the slides and their notes by default.</summary>
    public string? Target { get; init; }

    /// <summary>Gets the refs.</summary>
    public IReadOnlyList<string>? Targets { get; init; }

    /// <summary>Gets the notation; <see cref="MathTextFormat.UnicodeMath"/> by default.</summary>
    [JsonConverter(typeof(MathTextFormatConverter))]
    public MathTextFormat? Format { get; init; }

    /// <summary>Gets whether shapes whose text is locked are changed.</summary>
    public bool OverrideLocks { get; init; }
}

internal sealed class MathTextFormatConverter() : JsonStringEnumConverter<MathTextFormat>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal static class MathConversionOperations
{
    public static void ValidateLatex(ConvertLatexTextOperation operation, ValidationContext context)
    {
        LatexTextOptions options = OptionsOf(operation);
        if (options is { Inline: false, Display: false })
        {
            context.Report(PsaCodes.SchemaViolation, "/inline", "inline and display are both false, so there is nothing to convert.", null, ["inline or display"], "neither", "Leave one of them out.");
        }

        if (TextScopes.Validate(context, operation.Target, operation.Targets, MathTargets.Scope(), operation.OverrideLocks) is { } paragraphs)
        {
            TextScopes.CheckLocks(
                context, paragraphs.Where(entry => LatexTextConverter.HasSpan(entry.Paragraph, options)).Select(static entry => entry.Body).Distinct(), operation.OverrideLocks);
        }
    }

    public static void ApplyLatex(ConvertLatexTextOperation operation, ApplyContext context)
    {
        LatexTextOptions options = OptionsOf(operation);
        var refs = new JsonArray();
        var failed = new JsonArray();
        int converted = 0;
        int failures = 0;
        foreach (IGrouping<TextBody, TextScopeParagraph> body in TextScopes.Resolve(context, operation.Target, operation.Targets, MathTargets.Scope()).GroupBy(static entry => entry.Body).ToList())
        {
            if (!body.Any(static entry => entry.Paragraph.Items.OfType<Run>().Any(static run => run.Text.Contains('$', StringComparison.Ordinal))))
            {
                continue;
            }

            TextTargets.Changing(context, body.Key);
            LatexTextResult result = LatexTextConverter.Apply(body.Select(static entry => entry.Paragraph), options);
            foreach (MathItem item in result.Converted)
            {
                ElementRef reference = TextTargets.RefOf(item);
                context.ReportCreated(reference);
                if (converted++ < MathReports.MaxListed)
                {
                    refs.Add((JsonNode)reference.ToString());
                }
            }

            foreach (LatexTextFailure failure in result.Failed)
            {
                if (failures++ < MathReports.MaxListed)
                {
                    failed.Add((JsonNode)new JsonObject
                    {
                        ["ref"] = RefOf(failure.Paragraph, failure.Offset, failure.Text.Length),
                        ["text"] = failure.Text,
                        ["message"] = failure.Message,
                    });
                }
            }

            if (result.Converted.Count > 0)
            {
                context.ReportChanged(TextTargets.RefOf(body.Key));
            }
        }

        context.ReportData(FontEmbeddingOperations.ToData(new JsonObject { ["converted"] = converted, ["refs"] = refs, ["failed"] = failures, ["failures"] = failed }));
    }

    public static void ValidateText(ConvertMathToTextOperation operation, ValidationContext context)
    {
        if (operation.Target is null && operation.Targets is null)
        {
            _ = MathTargets.CheckLocks(context, MathTargets.In([context.Presentation]), operation.OverrideLocks, "/target");
        }
        else if (TextTargets.List(context, operation.Target, operation.Targets) is { } targets)
        {
            foreach ((string target, string pointer) in targets)
            {
                _ = MathTargets.Validate(context, target, pointer, operation.OverrideLocks);
            }
        }
    }

    public static void ApplyText(ConvertMathToTextOperation operation, ApplyContext context)
    {
        MathTextMode mode = operation.Format == MathTextFormat.Latex ? MathTextMode.Latex : MathTextMode.Linear;
        var texts = new List<(Paragraph Paragraph, InlineItem First, string Text)>();
        foreach (MathItem item in MathTargets.Resolve(context, operation.Target, operation.Targets))
        {
            MathTargets.Changing(context, item);
            var paragraph = (Paragraph)item.Parent!;
            string text = MathPlainText.GetPlainText(item.Content, mode);
            context.ReportDeleted(TextTargets.RefOf(item));
            List<InlineItem> items = ItemsOf(text, MathFormatting.Of(item.Content));
            int index = paragraph.IndexOf(item);
            paragraph.DetachRange(index, 1);
            paragraph.AttachRange(index, items);
            texts.Add((paragraph, items[0], text));
        }

        // The refs are those after the operation, so they are made when all equations are gone.
        var listed = new JsonArray();
        foreach ((Paragraph paragraph, InlineItem first, string text) in texts)
        {
            context.ReportChanged(TextTargets.RefOf(paragraph));
            if (listed.Count < MathReports.MaxListed)
            {
                listed.Add((JsonNode)new JsonObject { ["ref"] = RefOf(paragraph, AgentText.GetItemStart(paragraph, paragraph.IndexOf(first)), text.Length), ["text"] = text });
            }
        }

        context.ReportData(FontEmbeddingOperations.ToData(new JsonObject { ["converted"] = texts.Count, ["texts"] = listed }));
    }

    // Several equations are written on lines of their own.
    private static List<InlineItem> ItemsOf(string text, RunProperties? format)
    {
        var items = new List<InlineItem>();
        foreach (string line in text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n', '\v', '\r'))
        {
            if (items.Count > 0)
            {
                items.Add(new LineBreak(format?.Clone()));
            }

            items.Add(new Run(line, format?.Clone()));
        }

        return items;
    }

    private static string RefOf(Paragraph paragraph, int offset, int length)
    {
        TextBody body = paragraph.Body!;
        return body.GetRange(AgentText.GetParagraphStart(body, body.IndexOf(paragraph)) + offset, length).ToRef().ToString();
    }

    private static LatexTextOptions OptionsOf(ConvertLatexTextOperation operation)
    {
        return new LatexTextOptions { Inline = operation.Inline ?? true, Display = operation.Display ?? true };
    }
}
