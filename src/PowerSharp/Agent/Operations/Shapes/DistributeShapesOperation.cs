// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Text.Json.Serialization;
using PowerSharp.Primitives;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Arrangement;

namespace PowerSharp.AgentInterface.Operations.Shapes;

/// <summary>Spaces shapes of one parent evenly, or with a fixed gap (spec 09 section 12.3, FR-SHP-425).</summary>
public sealed record DistributeShapesOperation() : DeckOperation("distributeShapes")
{
    /// <summary>Gets the refs of the shapes, which have the same parent.</summary>
    public required IReadOnlyList<string> Targets { get; init; }

    /// <summary>Gets the axis.</summary>
    [JsonConverter(typeof(DistributeDirectionConverter))]
    public required DistributeDirection Direction { get; init; }

    /// <summary>Gets what the shapes are distributed against: the selection (default) or the slide.</summary>
    [JsonConverter(typeof(AlignReferenceConverter))]
    public AlignReference RelativeTo { get; init; }

    /// <summary>Gets the fixed gap between consecutive shapes, or <see langword="null"/> for equal gaps (FR-SHP-235).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public LengthJson? Spacing { get; init; }

    /// <summary>Gets what is measured; the rotated frame by default.</summary>
    [JsonConverter(typeof(BoundsKindConverter))]
    public BoundsKind? Bounds { get; init; }

    /// <summary>Gets a value indicating whether move locks of the shapes are ignored.</summary>
    public bool OverrideLocks { get; init; }
}

internal static class DistributeOperations
{
    public static void Validate(DistributeShapesOperation operation, ValidationContext context)
    {
        List<Shape>? shapes = ShapeTargets.Resolve(context, operation.Targets);
        if (operation.RelativeTo == AlignReference.KeyShape)
        {
            context.Report(PsaCodes.ValueOutOfRange, "/relativeTo", "Distribution has no key shape.", null, ["selection", "slide"], "keyShape", "Set relativeTo to selection or slide.");
            return;
        }

        Length? spacing = null;
        if (operation.Spacing is { } value)
        {
            if (!value.TryResolve(context, "/spacing", null, out Length gap)
                || !context.CheckRange(gap, Length.MinCoordinate, Length.MaxCoordinate, "/spacing"))
            {
                return;
            }

            spacing = gap;
        }

        if (shapes is null || !AlignOperations.CheckMoveLocks(context, shapes, operation.OverrideLocks))
        {
            return;
        }

        if (shapes.Count < 3 && spacing is null && operation.RelativeTo == AlignReference.Selection)
        {
            _ = ShapeOperationErrors.Report(context, "/targets", ShapeOperationErrors.TooFewShapes(shapes.Count, 3, "distributeShapes"));
            return;
        }

        AlignOperations.CheckRange(context, Distributor.CreatePlan(shapes[0].Tree!, shapes, operation.Direction, Options(operation, spacing)).Moves);
    }

    public static void Apply(DistributeShapesOperation operation, ApplyContext context)
    {
        List<Shape> shapes = ShapeTargets.Of(context, operation.Targets);
        ShapeFrame[] before = AlignOperations.Frames(shapes);
        shapes[0].Tree!.Distribute(shapes, operation.Direction, Options(operation, operation.Spacing?.AbsoluteLength));
        AlignOperations.ReportMoved(context, shapes, before);
    }

    private static DistributeOptions Options(DistributeShapesOperation operation, Length? spacing)
    {
        return new DistributeOptions { RelativeTo = operation.RelativeTo, Bounds = operation.Bounds, Spacing = spacing };
    }
}
