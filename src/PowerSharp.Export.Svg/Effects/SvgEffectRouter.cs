// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Export.Svg.Diagnostics;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Export.Svg.Effects;

/// <summary>How the effects of a layer are written.</summary>
internal enum SvgEffectRoute
{
    /// <summary>There are none, or they are dropped.</summary>
    None,

    /// <summary>One filter on the group of the layer.</summary>
    Filter,

    /// <summary>A raster island of the layer.</summary>
    Island,
}

/// <summary>Chooses between filters, raster islands and nothing for the effects of a layer (spec 29 FR-SVG-044, FR-SVG-045).</summary>
internal sealed class SvgEffectRouter
{
    // Two sides of a matrix are equal, and at right angles, within this fraction.
    private const double Tolerance = 1e-3;

    private readonly SvgEffectsMode _mode;
    private readonly SvgProfile _profile;
    private readonly DiagnosticsReporter? _reporter;

    /// <summary>Creates a router.</summary>
    /// <param name="mode">The option <see cref="SvgExportOptions.Effects"/>.</param>
    /// <param name="profile">The profile, which decides the blend modes of filters.</param>
    /// <param name="reporter">Reports <c>PS2904</c> for every kind that is dropped.</param>
    public SvgEffectRouter(SvgEffectsMode mode, SvgProfile profile, DiagnosticsReporter? reporter = null)
    {
        _mode = mode;
        _profile = profile;
        _reporter = reporter;
    }

    /// <summary>Routes the effects of a layer.</summary>
    /// <param name="effects">The effects, or <see langword="null"/>.</param>
    /// <param name="toPage">The matrix from the space of the layer to the page, in whose points effects are measured.</param>
    /// <param name="paint">Gives the paint of an overlay.</param>
    /// <returns>The route.</returns>
    public SvgEffectRoute Route(EffectStack? effects, Matrix3x2 toPage, Func<Graphics.Resources.PaintId, Paint> paint)
    {
        ArgumentNullException.ThrowIfNull(paint);
        if (effects is not { IsEmpty: false })
        {
            return SvgEffectRoute.None;
        }

        switch (_mode)
        {
            case SvgEffectsMode.Drop:
                Drop(effects);
                return SvgEffectRoute.None;
            case SvgEffectsMode.RasterIslands:
                return SvgEffectRoute.Island;
            default:
                break;
        }

        if (!IsSimilarity(toPage))
        {
            return SvgEffectRoute.Island;
        }

        foreach (Effect effect in effects)
        {
            if (!HasFilter(effect, paint))
            {
                return SvgEffectRoute.Island;
            }
        }

        return SvgEffectRoute.Filter;
    }

    private static bool IsSimilarity(Matrix3x2 m)
    {
        double across = Math.Sqrt(((double)m.M11 * m.M11) + ((double)m.M12 * m.M12));
        double down = Math.Sqrt(((double)m.M21 * m.M21) + ((double)m.M22 * m.M22));
        double skew = ((double)m.M11 * m.M21) + ((double)m.M12 * m.M22);
        return across > 0d && down > 0d && double.IsFinite(across * down)
            && Math.Abs(across - down) <= Tolerance * across && Math.Abs(skew) <= Tolerance * across * down;
    }

    private bool HasFilter(Effect effect, Func<Graphics.Resources.PaintId, Paint> paint)
    {
        return effect switch
        {
            OuterShadowEffect shadow => shadow is { ScaleX: 1f, ScaleY: 1f, SkewX: 0f, SkewY: 0f },
            InnerShadowEffect or SoftEdgeEffect => true,

            // RR-SVG-003: browsers round the radius of feMorphology to pixels, which a small glow does not survive (T29.06.03).
            GlowEffect glow => glow.Radius >= SvgEffectParameters.SmallestFilteredGlow,
            BlurEffect blur => blur.GrowBounds,
            FillOverlayEffect overlay => paint(overlay.Paint) is SolidPaint && SupportsBlend(overlay.Blend),
            _ => false,
        };
    }

    // SVG 1.1 section 15.9; Filter Effects Level 1 section 9.6 takes every mode of mix-blend-mode.
    private bool SupportsBlend(BlendMode blend)
    {
        return _profile == SvgProfile.Svg2 || blend is BlendMode.Normal or BlendMode.Multiply or BlendMode.Screen or BlendMode.Darken or BlendMode.Lighten;
    }

    private void Drop(EffectStack effects)
    {
        if (_reporter is not { } reporter || !reporter.IsEnabled(DiagnosticDescriptors.EffectsDropped))
        {
            return;
        }

        foreach (Effect effect in effects)
        {
            reporter.Report(DiagnosticDescriptors.EffectsDropped, deduplicationKey: "PS2904|" + effect.Kind.ToString());
        }
    }
}
