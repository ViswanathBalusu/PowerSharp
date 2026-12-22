// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp;

/// <summary>Where the title of the slides of a layout stands (spec 40 FR-ENH-100).</summary>
/// <param name="LayoutName">The layout name.</param>
/// <param name="Bounds">The position and size of the title; width and height are positive.</param>
/// <exception cref="ArgumentException">The name is blank or the bounds are empty.</exception>
public sealed record TitleRule(string LayoutName, Rect2D Bounds)
{
    private readonly Length _tolerance = new(BrandKit.DefaultToleranceEmu);

    /// <summary>Gets the layout name.</summary>
    public string LayoutName { get; } = BrandValues.NotBlank(LayoutName, nameof(LayoutName));

    /// <summary>Gets the bounds of the title.</summary>
    public Rect2D Bounds { get; } = Bounds.IsEmpty ? throw new ArgumentException("The bounds have a positive width and height.", nameof(Bounds)) : Bounds;

    /// <summary>Gets how far each edge of a title may differ from <see cref="Bounds"/> (default two points).</summary>
    public Length Tolerance
    {
        get => _tolerance;
        init => _tolerance = BrandValues.NotNegative(value, nameof(Tolerance));
    }
}
