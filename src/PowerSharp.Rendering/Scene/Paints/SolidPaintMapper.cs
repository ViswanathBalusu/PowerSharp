// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics.Paints;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Themes;

namespace PowerSharp.Rendering.Scene;

/// <summary>Resolves colors and makes solid paints (FR-SCN-093).</summary>
internal static class SolidPaintMapper
{
    /// <summary>Gets the paint of a color.</summary>
    /// <param name="color">The color as declared.</param>
    /// <param name="theme">The theme of <see cref="PageBuildState.Colors"/>, not that of the page that declares the shape, with the placeholder color when the fill comes from a style.</param>
    /// <param name="mode">The mode of the path that is filled.</param>
    internal static SolidPaint Map(ColorSpec color, EffectiveTheme theme, PathFillMode mode = PathFillMode.Normal)
    {
        return new SolidPaint(PathFillModeColors.Apply(theme.Resolve(color), mode));
    }
}
