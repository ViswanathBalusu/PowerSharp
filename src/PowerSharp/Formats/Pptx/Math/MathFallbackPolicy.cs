// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Formats.Pptx;

/// <summary>
/// What a save writes for programs that do not read equations, in the <c>mc:Fallback</c> beside a shape or table with math that is new or changed since the load (spec 19 section 6.8, FR-MTH-213). A shape whose
/// math did not change keeps the fallback that it was read with, whatever the policy says.
/// </summary>
public enum MathFallbackPolicy
{
    /// <summary>
    /// A picture of the shape, as PowerPoint writes it. It needs <see cref="LayoutServices.MathSnapshot"/>: without the service, for a table, for a notes page and when the service gives no picture, the save
    /// writes <see cref="LinearText"/>.
    /// </summary>
    Picture,

    /// <summary>The shape itself, with each equation as text in the UnicodeMath linear format, for example <c>a/b</c>.</summary>
    LinearText,

    /// <summary>No fallback: programs that do not read equations show nothing in the place of the shape.</summary>
    None,
}
