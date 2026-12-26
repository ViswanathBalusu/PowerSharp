// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics.Images.Effects;
using PowerSharp.Graphics.Paints;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Graphics.Building;

/// <summary>What a color is used for.</summary>
internal enum PaintRole
{
    /// <summary>A filled path.</summary>
    Fill,

    /// <summary>A stroked path.</summary>
    Line,

    /// <summary>Glyphs and their outlines.</summary>
    Text,

    /// <summary>An image.</summary>
    Picture,

    /// <summary>A shadow, a glow or an overlay.</summary>
    Effect,
}

/// <summary>Changes the colors of the commands that a <see cref="DisplayListBuilder"/> records, so that whoever draws need not know of it.</summary>
/// <remarks>Commands of sub-lists are changed when they are recorded, not when the sub-list is drawn. An imported list keeps its colors unless it is imported with a filter.</remarks>
internal abstract class DisplayListColorFilter
{
    /// <summary>Gets the color that takes the place of another one.</summary>
    internal abstract ColorF Map(ColorF color, PaintRole role);

    /// <summary>Gets the effect that changes an image, or <see langword="null"/> when it keeps its colors.</summary>
    /// <param name="role"><see cref="PaintRole.Picture"/> for an image that is drawn, the use of the paint for an image that is one.</param>
    internal abstract ImageEffect? GetImageEffect(PaintRole role);

    /// <summary>Tells whether shadows, glows and overlays are drawn.</summary>
    internal abstract bool DrawsEffects { get; }

    /// <summary>Gets the stops whose colors are mapped in the place of those of a gradient, with the way they are interpolated; by default the gradient itself.</summary>
    /// <param name="stops">The stops.</param>
    /// <param name="space">The space of the interpolation.</param>
    /// <param name="alpha">How the alpha takes part in it.</param>
    internal virtual (GradientStops Stops, GradientSpace Space, AlphaInterpolation Alpha) PrepareGradient(GradientStops stops, GradientSpace space, AlphaInterpolation alpha)
    {
        return (stops, space, alpha);
    }
}
