// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Graphics.Layers.Reference;

/// <summary>
/// The reference compositor (spec 03 section 6.2, FR-DLS-047): it composites a layer result over a backdrop with the blend mode and
/// the operator of the layer by the general formula of W3C Compositing and Blending Level 1 (section 9), on premultiplied colors in
/// double precision. The managed rasterizer, the raster islands and the native core are compared against it.
/// </summary>
/// <remarks>
/// <para>
/// With the layer result s (after opacity) and the backdrop b, straight colors Cs and Cb and alphas αs and αb, the formula is
/// </para>
/// <code>
/// Cs' = (1 - αb) · Cs + αb · B(Cb, Cs)          (the blended source; B is the blend function)
/// co  = αs · Fa · Cs' + αb · Fb · Cb             (premultiplied result color)
/// αo  = αs · Fa + αb · Fb
/// </code>
/// <para>
/// where the factors Fa and Fb belong to the operator (<see cref="Factors(CompositeOperator, double, double)"/>). The product
/// αs·Cs' is formed as <c>(1 - αb) · αs·Cs + αs · αb · B</c> from the premultiplied source, so the unblended mode
/// <see cref="BlendMode.Normal"/> and every blend over an empty backdrop reproduce the premultiplied source exactly.
/// <see cref="CompositeOperator.PlusLighter"/> clamps the sum to 1 as the W3C text defines.
/// </para>
/// <para>
/// The straight colors that the blend function needs are the premultiplied components divided by the alpha, clamped to [0, 1], and
/// are not needed where an alpha is 0. The functions are pure, use only <c>+ - * /</c>, comparisons and
/// <see cref="Math.Sqrt(double)"/> in a fixed order, and so give bit-identical results on every platform.
/// </para>
/// </remarks>
internal static class Compositor
{
    /// <summary>Composites a layer result over a backdrop.</summary>
    /// <param name="source">The layer result, premultiplied, with its opacity already applied.</param>
    /// <param name="backdrop">The backdrop, premultiplied.</param>
    /// <param name="blend">The blend mode that combines the source with the backdrop.</param>
    /// <param name="composite">The operator that composites the blended source with the backdrop.</param>
    /// <returns>The premultiplied result.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// A component is NaN or infinite or an alpha is outside [0, 1]; <paramref name="blend"/> or <paramref name="composite"/> is not defined.
    /// </exception>
    internal static PremultipliedColorD Composite(
        PremultipliedColorD source,
        PremultipliedColorD backdrop,
        BlendMode blend,
        CompositeOperator composite)
    {
        RequireColor(source, nameof(source));
        RequireColor(backdrop, nameof(backdrop));
        if ((uint)blend > (uint)BlendMode.Luminosity)
        {
            throw new ArgumentOutOfRangeException(nameof(blend), blend, "The blend mode is not defined.");
        }

        if ((uint)composite > (uint)CompositeOperator.PlusLighter)
        {
            throw new ArgumentOutOfRangeException(nameof(composite), composite, "The composite operator is not defined.");
        }

        double alphaS = source.A;
        double alphaB = backdrop.A;
        (double fa, double fb) = Factors(composite, alphaS, alphaB);

        double sourceR = source.R;
        double sourceG = source.G;
        double sourceB = source.B;
        if (blend != BlendMode.Normal && alphaS > 0.0 && alphaB > 0.0)
        {
            // alpha_s * Cs' = (1 - alpha_b) * alpha_s * Cs + alpha_s * alpha_b * B(Cb, Cs)
            BlendFunctions.Rgb cs = Straight(source);
            BlendFunctions.Rgb cb = Straight(backdrop);
            BlendFunctions.Rgb blended = BlendFunctions.Blend(blend, cb, cs);
            double keep = 1.0 - alphaB;
            double weight = alphaS * alphaB;
            sourceR = (keep * source.R) + (weight * blended.R);
            sourceG = (keep * source.G) + (weight * blended.G);
            sourceB = (keep * source.B) + (weight * blended.B);
        }

        double r = (fa * sourceR) + (fb * backdrop.R);
        double g = (fa * sourceG) + (fb * backdrop.G);
        double b = (fa * sourceB) + (fb * backdrop.B);
        double a = (fa * alphaS) + (fb * alphaB);
        if (composite == CompositeOperator.PlusLighter)
        {
            r = Math.Min(1.0, r);
            g = Math.Min(1.0, g);
            b = Math.Min(1.0, b);
            a = Math.Min(1.0, a);
        }

        return new PremultipliedColorD(r, g, b, a);
    }

    /// <summary>Composites a layer result over a backdrop, scaling the layer result by the layer opacity first.</summary>
    /// <param name="source">The layer result, premultiplied, before the opacity.</param>
    /// <param name="backdrop">The backdrop, premultiplied.</param>
    /// <param name="opacity">The layer opacity in [0, 1] that multiplies every component of <paramref name="source"/> (spec 03 section 6.2).</param>
    /// <param name="blend">The blend mode that combines the source with the backdrop.</param>
    /// <param name="composite">The operator that composites the blended source with the backdrop.</param>
    /// <returns>The premultiplied result.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="opacity"/> is NaN or outside [0, 1]; otherwise as <see cref="Composite(PremultipliedColorD, PremultipliedColorD, BlendMode, CompositeOperator)"/>.
    /// </exception>
    internal static PremultipliedColorD Composite(
        PremultipliedColorD source,
        PremultipliedColorD backdrop,
        double opacity,
        BlendMode blend,
        CompositeOperator composite)
    {
        if (!(opacity >= 0.0 && opacity <= 1.0))
        {
            throw new ArgumentOutOfRangeException(nameof(opacity), opacity, "The opacity must be a number in [0, 1].");
        }

        var scaled = new PremultipliedColorD(source.R * opacity, source.G * opacity, source.B * opacity, source.A * opacity);
        return Composite(scaled, backdrop, blend, composite);
    }

    /// <summary>Composites single-precision colors in double precision and rounds the result to single precision once.</summary>
    /// <param name="source">The layer result, premultiplied, with its opacity already applied.</param>
    /// <param name="backdrop">The backdrop, premultiplied.</param>
    /// <param name="blend">The blend mode that combines the source with the backdrop.</param>
    /// <param name="composite">The operator that composites the blended source with the backdrop.</param>
    /// <returns>The premultiplied result.</returns>
    /// <exception cref="ArgumentOutOfRangeException">As <see cref="Composite(PremultipliedColorD, PremultipliedColorD, BlendMode, CompositeOperator)"/>.</exception>
    internal static PremultipliedColorF Composite(
        PremultipliedColorF source,
        PremultipliedColorF backdrop,
        BlendMode blend,
        CompositeOperator composite)
    {
        return Composite(PremultipliedColorD.From(source), PremultipliedColorD.From(backdrop), blend, composite).ToSingle();
    }

    /// <summary>Gets the factors Fa and Fb of an operator (W3C Compositing and Blending Level 1, section 9.1).</summary>
    /// <param name="composite">The operator.</param>
    /// <param name="alphaSource">The alpha of the source, in [0, 1].</param>
    /// <param name="alphaBackdrop">The alpha of the backdrop, in [0, 1].</param>
    /// <returns>The factor Fa of the source and the factor Fb of the backdrop; plus-lighter is (1, 1) and is clamped by the caller.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="composite"/> is not defined.</exception>
    internal static (double Fa, double Fb) Factors(CompositeOperator composite, double alphaSource, double alphaBackdrop)
    {
        switch (composite)
        {
            case CompositeOperator.SourceOver:
                return (1.0, 1.0 - alphaSource);
            case CompositeOperator.Clear:
                return (0.0, 0.0);
            case CompositeOperator.Copy:
                return (1.0, 0.0);
            case CompositeOperator.Destination:
                return (0.0, 1.0);
            case CompositeOperator.DestinationOver:
                return (1.0 - alphaBackdrop, 1.0);
            case CompositeOperator.SourceIn:
                return (alphaBackdrop, 0.0);
            case CompositeOperator.DestinationIn:
                return (0.0, alphaSource);
            case CompositeOperator.SourceOut:
                return (1.0 - alphaBackdrop, 0.0);
            case CompositeOperator.DestinationOut:
                return (0.0, 1.0 - alphaSource);
            case CompositeOperator.SourceAtop:
                return (alphaBackdrop, 1.0 - alphaSource);
            case CompositeOperator.DestinationAtop:
                return (1.0 - alphaBackdrop, alphaSource);
            case CompositeOperator.Xor:
                return (1.0 - alphaBackdrop, 1.0 - alphaSource);
            case CompositeOperator.PlusLighter:
                return (1.0, 1.0);
            default:
                throw new ArgumentOutOfRangeException(nameof(composite), composite, "The composite operator is not defined.");
        }
    }

    /// <summary>
    /// Tells whether a layer whose result is fully transparent leaves the backdrop unchanged under an operator, so that a builder may
    /// drop a layer of opacity 0 (FR-DLS-018).
    /// </summary>
    /// <param name="composite">The operator.</param>
    /// <returns>
    /// <see langword="true"/> when Fb is 1 for a source alpha of 0 (source-over, destination, destination-over, destination-out,
    /// source-atop, xor and plus-lighter); <see langword="false"/> when the operator clears or replaces the backdrop (clear, copy,
    /// source-in, destination-in, source-out and destination-atop).
    /// </returns>
    internal static bool KeepsBackdropWhereSourceIsTransparent(CompositeOperator composite)
    {
        switch (composite)
        {
            case CompositeOperator.Clear:
            case CompositeOperator.Copy:
            case CompositeOperator.SourceIn:
            case CompositeOperator.DestinationIn:
            case CompositeOperator.SourceOut:
            case CompositeOperator.DestinationAtop:
                return false;
            default:
                return true;
        }
    }

    private static BlendFunctions.Rgb Straight(PremultipliedColorD color)
    {
        // The caller has checked that the alpha is positive.
        return new BlendFunctions.Rgb(
            Math.Clamp(color.R / color.A, 0.0, 1.0),
            Math.Clamp(color.G / color.A, 0.0, 1.0),
            Math.Clamp(color.B / color.A, 0.0, 1.0));
    }

    private static void RequireColor(PremultipliedColorD color, string paramName)
    {
        if (!double.IsFinite(color.R) || !double.IsFinite(color.G) || !double.IsFinite(color.B) || !(color.A >= 0.0 && color.A <= 1.0))
        {
            throw new ArgumentOutOfRangeException(paramName, color, "The components must be finite and the alpha must be in [0, 1].");
        }
    }
}
