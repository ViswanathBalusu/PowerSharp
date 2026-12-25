// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Runtime.CompilerServices;
using PowerSharp.Pictures;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Operations.Formatting;

/// <summary>Sets the fill of auto shapes, connectors, pictures and groups (spec 10 section 12.4, FR-FMT-410).</summary>
public sealed record SetFillOperation() : DeckOperation("setFill")
{
    /// <summary>Gets the refs of the shapes.</summary>
    public required IReadOnlyList<string> Targets { get; init; }

    /// <summary>Gets the fill.</summary>
    public required FillSpecJson Fill { get; init; }
}

internal static class SetFillOperations
{
    private static readonly ConditionalWeakTable<SetFillOperation, FillRequest> s_parsed = [];

    public static void Validate(SetFillOperation operation, ValidationContext context)
    {
        var request = FillRequest.Parse(new SpecReader(context), operation.Fill.Value, "/fill", FillUse.Shape);
        var targets = new List<(Shape Shape, string Pointer, string Ref)>();
        _ = FormattingOperationErrors.TryTargets(context, operation.Targets, targets);
        foreach ((Shape shape, string pointer, string target) in targets)
        {
            if (!FormattingOperationErrors.IsFormattable(shape))
            {
                FormattingOperationErrors.UnsupportedKind(context, pointer, target, shape, "fill", "Use setTableStyle or setCellFormat for tables and the chart operations for charts.");
            }
            else if (request?.Background == true && shape is not AutoShape)
            {
                FormattingOperationErrors.UnsupportedKind(context, pointer, target, shape, "background fill", "The fill \"background\" goes with auto shapes.");
            }
            else if (request?.Fill is PowerSharp.Formatting.GroupFill && shape.ParentGroup is null)
            {
                context.Report(
                    "PSA1013", pointer, PsaCodes.Format("PSA1013", "The shape is not in a group."), target, ["a shape in a group"], shape.GetType().Name,
                    "Give a fill of its own, or group the shape first.");
            }
        }

        if (request is not null)
        {
            s_parsed.AddOrUpdate(operation, request);
        }
    }

    public static void Apply(SetFillOperation operation, ApplyContext context)
    {
        FillRequest request = s_parsed.TryGetValue(operation, out FillRequest? parsed) ? parsed : throw new System.InvalidOperationException("The fill was not parsed.");
        foreach (string target in operation.Targets)
        {
            Shape shape = context.ResolveTarget<Shape>(target);
            var reference = ElementRef.Of(shape);
            context.ReportChanging(reference);
            if (shape is GroupShape group)
            {
                group.Format.Fill = request.Resolve(context, FormattingOperationErrors.BoxOf(shape));
            }
            else
            {
                if (shape is AutoShape auto)
                {
                    auto.UseBackgroundFill = request.Background;
                }

                FormattingOperationErrors.FormatOf(shape)!.Fill = request.Resolve(context, FormattingOperationErrors.BoxOf(shape));
            }

            context.ReportChanged(reference);
        }
    }
}
