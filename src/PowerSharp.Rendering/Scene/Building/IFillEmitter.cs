// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Themes;

namespace PowerSharp.Rendering.Scene;

/// <summary>An area to fill, for the background of a page or the inside of a shape.</summary>
/// <param name="Fill">The declared fill.</param>
/// <param name="Outline">The outline to fill, in the space of the current transform.</param>
/// <param name="Box">The size of the box that gradients, patterns and pictures are laid out in; its corner is the origin of the current space.</param>
/// <param name="Colors">
/// The theme of the page that is drawn (FR-SCN-050). Every color of the fill
/// is resolved with it.
/// </param>
/// <param name="Ref">The canonical ref of what is filled: a shape, or the page for a background.</param>
internal sealed record FillArea(Fill Fill, Path Outline, SizeF Box, EffectiveTheme Colors, string Ref)
{
    /// <summary>Gets the rule that decides what is inside the outline.</summary>
    internal FillRule FillRule { get; init; } = FillRule.NonZero;

    /// <summary>Gets the filled shape, or <see langword="null"/> for the background of a page.</summary>
    internal Shape? Shape { get; init; }

    /// <summary>Gets how the colors are changed for the path of a geometry; see <see cref="PathFillModeColors"/>.</summary>
    internal PathFillMode Mode { get; init; } = PathFillMode.Normal;

    /// <summary>Gets the matrix from the current space to the page, which a fill that does not turn with its shape needs.</summary>
    internal Matrix3x2 ToPage { get; init; } = Matrix3x2.Identity;

    /// <summary>Gets the matrix from the box of the fill to the page, or <see langword="null"/> when it is <see cref="ToPage"/>. They differ when a child shows the fill of its group.</summary>
    internal Matrix3x2? BoxToPage { get; init; }

    /// <summary>Gets the outline of the whole shape, in the space of the box; a gradient spans its bounds. Without it a gradient spans the box.</summary>
    internal Path? Boundary { get; init; }

    /// <summary>Gets what a gradient of the kind "shape" looks like.</summary>
    internal ShapeGradientForm GradientForm { get; init; }
}

/// <summary>
/// Draws fills of some kinds that are not solid: gradients and patterns (T24.02.05), pictures (T24.05.03). Implementations are listed in
/// <see cref="SceneComponents.FillEmitters"/> and keep no state between calls.
/// </summary>
internal interface IFillEmitter
{
    /// <summary>Draws the fill, or returns <see langword="false"/> and draws nothing when its kind is not one of this emitter.</summary>
    bool TryFill(PageBuildState page, FillArea area);
}
