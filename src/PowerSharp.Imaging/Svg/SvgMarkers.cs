// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paths;
using PowerSharp.Imaging.Diagnostics;
using PowerSharp.Imaging.Svg.Css;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Imaging.Svg;

/// <summary>The kind of a segment of path data that marker placement looks at (<see cref="SvgPathSegment"/>).</summary>
internal enum SvgPathSegmentKind : byte
{
    /// <summary>A moveto: it makes a vertex and starts a subpath.</summary>
    Move,

    /// <summary>A line, a curve or an arc: it makes a vertex at its end point.</summary>
    Draw,

    /// <summary>A closepath: it makes a vertex at the start of the subpath it closes and ends the subpath.</summary>
    Close,
}

/// <summary>
/// One command of path data as marker placement sees it (SVG 2 section 11.6 and the path directionality of section 9.6): where it ends and
/// which way it points at its start and at its end. An arc is one segment, not the cubics that it is converted to, so that no marker
/// lands inside it.
/// </summary>
/// <param name="Kind">The kind of the segment.</param>
/// <param name="End">The end point; for <see cref="SvgPathSegmentKind.Close"/> the start of the subpath.</param>
/// <param name="StartDirection">The direction at the start, not normalized; the zero vector when the segment has no direction there (a segment of zero length).</param>
/// <param name="EndDirection">The direction at the end, not normalized; the zero vector when the segment has none.</param>
internal readonly record struct SvgPathSegment(SvgPathSegmentKind Kind, Vector2 End, Vector2 StartDirection, Vector2 EndDirection)
{
    /// <summary>Gets the first of three vectors that is not zero, or the zero vector: the direction of a curve whose control points coincide with its end point (SVG 2 section 9.6.1).</summary>
    /// <param name="first">The vector to try first.</param>
    /// <param name="second">The vector to try second.</param>
    /// <param name="third">The vector to try last.</param>
    /// <returns>The first non-zero vector.</returns>
    internal static Vector2 FirstNonZero(Vector2 first, Vector2 second, Vector2 third)
    {
        if (first != Vector2.Zero)
        {
            return first;
        }

        return second != Vector2.Zero ? second : third;
    }
}

/// <summary>A vertex of a path with the directions that meet there, where the marker of that vertex is drawn (SVG 1.1 section 11.6.2).</summary>
/// <param name="Position">The position in the user space of the shape.</param>
/// <param name="HasIncoming">Whether a segment ends here with a direction.</param>
/// <param name="Incoming">The direction of the segment that ends here, not normalized.</param>
/// <param name="HasOutgoing">Whether a segment starts here with a direction.</param>
/// <param name="Outgoing">The direction of the segment that starts here, not normalized.</param>
internal readonly record struct SvgMarkerVertex(Vector2 Position, bool HasIncoming, Vector2 Incoming, bool HasOutgoing, Vector2 Outgoing)
{
    /// <summary>
    /// Gets the unit direction of <c>orient="auto"</c>: the bisector of the incoming and outgoing directions, the one direction when only
    /// one exists, and the x axis when there is none. Opposite directions (a path that turns back on itself) give the direction a quarter
    /// turn clockwise from the incoming one, the bisector of the half-turn from incoming to outgoing.
    /// </summary>
    /// <returns>The direction as a unit vector.</returns>
    internal (double X, double Y) GetAutoDirection()
    {
        bool hasIn = HasIncoming && TryNormalize(Incoming, out _);
        bool hasOut = HasOutgoing && TryNormalize(Outgoing, out _);
        if (hasIn && hasOut)
        {
            (double ix, double iy) = Normalize(Incoming);
            (double ox, double oy) = Normalize(Outgoing);
            double sx = ix + ox;
            double sy = iy + oy;
            double length = Math.Sqrt((sx * sx) + (sy * sy));
            if (length > 1e-9)
            {
                return (sx / length, sy / length);
            }

            // Opposite directions: the angle from incoming to outgoing is a half turn, so the bisector is a quarter turn from incoming.
            return (-iy, ix);
        }

        if (hasIn)
        {
            return Normalize(Incoming);
        }

        return hasOut ? Normalize(Outgoing) : (1.0, 0.0);
    }

    private static bool TryNormalize(Vector2 vector, out (double X, double Y) unit)
    {
        double x = vector.X;
        double y = vector.Y;
        double length = Math.Sqrt((x * x) + (y * y));
        if (length > 0.0 && double.IsFinite(length))
        {
            unit = (x / length, y / length);
            return true;
        }

        unit = (1.0, 0.0);
        return false;
    }

    private static (double X, double Y) Normalize(Vector2 vector)
    {
        TryNormalize(vector, out (double X, double Y) unit);
        return unit;
    }
}

/// <summary>Finds the vertices of a path, where markers are drawn (SVG 1.1 section 11.6.2, SVG 2 section 11.6).</summary>
/// <remarks>
/// <para>
/// <b>Vertices.</b> Every moveto, every line, curve or arc (at its end point) and every closepath (at the start of the subpath it
/// closes) is a vertex. The first vertex gets <c>marker-start</c>, the last <c>marker-end</c> and every other one <c>marker-mid</c>, so
/// the start and end of each further subpath take the mid marker. A drawing command after a closepath without a moveto starts a subpath
/// at the point of the closepath and adds no vertex of its own.
/// </para>
/// <para>
/// <b>Directions.</b> The direction of a segment at its start is the direction to its first control point that does not coincide with
/// the start, or to its end point; at its end likewise from the other side. A segment of zero length has none, so the direction at a vertex
/// is that of the nearest segment of the subpath that has one: backwards for the incoming direction and forwards for the outgoing one.
/// Closing a subpath makes its first vertex and its closepath vertex both see the closing segment and the first segment, so the join of a
/// closed subpath has the bisector and no start or end of the outline shows (SVG 2). The scans run once per subpath, so the work is linear
/// in the number of segments whatever the zero-length segments are.
/// </para>
/// </remarks>
internal static class SvgMarkerVertices
{
    /// <summary>Builds the vertices from path segments.</summary>
    /// <param name="segments">The segments in path order.</param>
    /// <returns>The vertices in path order.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="segments"/> is <see langword="null"/>.</exception>
    internal static SvgMarkerVertex[] Build(IReadOnlyList<SvgPathSegment> segments)
    {
        ArgumentNullException.ThrowIfNull(segments);
        var vertices = new List<SvgMarkerVertex>(segments.Count);
        int count = segments.Count;
        int index = 0;
        while (index < count)
        {
            bool hasMove = segments[index].Kind == SvgPathSegmentKind.Move;
            int bodyStart = hasMove ? index + 1 : index;
            int close = bodyStart;
            while (close < count && segments[close].Kind == SvgPathSegmentKind.Draw)
            {
                close++;
            }

            bool closed = close < count && segments[close].Kind == SvgPathSegmentKind.Close;
            int end = closed ? close + 1 : close;

            // The incoming direction after each segment of the subpath (the end direction of the nearest segment up to it that has one),
            // and the outgoing direction before each segment (the start direction of the nearest segment from it on that has one).
            int length = end - bodyStart;
            var incoming = new Vector2[length];
            var outgoing = new Vector2[length + 1];
            Vector2 carry = Vector2.Zero;
            for (int k = 0; k < length; k++)
            {
                Vector2 direction = segments[bodyStart + k].EndDirection;
                if (direction != Vector2.Zero)
                {
                    carry = direction;
                }

                incoming[k] = carry;
            }

            carry = Vector2.Zero;
            for (int k = length - 1; k >= 0; k--)
            {
                Vector2 direction = segments[bodyStart + k].StartDirection;
                if (direction != Vector2.Zero)
                {
                    carry = direction;
                }

                outgoing[k] = carry;
            }

            int drawn = close - bodyStart;
            Vector2 firstOut = drawn > 0 ? outgoing[0] : Vector2.Zero;
            if (hasMove)
            {
                // The start of a closed subpath sees the closing segment as its incoming direction.
                Vector2 closing = closed ? incoming[length - 1] : Vector2.Zero;
                vertices.Add(Create(segments[index].End, closing, firstOut));
            }

            for (int k = 0; k < drawn; k++)
            {
                vertices.Add(Create(segments[bodyStart + k].End, incoming[k], outgoing[k + 1]));
            }

            if (closed)
            {
                vertices.Add(Create(segments[close].End, incoming[length - 1], firstOut));
            }

            index = end;
            if (end == bodyStart && !hasMove)
            {
                // A segment that cannot start a subpath: skip it, so that the scan always advances.
                index++;
            }
        }

        return [.. vertices];
    }

    /// <summary>Builds the vertices of a path that was not read from path data: the geometry of a <c>line</c>, <c>polyline</c> or <c>polygon</c>.</summary>
    /// <param name="path">The path.</param>
    /// <returns>The vertices in path order.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    internal static SvgMarkerVertex[] FromPath(Path path)
    {
        ArgumentNullException.ThrowIfNull(path);
        var segments = new List<SvgPathSegment>(path.VerbCount);
        ReadOnlySpan<Vector2> points = path.Points;
        int next = 0;
        Vector2 current = Vector2.Zero;
        Vector2 start = Vector2.Zero;
        foreach (PathVerb verb in path.Verbs)
        {
            switch (verb)
            {
                case PathVerb.MoveTo:
                    current = start = points[next++];
                    segments.Add(new SvgPathSegment(SvgPathSegmentKind.Move, current, Vector2.Zero, Vector2.Zero));
                    break;
                case PathVerb.LineTo:
                    {
                        Vector2 target = points[next++];
                        Vector2 direction = target - current;
                        segments.Add(new SvgPathSegment(SvgPathSegmentKind.Draw, target, direction, direction));
                        current = target;
                        break;
                    }

                case PathVerb.QuadTo:
                    {
                        Vector2 control = points[next];
                        Vector2 target = points[next + 1];
                        next += 2;
                        segments.Add(new SvgPathSegment(
                            SvgPathSegmentKind.Draw,
                            target,
                            SvgPathSegment.FirstNonZero(control - current, target - current, Vector2.Zero),
                            SvgPathSegment.FirstNonZero(target - control, target - current, Vector2.Zero)));
                        current = target;
                        break;
                    }

                case PathVerb.CubicTo:
                    {
                        Vector2 control1 = points[next];
                        Vector2 control2 = points[next + 1];
                        Vector2 target = points[next + 2];
                        next += 3;
                        segments.Add(new SvgPathSegment(
                            SvgPathSegmentKind.Draw,
                            target,
                            SvgPathSegment.FirstNonZero(control1 - current, control2 - current, target - current),
                            SvgPathSegment.FirstNonZero(target - control2, target - control1, target - current)));
                        current = target;
                        break;
                    }

                default:
                    {
                        Vector2 direction = start - current;
                        segments.Add(new SvgPathSegment(SvgPathSegmentKind.Close, start, direction, direction));
                        current = start;
                        break;
                    }
            }
        }

        return Build(segments);
    }

    /// <summary>Gets the directions at the start and at the end of a path of one subpath: the arc that path data converts to cubics.</summary>
    /// <param name="path">The path, a move followed by segments; empty when the arc was left out.</param>
    /// <param name="startDirection">The direction at the start, or the zero vector.</param>
    /// <param name="endDirection">The direction at the end, or the zero vector.</param>
    internal static void GetEndDirections(Path path, out Vector2 startDirection, out Vector2 endDirection)
    {
        ArgumentNullException.ThrowIfNull(path);
        startDirection = Vector2.Zero;
        endDirection = Vector2.Zero;
        ReadOnlySpan<Vector2> points = path.Points;
        int next = 0;
        Vector2 current = Vector2.Zero;
        bool first = true;
        foreach (PathVerb verb in path.Verbs)
        {
            Vector2 segmentStart = current;
            Vector2 start;
            Vector2 end;
            switch (verb)
            {
                case PathVerb.MoveTo:
                    current = points[next++];
                    continue;
                case PathVerb.LineTo:
                    current = points[next++];
                    start = end = current - segmentStart;
                    break;
                case PathVerb.QuadTo:
                    {
                        Vector2 control = points[next];
                        current = points[next + 1];
                        next += 2;
                        start = SvgPathSegment.FirstNonZero(control - segmentStart, current - segmentStart, Vector2.Zero);
                        end = SvgPathSegment.FirstNonZero(current - control, current - segmentStart, Vector2.Zero);
                        break;
                    }

                case PathVerb.CubicTo:
                    {
                        Vector2 control1 = points[next];
                        Vector2 control2 = points[next + 1];
                        current = points[next + 2];
                        next += 3;
                        start = SvgPathSegment.FirstNonZero(control1 - segmentStart, control2 - segmentStart, current - segmentStart);
                        end = SvgPathSegment.FirstNonZero(current - control2, current - control1, current - segmentStart);
                        break;
                    }

                default:
                    continue;
            }

            if (first && start != Vector2.Zero)
            {
                startDirection = start;
                first = false;
            }

            if (end != Vector2.Zero)
            {
                endDirection = end;
            }
        }
    }

    private static SvgMarkerVertex Create(Vector2 position, Vector2 incoming, Vector2 outgoing)
    {
        return new SvgMarkerVertex(position, incoming != Vector2.Zero, incoming, outgoing != Vector2.Zero, outgoing);
    }
}

/// <summary>
/// Draws the markers of paths, lines, polylines and polygons (spec 14 section 4.21, FR-IMG-515; SVG 1.1 section 11.6, SVG 2 section
/// 11.6): <c>marker-start</c>, <c>marker-mid</c> and <c>marker-end</c> (the <c>marker</c> shorthand expands to them when the style is
/// read), <c>markerUnits</c>, <c>markerWidth</c> and <c>markerHeight</c>, <c>refX</c> and <c>refY</c>, <c>viewBox</c> with
/// <c>preserveAspectRatio</c>, <c>orient</c> (<c>auto</c>, <c>auto-start-reverse</c> and angles) and the clip of <c>overflow</c>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Placement.</b> The content of a marker is drawn once per vertex in the user space of the shape: the viewport transform of the
/// marker (its <c>viewBox</c> into <c>markerWidth</c> by <c>markerHeight</c>) takes the content into the viewport, the reference point
/// <c>refX</c>, <c>refY</c> (a point of the content) moves to the origin, the result is scaled by the <c>stroke-width</c> of the shape
/// unless <c>markerUnits</c> is <c>userSpaceOnUse</c>, rotated by the angle of <c>orient</c> and translated to the vertex. The clip is
/// the viewport rectangle in the space before the viewport transform, unless <c>overflow</c> is <c>visible</c> or <c>auto</c> (the style
/// sheet gives <c>marker</c> <c>overflow: hidden</c>). A width, height or <c>viewBox</c> of zero or less, and a scale of 0, draw nothing.
/// <c>auto-start-reverse</c> turns the start marker by a half turn; the other markers treat it as <c>auto</c>.
/// </para>
/// <para>
/// <b>Content.</b> The children of the <c>marker</c> are rendered by the interpretation with the style of the <c>marker</c> element as
/// their inheritance parent, as SVG requires: a marker does not inherit from the shape that uses it. A reference to something that is not a
/// <c>marker</c> draws nothing. A marker that is being drawn and is referenced again by its own content, directly or through other
/// markers, reports PS1411 and is not drawn the second time. Nesting through other markers is bounded by <see cref="SvgNesting.Max"/>
/// (PS1416).
/// </para>
/// <para>
/// <b>Limits.</b> Every marker instance counts against <c>MaxSvgElements</c> for the elements of its content (and one for itself), so that a
/// path with many vertices and a large marker cannot expand without bound; at the limit PS1416 is reported once and no further marker is
/// drawn. The vertices of a <c>path</c> are read once per element. An instance belongs to one interpretation and is not safe for
/// concurrent use.
/// </para>
/// </remarks>
internal sealed class SvgMarkers : ISvgMarkerSource
{
    private static readonly DiagnosticLocation s_location = new(PartName: nameof(ImageFormat.Svg));

    private readonly Dictionary<SvgElement, SvgMarkerVertex[]> _pathVertices = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<SvgElement, long> _contentCosts = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<SvgElement> _active = new(ReferenceEqualityComparer.Instance);
    private long _charged;
    private bool _exhausted;

    /// <inheritdoc/>
    public bool HasMarkers(SvgElement element, SvgStyle style, ISvgPaintServerHost? host)
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(style);
        if (host is null || _exhausted || !IsMarkable(element.Name))
        {
            return false;
        }

        foreach (CssProperty property in (ReadOnlySpan<CssProperty>)[CssProperty.MarkerStart, CssProperty.MarkerMid, CssProperty.MarkerEnd])
        {
            if (FindMarker(style, property, host) is not null)
            {
                return true;
            }
        }

        return false;
    }

    /// <inheritdoc/>
    public void DrawMarkers(DisplayListBuilder builder, SvgElement element, SvgStyle style, Path geometry, in SvgLengthContext context, ISvgPaintServerHost? host)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(style);
        ArgumentNullException.ThrowIfNull(geometry);
        if (host is null || _exhausted || !IsMarkable(element.Name))
        {
            return;
        }

        MarkerDefinition? start = CreateDefinition(style, CssProperty.MarkerStart, context, host);
        MarkerDefinition? mid = CreateDefinition(style, CssProperty.MarkerMid, context, host);
        MarkerDefinition? end = CreateDefinition(style, CssProperty.MarkerEnd, context, host);
        if (start is null && mid is null && end is null)
        {
            return;
        }

        SvgMarkerVertex[] vertices = GetVertices(element, geometry);
        if (vertices.Length == 0)
        {
            return;
        }

        double strokeWidth = SvgPainter.GetStrokeWidth(style, context);
        for (int i = 0; i < vertices.Length && !_exhausted; i++)
        {
            bool first = i == 0;
            bool last = i == vertices.Length - 1;
            if (first && start is { } startMarker)
            {
                Draw(builder, startMarker, vertices[i], strokeWidth, reverse: startMarker.Orient.IsAutoStartReverse, host);
            }

            if (!first && !last && mid is { } midMarker)
            {
                Draw(builder, midMarker, vertices[i], strokeWidth, reverse: false, host);
            }

            if (last && end is { } endMarker && !_exhausted)
            {
                Draw(builder, endMarker, vertices[i], strokeWidth, reverse: false, host);
            }
        }
    }

    private static bool IsMarkable(string name)
    {
        return name is "path" or "line" or "polyline" or "polygon";
    }

    private static SvgElement? FindMarker(SvgStyle style, CssProperty property, ISvgPaintServerHost host)
    {
        if (SvgReferences.Parse(style.GetValue(property), out string id) != SvgReferenceKind.Url)
        {
            return null;
        }

        return host.Document.GetElementById(id) is { Name: "marker" } marker ? marker : null;
    }

    // The orient attribute: auto, auto-start-reverse or an angle in degrees (an angle that does not parse is 0).
    private static SvgMarkerOrient ParseOrient(string? text)
    {
        if (text is null)
        {
            return SvgMarkerOrient.Angle(0.0);
        }

        ReadOnlySpan<char> value = text.AsSpan().Trim();
        if (value.SequenceEqual("auto"))
        {
            return SvgMarkerOrient.Auto;
        }

        if (value.SequenceEqual("auto-start-reverse"))
        {
            return SvgMarkerOrient.AutoStartReverse;
        }

        int position = 0;
        if (!SvgNumber.TryRead(value, ref position, out double number))
        {
            return SvgMarkerOrient.Angle(0.0);
        }

        ReadOnlySpan<char> unit = value[position..].Trim();
        double degrees;
        if (unit.IsEmpty || unit.Equals("deg", StringComparison.OrdinalIgnoreCase))
        {
            degrees = number;
        }
        else if (unit.Equals("grad", StringComparison.OrdinalIgnoreCase))
        {
            degrees = number * 0.9;
        }
        else if (unit.Equals("rad", StringComparison.OrdinalIgnoreCase))
        {
            degrees = number * 180.0 / Math.PI;
        }
        else if (unit.Equals("turn", StringComparison.OrdinalIgnoreCase))
        {
            degrees = number * 360.0;
        }
        else
        {
            return SvgMarkerOrient.Angle(0.0);
        }

        return double.IsFinite(degrees) ? SvgMarkerOrient.Angle(degrees) : SvgMarkerOrient.Angle(0.0);
    }

    private static (double Cos, double Sin) SinCosOf(double degrees)
    {
        (double sin, double cos) = SvgTransformList.SinCosDegrees(degrees);
        return (cos, sin);
    }

    private static Path CreateRectangle(RectangleF bounds)
    {
        float right = bounds.X + bounds.Width;
        float bottom = bounds.Y + bounds.Height;
        return new PathBuilder()
            .MoveTo(new Vector2(bounds.X, bounds.Y))
            .LineTo(new Vector2(right, bounds.Y))
            .LineTo(new Vector2(right, bottom))
            .LineTo(new Vector2(bounds.X, bottom))
            .Close()
            .ToPath();
    }

    private static bool IsFinite(in Matrix3x2 matrix)
    {
        return float.IsFinite(matrix.M11) && float.IsFinite(matrix.M12) && float.IsFinite(matrix.M21)
            && float.IsFinite(matrix.M22) && float.IsFinite(matrix.M31) && float.IsFinite(matrix.M32);
    }

    // The marker element of a property with what its attributes make of it; null when the property names no marker or the marker draws nothing.
    private static MarkerDefinition? CreateDefinition(SvgStyle style, CssProperty property, in SvgLengthContext context, ISvgPaintServerHost host)
    {
        if (FindMarker(style, property, host) is not { } marker)
        {
            return null;
        }

        SvgStyle markerStyle = host.Cascade.GetStyle(marker);
        var markerContext = SvgLengthContext.ForElement(markerStyle, context.ViewportWidth, context.ViewportHeight);
        double width = markerContext.Resolve(marker.GetAttribute("markerWidth"), SvgLengthAxis.X, 3.0);
        double height = markerContext.Resolve(marker.GetAttribute("markerHeight"), SvgLengthAxis.Y, 3.0);
        var viewport = SvgViewport.Create(
            0.0,
            0.0,
            width,
            height,
            SvgViewport.GetViewBox(marker),
            SvgViewport.GetAspectRatio(marker),
            SvgViewport.ClipsOverflow(markerStyle.GetValue(CssProperty.Overflow)));
        if (!viewport.IsRenderable)
        {
            return null;
        }

        double refX = markerContext.Resolve(marker.GetAttribute("refX"), SvgLengthAxis.X, 0.0);
        double refY = markerContext.Resolve(marker.GetAttribute("refY"), SvgLengthAxis.Y, 0.0);
        if (!double.IsFinite(refX) || !double.IsFinite(refY))
        {
            return null;
        }

        var reference = Vector2.Transform(new Vector2((float)refX, (float)refY), viewport.Transform);
        bool strokeUnits = !string.Equals(marker.GetAttribute("markerUnits")?.Trim(), "userSpaceOnUse", StringComparison.Ordinal);
        return new MarkerDefinition(marker, markerStyle, viewport, reference, strokeUnits, ParseOrient(marker.GetAttribute("orient")));
    }

    private SvgMarkerVertex[] GetVertices(SvgElement element, Path geometry)
    {
        if (element.Name != "path")
        {
            return SvgMarkerVertices.FromPath(geometry);
        }

        if (!_pathVertices.TryGetValue(element, out SvgMarkerVertex[]? vertices))
        {
            var segments = new List<SvgPathSegment>();
            if (element.TryGetAttribute("d", out string? data))
            {
                _ = SvgPathData.Parse(data, out _, segments);
            }

            vertices = segments.Count > 0 ? SvgMarkerVertices.Build(segments) : SvgMarkerVertices.FromPath(geometry);
            _pathVertices[element] = vertices;
        }

        return vertices;
    }

    private void Draw(DisplayListBuilder builder, MarkerDefinition marker, in SvgMarkerVertex vertex, double strokeWidth, bool reverse, ISvgPaintServerHost host)
    {
        double scale = marker.StrokeUnits ? strokeWidth : 1.0;
        if (!(scale > 0.0) || !double.IsFinite(scale))
        {
            return;
        }

        (double cos, double sin) = marker.Orient.IsAuto ? vertex.GetAutoDirection() : SinCosOf(marker.Orient.Degrees);
        if (reverse)
        {
            cos = -cos;
            sin = -sin;
        }

        Matrix3x2 placement = Matrix3x2.CreateTranslation(-marker.Reference)
            * Matrix3x2.CreateScale((float)scale)
            * new Matrix3x2((float)cos, (float)sin, -(float)sin, (float)cos, 0f, 0f)
            * Matrix3x2.CreateTranslation(vertex.Position);
        if (!IsFinite(placement) || !IsFinite(Matrix3x2.Multiply(placement, builder.CurrentTransform)))
        {
            return;
        }

        if (!TryCharge(marker.Element, host) || !TryEnter(marker.Element, host))
        {
            return;
        }

        try
        {
            SvgViewport viewport = marker.Viewport;
            int transforms = 1;
            builder.PushTransform(placement);
            bool clips = viewport.Clips;
            if (clips)
            {
                builder.PushClip(builder.AddPath(CreateRectangle(viewport.Bounds)), FillRule.NonZero, SvgRenderingHints.IsAntialiased(marker.Style));
            }

            if (!viewport.Transform.IsIdentity && IsFinite(Matrix3x2.Multiply(viewport.Transform, builder.CurrentTransform)))
            {
                builder.PushTransform(viewport.Transform);
                transforms++;
                host.RenderContent(builder, marker.Element, viewport.UserWidth, viewport.UserHeight);
            }
            else if (viewport.Transform.IsIdentity)
            {
                host.RenderContent(builder, marker.Element, viewport.UserWidth, viewport.UserHeight);
            }

            if (transforms > 1)
            {
                builder.PopTransform();
            }

            if (clips)
            {
                builder.PopClip();
            }

            builder.PopTransform();
        }
        finally
        {
            _active.Remove(marker.Element);
            _nesting--;
        }
    }

    private int _nesting;

    // A marker instance costs its elements; the total is bounded by MaxSvgElements, so that vertices times content cannot explode.
    private bool TryCharge(SvgElement marker, ISvgPaintServerHost host)
    {
        long cost = GetContentCost(marker);
        _charged += cost;
        if (_charged > host.Limits.MaxElements)
        {
            host.Limits.Exceeded(LimitIds.MaxSvgElements, host.Limits.MaxElements, _charged, s_location);
            _exhausted = true;
            return false;
        }

        return true;
    }

    // Marks the marker as being drawn; false (with PS1411 or PS1416) when it already is, or when markers nest too deep.
    private bool TryEnter(SvgElement marker, ISvgPaintServerHost host)
    {
        if (_nesting >= SvgNesting.Max)
        {
            host.Limits.Exceeded(SvgLimits.DepthId, SvgNesting.Max, (long)_nesting + 1, s_location);
            return false;
        }

        if (!_active.Add(marker))
        {
            SvgPaintServers.ReportCycle(host.Reporter, "marker " + (marker.Id ?? "marker"));
            return false;
        }

        _nesting++;
        return true;
    }

    private long GetContentCost(SvgElement marker)
    {
        if (_contentCosts.TryGetValue(marker, out long cost))
        {
            return cost;
        }

        // One for the instance and one per element of the content, counted without recursion.
        cost = 1;
        var stack = new Stack<SvgElement>();
        stack.Push(marker);
        while (stack.Count > 0)
        {
            SvgElement current = stack.Pop();
            foreach (SvgElement child in current.ChildElements)
            {
                cost++;
                stack.Push(child);
            }
        }

        _contentCosts[marker] = cost;
        return cost;
    }

    /// <summary>The <c>orient</c> of a marker.</summary>
    private readonly record struct SvgMarkerOrient(bool IsAuto, bool IsAutoStartReverse, double Degrees)
    {
        internal static SvgMarkerOrient Auto => new(true, false, 0.0);

        internal static SvgMarkerOrient AutoStartReverse => new(true, true, 0.0);

        internal static SvgMarkerOrient Angle(double degrees)
        {
            return new SvgMarkerOrient(false, false, degrees);
        }
    }

    /// <summary>A marker element with what its attributes resolve to for one shape.</summary>
    private readonly record struct MarkerDefinition(
        SvgElement Element,
        SvgStyle Style,
        SvgViewport Viewport,
        Vector2 Reference,
        bool StrokeUnits,
        SvgMarkerOrient Orient);
}
