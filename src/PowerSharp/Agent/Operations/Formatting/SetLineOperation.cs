// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Runtime.CompilerServices;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Operations.Formatting;

/// <summary>Changes the line of auto shapes, connectors and pictures (spec 10 section 12.4, FR-FMT-411).</summary>
public sealed record SetLineOperation() : DeckOperation("setLine")
{
    /// <summary>Gets the refs of the shapes.</summary>
    public required IReadOnlyList<string> Targets { get; init; }

    /// <summary>Gets the line.</summary>
    public required LineSpecJson Line { get; init; }
}

internal static class SetLineOperations
{
    private static readonly ConditionalWeakTable<SetLineOperation, LineRequest> s_parsed = [];

    public static void Validate(SetLineOperation operation, ValidationContext context)
    {
        var request = LineRequest.Parse(new SpecReader(context), operation.Line.Value, "/line");
        var targets = new List<(Shape Shape, string Pointer, string Ref)>();
        _ = FormattingOperationErrors.TryTargets(context, operation.Targets, targets);
        foreach ((Shape shape, string pointer, string target) in targets)
        {
            if (shape is not (AutoShape or Connector or PictureFrame))
            {
                FormattingOperationErrors.UnsupportedKind(
                    context, pointer, target, shape, "line", shape is GroupShape ? "Give the shapes inside the group." : "Use setBorders for tables and the chart operations for charts.");
            }
        }

        if (request is not null)
        {
            s_parsed.AddOrUpdate(operation, request);
        }
    }

    public static void Apply(SetLineOperation operation, ApplyContext context)
    {
        LineRequest request = s_parsed.TryGetValue(operation, out LineRequest? parsed) ? parsed : throw new System.InvalidOperationException("The line was not parsed.");
        foreach (string target in operation.Targets)
        {
            Shape shape = context.ResolveTarget<Shape>(target);
            var reference = ElementRef.Of(shape);
            context.ReportChanging(reference);
            ShapeFormat format = FormattingOperationErrors.FormatOf(shape)!;
            format.Line = request.Change(format.Line);
            context.ReportChanged(reference);
        }
    }
}
