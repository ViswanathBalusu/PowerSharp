// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using PowerSharp.Formats;
using PowerSharp.Graphics.Paths;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Conversion.Picture;
using PowerSharp.Import.Pdf.Diagnostics;
using PowerSharp.Import.Pdf.Document;
using GraphicsPath = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Import.Pdf.Conversion.Editable;

/// <summary>
/// Combines the paths of a page: unions, intersections and outlines of lines. The time and memory of the sweep grow with the number of edges that cross, which a
/// hostile page can make the square of their number, so the pairs of edges that lie side by side are counted first, against
/// <see cref="PdfImportLimits.MaxPathStepsPerPage"/>.
/// </summary>
/// <param name="guard">Receives PS3119 and cancels.</param>
/// <param name="limits">The limits.</param>
internal sealed class PathOperations(LimitGuard guard, PdfImportLimits limits)
{
    /// <summary>The flattening tolerance of curves in points (spec 31 section 6.6.2).</summary>
    public const float Tolerance = 0.1f;

    // What an edge, and a pair of edges whose boxes meet, cost compared with a pair that is only looked at.
    private const int EdgeSteps = 8;

    // The part of the steps of a page that one operation can take. It also bounds the memory of the operation.
    private const int OperationShare = 10;

    private const int MaxDashes = 100_000;

    private long _left = limits.MaxPathStepsPerPage;

    /// <summary>Takes steps from those of the page.</summary>
    /// <param name="steps">The number of steps.</param>
    /// <returns><see langword="false"/> when there are not enough (PS3119).</returns>
    public bool TryTake(long steps)
    {
        if (steps > Math.Min(_left, Math.Max(1, limits.MaxPathStepsPerPage / OperationShare)))
        {
            guard.Aggregator?.Report(DiagnosticDescriptors.PdfLimitReached);
            return false;
        }

        _left -= steps;
        return true;
    }

    /// <summary>Unites areas, each filled with the nonzero rule.</summary>
    /// <param name="paths">The areas.</param>
    /// <returns>The outline, or <see langword="null"/> when it takes too many steps.</returns>
    public GraphicsPath? Union(IReadOnlyList<GraphicsPath> paths)
    {
        return CanSweep(paths) ? PathGeometry.Union(paths, Tolerance, guard.CancellationToken) : null;
    }

    /// <summary>Intersects areas.</summary>
    /// <param name="first">An area.</param>
    /// <param name="firstRule">Its rule.</param>
    /// <param name="second">Another area.</param>
    /// <param name="secondRule">Its rule.</param>
    /// <returns>The common area, which is the same under both rules; <see langword="null"/> when it takes too many steps.</returns>
    public GraphicsPath? Intersect(GraphicsPath first, FillRule firstRule, GraphicsPath second, FillRule secondRule)
    {
        return CanSweep([first, second]) ? PathIntersection.Intersect([(first, firstRule), (second, secondRule)], Tolerance, guard.CancellationToken) : null;
    }

    /// <summary>Tells whether the two fill rules show different areas.</summary>
    /// <param name="path">The path.</param>
    /// <returns>The answer, or <see langword="null"/> when it takes too many steps.</returns>
    public bool? DependsOnRule(GraphicsPath path)
    {
        return CanSweep([path]) ? EvenOddOutline.HasOverlap(path, Tolerance, guard.CancellationToken) : null;
    }

    /// <summary>Makes the area of a line.</summary>
    /// <param name="path">The path in page space.</param>
    /// <param name="stroke">The line.</param>
    /// <param name="toSlide">The matrix from the page to the slide in points.</param>
    /// <returns>The area on the slide, filled with the nonzero rule; <see langword="null"/> when it cannot be made.</returns>
    public GraphicsPath? Outline(PdfPath path, PdfStroke stroke, in PdfMatrix toSlide)
    {
        // The width can depend on the direction, so the outline is made in user space.
        PdfMatrix userToSlide = stroke.Matrix * toSlide;
        bool inUserSpace = userToSlide.TryInvert(out PdfMatrix toUser) && !stroke.IsHairline;
        PdfStroke line = inUserSpace ? stroke : stroke with { Width = PaintMapper.HairlineWidth, Dash = PdfDash.Solid };
        if (MarkWriter.ToPath(path, toSlide) is not { } placed
            || MarkWriter.ToPath(path, inUserSpace ? toSlide * toUser : toSlide) is not { } outline
            || MarkWriter.ToStroke(line, 1) is not { } style
            || !TryTake(EdgeSteps * CountEdges(placed)))
        {
            return null;
        }

        if (style.IsDashed && CountDashes(outline, style) > MaxDashes)
        {
            guard.Aggregator?.Report(DiagnosticDescriptors.PdfLimitReached);
            style = MarkWriter.ToStroke(line with { Dash = PdfDash.Solid }, 1)!;
        }

        return Stroker.Stroke(outline, style, MarkWriter.ToMatrix(inUserSpace ? userToSlide : PdfMatrix.Identity), Tolerance);
    }

    /// <summary>Converts a path of the graphics library.</summary>
    /// <param name="path">The path, of lines and cubic curves.</param>
    /// <returns>The same path.</returns>
    public static PdfPath ToPdfPath(GraphicsPath path)
    {
        ArgumentNullException.ThrowIfNull(path);
        var result = new Content.PathBuilder();
        int next = 0;
        foreach (PathVerb verb in path.Verbs)
        {
            switch (verb)
            {
                case PathVerb.MoveTo:
                    result.MoveTo(PdfMatrix.Identity, path.Points[next].X, path.Points[next].Y);
                    next++;
                    break;

                case PathVerb.LineTo:
                    _ = result.LineTo(PdfMatrix.Identity, path.Points[next].X, path.Points[next].Y);
                    next++;
                    break;

                case PathVerb.CubicTo:
                    _ = result.CurveTo(PdfMatrix.Identity, Point(path.Points[next]), Point(path.Points[next + 1]), Point(path.Points[next + 2]));
                    next += 3;
                    break;

                case PathVerb.Close:
                    _ = result.Close();
                    break;

                default:
                    throw new ArgumentException("The path has a part that a page cannot have.", nameof(path));
            }
        }

        return result.Build();
    }

    private static PdfPoint Point(Vector2 point)
    {
        return new PdfPoint(point.X, point.Y);
    }

    private static double CountDashes(GraphicsPath path, StrokeStyle style)
    {
        double total = 0;
        foreach (Subpath subpath in path.EnumerateSubpaths())
        {
            for (int i = 1; i < subpath.Points.Length; i++)
            {
                total += Vector2.Distance(subpath.Points[i - 1], subpath.Points[i]);
            }
        }

        return total / style.DashPatternLength * style.DashArray.Length;
    }

    private static long CountEdges(GraphicsPath path)
    {
        long count = 0;
        foreach (Subpath subpath in path.EnumerateSubpaths())
        {
            int next = 1;
            foreach (PathVerb verb in subpath.Verbs[1..])
            {
                count++;
                if (verb == PathVerb.CubicTo)
                {
                    count += Flattener.CubicSegmentCount(subpath.Points[next - 1], subpath.Points[next], subpath.Points[next + 1], subpath.Points[next + 2], Tolerance);
                    next += 3;
                }
                else if (verb != PathVerb.Close)
                {
                    next++;
                }
            }

            count++;
        }

        return count;
    }

    private bool CanSweep(IReadOnlyList<GraphicsPath> paths)
    {
        long steps = 0;
        foreach (GraphicsPath path in paths)
        {
            guard.Tick();
            steps += EdgeSteps * CountEdges(path);
        }

        if (!TryTake(steps))
        {
            return false;
        }

        List<Edge> edges = [];
        var points = new ArrayBufferWriter<Vector2>();
        var runs = new ArrayBufferWriter<FlatSubpath>();
        foreach (GraphicsPath path in paths)
        {
            points.ResetWrittenCount();
            runs.ResetWrittenCount();
            Flattener.Flatten(path, Tolerance, points, runs);
            foreach (FlatSubpath run in runs.WrittenSpan)
            {
                ReadOnlySpan<Vector2> corners = points.WrittenSpan.Slice(run.Start, run.Count);
                for (int i = 0; i < corners.Length; i++)
                {
                    edges.Add(new Edge(corners[i], corners[(i + 1) % corners.Length]));
                }
            }
        }

        Span<Edge> sorted = CollectionsMarshal.AsSpan(edges);
        sorted.Sort(static (a, b) => a.Left.CompareTo(b.Left));
        long most = Math.Min(_left, Math.Max(1, limits.MaxPathStepsPerPage / OperationShare));
        steps = 0;
        for (int i = 0; i < sorted.Length && steps <= most; i++)
        {
            guard.Tick();
            for (int k = i + 1; k < sorted.Length && sorted[k].Left <= sorted[i].Right && steps <= most; k++)
            {
                steps += sorted[k].Top <= sorted[i].Bottom && sorted[i].Top <= sorted[k].Bottom ? EdgeSteps : 1;
            }
        }

        return TryTake(steps);
    }

    private readonly struct Edge(Vector2 a, Vector2 b)
    {
        public float Left { get; } = Math.Min(a.X, b.X);

        public float Right { get; } = Math.Max(a.X, b.X);

        public float Top { get; } = Math.Min(a.Y, b.Y);

        public float Bottom { get; } = Math.Max(a.Y, b.Y);
    }
}
