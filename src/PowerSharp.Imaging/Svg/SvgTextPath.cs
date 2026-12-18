// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Graphics.Paths;
using PowerSharp.Imaging.Diagnostics;
using PowerSharp.Imaging.Svg.Css;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Imaging;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Imaging.Svg;

/// <summary>
/// The path of a <c>textPath</c> element (spec 14 FR-IMG-517, SVG 2 section 11.8): its geometry as a polyline measured by arc length, the
/// <c>startOffset</c>, and the position and direction at a distance along it.
/// </summary>
/// <remarks>
/// <para>
/// <b>Geometry.</b> The <c>path</c> attribute (SVG 2) gives path data in the user space of the text; when it is absent or has no segment, the
/// <c>href</c> names a <c>path</c> or basic shape whose geometry, under its own <c>transform</c>, is used. A reference to nothing, or to an
/// element without geometry, puts the <c>textPath</c> in error: <see cref="Create"/> returns <see langword="null"/> and its content is not
/// rendered. <c>side="right"</c> reverses the path. Curves are flattened to within 1/2000 of the larger side of the path's bounds (and at
/// most <see cref="Flattener"/>'s cap per curve), so the measurement is deterministic; the subpaths are measured one after another and a
/// move between them adds no length.
/// </para>
/// <para>
/// <b>startOffset.</b> A length in user units, or a percentage of the length of the path; a length is in the units of the referenced
/// element's <c>pathLength</c> when it has a positive one. Negative values and values beyond the end are allowed.
/// </para>
/// <para>
/// <b>Not supported.</b> <c>method="stretch"</c> lays out as <c>align</c> with PS1410; <c>spacing</c> has no effect (glyphs keep their
/// advances, which <c>exact</c> asks for and <c>auto</c> allows).
/// </para>
/// </remarks>
internal sealed class SvgTextPath
{
    private static readonly DiagnosticLocation s_location = new(PartName: nameof(ImageFormat.Svg));

    private readonly Segment[] _segments;

    private SvgTextPath(Segment[] segments, double startOffset, PointF end)
    {
        _segments = segments;
        Length = segments.Length == 0 ? 0.0 : segments[^1].Start + segments[^1].Length;
        StartOffset = startOffset;
        EndPoint = end;
    }

    /// <summary>Gets the length of the path in user units.</summary>
    internal double Length { get; }

    /// <summary>Gets the <c>startOffset</c> in user units.</summary>
    internal double StartOffset { get; }

    /// <summary>Gets the end point of the path, where the current text position goes after the <c>textPath</c>.</summary>
    internal PointF EndPoint { get; }

    /// <summary>Reads the path of a <c>textPath</c> element.</summary>
    /// <param name="textPath">The <c>textPath</c> element.</param>
    /// <param name="style">Its style.</param>
    /// <param name="context">Its length context.</param>
    /// <param name="document">The document, in which <c>href</c> is looked up; <see langword="null"/> when it is not known.</param>
    /// <param name="cascade">The cascade, which gives the style of the referenced element.</param>
    /// <param name="reporter">The reporter that receives PS1410.</param>
    /// <returns>The path, or <see langword="null"/> when the element is in error.</returns>
    /// <exception cref="ArgumentNullException">An argument other than <paramref name="document"/> is <see langword="null"/>.</exception>
    internal static SvgTextPath? Create(SvgElement textPath, SvgStyle style, in SvgLengthContext context, SvgDocument? document, Cascade cascade, DiagnosticsReporter reporter)
    {
        ArgumentNullException.ThrowIfNull(textPath);
        ArgumentNullException.ThrowIfNull(style);
        ArgumentNullException.ThrowIfNull(cascade);
        ArgumentNullException.ThrowIfNull(reporter);
        Path? geometry = null;
        Matrix3x2 transform = Matrix3x2.Identity;
        double pathLength = 0.0;
        if (textPath.GetAttribute("path") is { } data)
        {
            Path parsed = SvgPathData.Parse(data, out _);
            geometry = parsed.IsEmpty ? null : parsed;
        }

        if (geometry is null)
        {
            string href = textPath.GetAttribute(SvgNames.Href)?.Trim(' ', '\t', '\r', '\n', '\f') ?? string.Empty;
            if (href.Length < 2 || href[0] != '#' || document?.GetElementById(href[1..]) is not { } target || !SvgShapes.IsShape(target.Name))
            {
                return null;
            }

            SvgStyle targetStyle = cascade.GetStyle(target);
            var targetContext = SvgLengthContext.ForElement(targetStyle, context.ViewportWidth, context.ViewportHeight);
            geometry = SvgShapes.CreatePath(target, targetContext, reporter);
            if (geometry is null)
            {
                return null;
            }

            if (!SvgTransformList.TryGetElementTransform(target, targetStyle, targetContext, out transform))
            {
                transform = Matrix3x2.Identity;
            }

            pathLength = ReadPathLength(target.GetAttribute("pathLength"));
        }

        if (string.Equals(textPath.GetAttribute("method")?.Trim(), "stretch", StringComparison.Ordinal))
        {
            Report(reporter, "textPath method");
        }

        bool reverse = string.Equals(textPath.GetAttribute("side")?.Trim(), "right", StringComparison.Ordinal);
        List<Segment> segments = Measure(geometry, transform, reverse, out PointF end);
        double total = segments.Count == 0 ? 0.0 : segments[^1].Start + segments[^1].Length;
        double startOffset = 0.0;
        if (textPath.GetAttribute("startOffset") is { } offsetText && SvgLength.TryParse(offsetText, out SvgLength offset))
        {
            if (offset.Unit == SvgLengthUnit.Percent)
            {
                startOffset = offset.Value / 100.0 * total;
            }
            else
            {
                startOffset = context.Resolve(offset, SvgLengthAxis.X);
                if (pathLength > 0.0)
                {
                    startOffset *= total / pathLength;
                }
            }

            if (!double.IsFinite(startOffset))
            {
                startOffset = 0.0;
            }
        }

        return new SvgTextPath([.. segments], startOffset, end);
    }

    /// <summary>Gives the point and the direction of the path at a distance from its start.</summary>
    /// <param name="distance">The distance along the path in user units.</param>
    /// <param name="x">The x of the point.</param>
    /// <param name="y">The y of the point.</param>
    /// <param name="angle">The direction of the path at the point, in radians from the positive x axis toward the positive y axis.</param>
    /// <returns><see langword="false"/> when the distance is before the start or past the end of the path (the glyph is hidden), or the path has no length.</returns>
    internal bool TryGetPoint(double distance, out double x, out double y, out double angle)
    {
        x = 0.0;
        y = 0.0;
        angle = 0.0;
        if (_segments.Length == 0 || !(distance >= 0.0) || distance > Length)
        {
            return false;
        }

        // The last segment that starts at or before the distance.
        int low = 0;
        int high = _segments.Length - 1;
        while (low < high)
        {
            int middle = (low + high + 1) / 2;
            if (_segments[middle].Start <= distance)
            {
                low = middle;
            }
            else
            {
                high = middle - 1;
            }
        }

        Segment segment = _segments[low];
        double t = Math.Clamp((distance - segment.Start) / segment.Length, 0.0, 1.0);
        double dx = segment.X1 - segment.X0;
        double dy = segment.Y1 - segment.Y0;
        x = segment.X0 + (t * dx);
        y = segment.Y0 + (t * dy);
        angle = DeterministicMath.Atan2(dy, dx);
        return true;
    }

    // The flattened path as segments of positive length with their start distance; subpaths follow each other without a gap.
    private static List<Segment> Measure(Path path, Matrix3x2 transform, bool reverse, out PointF end)
    {
        var points = new ArrayBufferWriter<Vector2>();
        var subpaths = new ArrayBufferWriter<FlatSubpath>();
        RectangleF bounds = path.Bounds;
        double extent = Math.Max(Math.Abs((double)bounds.Width), Math.Abs((double)bounds.Height));
        float tolerance = (float)Math.Max(extent / 2000.0, 1e-4);
        if (!float.IsFinite(tolerance))
        {
            tolerance = Flattener.DefaultTolerance;
        }

        Flattener.Flatten(path, transform, tolerance, points, subpaths);
        ReadOnlySpan<Vector2> flat = points.WrittenSpan;
        var lines = new List<(double X0, double Y0, double X1, double Y1)>();
        foreach (FlatSubpath subpath in subpaths.WrittenSpan)
        {
            int last = subpath.Start + subpath.Count - 1;
            for (int i = subpath.Start; i < last; i++)
            {
                lines.Add((flat[i].X, flat[i].Y, flat[i + 1].X, flat[i + 1].Y));
            }

            if (subpath.IsClosed && subpath.Count > 1)
            {
                lines.Add((flat[last].X, flat[last].Y, flat[subpath.Start].X, flat[subpath.Start].Y));
            }
        }

        if (reverse)
        {
            lines.Reverse();
            for (int i = 0; i < lines.Count; i++)
            {
                (double x0, double y0, double x1, double y1) = lines[i];
                lines[i] = (x1, y1, x0, y0);
            }
        }

        var segments = new List<Segment>(lines.Count);
        double start = 0.0;
        end = flat.Length > 0 ? new PointF(flat[^1].X, flat[^1].Y) : default;
        foreach ((double x0, double y0, double x1, double y1) in lines)
        {
            double dx = x1 - x0;
            double dy = y1 - y0;
            double length = Math.Sqrt((dx * dx) + (dy * dy));
            if (!(length > 0.0) || !double.IsFinite(length))
            {
                continue;
            }

            segments.Add(new Segment(x0, y0, x1, y1, start, length));
            start += length;
            end = new PointF((float)x1, (float)y1);
        }

        return segments;
    }

    // A positive, finite number alone; anything else is 0 (no pathLength).
    private static double ReadPathLength(string? text)
    {
        if (text is null)
        {
            return 0.0;
        }

        int position = 0;
        SvgNumber.SkipWhitespace(text, ref position);
        if (!SvgNumber.TryRead(text, ref position, out double value))
        {
            return 0.0;
        }

        SvgNumber.SkipWhitespace(text, ref position);
        return position == text.Length && value > 0.0 && double.IsFinite(value) ? value : 0.0;
    }

    private static void Report(DiagnosticsReporter reporter, string key)
    {
        if (reporter.IsEnabled(DiagnosticDescriptors.SvgFeatureIgnored))
        {
            reporter.Report(DiagnosticDescriptors.SvgFeatureIgnored, s_location, deduplicationKey: "text " + key);
        }
    }

    private readonly record struct Segment(double X0, double Y0, double X1, double Y1, double Start, double Length);
}
