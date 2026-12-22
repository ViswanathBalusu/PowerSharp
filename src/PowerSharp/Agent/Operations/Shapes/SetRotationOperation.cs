// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Primitives;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Operations.Shapes;

/// <summary>Sets or adds the rotation of a shape (spec 09 section 12.3, FR-SHP-415).</summary>
public sealed record SetRotationOperation() : DeckOperation("setRotation")
{
    /// <summary>Gets the ref of the shape.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the clockwise angle in degrees, from -3,600 to 3,600; the result is normalized to 0 up to 360.</summary>
    public required double Degrees { get; init; }

    /// <summary>Gets a value indicating whether the angle is added to the current rotation.</summary>
    public bool Relative { get; init; }

    /// <summary>Gets a value indicating whether a rotation lock of the shape is ignored.</summary>
    public bool OverrideLocks { get; init; }
}

internal static class RotationOperations
{
    public static void Validate(SetRotationOperation operation, ValidationContext context)
    {
        _ = context.CheckRange<double>(operation.Degrees, -3600, 3600, "/degrees");
        ValidateTarget(context, operation.Target, operation.OverrideLocks, flip: false);
    }

    public static void Apply(SetRotationOperation operation, ApplyContext context)
    {
        Shape shape = context.ResolveTarget<Shape>(operation.Target);
        Angle current = shape.GetEffectiveFrame().Value.Rotation.Normalize();
        var turn = Angle.FromDegrees(operation.Degrees);
        Angle rotation = (operation.Relative ? current + turn.Normalize() : turn).Normalize();
        if (rotation == current)
        {
            return;
        }

        shape.Transform = new DeclaredTransform(null, null, rotation, null, null);
        context.ReportChanged(ElementRef.Of(shape));
    }

    /// <summary>The checks that rotation and flips share: the kind, and the rotation lock (FR-SHP-042).</summary>
    public static void ValidateTarget(ValidationContext context, string target, bool overrideLocks, bool flip)
    {
        if (!context.TryResolveTarget(target, "/target", out Shape? shape))
        {
            return;
        }

        if (!RotationSupport.Supports(shape.Kind))
        {
            var kinds = new List<string>();
            foreach (ShapeKind kind in System.Enum.GetValues<ShapeKind>())
            {
                if (RotationSupport.Supports(kind))
                {
                    kinds.Add(kind.ToString());
                }
            }

            _ = ShapeOperationErrors.Report(context, "/target", ShapeOperationErrors.KindWithoutRotation(shape.Kind.ToString(), flip, kinds), ElementRef.Of(shape).ToString());
            return;
        }

        _ = ShapeTargets.CheckLock(context, shape, ShapeLockFlags.Rotate, "rotate", overrideLocks, "/target");
    }
}
