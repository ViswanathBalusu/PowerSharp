// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Operations.Shapes;

/// <summary>Sets or toggles the flips of a shape (spec 09 section 12.3, FR-SHP-416).</summary>
public sealed record SetFlipOperation() : DeckOperation("setFlip")
{
    /// <summary>Gets the ref of the shape.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the horizontal flip to set, or with <see cref="Toggle"/> whether to toggle it; <see langword="null"/> leaves it.</summary>
    public bool? Horizontal { get; init; }

    /// <summary>Gets the vertical flip to set, or with <see cref="Toggle"/> whether to toggle it; <see langword="null"/> leaves it.</summary>
    public bool? Vertical { get; init; }

    /// <summary>Gets a value indicating whether the flips that are <see langword="true"/> are reversed instead of set.</summary>
    public bool Toggle { get; init; }

    /// <summary>Gets a value indicating whether a rotation lock of the shape is ignored.</summary>
    public bool OverrideLocks { get; init; }
}

internal static class FlipOperations
{
    public static void Validate(SetFlipOperation operation, ValidationContext context)
    {
        if (operation.Horizontal is null && operation.Vertical is null)
        {
            context.Report(PsaCodes.SchemaViolation, "/horizontal", "setFlip needs horizontal or vertical.", null, ["horizontal", "vertical"], "neither", "Set horizontal or vertical to true or false; with toggle, to true.");
        }

        RotationOperations.ValidateTarget(context, operation.Target, operation.OverrideLocks, flip: true);
    }

    public static void Apply(SetFlipOperation operation, ApplyContext context)
    {
        Shape shape = context.ResolveTarget<Shape>(operation.Target);
        ShapeFrame frame = shape.GetEffectiveFrame().Value;
        bool horizontal = Next(frame.FlipHorizontal, operation.Horizontal, operation.Toggle);
        bool vertical = Next(frame.FlipVertical, operation.Vertical, operation.Toggle);
        if (horizontal == frame.FlipHorizontal && vertical == frame.FlipVertical)
        {
            return;
        }

        shape.Transform = new DeclaredTransform(
            null,
            null,
            null,
            horizontal == frame.FlipHorizontal ? null : horizontal,
            vertical == frame.FlipVertical ? null : vertical);
        context.ReportChanged(ElementRef.Of(shape));
    }

    private static bool Next(bool current, bool? requested, bool toggle)
    {
        return toggle ? current ^ (requested == true) : requested ?? current;
    }
}
