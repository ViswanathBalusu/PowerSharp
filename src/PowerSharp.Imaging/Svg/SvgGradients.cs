// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Graphics.Paints;
using PowerSharp.Imaging.Svg.Css;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Imaging.Svg;

/// <summary>
/// Creates the paints of <c>linearGradient</c> and <c>radialGradient</c> (spec 14 section 6.9.7, FR-IMG-511, RR-IMG-011).
/// </summary>
/// <remarks>
/// <para>
/// <b>Attributes</b> take the first value along the <c>href</c> chain (<see cref="SvgHrefChain"/>); the geometry attributes (<c>x1</c>,
/// <c>cx</c> and so on) only from elements of the referenced element's own kind. <c>gradientUnits</c> is <c>objectBoundingBox</c> unless it
/// is <c>userSpaceOnUse</c>; <c>spreadMethod</c> is <c>pad</c>, <c>reflect</c> or <c>repeat</c> (anything else is <c>pad</c>). The paint's
/// transform maps the gradient space to the space of the drawing command: <c>gradientTransform</c>, then for <c>objectBoundingBox</c>
/// units the matrix [w 0 0 h x y] of the bounding box of the shape's geometry (stroke not included), then the space transform of the
/// request. A bounding box without width or height, or a transform that cannot be inverted, makes the paint <c>none</c>.
/// </para>
/// <para>
/// <b>Stops</b> are the <c>stop</c> children of the first element of the chain that has any. An offset is a number or a percentage,
/// clamped to [0, 1] (an invalid one is 0) and raised to the largest offset before it (monotonic correction), so that equal offsets
/// stay hard stops. A stop's colour is <c>stop-color</c> with <c>currentColor</c> resolved, its alpha multiplied by <c>stop-opacity</c>
/// and the opacity that the request folds in. No stop paints <c>none</c>, and so do a single stop and the degenerate geometries below,
/// which paint a solid colour: the last stop's, as SVG 1.1 asks.
/// </para>
/// <para>
/// <b>Geometry.</b> A linear gradient whose start and end coincide and a radial gradient of radius 0 are solid in the colour of the last
/// stop; a negative radius is an error that paints <c>none</c>. A radial gradient's focal point (<c>fx</c>, <c>fy</c>, the centre when not
/// given) that lies outside the end circle moves to the circle along the line from the centre, to 0.999 of the radius (§6.9.7); the focal
/// radius <c>fr</c> (SVG 2, default 0) is limited to the radius. Colours interpolate in <c>sRGB</c>, or in linear RGB when the
/// gradient's <c>color-interpolation</c> is <c>linearRGB</c> (RR-IMG-011), without premultiplying the alpha.
/// </para>
/// </remarks>
internal static class SvgGradients
{
    /// <summary>The factor that a focal point outside the end circle is moved to (spec 14 section 6.9.7).</summary>
    internal const double FocalCorrection = 0.999;

    /// <summary>Creates the paint of a gradient for a fill or a stroke.</summary>
    /// <param name="request">The request.</param>
    /// <param name="host">The host of the interpretation.</param>
    /// <param name="paint">The paint, or <see langword="null"/> when the gradient paints nothing.</param>
    /// <returns><see langword="true"/>: the gradient is handled, also when it paints nothing.</returns>
    internal static bool TryCreate(in SvgPaintServerRequest request, ISvgPaintServerHost host, out Paint? paint)
    {
        paint = null;
        SvgElement server = request.Server;
        List<SvgElement> chain = SvgHrefChain.Resolve(host.Document, server, host.Limits, host.Reporter);
        bool boundingBoxUnits = !string.Equals(SvgHrefChain.GetAttribute(chain, "gradientUnits")?.Trim(), "userSpaceOnUse", StringComparison.Ordinal);
        RectangleF box = request.Geometry.Bounds;
        if (boundingBoxUnits && !IsUsableBox(box))
        {
            return true;
        }

        if (!TryGetTransform(chain, boundingBoxUnits, box, request.SpaceTransform, host, out Matrix3x2 transform))
        {
            return true;
        }

        GradientStop[]? stops = CreateStops(chain, host, request.Opacity);
        if (stops is null)
        {
            return true;
        }

        SvgStyle serverStyle = host.Cascade.GetStyle(server);
        var context = SvgLengthContext.ForElement(serverStyle, request.Context.ViewportWidth, request.Context.ViewportHeight);
        GradientSpace space = serverStyle.GetValue(CssProperty.ColorInterpolation) == "linearrgb" ? GradientSpace.LinearSrgb : GradientSpace.Srgb;
        ExtendMode extend = SvgHrefChain.GetAttribute(chain, "spreadMethod")?.Trim() switch
        {
            "reflect" => ExtendMode.Reflect,
            "repeat" => ExtendMode.Repeat,
            _ => ExtendMode.Pad,
        };

        string kind = server.Name;
        if (string.Equals(kind, "linearGradient", StringComparison.Ordinal))
        {
            paint = CreateLinear(chain, kind, stops, extend, space, transform, boundingBoxUnits, context);
        }
        else
        {
            paint = CreateRadial(chain, kind, stops, extend, space, transform, boundingBoxUnits, context);
        }

        return true;
    }

    /// <summary>Tells whether a bounding box can map the unit square: finite, with a width and a height above 0.</summary>
    /// <param name="box">The bounding box.</param>
    /// <returns><see langword="true"/> when the box has an area.</returns>
    internal static bool IsUsableBox(RectangleF box)
    {
        return float.IsFinite(box.X) && float.IsFinite(box.Y) && float.IsFinite(box.Width) && float.IsFinite(box.Height)
            && box.Width > 0f && box.Height > 0f;
    }

    // gradientTransform, then the bounding box matrix, then the space transform: row vectors, so the first one applies first.
    private static bool TryGetTransform(List<SvgElement> chain, bool boundingBoxUnits, RectangleF box, Matrix3x2 space, ISvgPaintServerHost host, out Matrix3x2 transform)
    {
        transform = Matrix3x2.Identity;
        if (SvgHrefChain.GetAttribute(chain, "gradientTransform") is { } text)
        {
            if (SvgTransformList.TryParse(text, out Matrix3x2 parsed))
            {
                transform = parsed;
            }
            else
            {
                SvgPaintServers.ReportIgnored(host.Reporter, "gradientTransform");
            }
        }

        if (boundingBoxUnits)
        {
            transform = Matrix3x2.Multiply(transform, new Matrix3x2(box.Width, 0f, 0f, box.Height, box.X, box.Y));
        }

        transform = Matrix3x2.Multiply(transform, space);
        return SvgPaintServers.IsInvertible(transform);
    }

    // The stops with the monotonic correction, or null when there is no stop (paint none). A single stop is a solid colour: the paint
    // functions turn a one-stop list into a SolidPaint.
    private static GradientStop[]? CreateStops(List<SvgElement> chain, ISvgPaintServerHost host, float opacity)
    {
        SvgElement? provider = SvgHrefChain.GetFirstWithChildren(chain, "stop");
        if (provider is null)
        {
            return null;
        }

        var stops = new List<GradientStop>();
        double floor = 0.0;
        foreach (SvgElement child in provider.ChildElements)
        {
            if (!string.Equals(child.Name, "stop", StringComparison.Ordinal))
            {
                continue;
            }

            double offset = ReadOffset(child.GetAttribute("offset"));
            offset = Math.Max(offset, floor);
            floor = offset;
            SvgStyle style = host.Cascade.GetStyle(child);
            ColorF color = style.GetColor(CssProperty.StopColor);
            float alpha = color.A * SvgPainter.GetOpacity(style, CssProperty.StopOpacity) * opacity;
            stops.Add(new GradientStop((float)offset, color with { A = Math.Clamp(alpha, 0f, 1f) }));
        }

        return stops.Count == 0 ? null : [.. stops];
    }

    // <number> | <percentage>, clamped to [0, 1]; a value in error is 0.
    private static double ReadOffset(string? text)
    {
        if (text is null)
        {
            return 0.0;
        }

        ReadOnlySpan<char> span = text.AsSpan();
        int position = 0;
        SvgNumber.SkipWhitespace(span, ref position);
        if (!SvgNumber.TryRead(span, ref position, out double value))
        {
            return 0.0;
        }

        if (position < span.Length && span[position] == '%')
        {
            value /= 100.0;
            position++;
        }

        SvgNumber.SkipWhitespace(span, ref position);
        return position == span.Length ? Math.Clamp(value, 0.0, 1.0) : 0.0;
    }

    private static Paint? CreateLinear(List<SvgElement> chain, string kind, GradientStop[] stops, ExtendMode extend, GradientSpace space, Matrix3x2 transform, bool boundingBoxUnits, in SvgLengthContext context)
    {
        double x1 = ReadGeometry(chain, kind, "x1", new SvgLength(0.0, SvgLengthUnit.Percent), SvgLengthAxis.X, boundingBoxUnits, context);
        double y1 = ReadGeometry(chain, kind, "y1", new SvgLength(0.0, SvgLengthUnit.Percent), SvgLengthAxis.Y, boundingBoxUnits, context);
        double x2 = ReadGeometry(chain, kind, "x2", new SvgLength(100.0, SvgLengthUnit.Percent), SvgLengthAxis.X, boundingBoxUnits, context);
        double y2 = ReadGeometry(chain, kind, "y2", new SvgLength(0.0, SvgLengthUnit.Percent), SvgLengthAxis.Y, boundingBoxUnits, context);
        if (!IsFloat(x1) || !IsFloat(y1) || !IsFloat(x2) || !IsFloat(y2))
        {
            return null;
        }

        // The start and the end coincide: the area is painted in the colour of the last stop.
        if (stops.Length == 1 || (x1 == x2 && y1 == y2))
        {
            return CreateSolid(stops);
        }

        return new LinearGradientPaint(
            new PointF((float)x1, (float)y1),
            new PointF((float)x2, (float)y2),
            GradientStops.Create(stops),
            extend,
            space,
            AlphaInterpolation.Straight,
            transform.IsIdentity ? null : transform);
    }

    private static Paint? CreateRadial(List<SvgElement> chain, string kind, GradientStop[] stops, ExtendMode extend, GradientSpace space, Matrix3x2 transform, bool boundingBoxUnits, in SvgLengthContext context)
    {
        var half = new SvgLength(50.0, SvgLengthUnit.Percent);
        double cx = ReadGeometry(chain, kind, "cx", half, SvgLengthAxis.X, boundingBoxUnits, context);
        double cy = ReadGeometry(chain, kind, "cy", half, SvgLengthAxis.Y, boundingBoxUnits, context);
        double r = ReadGeometry(chain, kind, "r", half, SvgLengthAxis.Other, boundingBoxUnits, context);
        double fx = TryReadGeometry(chain, kind, "fx", SvgLengthAxis.X, boundingBoxUnits, context, out double focalX) ? focalX : cx;
        double fy = TryReadGeometry(chain, kind, "fy", SvgLengthAxis.Y, boundingBoxUnits, context, out double focalY) ? focalY : cy;
        double fr = ReadGeometry(chain, kind, "fr", new SvgLength(0.0, SvgLengthUnit.Percent), SvgLengthAxis.Other, boundingBoxUnits, context);
        if (!IsFloat(cx) || !IsFloat(cy) || !IsFloat(r) || !IsFloat(fx) || !IsFloat(fy) || !IsFloat(fr) || r < 0.0)
        {
            // A negative radius is an error (SVG 1.1 section 13.2.3): nothing is painted.
            return null;
        }

        if (stops.Length == 1 || r == 0.0)
        {
            return CreateSolid(stops);
        }

        if (!(fr > 0.0))
        {
            fr = 0.0;
        }

        fr = Math.Min(fr, r);

        // The focal point outside the end circle moves onto the line from the centre, to 0.999 of the radius.
        double dx = fx - cx;
        double dy = fy - cy;
        double distance = Math.Sqrt((dx * dx) + (dy * dy));
        if (distance > r)
        {
            double scale = r * FocalCorrection / distance;
            fx = cx + (dx * scale);
            fy = cy + (dy * scale);
        }

        return new RadialGradientPaint(
            new PointF((float)fx, (float)fy),
            (float)fr,
            new PointF((float)cx, (float)cy),
            (float)r,
            GradientStops.Create(stops),
            extend,
            space,
            AlphaInterpolation.Straight,
            transform.IsIdentity ? null : transform);
    }

    private static SolidPaint? CreateSolid(GradientStop[] stops)
    {
        ColorF color = stops[^1].Color;
        return color.A > 0f ? new SolidPaint(color) : null;
    }

    // An attribute that has no default of its own: absent or not a length means "not given".
    private static bool TryReadGeometry(List<SvgElement> chain, string kind, string name, SvgLengthAxis axis, bool boundingBoxUnits, in SvgLengthContext context, out double value)
    {
        value = 0.0;
        if (SvgHrefChain.GetAttribute(chain, name, kind) is not { } text || !SvgLength.TryParse(text, out _))
        {
            return false;
        }

        value = SvgPaintServers.ReadLength(text, default, axis, boundingBoxUnits, context);
        return true;
    }

    private static double ReadGeometry(List<SvgElement> chain, string kind, string name, SvgLength fallback, SvgLengthAxis axis, bool boundingBoxUnits, in SvgLengthContext context)
    {
        return SvgPaintServers.ReadLength(SvgHrefChain.GetAttribute(chain, name, kind), fallback, axis, boundingBoxUnits, context);
    }

    private static bool IsFloat(double value)
    {
        return double.IsFinite(value) && float.IsFinite((float)value);
    }
}
