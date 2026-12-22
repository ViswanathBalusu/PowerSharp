// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics.Backends;

namespace PowerSharp.Export.Svg;

/// <summary>The constructs that an SVG document expresses without a raster island (spec 29 FR-SVG-049).</summary>
internal static class SvgBackendCapabilities
{
    /// <summary>Gets the constructs of a profile and the modes of the options.</summary>
    /// <param name="profile">The profile.</param>
    /// <param name="text">The text mode.</param>
    /// <param name="effects">The effects mode.</param>
    /// <returns>The flags; never <see cref="BackendCapabilities.ShapeGradients"/>.</returns>
    public static BackendCapabilities For(SvgProfile profile, SvgTextMode text, SvgEffectsMode effects)
    {
        return BackendCapabilities.RectGradients
            | BackendCapabilities.PatternPaint
            | BackendCapabilities.ImageTiling
            | BackendCapabilities.Links
            | BackendCapabilities.Isolation
            | BackendCapabilities.SoftMasks
            | (text == SvgTextMode.Text ? BackendCapabilities.TextAsGlyphs : BackendCapabilities.None)
            | (effects == SvgEffectsMode.Filters ? BackendCapabilities.Effects : BackendCapabilities.None)
            | (profile == SvgProfile.Svg2 ? BackendCapabilities.BlendModes : BackendCapabilities.None);
    }
}
