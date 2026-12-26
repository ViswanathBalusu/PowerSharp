// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface.Operations.Text;
using PowerSharp.Equations;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;

namespace PowerSharp.AgentInterface.Operations.Equations;

/// <summary>
/// Inserts an equation (spec 19 section 12.3, FR-MTH-402): exactly one of <see cref="Latex"/>, <see cref="MathML"/>, <see cref="UnicodeMath"/> and <see cref="Omml"/>.
/// </summary>
public sealed record InsertMathOperation() : DeckOperation("insertMath")
{
    /// <summary>
    /// Gets the place: a paragraph ref with an empty range, such as <c>slide:257/shape:4/text/para:0@5..5</c>, for an equation in a line of text; or the ref of a text, a shape or
    /// a table cell for a paragraph of its own.
    /// </summary>
    public required string Target { get; init; }

    /// <summary>Gets the index of the new paragraph for a text, 0 to the number of paragraphs; the end when left out. A text that is empty is filled instead.</summary>
    public int? ParagraphIndex { get; init; }

    /// <summary>Gets the equation as LaTeX math, without <c>$</c> signs.</summary>
    public string? Latex { get; init; }

    /// <summary>Gets the equation as a presentation MathML element.</summary>
    [JsonPropertyName("mathml")]
    public string? MathML { get; init; }

    /// <summary>Gets the equation in the linear format of Unicode Technical Note 28.</summary>
    public string? UnicodeMath { get; init; }

    /// <summary>Gets the equation as Office Math XML: an <c>m:oMath</c> or <c>m:oMathPara</c> element.</summary>
    public string? Omml { get; init; }

    /// <summary>Gets whether the equation is display math, which has its paragraph for itself; <see langword="true"/> by default when the paragraph is new or empty.</summary>
    public bool? Display { get; init; }

    /// <summary>Gets the alignment of display math.</summary>
    [JsonConverter(typeof(MathJustificationConverter))]
    public MathJustification? Justification { get; init; }

    /// <summary>Gets the math font; Cambria Math by default.</summary>
    public string? Font { get; init; }

    /// <summary>Gets the font size in points, 1 to 4000.</summary>
    public double? Size { get; init; }

    /// <summary>Gets the color.</summary>
    public ColorValueJson? Color { get; init; }

    /// <summary>Gets whether a shape whose text is locked is changed.</summary>
    public bool OverrideLocks { get; init; }
}

internal sealed class MathJustificationConverter() : JsonStringEnumConverter<MathJustification>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal static class InsertMathOperations
{
    public static void Validate(InsertMathOperation operation, ValidationContext context)
    {
        MathContent? content = SourceOf(operation).Validate(context);
        FormatOf(operation)?.Validate(context, string.Empty);
        TextFormatChecks.Known(context, operation.Justification is MathJustification.Unknown, "/justification", "justification", "center");
        if (Place(operation, context) is not { } place)
        {
            return;
        }

        bool display = operation.Display ?? place.IsAlone;
        if (display && !place.IsAlone)
        {
            context.Report(
                PsaCodes.ValueOutOfRange, "/display", "Display math has its paragraph for itself, and the paragraph of the target has text.", operation.Target, ["false"], "true",
                "Leave display out for an equation in the line of text, or give the ref of the text with paragraphIndex for a paragraph of its own.");
        }

        if (!display && operation.Justification is not null)
        {
            context.Report(
                PsaCodes.ValueOutOfRange, "/justification", "Only display math has a justification.", operation.Target, ["display math"], "an equation in a line of text",
                "Leave justification out; setParagraphFormat aligns the paragraph.");
        }

        if (content is not null)
        {
            _ = MathContentSource.CheckDisplay(context, content, display, "/display");
        }
    }

    public static void Apply(InsertMathOperation operation, ApplyContext context)
    {
        MathContent content = SourceOf(operation).Read(out MathConversionReport? report);
        Paragraph? paragraph;
        TextBody body;
        int offset = 0;
        if (TextTargets.Parse(context.Presentation, context.Aliases, context.OperationIndex, operation.Target) is { Range: not null })
        {
            TextRefTarget text = TextTargets.Text(context, operation.Target);
            paragraph = text.Paragraph!;
            body = paragraph.Body!;
            offset = text.Range.Start;
        }
        else
        {
            ModelNode node = context.ResolveTarget<ModelNode>(operation.Target);
            _ = TextTargets.TryOwner(node, out TextBody? found, out _);
            body = found ?? TextBodyOwner.Ensure((ITextBodyOwner)node);
            TextTargets.Changing(context, body);
            paragraph = operation.ParagraphIndex is null && body.Paragraphs is [var only] && IsEmpty(only) ? only : null;
        }

        bool display = operation.Display ?? (paragraph is null || IsEmpty(paragraph));
        var item = MathItem.FromContent(display ? MathDisplay.Of(content) : MathDisplay.InlineOf(content)!);
        MathFormatting.Complete(item);
        if (FormatOf(operation) is { } format)
        {
            item.ApplyFormat(format.ApplyTo);
        }

        if (operation.Justification is { } justification && item.Content is MathParagraph block)
        {
            block.Justification = justification;
        }

        if (paragraph is null)
        {
            paragraph = body.InsertMathParagraph(operation.ParagraphIndex ?? body.Paragraphs.Count, item);
            context.ReportCreated(TextTargets.RefOf(item));
            context.ReportCreated(TextTargets.RefOf(paragraph));
            context.ReportChanged(TextTargets.RefOf(body));
        }
        else
        {
            if (display)
            {
                // Runs without text would stand beside the display math.
                paragraph.DetachRange(0, paragraph.Items.Count);
                paragraph.InsertItem(0, item);
            }
            else
            {
                paragraph.InsertMath(offset, item);
            }

            context.ReportCreated(TextTargets.RefOf(item));
            context.ReportChanged(TextTargets.RefOf(paragraph));
        }

        MathReports.Losses(context, report);
    }

    private static MathContentSource SourceOf(InsertMathOperation operation)
    {
        return new MathContentSource(operation.Latex, operation.MathML, operation.UnicodeMath, operation.Omml);
    }

    private static RunFormatJson? FormatOf(InsertMathOperation operation)
    {
        var format = new RunFormatJson { Font = operation.Font, Size = operation.Size, Color = operation.Color };
        return format.IsEmpty ? null : format;
    }

    private static bool IsEmpty(Paragraph paragraph)
    {
        return paragraph.Items.All(static item => item is Run { Text.Length: 0 });
    }

    // Whether the equation would have its paragraph for itself.
    private static (bool IsAlone, TextBody? Body)? Place(InsertMathOperation operation, ValidationContext context)
    {
        bool hasRange = TextTargets.Parse(context.Presentation, context.Aliases, context.OperationIndex, operation.Target) is { Range: not null };
        if (!hasRange)
        {
            if (!context.TryResolveTarget(operation.Target, "/target", out object? node))
            {
                return null;
            }

            if (node is not (Paragraph or InlineItem))
            {
                if (!TextTargets.TryOwner(node, out TextBody? body, out ModelNode? owner))
                {
                    TextTargets.ReportNoText(context, node, "/target", "a paragraph with an empty range, a text, a shape or a cell");
                    return null;
                }

                if (!CheckKind(context, body, operation.Target) || !TextTargets.CheckLock(context, owner, operation.OverrideLocks, "/target"))
                {
                    return null;
                }

                return !context.CheckIndex(operation.ParagraphIndex ?? 0, body?.Paragraphs.Count ?? 1, allowEnd: true, "/paragraphIndex") ? null : (true, body);
            }
        }

        // Also says that a paragraph needs an offset, and which ones it has.
        if (!TextTargets.TryOffset(context, operation.Target, paragraphOnly: true, out TextRefTarget? text)
            || !CheckKind(context, text.Paragraph!.Body, operation.Target)
            || !TextTargets.CheckLock(context, text.Body, operation.OverrideLocks, "/target"))
        {
            return null;
        }

        if (operation.ParagraphIndex is not null)
        {
            context.Report(
                PsaCodes.SchemaViolation, "/paragraphIndex", "paragraphIndex goes with a text ref, and the target is a place in a paragraph.", operation.Target, ["a text ref"], "a para: ref",
                "Leave paragraphIndex out, or give the ref of the text, as in slide:257/shape:4/text.");
            return null;
        }

        return (IsEmpty(text.Paragraph), text.Body);
    }

    // A chart and a SmartArt graphic keep their text in parts of their own, where PowerPoint reads no equation.
    private static bool CheckKind(ValidationContext context, TextBody? body, string target)
    {
        if (body is null or { Parent: Shape or TableCell })
        {
            return true;
        }

        MathOperationErrors.NoMathAllowed(context, "/target", target, "text of a " + (body.Parent?.GetType().Name ?? "detached text"));
        return false;
    }
}
