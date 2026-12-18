// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Export.Pdf.Content;
using PowerSharp.Export.Pdf.Reuse;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Export;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Pdf.Shading;

/// <summary>
/// Writes fills with <see cref="RectGradientPaint"/> (OOXML <c>path="rect"</c>) exactly, as up to four clipped axial shadings and a solid fill
/// of the focus rectangle (spec 27 FR-PDF-117, SR-PDF-043, RR-PDF-003, section 6.6): the decomposition that PDF, XPS and SVG share
/// (<see cref="RectGradientDecomposition"/>).
/// </summary>
/// <remarks>
/// <para>
/// <b>Decomposition.</b> t(p) = max(t<sub>x</sub>, t<sub>y</sub>) between the focus rectangle F and the bounds B (spec 03 section 6.5) depends
/// on one coordinate only in each of the wedges that <see cref="RectGradientDecomposition.Decompose"/> cuts out of the plane around F. Each
/// wedge is therefore an axial shading along its axis with the stops of the paint and <c>/Extend [true true]</c>, painted by
/// <see cref="GradientFillWriter"/> inside a clip to the wedge polygon (<c>q wedge W n /Shn sh Q</c>), and F itself is filled with the color at
/// t = 0. Everything is written in <em>paint space</em>: the fill path is the clip, then the paint transform is a <c>cm</c>, so the isolines of
/// each wedge stay perpendicular to its axis under any transform; the wedges reach <see cref="CoverMargin"/> past the bounds of the fill path
/// mapped into paint space, so the path clip is what cuts the shape out. The content is
/// <c>q path W n q cm [background] [focus] (q wedge W n /Shn sh Q)… Q Q</c>, with the scopes written as <see cref="PdfContentWriter"/> folds them.
/// </para>
/// <para>
/// <b>Seams (RR-PDF-003).</b> The decomposition widens a wedge by <see cref="RectGradientDecomposition.OverlapPoints"/> (in paint units) across
/// each diagonal that it shares with a neighbour; both wedges have the same color on the diagonal, so the overlap changes no color and leaves no
/// anti-aliasing seam. With opaque stops the focus rectangle is grown by the same distance on each side that has a wedge and painted
/// <em>below</em> the wedges, so no seam shows between F and the wedges either. With a stop that is not opaque the focus rectangle is not
/// grown, because a second coat would change the color, unless the alphas are one soft mask (see below), which makes every coat opaque.
/// </para>
/// <para>
/// <b>Background.</b> Outside the bounds t is 1, and a side of F that touches B (margin zero) has no wedge, so where the fill path reaches past
/// such a side nothing else would paint it (the reference evaluator gives t = 1 for every point beyond a side with no room). The background is
/// then painted first with the last stop: with opaque stops as the whole cover rectangle below everything, so its edges never meet a wedge
/// edge; with a stop that is not opaque as exactly the cover rectangle minus the region that the wedges and F own (an even-odd fill of the
/// cover and the rectangle bounded by the bare sides), so no point is painted twice.
/// </para>
/// <para>
/// <b>What is not a shading.</b> A gradient whose stops are all transparent paints nothing, a paint transform that cannot be inverted paints
/// nothing (FR-DLS-037), and one stop is a solid fill of the path. A focus rectangle outside the bounds is clamped to them, as the decomposition
/// does (the reference evaluator differs only for such a rectangle, which <c>fillToRect</c> can produce and PowerPoint does not). A wedge whose
/// axis rounds to a point is painted by <see cref="GradientFillWriter"/> with its last color.
/// </para>
/// <para>
/// <b>Transparent stops (FR-PDF-114).</b> When <see cref="GradientFillWriter.AlphaMasks"/> allows soft masks, a gradient with a stop alpha
/// below 1 is painted like an opaque one, with the colors made opaque (<see cref="GradientChannel.Color"/>), under one luminosity soft mask
/// (<see cref="AlphaGradientWriter.TryGetPaintedMaskState{TState}"/>) whose group paints the same background, focus and wedges with the alphas
/// as opaque gray (<see cref="GradientChannel.Alpha"/>): <c>q path W n q cm /GSn gs [background] [focus] (q wedge W n /Shn sh Q)… Q Q</c>.
/// Every coat is opaque in the colors and in the mask, so the overlap strips and the grown focus change nothing, where a mask per wedge
/// would compose the alpha twice there and show a line. The mask group's box is the cover rectangle in paint space. Otherwise the stops
/// reach <see cref="GradientFillWriter"/> wedge by wedge, which refuses them, and the solid colors of the focus and the background need a
/// content writer that applies opacities (T27.04.01) and are refused otherwise.
/// </para>
/// <para>
/// <b>Interning (FR-PDF-120).</b> The wedge shadings and their function are those of <see cref="GradientFillWriter"/>, interned by structure
/// across the document, so the same rectangle gradient on another shape or page names the same objects. An instance is not thread-safe.
/// </para>
/// </remarks>
internal sealed class RectGradientWriter
{
    /// <summary>The distance, in paint units, by which the wedges extend past the bounds of the fill path in paint space.</summary>
    public const float CoverMargin = 1f;

    // A path reaches past the bounds when it does so by more than this fraction of the larger side of the bounds (or of 1); smaller
    // differences are rounding of the inverse transform.
    private const double ReachTolerance = 1e-4;
    private const long AlphaOne = 1_000_000;

    private readonly GradientFillWriter _gradients;

    /// <summary>Creates a writer.</summary>
    /// <param name="gradients">The writer of the axial shadings of the wedges, shared with every other gradient of the document.</param>
    /// <exception cref="ArgumentNullException"><paramref name="gradients"/> is <see langword="null"/>.</exception>
    public RectGradientWriter(GradientFillWriter gradients)
    {
        ArgumentNullException.ThrowIfNull(gradients);
        _gradients = gradients;
    }

    /// <summary>Gets the writer of the axial shadings.</summary>
    public GradientFillWriter Gradients => _gradients;

    /// <summary>
    /// Fills a path with a rectangle gradient: the path clip, the paint transform, the background when the path reaches past a side of the
    /// bounds that has no wedge, the focus rectangle and the wedge shadings (see the remarks).
    /// </summary>
    /// <param name="content">The writer of the content stream.</param>
    /// <param name="resources">The resources of the content stream.</param>
    /// <param name="path">The path in the current user space.</param>
    /// <param name="fillRule">The fill rule, which becomes the clip rule.</param>
    /// <param name="paint">The paint.</param>
    /// <returns><see langword="false"/> when a <c>q</c> would exceed the depth limit; the scopes that were opened are closed again.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The stops are more than one stop function can hold.</exception>
    /// <exception cref="NotSupportedException">
    /// A stop alpha below 1 without the soft masks of <see cref="GradientFillWriter.AlphaMasks"/> or under PDF/A-1 (T27.06.03), or then a solid
    /// color with an alpha below 1 that the content writer cannot apply (T27.04.01).
    /// </exception>
    /// <exception cref="InvalidOperationException">Another object is open.</exception>
    public bool TryFill(PdfContentWriter content, PdfResourceScope resources, Path path, FillRule fillRule, RectGradientPaint paint)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(resources);
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(paint);
        GradientStops stops = paint.Stops;
        if (path.IsEmpty || IsInvisible(stops) || !Affine.TryInvert(paint.Transform, out Matrix3x2 inverse))
        {
            return true;
        }

        if (stops.IsSolid)
        {
            // One stop: its color everywhere.
            return FillSolid(content, path, fillRule, stops[0].Color);
        }

        RectangleF reach = Affine.TransformBounds(path.Bounds, inverse);
        if (!reach.IsFinite)
        {
            return true;
        }

        RectangleF cover = reach.Inflate(CoverMargin, CoverMargin);
        var geometry = new Geometry(paint.Focus, paint.Bounds);
        bool opaque = IsOpaque(stops);
        bool masked = !opaque && _gradients.AlphaMasks is { AllowsMasks: true };
        bool background = geometry.ReachesPastABareSide(reach);
        if (!masked)
        {
            RequireColor(content, stops[0].Color);
            if (background)
            {
                RequireColor(content, stops[stops.Count - 1].Color);
            }
        }

        IReadOnlyList<RectGradientWedge> wedges = RectGradientDecomposition.Decompose(paint.Focus, paint.Bounds, cover);
        if (!content.TryPushClip(path, fillRule))
        {
            return false;
        }

        if (!content.TryPushTransform(paint.Transform))
        {
            content.PopClip();
            return false;
        }

        bool written = masked
            ? TryPaintMasked(content, resources, paint, geometry, cover, wedges, background)
            : TryPaint(content, resources, paint, geometry, cover, wedges, opaque, background, GradientChannel.ColorAndAlpha);
        content.PopTransform();
        content.PopClip();
        return written;
    }

    /// <summary>Gets the polygon of a wedge as a closed path in paint space.</summary>
    /// <param name="wedge">The wedge.</param>
    /// <returns>The closed polygon.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="wedge"/> is <see langword="null"/>.</exception>
    public static Path WedgePath(RectGradientWedge wedge)
    {
        ArgumentNullException.ThrowIfNull(wedge);
        var builder = new PathBuilder();
        for (int i = 0; i < wedge.Polygon.Count; i++)
        {
            PointF vertex = wedge.Polygon[i];
            _ = i == 0 ? builder.MoveTo(new Vector2(vertex.X, vertex.Y)) : builder.LineTo(new Vector2(vertex.X, vertex.Y));
        }

        return builder.Close().ToPath();
    }

    private bool TryPaint(
        PdfContentWriter content,
        PdfResourceScope resources,
        RectGradientPaint paint,
        in Geometry geometry,
        RectangleF cover,
        IReadOnlyList<RectGradientWedge> wedges,
        bool opaque,
        bool background,
        GradientChannel channel)
    {
        GradientStops stops = paint.Stops;
        if (background)
        {
            ColorF last = Coat(stops[stops.Count - 1].Color, channel);
            if (opaque)
            {
                FillVisible(content, Rectangle(cover.Left, cover.Top, cover.Right, cover.Bottom), FillRule.NonZero, last);
            }
            else
            {
                FillVisible(content, geometry.ExactBackground(cover), FillRule.EvenOdd, last);
            }
        }

        // The focus rectangle in the color at t = 0, grown below the wedges when a second coat changes nothing.
        float grow = opaque ? RectGradientDecomposition.OverlapPoints : 0f;
        double left = geometry.FocusLeft - (geometry.HasLeft ? grow : 0d);
        double right = geometry.FocusRight + (geometry.HasRight ? grow : 0d);
        double top = geometry.FocusTop - (geometry.HasTop ? grow : 0d);
        double bottom = geometry.FocusBottom + (geometry.HasBottom ? grow : 0d);
        if (right > left && bottom > top)
        {
            FillVisible(content, Rectangle(left, top, right, bottom), FillRule.NonZero, Coat(stops[0].Color, channel));
        }

        foreach (RectGradientWedge wedge in wedges)
        {
            var axis = new LinearGradientPaint(wedge.AxisStart, wedge.AxisEnd, stops, ExtendMode.Pad, paint.Space, paint.AlphaInterpolation);
            if (!_gradients.TryFill(content, resources, WedgePath(wedge), FillRule.NonZero, axis, channel))
            {
                return false;
            }
        }

        return true;
    }

    // FR-PDF-114 with RR-PDF-003: the opaque colors under one soft mask whose group paints the same coats with the alphas as opaque gray.
    private bool TryPaintMasked(
        PdfContentWriter content,
        PdfResourceScope resources,
        RectGradientPaint paint,
        in Geometry geometry,
        RectangleF cover,
        IReadOnlyList<RectGradientWedge> wedges,
        bool background)
    {
        MaskContent mask = new(this, paint, geometry, cover, wedges, background);
        MaskKey key = new(paint.Focus, paint.Bounds, paint.Stops, paint.Space, background);
        SubListBox box = new(cover.Left, cover.Top, cover.Right, cover.Bottom);
        if (!_gradients.AlphaMasks!.TryGetPaintedMaskState(key, box, mask, static (gray, grayResources, group) => group.Paint(gray, grayResources), out int state))
        {
            return false;
        }

        // The ExtGState follows the cm of the paint transform, so the mask is read in paint space, where its group is painted.
        content.SetExtGState(resources.Use(PdfResourceKind.ExtGState, state));
        return TryPaint(content, resources, paint, geometry, cover, wedges, opaque: true, background, GradientChannel.Color);
    }

    // A solid coat as a channel paints it: as it is, opaque, or as the opaque gray of its alpha (rounded as the alpha functions round it).
    private static ColorF Coat(ColorF color, GradientChannel channel)
    {
        switch (channel)
        {
            case GradientChannel.Color:
                return new ColorF(color.R, color.G, color.B, 1f);
            case GradientChannel.Alpha:
                float gray = (float)(Math.Round(Math.Clamp((double)color.A, 0.0, 1.0) * AlphaOne, MidpointRounding.AwayFromZero) / AlphaOne);
                return new ColorF(gray, gray, gray, 1f);
            default:
                return color;
        }
    }

    // Opaque colors draw, fully transparent ones draw nothing, and anything between needs the ExtGStates of the content writer.
    private static bool FillSolid(PdfContentWriter content, Path path, FillRule fillRule, ColorF color)
    {
        RequireColor(content, color);
        FillVisible(content, path, fillRule, color);
        return true;
    }

    private static void FillVisible(PdfContentWriter content, Path path, FillRule fillRule, ColorF color)
    {
        if (color.A > 0f)
        {
            content.FillPath(path, fillRule, color);
        }
    }

    private static void RequireColor(PdfContentWriter content, ColorF color)
    {
        if (color.A > 0f && color.A < 1f && !content.AppliesColorAlpha)
        {
            throw new NotSupportedException("The alpha of a rectangle gradient's focus or background color cannot be written to PDF yet; it needs the ExtGState of T27.04.01 and T27.05.01.");
        }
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

    // A gradient whose every stop rounds to alpha 0, as the stop functions round it, shows nothing.
    private static bool IsInvisible(GradientStops stops)
    {
        foreach (GradientStop stop in stops.AsSpan())
        {
            if ((long)Math.Round(Math.Clamp((double)stop.Color.A, 0.0, 1.0) * AlphaOne, MidpointRounding.AwayFromZero) != 0)
            {
                return false;
            }
        }

        return true;
    }

    private static Path Rectangle(double left, double top, double right, double bottom)
    {
        return new PathBuilder()
            .MoveTo(new Vector2((float)left, (float)top))
            .LineTo(new Vector2((float)right, (float)top))
            .LineTo(new Vector2((float)right, (float)bottom))
            .LineTo(new Vector2((float)left, (float)bottom))
            .Close()
            .ToPath();
    }

    // What the group of the soft mask is painted from: the paint, its geometry and cover, and whether the background is painted.
    private readonly record struct MaskKey(RectangleF Focus, RectangleF Bounds, GradientStops Stops, GradientSpace Space, bool Background);

    // The group content of the soft mask: the coats of the opaque colors, with the alphas as opaque gray.
    private sealed class MaskContent(
        RectGradientWriter writer,
        RectGradientPaint paint,
        Geometry geometry,
        RectangleF cover,
        IReadOnlyList<RectGradientWedge> wedges,
        bool background)
    {
        public bool Paint(PdfContentWriter content, PdfResourceScope resources)
        {
            return writer.TryPaint(content, resources, paint, geometry, cover, wedges, opaque: true, background, GradientChannel.Alpha);
        }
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

        // True when the path (its bounds in paint space) lies past the bounds on a side that has no wedge.
        public bool ReachesPastABareSide(RectangleF reach)
        {
            double tolerance = ReachTolerance * Math.Max(1d, Math.Max(_boundsRight - _boundsLeft, _boundsBottom - _boundsTop));
            return (!HasLeft && reach.Left < _boundsLeft - tolerance)
                || (!HasRight && reach.Right > _boundsRight + tolerance)
                || (!HasTop && reach.Top < _boundsTop - tolerance)
                || (!HasBottom && reach.Bottom > _boundsBottom + tolerance);
        }

        // The region that only the background paints: the cover minus the rectangle that the bare sides bound (open towards the sides that
        // have a wedge, where the wedges reach the cover), as two rectangles filled with the even-odd rule.
        public Path ExactBackground(RectangleF cover)
        {
            double left = Math.Clamp(HasLeft ? cover.Left : _boundsLeft, cover.Left, cover.Right);
            double right = Math.Clamp(HasRight ? cover.Right : _boundsRight, cover.Left, cover.Right);
            double top = Math.Clamp(HasTop ? cover.Top : _boundsTop, cover.Top, cover.Bottom);
            double bottom = Math.Clamp(HasBottom ? cover.Bottom : _boundsBottom, cover.Top, cover.Bottom);
            PathBuilder builder = new PathBuilder()
                .MoveTo(new Vector2(cover.Left, cover.Top))
                .LineTo(new Vector2(cover.Right, cover.Top))
                .LineTo(new Vector2(cover.Right, cover.Bottom))
                .LineTo(new Vector2(cover.Left, cover.Bottom))
                .Close();
            if (right > left && bottom > top)
            {
                _ = builder
                    .MoveTo(new Vector2((float)left, (float)top))
                    .LineTo(new Vector2((float)right, (float)top))
                    .LineTo(new Vector2((float)right, (float)bottom))
                    .LineTo(new Vector2((float)left, (float)bottom))
                    .Close();
            }

            return builder.ToPath();
        }
    }
}
