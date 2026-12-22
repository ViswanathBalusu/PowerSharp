// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Operations.Shapes;

/// <summary>Marks a shape as decoration, which screen readers leave out, or as content again (spec 09 section 12.3, FR-SHP-430).</summary>
public sealed record SetDecorativeOperation() : DeckOperation("setDecorative")
{
    /// <summary>Gets the ref of the shape.</summary>
    public required string Target { get; init; }

    /// <summary>Gets a value indicating whether the shape is decoration.</summary>
    public required bool Decorative { get; init; }

    /// <summary>
    /// Gets whether the alternative text and its title are removed when <see cref="Decorative"/> is <see langword="true"/>; they are unless this is
    /// <see langword="false"/>.
    /// </summary>
    public bool? ClearAltText { get; init; }
}

internal static class DecorativeOperations
{
    public static void Validate(SetDecorativeOperation operation, ValidationContext context)
    {
        _ = context.TryResolveTarget(operation.Target, "/target", out Shape? _);
    }

    public static void Apply(SetDecorativeOperation operation, ApplyContext context)
    {
        Shape shape = context.ResolveTarget<Shape>(operation.Target);
        bool clears = operation.Decorative && operation.ClearAltText != false && (shape.AltText is not null || shape.AltTextTitle is not null);
        if (shape.IsDecorative == operation.Decorative && !clears)
        {
            return;
        }

        shape.IsDecorative = operation.Decorative;
        if (clears)
        {
            shape.AltText = null;
            shape.AltTextTitle = null;
        }

        context.ReportChanged(ElementRef.Of(shape));
    }
}
