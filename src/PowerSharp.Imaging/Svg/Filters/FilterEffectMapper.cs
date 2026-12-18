// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Graphics.Effects;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Imaging.Svg.Filters;

/// <summary>The display-list effect that a recognized filter chain maps to.</summary>
internal enum FilterEffectChainKind : byte
{
    /// <summary><c>feGaussianBlur</c> of <c>SourceGraphic</c>: a <see cref="BlurEffect"/>.</summary>
    Blur,

    /// <summary><c>feDropShadow</c>, or the shadow chain of blur, offset, flood and merge: an <see cref="OuterShadowEffect"/>.</summary>
    Shadow,
}

/// <summary>A filter graph whose primitives form a chain that a display-list effect reproduces, with the primitives that give its parameters.</summary>
/// <param name="Kind">The effect.</param>
/// <param name="Blur">The <c>feGaussianBlur</c> that gives the blur, or <see langword="null"/> for none.</param>
/// <param name="Offset">The <c>feOffset</c> that gives the shadow offset, or <see langword="null"/> for none.</param>
/// <param name="Flood">The <c>feFlood</c> that gives the shadow colour, or <see langword="null"/> for opaque black.</param>
/// <param name="DropShadow">The <c>feDropShadow</c> that gives every parameter of the shadow, or <see langword="null"/>.</param>
internal sealed record FilterEffectChain(FilterEffectChainKind Kind, FilterNode? Blur, FilterNode? Offset, FilterNode? Flood, FilterNode? DropShadow);

/// <summary>A filter drawn as a display-list effect: the effect of a layer around the content of the element, clipped to the filter region.</summary>
/// <param name="Effect">The effect, or <see langword="null"/> when the chain changes nothing (a blur of standard deviation 0) and only the region clips.</param>
/// <param name="Region">The filter region in the user space of the element.</param>
internal readonly record struct SvgFilterEffect(Effect? Effect, RectangleF Region);

/// <summary>
/// Maps the filter chains that DrawingML effects reproduce to display-list effects instead of rasterizing them (spec 14 section 6.9.10,
/// FR-IMG-520), so that they stay vector and resolution-independent.
/// </summary>
/// <remarks>
/// <para>
/// <b>Recognized chains.</b> Every primitive of the filter must take part, and none may give its own subregion (<c>x</c>, <c>y</c>,
/// <c>width</c>, <c>height</c>), since a subregion clips its result:
/// </para>
/// <list type="bullet">
/// <item><description><c>feGaussianBlur</c> of <c>SourceGraphic</c> with <c>edgeMode="none"</c> → <see cref="BlurEffect"/> with radius 2σ (the effect's σ is its radius ÷ 2) that grows the bounds.</description></item>
/// <item><description><c>feDropShadow</c> of <c>SourceGraphic</c> → <see cref="OuterShadowEffect"/> with the flood colour and opacity, blur radius 2σ, and the distance and direction of (dx, dy).</description></item>
/// <item><description>The shadow chain: <c>SourceAlpha</c> → <c>feGaussianBlur</c> and <c>feOffset</c> (one of each at most, at least one, in either order), optionally coloured by
/// <c>feFlood</c> + <c>feComposite operator="in"</c> (the core may then start from <c>SourceGraphic</c>, whose alpha is all that <c>in</c> reads), and placed under
/// <c>SourceGraphic</c> by <c>feMerge</c> (shadow node, then <c>SourceGraphic</c>) or <c>feComposite operator="over"</c> (<c>SourceGraphic</c> over the shadow)
/// → <see cref="OuterShadowEffect"/>; without a flood the shadow is opaque black.</description></item>
/// </list>
/// <para>
/// <b>When the effect is not used.</b> An effect has one blur radius, so the mapping needs the same standard deviation along both axes
/// (after <c>primitiveUnits="objectBoundingBox"</c> scales them by the box) and a transform to the page that keeps circles circles (a
/// uniform scale with rotation or reflection); otherwise the filter is evaluated in pixels as before. Effect lengths are in the user space of
/// the element, the space of the layer that carries them; the renderer maps them with the layer's transform (FR-DLS-046).
/// </para>
/// <para>
/// <b>Approximations.</b> The effect composes in the colour space of the renderer, not in <c>color-interpolation-filters</c>; for content of one
/// colour, and for every shadow, the result is the same, and colour edges inside a blurred element may differ slightly. The offset is exact
/// rather than rounded to whole pixels of a grid.
/// </para>
/// </remarks>
internal static class FilterEffectMapper
{
    // The relative tolerance of "equal" standard deviations and of a similarity transform.
    private const double Tolerance = 1e-6;

    /// <summary>Recognizes the chain of a filter graph.</summary>
    /// <param name="graph">The graph.</param>
    /// <returns>The chain, or <see langword="null"/> when the graph is not one of the recognized chains.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="graph"/> is <see langword="null"/>.</exception>
    internal static FilterEffectChain? Recognize(SvgFilterGraph graph)
    {
        ArgumentNullException.ThrowIfNull(graph);
        IReadOnlyList<FilterNode> nodes = graph.Nodes;
        if (nodes.Count == 0 || graph.UnsupportedPrimitive is not null || graph.UsesEmptyInput)
        {
            return null;
        }

        foreach (FilterNode node in nodes)
        {
            if (!IsPlain(node))
            {
                return null;
            }
        }

        if (nodes.Count == 1)
        {
            FilterNode only = nodes[0];
            if (only.Inputs.Length != 1 || only.Inputs[0].Kind != FilterInputKind.SourceGraphic)
            {
                return null;
            }

            return only.Kind switch
            {
                FilterPrimitiveKind.GaussianBlur when only.Edge == FilterEdgeMode.None => new FilterEffectChain(FilterEffectChainKind.Blur, only, null, null, null),
                FilterPrimitiveKind.DropShadow => new FilterEffectChain(FilterEffectChainKind.Shadow, null, null, null, only),
                _ => null,
            };
        }

        return RecognizeShadowChain(nodes);
    }

    /// <summary>Creates the effect of a recognized chain for an element.</summary>
    /// <param name="chain">The chain.</param>
    /// <param name="region">The filter region, with the units of the primitives.</param>
    /// <param name="userToPage">The transform from the user space of the element to the page of the builder (its current transform).</param>
    /// <param name="effect">The effect and the region when the result is <see langword="true"/>.</param>
    /// <returns><see langword="false"/> when the effect cannot reproduce the filter here (an anisotropic blur or transform, a value that is not finite): the filter is then evaluated in pixels.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="chain"/> is <see langword="null"/>.</exception>
    internal static bool TryCreate(FilterEffectChain chain, in FilterRegion region, Matrix3x2 userToPage, out SvgFilterEffect effect)
    {
        ArgumentNullException.ThrowIfNull(chain);
        effect = default;
        var bounds = new RectangleF((float)region.X, (float)region.Y, (float)region.Width, (float)region.Height);
        if (!bounds.IsFinite || !IsSimilarity(userToPage))
        {
            return false;
        }

        double boxX = 1.0;
        double boxY = 1.0;
        if (region.PrimitiveUnitsBoundingBox && region.BoundingBox is { } box)
        {
            boxX = box.Width;
            boxY = box.Height;
        }

        if (chain.Kind == FilterEffectChainKind.Blur)
        {
            if (!TryGetSigma(chain.Blur!, boxX, boxY, clampEachAxis: false, out double sigma))
            {
                return false;
            }

            float radius = (float)(2.0 * sigma);
            if (!float.IsFinite(radius))
            {
                return false;
            }

            effect = new SvgFilterEffect(radius > 0f ? new BlurEffect(radius, growBounds: true) : null, bounds);
            return true;
        }

        double shadowSigma = 0.0;
        double dx;
        double dy;
        ColorF color;
        if (chain.DropShadow is { } drop)
        {
            if (!TryGetSigma(drop, boxX, boxY, clampEachAxis: true, out shadowSigma))
            {
                return false;
            }

            dx = drop.Dx * boxX;
            dy = drop.Dy * boxY;
            color = drop.FloodColor;
        }
        else
        {
            if (chain.Blur is { } blur && !TryGetSigma(blur, boxX, boxY, clampEachAxis: false, out shadowSigma))
            {
                return false;
            }

            dx = (chain.Offset?.Dx ?? 0.0) * boxX;
            dy = (chain.Offset?.Dy ?? 0.0) * boxY;
            color = chain.Flood?.FloodColor ?? new ColorF(0f, 0f, 0f, 1f);
        }

        double distance = Math.Sqrt((dx * dx) + (dy * dy));
        double direction = distance > 0.0 ? DeterministicMath.Atan2(dy, dx) : 0.0;
        float blurRadius = (float)(2.0 * shadowSigma);
        float floatDistance = (float)distance;
        float floatDirection = (float)direction;
        if (!float.IsFinite(blurRadius) || !float.IsFinite(floatDistance) || !float.IsFinite(floatDirection)
            || !float.IsFinite(color.R) || !float.IsFinite(color.G) || !float.IsFinite(color.B) || !float.IsFinite(color.A))
        {
            return false;
        }

        var shadowColor = new ColorF(Clamp01(color.R), Clamp01(color.G), Clamp01(color.B), Clamp01(color.A));
        effect = new SvgFilterEffect(new OuterShadowEffect(shadowColor, blurRadius, floatDistance, floatDirection), bounds);
        return true;
    }

    /// <summary>Tells whether the linear part of a transform is a uniform scale with a rotation or reflection, which maps a circular blur to a circular blur.</summary>
    /// <param name="transform">The transform.</param>
    /// <returns><see langword="true"/> for a similarity that does not collapse the plane.</returns>
    internal static bool IsSimilarity(Matrix3x2 transform)
    {
        double a = transform.M11;
        double b = transform.M12;
        double c = transform.M21;
        double d = transform.M22;
        double scaleX = (a * a) + (b * b);
        double scaleY = (c * c) + (d * d);
        double dot = (a * c) + (b * d);
        double scale = Math.Max(scaleX, scaleY);
        if (!(scale > 0.0) || !double.IsFinite(scale))
        {
            return false;
        }

        return Math.Abs(scaleX - scaleY) <= Tolerance * scale && Math.Abs(dot) <= Tolerance * scale;
    }

    private static FilterEffectChain? RecognizeShadowChain(IReadOnlyList<FilterNode> nodes)
    {
        int lastIndex = nodes.Count - 1;
        FilterNode last = nodes[lastIndex];
        FilterInput shadowInput;
        if (last.Kind == FilterPrimitiveKind.Merge && last.Inputs.Length == 2 && last.Inputs[1].Kind == FilterInputKind.SourceGraphic)
        {
            shadowInput = last.Inputs[0];
        }
        else if (last.Kind == FilterPrimitiveKind.Composite && last.Operator == FilterCompositeOperator.Over
            && last.Inputs[0].Kind == FilterInputKind.SourceGraphic)
        {
            shadowInput = last.Inputs[1];
        }
        else
        {
            return null;
        }

        if (shadowInput.Kind != FilterInputKind.Result)
        {
            return null;
        }

        var used = new HashSet<int> { lastIndex };
        int coreIndex = shadowInput.Node;
        FilterNode shadow = nodes[coreIndex];
        FilterNode? flood = null;
        bool sourceGraphicAllowed = false;
        if (shadow.Kind == FilterPrimitiveKind.Composite && shadow.Operator == FilterCompositeOperator.In)
        {
            // The flood coloured "in" the alpha of the core: only the alpha of the core counts, so the core may start from SourceGraphic.
            if (shadow.Inputs[0].Kind != FilterInputKind.Result || shadow.Inputs[1].Kind != FilterInputKind.Result
                || nodes[shadow.Inputs[0].Node].Kind != FilterPrimitiveKind.Flood)
            {
                return null;
            }

            used.Add(coreIndex);
            used.Add(shadow.Inputs[0].Node);
            flood = nodes[shadow.Inputs[0].Node];
            coreIndex = shadow.Inputs[1].Node;
            sourceGraphicAllowed = true;
        }

        FilterNode? blur = null;
        FilterNode? offset = null;
        for (int step = 0; ; step++)
        {
            if (step == 2 || !used.Add(coreIndex))
            {
                return null;
            }

            FilterNode core = nodes[coreIndex];
            if (core.Kind == FilterPrimitiveKind.GaussianBlur && blur is null && core.Edge == FilterEdgeMode.None)
            {
                blur = core;
            }
            else if (core.Kind == FilterPrimitiveKind.Offset && offset is null)
            {
                offset = core;
            }
            else
            {
                return null;
            }

            FilterInput input = core.Inputs[0];
            if (input.Kind == FilterInputKind.Result)
            {
                coreIndex = input.Node;
                continue;
            }

            if (input.Kind == FilterInputKind.SourceAlpha || (input.Kind == FilterInputKind.SourceGraphic && sourceGraphicAllowed))
            {
                break;
            }

            return null;
        }

        return used.Count == nodes.Count ? new FilterEffectChain(FilterEffectChainKind.Shadow, blur, offset, flood, null) : null;
    }

    // The one standard deviation of a blur in user units; false when the two axes differ. A blur passes its input through when a value
    // is negative or both are 0 (feGaussianBlur), or blurs nothing along an axis whose value is not positive (feDropShadow).
    private static bool TryGetSigma(FilterNode node, double boxX, double boxY, bool clampEachAxis, out double sigma)
    {
        double x = node.StdDeviationX * boxX;
        double y = node.StdDeviationY * boxY;
        sigma = 0.0;
        if (double.IsNaN(x) || double.IsNaN(y))
        {
            return false;
        }

        if (clampEachAxis)
        {
            x = Math.Max(x, 0.0);
            y = Math.Max(y, 0.0);
        }
        else if (x < 0.0 || y < 0.0 || (x == 0.0 && y == 0.0))
        {
            return true;
        }

        double larger = Math.Max(x, y);
        if (Math.Abs(x - y) > Tolerance * larger || !double.IsFinite(larger))
        {
            return false;
        }

        sigma = larger;
        return true;
    }

    private static bool IsPlain(FilterNode node)
    {
        SvgElement element = node.Element;
        return element.GetAttribute("x") is null && element.GetAttribute("y") is null
            && element.GetAttribute("width") is null && element.GetAttribute("height") is null;
    }

    private static float Clamp01(float value)
    {
        return !(value > 0f) ? 0f : (value >= 1f ? 1f : value);
    }
}
