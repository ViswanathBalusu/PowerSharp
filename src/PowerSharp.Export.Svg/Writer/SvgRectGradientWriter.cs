// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Export;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Svg.Writer;

/// <summary>What <see cref="SvgRectGradientWriter.Plan"/> decides for a rectangle gradient.</summary>
internal enum SvgRectGradientOutcome
{
    /// <summary>The paint is the wedges of <see cref="RectGradientDecomposition"/>: <see cref="SvgRectGradientWriter.WriteClipped"/> writes them.</summary>
    Wedges,

    /// <summary>The paint is one color everywhere (<see cref="SvgRectGradientPlan.Color"/>): write a solid fill.</summary>
    Solid,

    /// <summary>The paint draws nothing: every stop is transparent.</summary>
    Nothing,

    /// <summary>The paint is a fill-only raster island, because <c>SplitRectGradients</c> is off (FR-SVG-029; the islands belong to S29.05).</summary>
    Island,
}

/// <summary>The decision about a rectangle gradient.</summary>
/// <param name="Outcome">What to write.</param>
/// <param name="Color">The color of a <see cref="SvgRectGradientOutcome.Solid"/> outcome; transparent black otherwise.</param>
internal readonly record struct SvgRectGradientPlan(SvgRectGradientOutcome Outcome, ColorF Color = default);

/// <summary>
/// Writes <see cref="RectGradientPaint"/> as clipped linear gradients and a focus fill (spec 29 FR-SVG-029; spec 27 section 6.6, FR-PDF-117), the exact decomposition that PDF and XPS share.
/// </summary>
/// <remarks>
/// <para>
/// <b>Decomposition.</b> t(p) = max(t<sub>x</sub>, t<sub>y</sub>) between the focus rectangle F and the bounds B (spec 03 section 6.5) depends on one coordinate only in each of the four wedges that
/// <see cref="RectGradientDecomposition"/> cuts out of the plane around F, so each wedge is a <em>linear</em> gradient along its axis with the stops of the paint (<c>pad</c> beyond both ends), and F itself
/// is the color of the first stop. Everything is written in <em>paint space</em>, inside <c>&lt;g transform="matrix(…)"&gt;</c> with the paint transform (left out for the identity), because that is the space
/// in which the isolines of the wedges are perpendicular to their axes; under a transform that is not a similarity a gradient written in the space of the command would bend them. The wedge polygons
/// extend beyond the shape (<see cref="CoverMargin"/> past the bounds of the shape mapped into paint space), so the clip is what cuts the shape out.
/// </para>
/// <para>
/// <b>Markup.</b> The shape is the clip: <c>&lt;g clip-path="url(#cpN)"&gt;</c> (<see cref="SvgGroupWriter.StartClip"/>, with the fill rule of the fill, or the nonzero outline of a stroke), holding the
/// group of the paint transform, which holds, in painting order, the background (see below), the focus rectangle and the wedges left, right, top, bottom, each a <c>&lt;rect&gt;</c> or
/// <c>&lt;path&gt;</c> with <c>fill="#rrggbb"</c> or <c>fill="url(#lgN)"</c>. The wedge gradients are ordinary linear gradients (<see cref="SvgGradientWriter"/>, so equal ones are written once and
/// <see cref="GradientSpace.LinearSrgb"/> gets its inserted stops, FR-SVG-027) with no transform of their own. A wedge is widened by <see cref="RectGradientDecomposition.OverlapPoints"/> across the
/// diagonal that it shares with a neighbour, and with opaque stops the focus rectangle is grown by the same distance on each side that has a wedge and painted <em>below</em> the wedges, so that no seam
/// of anti-aliasing shows between any two of them; the wedge on top has the exact color, and the overlap changes none (RR-SVG-002).
/// </para>
/// <para>
/// <b>Background.</b> Outside the bounds t is 1. A side of the focus rectangle that touches the bounds has no wedge (its margin is zero), so where the shape reaches beyond the bounds on such a side
/// nothing would paint it; then the cover rectangle is painted first with the last stop. That is exact for opaque stops, which are the rule; with a stop that is not opaque the background would show
/// through the wedges, so the paint needs a raster island and the writer says so (<see cref="NotSupportedException"/>).
/// </para>
/// <para>
/// <b>What is not written.</b> A focus rectangle that is not inside the bounds is clamped to them, as <see cref="RectGradientDecomposition.Decompose"/> does (the reference evaluator gives t = 1 on a side
/// with no room, which differs only for such a focus rectangle, one that <c>fillToRect</c> can produce but PowerPoint does not). The stops are straight and SVG interpolates them unpremultiplied, as for
/// the other gradients (spec 29 section 13, open question 13).
/// </para>
/// </remarks>
internal static class SvgRectGradientWriter
{
    /// <summary>The distance, in paint units, by which the wedges extend past the bounds of the shape in paint space, so that no edge of the shape lies on the edge of a wedge.</summary>
    public const float CoverMargin = 1f;

    // A shape reaches past the bounds when it does so by more than this fraction of the larger side (or of 1); smaller differences are rounding of the inverse transform.
    private const double ReachTolerance = 1e-4;

    private const string IdentityMatrix = "matrix(1 0 0 1 0 0)";

    /// <summary>Decides how a rectangle gradient is written.</summary>
    /// <param name="paint">The paint.</param>
    /// <param name="splitRectGradients">The <c>SplitRectGradients</c> option: <see langword="true"/> for the exact decomposition, <see langword="false"/> for a raster island (FR-SVG-029).</param>
    /// <returns>The plan: one color or nothing when the stops need no gradient, an island when the decomposition is off, the wedges otherwise.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="paint"/> is <see langword="null"/>.</exception>
    public static SvgRectGradientPlan Plan(RectGradientPaint paint, bool splitRectGradients)
    {
        ArgumentNullException.ThrowIfNull(paint);
        if (SvgGradientWriter.PlanStops(paint.Stops) is { } early)
        {
            return early.Outcome == SvgGradientOutcome.Solid
                ? new SvgRectGradientPlan(SvgRectGradientOutcome.Solid, early.Color)
                : new SvgRectGradientPlan(SvgRectGradientOutcome.Nothing);
        }

        return new SvgRectGradientPlan(splitRectGradients ? SvgRectGradientOutcome.Wedges : SvgRectGradientOutcome.Island);
    }

    /// <summary>Writes the paint through a clip: <c>&lt;g clip-path&gt;</c> around the background, the focus rectangle and the wedges, then ends the group.</summary>
    /// <param name="groups">The group writer of the page, which writes the pending transforms and the clip group.</param>
    /// <param name="body">The buffer of the page body, the one that <paramref name="groups"/> writes to.</param>
    /// <param name="definitions">The definitions of the document, which receive the clip path and the wedge gradients.</param>
    /// <param name="profile">The profile of the document.</param>
    /// <param name="paint">A paint whose <see cref="Plan"/> is <see cref="SvgRectGradientOutcome.Wedges"/>.</param>
    /// <param name="area">The painted area in the current space: the path of a fill, or the outline of a stroke.</param>
    /// <param name="rule">The rule that decides the inside of <paramref name="area"/>.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The plan of the paint is not <see cref="SvgRectGradientOutcome.Wedges"/>.</exception>
    /// <exception cref="NotSupportedException">The shape reaches past a side of the bounds that touches the focus rectangle and a stop is not opaque, which needs a raster island (S29.05).</exception>
    public static void WriteClipped(
        SvgGroupWriter groups,
        SvgPageBuffer body,
        SvgDefinitions definitions,
        SvgProfile profile,
        RectGradientPaint paint,
        Path area,
        FillRule rule)
    {
        ArgumentNullException.ThrowIfNull(groups);
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(definitions);
        ArgumentNullException.ThrowIfNull(paint);
        ArgumentNullException.ThrowIfNull(area);
        if (Plan(paint, splitRectGradients: true).Outcome != SvgRectGradientOutcome.Wedges)
        {
            throw new ArgumentException("The paint is not written as wedges; see Plan.", nameof(paint));
        }

        if (area.IsEmpty || !Affine.TryInvert(paint.Transform, out Matrix3x2 inverse))
        {
            // Nothing to paint, or a paint space that cannot be inverted (FR-DLS-037).
            return;
        }

        RectangleF reach = Affine.TransformBounds(area.Bounds, inverse);
        if (!reach.IsFinite)
        {
            return;
        }

        var cover = new RectangleF(reach.X - CoverMargin, reach.Y - CoverMargin, reach.Width + (2f * CoverMargin), reach.Height + (2f * CoverMargin));
        var geometry = new Geometry(paint.Focus, paint.Bounds);
        bool opaque = IsOpaque(paint.Stops);
        bool background = geometry.ShapeReachesPastABareSide(reach);
        if (background && !opaque)
        {
            throw new NotSupportedException(
                "A rectangle gradient with a stop that is not opaque, drawn past a side of its bounds that touches the focus rectangle, cannot be written to SVG without the raster islands of T29.05.03 (FR-SVG-029).");
        }

        IReadOnlyList<RectGradientWedge> wedges = RectGradientDecomposition.Decompose(paint.Focus, paint.Bounds, cover);
        _ = groups.StartClip(area, rule);
        bool transformed = WriteTransform(body, paint.Transform);
        if (background)
        {
            WriteBackground(body, cover, paint.Stops[paint.Stops.Count - 1].Color);
        }

        WriteFocus(body, geometry, paint.Stops[0].Color, grow: opaque ? RectGradientDecomposition.OverlapPoints : 0f);
        foreach (RectGradientWedge wedge in wedges)
        {
            WriteWedge(body, definitions, profile, paint, wedge);
        }

        if (transformed)
        {
            _ = body.EndElement();
        }

        _ = body.EndElement();
    }

    private static bool IsOpaque(GradientStops stops)
    {
        foreach (GradientStop stop in stops.AsSpan())
        {
            if (!(stop.Color.A >= 1f))
            {
                return false;
            }
        }

        return true;
    }

    // The group of the paint transform; false (and nothing written) for the identity.
    private static bool WriteTransform(SvgPageBuffer body, Matrix3x2 transform)
    {
        string matrix = SvgNumberFormat.FormatMatrix(transform.M11, transform.M12, transform.M21, transform.M22, transform.M31, transform.M32);
        if (matrix == IdentityMatrix)
        {
            return false;
        }

        _ = body.StartElement("g").Attribute(SvgGroupWriter.TransformAttribute, matrix);
        return true;
    }

    private static void WriteBackground(SvgPageBuffer body, RectangleF cover, ColorF color)
    {
        if (SvgPaintWriter.IsVisible(color))
        {
            WriteRectangle(body, cover.Left, cover.Top, cover.Right, cover.Bottom, color);
        }
    }

    // The focus rectangle in the color at t = 0, grown by `grow` on each side that has a wedge.
    private static void WriteFocus(SvgPageBuffer body, Geometry geometry, ColorF color, float grow)
    {
        if (!SvgPaintWriter.IsVisible(color))
        {
            return;
        }

        double left = geometry.FocusLeft - (geometry.HasLeft ? grow : 0d);
        double right = geometry.FocusRight + (geometry.HasRight ? grow : 0d);
        double top = geometry.FocusTop - (geometry.HasTop ? grow : 0d);
        double bottom = geometry.FocusBottom + (geometry.HasBottom ? grow : 0d);
        if (right > left && bottom > top)
        {
            WriteRectangle(body, left, top, right, bottom, color);
        }
    }

    private static void WriteRectangle(SvgPageBuffer body, double left, double top, double right, double bottom, ColorF color)
    {
        var rectangle = new PathBuilder()
            .MoveTo(new Vector2((float)left, (float)top))
            .LineTo(new Vector2((float)right, (float)top))
            .LineTo(new Vector2((float)right, (float)bottom))
            .LineTo(new Vector2((float)left, (float)bottom))
            .Close()
            .ToPath();
        if (SvgPathData.StartShape(body, rectangle, FillRule.NonZero))
        {
            SvgPaintWriter.WriteFill(body, color);
            _ = body.EndElement();
        }
    }

    private static void WriteWedge(SvgPageBuffer body, SvgDefinitions definitions, SvgProfile profile, RectGradientPaint paint, RectGradientWedge wedge)
    {
        var axis = new LinearGradientPaint(wedge.AxisStart, wedge.AxisEnd, paint.Stops, ExtendMode.Pad, paint.Space, paint.AlphaInterpolation);
        SvgGradientPlan plan = SvgGradientWriter.Plan(axis, profile);
        if (plan.Outcome == SvgGradientOutcome.Nothing)
        {
            return;
        }

        var builder = new PathBuilder();
        for (int i = 0; i < wedge.Polygon.Count; i++)
        {
            PointF vertex = wedge.Polygon[i];
            _ = i == 0 ? builder.MoveTo(new Vector2(vertex.X, vertex.Y)) : builder.LineTo(new Vector2(vertex.X, vertex.Y));
        }

        var polygon = builder.Close().ToPath();
        if (!SvgPathData.StartShape(body, polygon, FillRule.NonZero))
        {
            return;
        }

        if (plan.Outcome == SvgGradientOutcome.Solid)
        {
            // An axis with no direction (a margin lost to rounding): the last stop, as SVG and the display list paint it.
            SvgPaintWriter.WriteFill(body, plan.Color);
        }
        else
        {
            SvgGradientWriter.WriteFill(body, SvgGradientWriter.Define(definitions, body.CoordinateDecimals, axis, profile));
        }

        _ = body.EndElement();
    }

    // The focus rectangle clamped to the bounds, which is what RectGradientDecomposition decomposes around.
    private readonly struct Geometry
    {
        private readonly double _boundsLeft;
        private readonly double _boundsTop;
        private readonly double _boundsRight;
        private readonly double _boundsBottom;

        public Geometry(RectangleF focus, RectangleF bounds)
        {
            _boundsLeft = bounds.Left;
            _boundsTop = bounds.Top;
            _boundsRight = bounds.Right;
            _boundsBottom = bounds.Bottom;
            FocusLeft = Math.Clamp((double)focus.Left, _boundsLeft, _boundsRight);
            FocusRight = Math.Clamp((double)focus.Right, _boundsLeft, _boundsRight);
            FocusTop = Math.Clamp((double)focus.Top, _boundsTop, _boundsBottom);
            FocusBottom = Math.Clamp((double)focus.Bottom, _boundsTop, _boundsBottom);
        }

        public double FocusLeft { get; }

        public double FocusRight { get; }

        public double FocusTop { get; }

        public double FocusBottom { get; }

        // A wedge exists on a side when the focus rectangle has room between itself and the bounds there.
        public bool HasLeft => FocusLeft - _boundsLeft > 0d;

        public bool HasRight => _boundsRight - FocusRight > 0d;

        public bool HasTop => FocusTop - _boundsTop > 0d;

        public bool HasBottom => _boundsBottom - FocusBottom > 0d;

        // True when the shape (its bounds in paint space) lies past the bounds on a side that has no wedge.
        public bool ShapeReachesPastABareSide(RectangleF reach)
        {
            double tolerance = ReachTolerance * Math.Max(1d, Math.Max(_boundsRight - _boundsLeft, _boundsBottom - _boundsTop));
            return (!HasLeft && reach.Left < _boundsLeft - tolerance)
                || (!HasRight && reach.Right > _boundsRight + tolerance)
                || (!HasTop && reach.Top < _boundsTop - tolerance)
                || (!HasBottom && reach.Bottom > _boundsBottom + tolerance);
        }
    }
}
