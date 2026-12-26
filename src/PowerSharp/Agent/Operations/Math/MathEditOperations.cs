// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface.Operations.Fonts;
using PowerSharp.AgentInterface.Operations.Text;
using PowerSharp.Equations;
using PowerSharp.RichText;

namespace PowerSharp.AgentInterface.Operations.Equations;

/// <summary>
/// Puts another equation in the place of one (spec 19 section 12.3, FR-MTH-403). It stays display math or an equation in the line, and keeps the justification, the font, the size and the color
/// that the new notation does not name.
/// </summary>
public sealed record SetMathOperation() : DeckOperation("setMath")
{
    /// <summary>Gets the <c>math:</c> ref of the equation.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the equation as LaTeX math, without <c>$</c> signs.</summary>
    public string? Latex { get; init; }

    /// <summary>Gets the equation as a presentation MathML element.</summary>
    [JsonPropertyName("mathml")]
    public string? MathML { get; init; }

    /// <summary>Gets the equation in the linear format of Unicode Technical Note 28.</summary>
    public string? UnicodeMath { get; init; }

    /// <summary>Gets the equation as Office Math XML: an <c>m:oMath</c> or <c>m:oMathPara</c> element.</summary>
    public string? Omml { get; init; }

    /// <summary>Gets the LaTeX that the equation has now; the operation is rejected when it has another.</summary>
    public string? ExpectLatex { get; init; }

    /// <summary>Gets whether a shape whose text is locked is changed.</summary>
    public bool OverrideLocks { get; init; }
}

/// <summary>Removes equations (FR-MTH-403). The paragraph stays; <c>deleteParagraph</c> removes it too.</summary>
public sealed record DeleteMathOperation() : DeckOperation("deleteMath")
{
    /// <summary>Gets one <c>math:</c> ref.</summary>
    public string? Target { get; init; }

    /// <summary>Gets the <c>math:</c> refs, with the indexes before the operation.</summary>
    public IReadOnlyList<string>? Targets { get; init; }

    /// <summary>Gets whether a shape whose text is locked is changed.</summary>
    public bool OverrideLocks { get; init; }
}

/// <summary>Formats whole equations (FR-MTH-404): each member applies to every run and structure of them.</summary>
public sealed record SetMathFormatOperation() : DeckOperation("setMathFormat")
{
    /// <summary>Gets one ref: an equation, or a paragraph, text, shape, cell or slide for all equations in it.</summary>
    public string? Target { get; init; }

    /// <summary>Gets the refs.</summary>
    public IReadOnlyList<string>? Targets { get; init; }

    /// <summary>Gets the math font.</summary>
    public string? Font { get; init; }

    /// <summary>Gets the font size in points, 1 to 4000.</summary>
    public double? Size { get; init; }

    /// <summary>Gets the color.</summary>
    public ColorValueJson? Color { get; init; }

    /// <summary>Gets whether the equations are bold.</summary>
    public bool? Bold { get; init; }

    /// <summary>Gets whether the equations are italic.</summary>
    public bool? Italic { get; init; }

    /// <summary>Gets the alignment of display math. Equations in a line of text that a wider ref covers are left as they are.</summary>
    [JsonConverter(typeof(MathJustificationConverter))]
    public MathJustification? Justification { get; init; }

    /// <summary>Gets whether a shape whose text is locked is changed.</summary>
    public bool OverrideLocks { get; init; }
}

internal static class MathEditOperations
{
    public static void ValidateSet(SetMathOperation operation, ValidationContext context)
    {
        var source = new MathContentSource(operation.Latex, operation.MathML, operation.UnicodeMath, operation.Omml);
        MathContent? content = source.Validate(context);
        if (!MathTargets.TryMath(context, operation.Target, "/target", operation.OverrideLocks, out MathItem? item))
        {
            return;
        }

        if (operation.ExpectLatex is { } expected)
        {
            _ = context.CheckExpectValue(GuardValue.FromText(expected), GuardValue.FromText(item.ToLatex()), "/expectLatex", operation.Target);
        }

        if (content is not null)
        {
            _ = MathContentSource.CheckDisplay(context, content, item.IsDisplay, source.Pointer);
        }
    }

    public static void ApplySet(SetMathOperation operation, ApplyContext context)
    {
        MathItem item = context.ResolveTarget<MathItem>(operation.Target);
        MathTargets.Changing(context, item);
        MathContent content = new MathContentSource(operation.Latex, operation.MathML, operation.UnicodeMath, operation.Omml).Read(out MathConversionReport? report);
        content = item.IsDisplay ? MathDisplay.Of(content) : MathDisplay.InlineOf(content)!;
        if (content is MathParagraph { Justification: null } block && item.Content is MathParagraph { Justification: { } justification })
        {
            block.Justification = justification;
        }

        // Formatted before it goes in, so that the operation is one change of the equation.
        RunProperties? old = MathFormatting.Of(item.Content);
        MathFormatting.Prepare(content, old);
        item.SetContent(content);
        context.ReportChanged(TextTargets.RefOf(item));
        MathReports.Losses(context, report);
    }

    public static void ValidateDelete(DeleteMathOperation operation, ValidationContext context)
    {
        if (TextTargets.List(context, operation.Target, operation.Targets) is not { } targets)
        {
            return;
        }

        var seen = new HashSet<MathItem>(ReferenceEqualityComparer.Instance);
        foreach ((string target, string pointer) in targets)
        {
            if (MathTargets.TryMath(context, target, pointer, operation.OverrideLocks, out MathItem? item) && !seen.Add(item))
            {
                context.Report(PsaCodes.ValueOutOfRange, pointer, "The equation is listed twice in targets.", target, ["distinct equations"], null, "List each equation once.");
            }
        }
    }

    public static void ApplyDelete(DeleteMathOperation operation, ApplyContext context)
    {
        // All refs are resolved before the first equation goes: the indexes are those before the operation.
        var items = new List<(MathItem Item, ElementRef Ref)>();
        foreach (string target in TextTargets.List(operation.Target, operation.Targets))
        {
            MathItem item = context.ResolveTarget<MathItem>(target);
            MathTargets.Changing(context, item);
            items.Add((item, TextTargets.RefOf(item)));
        }

        foreach ((MathItem item, ElementRef reference) in items)
        {
            var paragraph = (Paragraph)item.Parent!;
            paragraph.RemoveItemAt(paragraph.IndexOf(item));
            context.ReportDeleted(reference);
            context.ReportChanged(TextTargets.RefOf(paragraph));
        }
    }

    public static void ValidateFormat(SetMathFormatOperation operation, ValidationContext context)
    {
        RunFormatJson format = FormatOf(operation);
        if (format.IsEmpty && operation.Justification is null)
        {
            context.Report(
                PsaCodes.SchemaViolation, string.Empty, "The operation has no formatting.", null, ["font", "size", "color", "bold", "italic", "justification"], "none of them", "Give at least one property to set.");
        }
        else if (!format.IsEmpty)
        {
            format.Validate(context, string.Empty);
        }

        TextFormatChecks.Known(context, operation.Justification is MathJustification.Unknown, "/justification", "justification", "center");
        if (TextTargets.List(context, operation.Target, operation.Targets) is not { } targets)
        {
            return;
        }

        foreach ((string target, string pointer) in targets)
        {
            if (MathTargets.Validate(context, target, pointer, operation.OverrideLocks) is { IsMath: true, Items: [{ IsDisplay: false }] } && operation.Justification is not null)
            {
                context.Report(
                    PsaCodes.ValueOutOfRange, "/justification", "Only display math has a justification.", target, ["display math"], "an equation in a line of text",
                    "Leave justification out; setParagraphFormat aligns the paragraph.");
            }
        }
    }

    public static void ApplyFormat(SetMathFormatOperation operation, ApplyContext context)
    {
        RunFormatJson format = FormatOf(operation);
        int count = 0;
        foreach (MathItem item in MathTargets.Resolve(context, operation.Target, operation.Targets))
        {
            bool justifies = operation.Justification is not null && item.IsDisplay;
            if (format.IsEmpty && !justifies)
            {
                continue;
            }

            MathTargets.Changing(context, item);
            if (!format.IsEmpty)
            {
                item.ApplyFormat(format.ApplyTo);
            }

            if (justifies)
            {
                ((MathParagraph)item.Content).Justification = operation.Justification;
            }

            count++;
            context.ReportChanged(TextTargets.RefOf(item));
        }

        context.ReportData(FontEmbeddingOperations.ToData(new JsonObject { ["formatted"] = count }));
    }

    private static RunFormatJson FormatOf(SetMathFormatOperation operation)
    {
        return new RunFormatJson { Font = operation.Font, Size = operation.Size, Color = operation.Color, Bold = operation.Bold, Italic = operation.Italic };
    }
}
