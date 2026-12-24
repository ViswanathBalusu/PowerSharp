// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Export;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Xps.Writer;

/// <summary>What <see cref="XpsRectGradientWriter.Plan"/> decides for a rectangle gradient.</summary>
internal enum XpsRectGradientOutcome
{
    /// <summary>The paint is the wedges of <see cref="RectGradientDecomposition"/>: <see cref="XpsRectGradientWriter.WriteClipped"/> writes them.</summary>
    Wedges,

    /// <summary>The paint is one color everywhere (<see cref="XpsRectGradientPlan.Color"/>): write a solid fill.</summary>
    Solid,

    /// <summary>The paint draws nothing: every stop is transparent at 8 bits, or the paint transform cannot be inverted (FR-DLS-037).</summary>
    Nothing,
}

/// <summary>The decision about a rectangle gradient.</summary>
/// <param name="Outcome">What to write.</param>
/// <param name="Color">The color of a <see cref="XpsRectGradientOutcome.Solid"/> outcome; transparent black otherwise.</param>
internal readonly record struct XpsRectGradientPlan(XpsRectGradientOutcome Outcome, ColorF Color = default);

/// <summary>
/// Writes <see cref="RectGradientPaint"/> as clipped canvases with linear gradient brushes and a focus rectangle (spec 28 FR-XPS-043; spec 27 section 6.6, FR-PDF-117), the exact decomposition that PDF, SVG and XPS
/// share; the shape gradient of FR-XPS-044 is a raster island that this writer does not draw.
/// </summary>
/// <remarks>
/// <para>
/// <b>Decomposition.</b> t(p) = max(t<sub>x</sub>, t<sub>y</sub>) between the focus rectangle F and the bounds B (spec 03 section 6.5) depends on one coordinate only in each of the four wedges that
/// <see cref="RectGradientDecomposition"/> cuts out of the plane around F, so each wedge is a <em>linear</em> gradient along its axis with the stops of the paint (<c>Pad</c> beyond both ends), and F itself
/// is the color of the first stop. Everything is written in <em>paint space</em>, inside a canvas whose <c>RenderTransform</c> is the paint transform (none for the identity), because that is the space
/// in which the isolines of the wedges are perpendicular to their axes; under a transform that is not a similarity a gradient written in the space of the command would bend them. The wedge polygons
/// extend beyond the shape (<see cref="CoverMargin"/> past the bounds of the shape mapped into paint space), so the clip is what cuts the shape out.
/// </para>
/// <para>
/// <b>Markup.</b> The shape is the clip of the outer canvas (<c>Clip</c> with the fill rule of the fill, or the non-zero outline of a stroke, <see cref="Stroker"/>). Inside it, in this order and in paint space:
/// the background rectangle (see below), the focus rectangle as a <c>Path</c> with a solid <c>Fill</c>, and for each wedge in the order left, right, top, bottom a <c>Canvas</c> whose <c>Clip</c> is the wedge polygon,
/// holding one <c>Path</c> that fills the bounding box of the polygon with a <c>LinearGradientBrush</c> (<see cref="XpsBrushWriter"/>: absolute mapping, <c>Pad</c>, the stops of the paint, no transform of its own).
/// A clip and a transform are never on one canvas, so the order of the two does not depend on how a consumer reads such an element (spec 28 open question 9). A wedge is widened by
/// <see cref="RectGradientDecomposition.OverlapPoints"/> across the diagonal that it shares with a neighbour, and with opaque stops the focus rectangle is grown by the same distance on each side that has a wedge and
/// painted <em>below</em> the wedges, so that no seam of anti-aliasing shows between any two of them; the wedge on top has the exact color, and the overlap changes none.
/// </para>
/// <para>
/// <b>Background.</b> Outside the bounds t is 1. A side of the focus rectangle that touches the bounds has no wedge (its margin is zero), so where the shape reaches beyond the bounds on such a side
/// nothing would paint it; then the cover rectangle is painted first with the last stop. That is exact for opaque stops, which are the rule; with a stop that is not opaque the background would show
/// through the wedges, so the paint needs a raster island and the writer says so (<see cref="NotSupportedException"/>, T28.05.03).
/// </para>
/// <para>
/// <b>What is not written.</b> A focus rectangle that is not inside the bounds is clamped to them, as <see cref="RectGradientDecomposition.Decompose"/> does. A wedge whose coordinates cannot be written (the margin is
/// so small that the corner lines reach beyond 1e9 points) needs a raster island, like a stop that is not opaque beyond a bare side. The stops are straight and XPS interpolates them unpremultiplied
/// (<see cref="XpsBrushWriter"/>, RR-XPS-002). Every value is formatted before the first element is started, so that a failure leaves the page as it was.
/// </para>
/// </remarks>
internal static class XpsRectGradientWriter
{
    /// <summary>The distance, in paint units, by which the wedges extend past the bounds of the shape in paint space, so that no edge of the shape lies on the edge of a wedge.</summary>
    public const float CoverMargin = 1f;

    /// <summary>The largest distance between the outline made for a stroke and the exact stroke boundary, in points of the page.</summary>
    public const float OutlineTolerance = 0.01f;

    // A shape reaches past the bounds when it does so by more than this fraction of the larger side (or of 1); smaller differences are rounding of the inverse transform.
    private const double ReachTolerance = 1e-4;

    /// <summary>Decides how a rectangle gradient is written.</summary>
    /// <param name="paint">The paint.</param>
    /// <returns>
    /// Nothing for a paint transform that cannot be inverted or stops that are all transparent, one color for stops that are one color, the wedges otherwise.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="paint"/> is <see langword="null"/>.</exception>
    public static XpsRectGradientPlan Plan(RectGradientPaint paint)
    {
        ArgumentNullException.ThrowIfNull(paint);
        if (!Affine.TryInvert(paint.Transform, out _))
        {
            return new XpsRectGradientPlan(XpsRectGradientOutcome.Nothing);
        }

        if (XpsBrushWriter.PlanStops(paint.Stops) is { } early)
        {
            return early.Outcome == XpsBrushOutcome.Solid
                ? new XpsRectGradientPlan(XpsRectGradientOutcome.Solid, early.Color)
                : new XpsRectGradientPlan(XpsRectGradientOutcome.Nothing);
        }

        return new XpsRectGradientPlan(XpsRectGradientOutcome.Wedges);
    }

    /// <summary>
    /// The largest number of dashes of a stroke that keeps a vector form. The islands are chosen before the page is written, with an outline of another tolerance, so writing accepts twice as many.
    /// </summary>
    public const int MaxOutlinedDashes = StrokeOutliner.MaxDashes;

    /// <summary>Makes the area that a stroke paints, for a paint that fills the area (a rectangle gradient is a fill of the outline of the stroke).</summary>
    /// <param name="path">The stroked path.</param>
    /// <param name="style">The stroke style.</param>
    /// <param name="transform">The transform from the user space of the path to the page: the outline is made in user space within <see cref="OutlineTolerance"/> points of the page.</param>
    /// <param name="outline">The outline, to be filled with the non-zero rule; <see cref="Path.Empty"/> when the stroke draws nothing.</param>
    /// <param name="maxDashes">The largest number of dashes.</param>
    /// <returns>
    /// <see langword="false"/> for a hairline (XPS draws it with a fixed width, spec 28 FR-XPS-027, which has no outline), when the outline overflows the range of single-precision numbers, or when the stroke has
    /// more than <paramref name="maxDashes"/> dashes, whose outlines would take gigabytes.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> or <paramref name="style"/> is <see langword="null"/>.</exception>
    public static bool TryCreateStrokeArea(Path path, StrokeStyle style, Matrix3x2 transform, out Path outline, int maxDashes = 2 * MaxOutlinedDashes)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(style);
        outline = Path.Empty;
        if (style.IsHairline)
        {
            return false;
        }

        float tolerance = Flattener.UserSpaceTolerance(transform, OutlineTolerance);
        try
        {
            return Stroker.TryStrokeWithin(path, style, tolerance, clip: null, maxDashes, out outline);
        }
        catch (ArgumentException)
        {
            // Only an outline beyond the float range fails here (the style and the tolerance are valid).
            return false;
        }
    }

    /// <summary>Writes the paint through a clip: a canvas clipped to the area around the paint transform canvas, the background, the focus rectangle and the clipped wedges.</summary>
    /// <param name="page">The page writer; the canvases that the content lies in are open.</param>
    /// <param name="paint">A paint whose <see cref="Plan"/> is <see cref="XpsRectGradientOutcome.Wedges"/>.</param>
    /// <param name="area">The painted area in the current space: the path of a fill, or the outline of a stroke.</param>
    /// <param name="rule">The rule that decides the inside of <paramref name="area"/>.</param>
    /// <returns><see langword="true"/> when elements were written; <see langword="false"/> when the area is empty or its bounds cannot be mapped into paint space.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The plan of the paint is not <see cref="XpsRectGradientOutcome.Wedges"/>, or a coordinate of the area is larger than 1e9 in magnitude.</exception>
    /// <exception cref="NotSupportedException">The shape reaches past a side of the bounds that touches the focus rectangle and a stop is not opaque, or a wedge is too large to write (T28.05.03).</exception>
    public static bool WriteClipped(FixedPageWriter page, RectGradientPaint paint, Path area, FillRule rule)
    {
        ArgumentNullException.ThrowIfNull(page);
        XpsRectGradientMarkup? markup = Prepare(paint, area, rule);
        markup?.Write(page);
        return markup is not null;
    }

    /// <summary>Formats everything that <see cref="WriteClipped"/> writes, so that writing cannot fail halfway.</summary>
    /// <param name="paint">A paint whose <see cref="Plan"/> is <see cref="XpsRectGradientOutcome.Wedges"/>.</param>
    /// <param name="area">The painted area in the current space: the path of a fill, or the outline of a stroke.</param>
    /// <param name="rule">The rule that decides the inside of <paramref name="area"/>.</param>
    /// <returns>The markup; <see langword="null"/> when the area is empty or its bounds cannot be mapped into paint space.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The plan of the paint is not <see cref="XpsRectGradientOutcome.Wedges"/>, or a coordinate of the area is larger than 1e9 in magnitude.</exception>
    /// <exception cref="NotSupportedException">The shape reaches past a side of the bounds that touches the focus rectangle and a stop is not opaque, or a wedge is too large to write (T28.05.03).</exception>
    public static XpsRectGradientMarkup? Prepare(RectGradientPaint paint, Path area, FillRule rule)
    {
        return Format(paint, area, rule, out XpsRectGradientMarkup? markup) is { } refusal ? throw new NotSupportedException(refusal) : markup;
    }

    /// <summary>Tells whether <see cref="Prepare"/> can express the paint over an area; otherwise it is a raster island (FR-XPS-043).</summary>
    /// <param name="paint">A paint whose <see cref="Plan"/> is <see cref="XpsRectGradientOutcome.Wedges"/>.</param>
    /// <param name="area">The painted area in the current space: the path of a fill, or the outline of a stroke.</param>
    /// <param name="rule">The rule that decides the inside of <paramref name="area"/>.</param>
    /// <returns><see langword="true"/> when the paint has a vector form there.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The plan of the paint is not <see cref="XpsRectGradientOutcome.Wedges"/>, or a coordinate of the area is larger than 1e9 in magnitude.</exception>
    public static bool CanPrepare(RectGradientPaint paint, Path area, FillRule rule)
    {
        return Format(paint, area, rule, out _) is null;
    }

    // Gives the markup, or the reason why there is none.
    private static string? Format(RectGradientPaint paint, Path area, FillRule rule, out XpsRectGradientMarkup? markup)
    {
        markup = null;
        ArgumentNullException.ThrowIfNull(paint);
        ArgumentNullException.ThrowIfNull(area);
        if (Plan(paint).Outcome != XpsRectGradientOutcome.Wedges)
        {
            throw new ArgumentException("The paint is not written as wedges; see Plan.", nameof(paint));
        }

        if (area.IsEmpty || !Affine.TryInvert(paint.Transform, out Matrix3x2 inverse))
        {
            return null;
        }

        RectangleF reach = Affine.TransformBounds(area.Bounds, inverse);
        if (!reach.IsFinite)
        {
            return null;
        }

        var cover = new RectangleF(reach.X - CoverMargin, reach.Y - CoverMargin, reach.Width + (2f * CoverMargin), reach.Height + (2f * CoverMargin));
        var geometry = new Geometry(paint.Focus, paint.Bounds);
        bool opaque = IsOpaque(paint.Stops);
        bool background = geometry.ShapeReachesPastABareSide(reach);
        if (background && !opaque)
        {
            return "A rectangle gradient with a stop that is not opaque, drawn past a side of its bounds that touches the focus rectangle, cannot be written to XPS without the raster islands of T28.05.03 (FR-XPS-043).";
        }

        string clip = XpsGeometryWriter.Write(area, rule);
        if (clip.Length == 0)
        {
            return null;
        }

        List<XpsRectGradientWedge> wedges;
        try
        {
            wedges = FormatWedges(paint, RectGradientDecomposition.Decompose(paint.Focus, paint.Bounds, cover));
        }
        catch (ArgumentException exception)
        {
            return "A rectangle gradient whose wedges reach beyond the coordinates that XPS markup can hold needs the raster islands of T28.05.03 (FR-XPS-043): " + exception.Message;
        }

        ColorF last = paint.Stops[paint.Stops.Count - 1].Color;
        markup = new XpsRectGradientMarkup(
            clip,
            TransformText(paint.Transform),
            background && XpsBrushWriter.IsVisible(last) ? (Rectangle(cover.Left, cover.Top, cover.Right, cover.Bottom), XpsBrushWriter.FormatColor(last)) : null,
            Focus(geometry, paint.Stops[0].Color, opaque ? RectGradientDecomposition.OverlapPoints : 0f),
            wedges);
        return null;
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

    // The RenderTransform of the paint transform, or null for the identity (as it is written).
    private static string? TransformText(Matrix3x2 transform)
    {
        string text = XpsNumberFormat.Matrix(transform.M11, transform.M12, transform.M21, transform.M22, transform.M31, transform.M32);
        return string.Equals(text, "1,0,0,1,0,0", StringComparison.Ordinal) ? null : text;
    }

    // F1 M l,t L r,t L r,b L l,b Z
    private static string Rectangle(double left, double top, double right, double bottom)
    {
        var rectangle = new PathBuilder()
            .MoveTo(new Vector2((float)left, (float)top))
            .LineTo(new Vector2((float)right, (float)top))
            .LineTo(new Vector2((float)right, (float)bottom))
            .LineTo(new Vector2((float)left, (float)bottom))
            .Close()
            .ToPath();
        return XpsGeometryWriter.Write(rectangle, FillRule.NonZero);
    }

    // The focus rectangle in the color at t = 0, grown by `grow` on each side that has a wedge; null when it is empty or invisible.
    private static (string Data, string Color)? Focus(Geometry geometry, ColorF color, float grow)
    {
        if (!XpsBrushWriter.IsVisible(color))
        {
            return null;
        }

        double left = geometry.FocusLeft - (geometry.HasLeft ? grow : 0d);
        double right = geometry.FocusRight + (geometry.HasRight ? grow : 0d);
        double top = geometry.FocusTop - (geometry.HasTop ? grow : 0d);
        double bottom = geometry.FocusBottom + (geometry.HasBottom ? grow : 0d);
        return right > left && bottom > top ? (Rectangle(left, top, right, bottom), XpsBrushWriter.FormatColor(color)) : null;
    }

    private static List<XpsRectGradientWedge> FormatWedges(RectGradientPaint paint, IReadOnlyList<RectGradientWedge> wedges)
    {
        var result = new List<XpsRectGradientWedge>(wedges.Count);
        foreach (RectGradientWedge wedge in wedges)
        {
            var axis = new LinearGradientPaint(wedge.AxisStart, wedge.AxisEnd, paint.Stops, ExtendMode.Pad, paint.Space, paint.AlphaInterpolation);
            XpsBrushPlan plan = XpsBrushWriter.Plan(axis);
            if (plan.Outcome == XpsBrushOutcome.Nothing)
            {
                continue;
            }

            var builder = new PathBuilder();
            float left = float.MaxValue, top = float.MaxValue, right = float.MinValue, bottom = float.MinValue;
            for (int i = 0; i < wedge.Polygon.Count; i++)
            {
                PointF vertex = wedge.Polygon[i];
                _ = i == 0 ? builder.MoveTo(new Vector2(vertex.X, vertex.Y)) : builder.LineTo(new Vector2(vertex.X, vertex.Y));
                left = Math.Min(left, vertex.X);
                top = Math.Min(top, vertex.Y);
                right = Math.Max(right, vertex.X);
                bottom = Math.Max(bottom, vertex.Y);
            }

            string clip = XpsGeometryWriter.Write(builder.Close().ToPath(), FillRule.NonZero);
            string data = Rectangle(left, top, right, bottom);
            result.Add(plan.Outcome == XpsBrushOutcome.Solid
                ? new XpsRectGradientWedge(clip, data, XpsBrushWriter.FormatColor(plan.Color), Brush: null)
                : new XpsRectGradientWedge(clip, data, Color: null, XpsBrushWriter.Prepare(axis)));
        }

        return result;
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

/// <summary>One clipped wedge of <see cref="XpsRectGradientMarkup"/>: the clip polygon, the rectangle that is filled, and its fill (a color when the axis has no direction, else a brush).</summary>
/// <param name="Clip">The geometry of the clip of the wedge canvas.</param>
/// <param name="Data">The geometry of the rectangle that the path fills.</param>
/// <param name="Color">The color of a solid fill, or <see langword="null"/> when <paramref name="Brush"/> fills.</param>
/// <param name="Brush">The linear gradient brush, or <see langword="null"/> for a solid fill.</param>
internal readonly record struct XpsRectGradientWedge(string Clip, string Data, string? Color, XpsGradientBrush? Brush);

/// <summary>The markup of a rectangle gradient over an area, formatted by <see cref="XpsRectGradientWriter.Prepare"/>.</summary>
internal sealed class XpsRectGradientMarkup
{
    private readonly string _clip;
    private readonly string? _transform;
    private readonly (string Data, string Color)? _background;
    private readonly (string Data, string Color)? _focus;
    private readonly List<XpsRectGradientWedge> _wedges;

    internal XpsRectGradientMarkup(string clip, string? transform, (string Data, string Color)? background, (string Data, string Color)? focus, List<XpsRectGradientWedge> wedges)
    {
        _clip = clip;
        _transform = transform;
        _background = background;
        _focus = focus;
        _wedges = wedges;
    }

    /// <summary>Gets the wedges in the order they are written.</summary>
    public IReadOnlyList<XpsRectGradientWedge> Wedges => _wedges;

    /// <summary>Writes the canvases and paths.</summary>
    /// <param name="page">The page writer; the canvases that the content lies in are open.</param>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is <see langword="null"/>.</exception>
    public void Write(FixedPageWriter page)
    {
        ArgumentNullException.ThrowIfNull(page);
        page.StartCanvas(clip: _clip);
        if (_transform is not null)
        {
            page.StartCanvas(transform: _transform);
        }

        if (_background is { } background)
        {
            WritePath(page, background.Data, background.Color, brush: null);
        }

        if (_focus is { } focus)
        {
            WritePath(page, focus.Data, focus.Color, brush: null);
        }

        foreach (XpsRectGradientWedge wedge in _wedges)
        {
            page.StartCanvas(clip: wedge.Clip);
            WritePath(page, wedge.Data, wedge.Color, wedge.Brush);
            page.EndCanvas();
        }

        if (_transform is not null)
        {
            page.EndCanvas();
        }

        page.EndCanvas();
    }

    // <Path Data="..." Fill="#..."/> or <Path Data="..."><Path.Fill><LinearGradientBrush .../></Path.Fill></Path>.
    private static void WritePath(FixedPageWriter page, string data, string? color, XpsGradientBrush? brush)
    {
        page.Xml.WriteStartElement("Path", page.Namespace);
        page.Xml.WriteAttributeString("Data", data);
        if (brush is not null)
        {
            brush.WriteProperty(page.Xml, page.Namespace, "Path.Fill");
        }
        else
        {
            page.Xml.WriteAttributeString("Fill", color);
        }

        page.Xml.WriteEndElement();
    }
}
