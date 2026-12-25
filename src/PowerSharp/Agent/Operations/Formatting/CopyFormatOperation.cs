// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.AgentInterface.Operations.Text;
using PowerSharp.Formatting;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Operations.Formatting;

/// <summary>Copies declared formatting from one shape to others, like the format painter (spec 10 section 12.4, FR-FMT-416).</summary>
public sealed record CopyFormatOperation() : DeckOperation("copyFormat")
{
    /// <summary>Gets the ref of the shape whose formatting is copied.</summary>
    public required string Source { get; init; }

    /// <summary>Gets the refs of the shapes that receive it.</summary>
    public required IReadOnlyList<string> Targets { get; init; }

    /// <summary>Gets the parts: <c>fill</c>, <c>line</c>, <c>effects</c>, <c>threeD</c>, <c>style</c>; all that both shapes have when left out.</summary>
    public IReadOnlyList<string>? Parts { get; init; }

    /// <summary>Gets a value indicating whether a text copy also copies the paragraph properties (spec 11 FR-TXT-243).</summary>
    public bool IncludeParagraph { get; init; }

    /// <summary>Gets a value indicating whether a text copy formats the text of a shape whose text is locked.</summary>
    public bool OverrideLocks { get; init; }
}

internal static class CopyFormatOperations
{
    private static readonly (string Name, FormatParts Part)[] s_parts =
    [
        ("fill", FormatParts.Fill), ("line", FormatParts.Line), ("effects", FormatParts.Effects), ("threeD", FormatParts.ThreeD), ("style", FormatParts.Style),
    ];

    private const FormatParts GroupParts = FormatParts.Fill | FormatParts.Effects | FormatParts.ThreeD;

    public static void Validate(CopyFormatOperation operation, ValidationContext context)
    {
        // A source that addresses text copies run formatting between ranges (spec 11 section 12.2); any other source copies that of a shape.
        if (IsText(operation.Source))
        {
            if (operation.Parts is not null)
            {
                context.Report(PsaCodes.ValueOutOfRange, "/parts", "parts applies to shapes, not to text.", null, ["no parts"], "parts", "Leave parts out to copy text formatting.");
            }

            FormattingMaintenanceOperations.ValidateCopy(context, operation.Source, operation.Targets, operation.OverrideLocks);
            return;
        }

        for (int i = 0; i < (operation.Parts?.Count ?? 0); i++)
        {
            if (!s_parts.Any(part => part.Name == operation.Parts![i]))
            {
                context.Report(
                    PsaCodes.ValueOutOfRange, "/parts/" + i.ToString(CultureInfo.InvariantCulture), "There is no such part.", null,
                    [.. s_parts.Select(static part => part.Name)], operation.Parts![i], "Use the parts that expected lists.");
            }
        }

        if (operation.Parts is { Count: 0 })
        {
            context.Report(PsaCodes.ValueOutOfRange, "/parts", "parts is empty.", null, [.. s_parts.Select(static part => part.Name)], "[]", "Leave parts out to copy all.");
        }

        Shape? source = null;
        if (context.TryResolveTarget(operation.Source, "/source", out Shape? shape))
        {
            source = shape;
            if (!FormattingOperationErrors.IsFormattable(shape))
            {
                FormattingOperationErrors.UnsupportedKind(context, "/source", operation.Source, shape, "formatting to copy", "Give an auto shape, connector, picture or group.");
            }
        }

        var targets = new List<(Shape Shape, string Pointer, string Ref)>();
        _ = FormattingOperationErrors.TryTargets(context, operation.Targets, targets);
        foreach ((Shape target, string pointer, string reference) in targets)
        {
            if (!FormattingOperationErrors.IsFormattable(target))
            {
                FormattingOperationErrors.UnsupportedKind(context, pointer, reference, target, "formatting", "Give auto shapes, connectors, pictures or groups.");
            }
            else if (operation.Parts is { } names && (source is GroupShape || target is GroupShape) && names.Any(static name => name is "line" or "style"))
            {
                string[] applicable = ["fill", "effects", "threeD"];
                context.Report(
                    "PSA1015", pointer, PsaCodes.Format("PSA1015", "A group has no line and no style."), reference, applicable, string.Join(", ", names),
                    "Use parts fill, effects and threeD with groups.");
            }
        }
    }

    public static void Apply(CopyFormatOperation operation, ApplyContext context)
    {
        if (IsText(operation.Source))
        {
            FormattingMaintenanceOperations.ApplyCopy(context, operation.Source, operation.Targets, operation.IncludeParagraph);
            return;
        }

        Shape source = context.ResolveTarget<Shape>(operation.Source);
        FormatParts parts = operation.Parts is { } names
            ? names.Aggregate(FormatParts.None, static (all, name) => all | s_parts.First(part => part.Name == name).Part)
            : FormatParts.All;
        foreach (string target in operation.Targets)
        {
            Shape shape = context.ResolveTarget<Shape>(target);
            var reference = ElementRef.Of(shape);
            context.ReportChanging(reference);
            Copy(source, shape, parts);
            context.ReportChanged(reference);
        }
    }

    private static bool IsText(string source)
    {
        return source.Contains("/text", StringComparison.Ordinal) || source.Contains("/para:", StringComparison.Ordinal);
    }

    private static void Copy(Shape source, Shape target, FormatParts parts)
    {
        ShapeFormat? from = FormattingOperationErrors.FormatOf(source);
        ShapeFormat? to = FormattingOperationErrors.FormatOf(target);
        if (from is not null && to is not null)
        {
            from.CopyTo(to, parts);
            return;
        }

        parts &= GroupParts;
        GroupFormat? group = (source as GroupShape)?.Format;
        Fill? fill = group is null ? from!.Fill : group.Fill;
        EffectProperties? effects = group is null ? from!.Effects : group.Effects;
        Scene3D? scene = group is null ? from!.Scene3D : group.Scene3D;
        if (target is GroupShape other)
        {
            if ((parts & FormatParts.Fill) != 0)
            {
                other.Format.Fill = fill;
            }

            if ((parts & FormatParts.Effects) != 0)
            {
                other.Format.Effects = effects;
            }

            if ((parts & FormatParts.ThreeD) != 0)
            {
                other.Format.Scene3D = scene;
            }

            return;
        }

        if ((parts & FormatParts.Fill) != 0)
        {
            to!.Fill = fill;
        }

        if ((parts & FormatParts.Effects) != 0)
        {
            to!.Effects = effects;
        }

        if ((parts & FormatParts.ThreeD) != 0)
        {
            to!.Scene3D = scene;
        }
    }
}
