// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics.Images;
using PowerSharp.Imaging.Svg.Css;

namespace PowerSharp.Imaging.Svg;

/// <summary>
/// The rendering hints of SVG that reach the display list (spec 14 section 6.9.6, FR-IMG-527): <c>shape-rendering: crispEdges</c> turns
/// antialiasing off where the display list has the choice, and <c>image-rendering: pixelated</c> (also <c>crisp-edges</c> and
/// <c>optimizeSpeed</c>) selects nearest-neighbour sampling.
/// </summary>
/// <remarks>
/// <para>
/// <b>What the display list can carry.</b> Only <c>PushClip</c> has an antialiasing flag; a fill or a stroke has none, so for those the
/// renderer's own choice stays, which the specification allows (the other values of <c>shape-rendering</c> are hints). The clips that
/// take the flag are the clip paths of <c>clipPath</c> elements (when every child of a path that was combined asked for crisp edges),
/// the clips of viewports (the root, nested <c>svg</c>, <c>use</c> of <c>svg</c> or <c>symbol</c>, <c>marker</c>) with the
/// <c>shape-rendering</c> of the element that makes the viewport, and the image. Everything else is antialiased, as the default.
/// </para>
/// <para>
/// <b>Values.</b> <c>crispEdges</c> is compared as a lowercase keyword, because the cascade lowercases the keyword values of the
/// property (<c>crispedges</c> is how it is stored). <c>auto</c>, <c>optimizeSpeed</c> and <c>geometricPrecision</c> antialias.
/// </para>
/// </remarks>
internal static class SvgRenderingHints
{
    /// <summary>Tells whether the edges of a shape or clip are antialiased.</summary>
    /// <param name="style">The style of the element.</param>
    /// <returns><see langword="false"/> only for <c>shape-rendering: crispEdges</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="style"/> is <see langword="null"/>.</exception>
    internal static bool IsAntialiased(SvgStyle style)
    {
        ArgumentNullException.ThrowIfNull(style);
        return !style.GetValue(CssProperty.ShapeRendering).AsSpan().Trim().Equals("crispedges", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Gets the resampling filter of an image from its <c>image-rendering</c>.</summary>
    /// <param name="style">The style of the element.</param>
    /// <returns><see cref="ImageInterpolation.Nearest"/> for <c>pixelated</c>, <c>crisp-edges</c> and <c>optimizeSpeed</c>; the filters of <see cref="SvgImageElement.GetInterpolation(string)"/> otherwise.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="style"/> is <see langword="null"/>.</exception>
    internal static ImageInterpolation GetInterpolation(SvgStyle style)
    {
        ArgumentNullException.ThrowIfNull(style);
        return SvgImageElement.GetInterpolation(style.GetValue(CssProperty.ImageRendering));
    }
}
