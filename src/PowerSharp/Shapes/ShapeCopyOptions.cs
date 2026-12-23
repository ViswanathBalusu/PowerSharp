// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Shapes;

/// <summary>What a copy of a shape brings with it.</summary>
public sealed record ShapeCopyOptions
{
    /// <summary>
    /// Gets whether the animations of the shape are copied: its effects come to the end of the main sequence of the page, with their triggers (FR-ANI-252). What a click on another shape or on this one
    /// starts is not copied, as in PowerPoint.
    /// </summary>
    public bool IncludeAnimations { get; init; }
}
