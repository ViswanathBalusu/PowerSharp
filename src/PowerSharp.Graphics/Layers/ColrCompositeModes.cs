// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Graphics.Layers;

/// <summary>
/// The mapping of the 28 composite modes of the <c>COLR</c> version 1 table (OpenType 1.9.1, <c>PaintComposite</c>, enumeration
/// <c>CompositeMode</c>) to display-list layer parameters (spec 03 section 4.5, FR-DLS-048).
/// </summary>
/// <remarks>
/// A Porter-Duff mode (0 to 12) maps to <see cref="BlendMode.Normal"/> with the operator; a blend mode (13 to 27) maps to the
/// blend mode with <see cref="CompositeOperator.SourceOver"/>. The producer puts the source in one isolated layer with the
/// returned pair so that the composite never reads the page backdrop; the backdrop of the composite is the content drawn before
/// it inside the colour glyph's own isolated layer. The font's <c>COMPOSITE_PLUS</c> is <see cref="CompositeOperator.PlusLighter"/>.
/// </remarks>
public static class ColrCompositeModes
{
    /// <summary>The number of composite modes of <c>COLR</c> version 1: the values 0 to 27.</summary>
    public const int Count = 28;

    private static readonly (BlendMode Blend, CompositeOperator Composite)[] s_modes =
    [
        (BlendMode.Normal, CompositeOperator.Clear),
        (BlendMode.Normal, CompositeOperator.Copy),
        (BlendMode.Normal, CompositeOperator.Destination),
        (BlendMode.Normal, CompositeOperator.SourceOver),
        (BlendMode.Normal, CompositeOperator.DestinationOver),
        (BlendMode.Normal, CompositeOperator.SourceIn),
        (BlendMode.Normal, CompositeOperator.DestinationIn),
        (BlendMode.Normal, CompositeOperator.SourceOut),
        (BlendMode.Normal, CompositeOperator.DestinationOut),
        (BlendMode.Normal, CompositeOperator.SourceAtop),
        (BlendMode.Normal, CompositeOperator.DestinationAtop),
        (BlendMode.Normal, CompositeOperator.Xor),
        (BlendMode.Normal, CompositeOperator.PlusLighter),
        (BlendMode.Screen, CompositeOperator.SourceOver),
        (BlendMode.Overlay, CompositeOperator.SourceOver),
        (BlendMode.Darken, CompositeOperator.SourceOver),
        (BlendMode.Lighten, CompositeOperator.SourceOver),
        (BlendMode.ColorDodge, CompositeOperator.SourceOver),
        (BlendMode.ColorBurn, CompositeOperator.SourceOver),
        (BlendMode.HardLight, CompositeOperator.SourceOver),
        (BlendMode.SoftLight, CompositeOperator.SourceOver),
        (BlendMode.Difference, CompositeOperator.SourceOver),
        (BlendMode.Exclusion, CompositeOperator.SourceOver),
        (BlendMode.Multiply, CompositeOperator.SourceOver),
        (BlendMode.Hue, CompositeOperator.SourceOver),
        (BlendMode.Saturation, CompositeOperator.SourceOver),
        (BlendMode.Color, CompositeOperator.SourceOver),
        (BlendMode.Luminosity, CompositeOperator.SourceOver),
    ];

    /// <summary>Maps a <c>COLR</c> version 1 composite mode to the blend mode and operator of a layer.</summary>
    /// <param name="compositeMode">The value of the <c>CompositeMode</c> field, 0 (<c>COMPOSITE_CLEAR</c>) to 27 (<c>COMPOSITE_HSL_LUMINOSITY</c>).</param>
    /// <returns>The blend mode and the composite operator of the layer.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="compositeMode"/> is not in [0, 27].</exception>
    public static (BlendMode Blend, CompositeOperator Composite) Map(int compositeMode)
    {
        if ((uint)compositeMode >= Count)
        {
            throw new ArgumentOutOfRangeException(nameof(compositeMode), compositeMode, "The COLR composite mode must be in [0, 27].");
        }

        return s_modes[compositeMode];
    }

    /// <summary>Maps a <c>COLR</c> version 1 composite mode without throwing for values that the table does not define.</summary>
    /// <param name="compositeMode">The value of the <c>CompositeMode</c> field.</param>
    /// <param name="blend">Receives the blend mode, or <see cref="BlendMode.Normal"/> when the mode is not defined.</param>
    /// <param name="composite">Receives the operator, or <see cref="CompositeOperator.SourceOver"/> when the mode is not defined.</param>
    /// <returns><see langword="true"/> when <paramref name="compositeMode"/> is in [0, 27].</returns>
    public static bool TryMap(int compositeMode, out BlendMode blend, out CompositeOperator composite)
    {
        if ((uint)compositeMode >= Count)
        {
            blend = BlendMode.Normal;
            composite = CompositeOperator.SourceOver;
            return false;
        }

        (blend, composite) = s_modes[compositeMode];
        return true;
    }
}
