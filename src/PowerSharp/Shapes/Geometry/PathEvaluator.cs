// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Shapes.Geometry;

/// <summary>
/// Evaluates the paths of a geometry definition from the values of its guides: step 4 and the path part of step 6 of spec 09
/// section 6.4 (FR-SHP-130 to FR-SHP-134, FR-SHP-139, FR-SHP-140; ECMA-376 Part 1 section 20.1.9.15).
/// </summary>
/// <remarks>
/// <para>
/// <b>Coordinate space.</b> Each path has its own: the path is evaluated in it, arcs with their radii and angles included, and when its
/// width <c>w</c> (or height <c>h</c>) is above 0, every x (or y) of the result is then scaled by the shape width ÷ <c>w</c> (or
/// height ÷ <c>h</c>); otherwise values are shape-local EMU (FR-SHP-130). So the angles of an arc are those of the path, not of the
/// stretched shape: with radii scaled first, the arcs of <c>cloud</c> do not meet unless the shape is square.
/// </para>
/// <para>
/// <b>Commands.</b> <c>moveTo</c>, <c>lnTo</c>, <c>quadBezTo</c>, <c>cubicBezTo</c> and <c>close</c> become the segments of the
/// same kind; <c>arcTo</c> becomes cubic Béziers (<see cref="ArcConverter"/>). The current point starts at (0, 0), so a path whose
/// first drawing command is not <c>moveTo</c> starts there (FR-SHP-131); every figure of the result starts with a
/// <see cref="SegmentKind.MoveTo"/>, implied at the current point when the definition draws without moving first, also after a
/// <c>close</c>, which returns the current point to the start of the figure. A <c>close</c> with no open figure is ignored.
/// </para>
/// <para>
/// <b>Values that are not finite.</b> A path with a coordinate that is not finite (a guide that overflowed, FR-SHP-118) is dropped
/// and reported once per evaluation as <c>PS0910</c> (<c>NonFiniteGeometryResult</c>) with the number of dropped paths
/// (FR-SHP-139). The other paths are kept.
/// </para>
/// <para>
/// <b>Bounds.</b> The path bounds are the tight bounds of every segment of the kept paths: the end points, and the extrema of each
/// Bézier found from the roots of its derivative, not its control points (FR-SHP-140).
/// </para>
/// </remarks>
internal static class PathEvaluator
{
    // The most segments for which a thread keeps its list.
    private const int MaxKeptSegments = 1024;

    // The segments of the path that the thread evaluates; the result is a copy of them.
    [ThreadStatic]
    private static List<EvaluatedSegment>? s_segments;

    /// <summary>Evaluates the paths of a body.</summary>
    /// <param name="body">The compiled body of the definition.</param>
    /// <param name="slots">The evaluated guides of the definition (see <see cref="GuideProgram"/>).</param>
    /// <param name="width">The width of the shape in EMU.</param>
    /// <param name="height">The height of the shape in EMU.</param>
    /// <param name="context">Where diagnostics go.</param>
    /// <param name="bounds">The tight bounds of the paths, or <see cref="EvaluatedRect.Empty"/> when there is no segment.</param>
    /// <returns>The paths with finite coordinates, in definition order.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="body"/> is <see langword="null"/>.</exception>
    internal static EvaluatedPath[] Evaluate(
        GeometryBody body,
        ReadOnlySpan<double> slots,
        double width,
        double height,
        in GeometryEvaluationContext context,
        out EvaluatedRect bounds)
    {
        ArgumentNullException.ThrowIfNull(body);
        var paths = new EvaluatedPath[body.Paths.Length];
        int count = 0;
        var builder = new BoundsBuilder();
        int dropped = 0;
        int firstDropped = -1;
        CancellationCheckpoint checkpoint = context.CreateCheckpoint();
        for (int i = 0; i < body.Paths.Length; i++)
        {
            checkpoint.Tick();
            EvaluatedSegment[] segments = EvaluatePath(body.Paths[i], slots, width, height, ref checkpoint);
            if (!AllFinite(segments))
            {
                dropped++;
                firstDropped = firstDropped < 0 ? i : firstDropped;
                continue;
            }

            builder.Add(segments);
            CompiledPath path = body.Paths[i];
            paths[count++] = new EvaluatedPath(path.Fill, path.Stroke, path.ExtrusionOk, Array.AsReadOnly(segments));
        }

        if (dropped > 0)
        {
            ReportNonFinite(dropped, firstDropped, context);
        }

        bounds = builder.ToRect();
        return count == paths.Length ? paths : paths[..count];
    }

    /// <summary>Evaluates one path into segments; the coordinates may not be finite.</summary>
    /// <param name="path">The compiled path.</param>
    /// <param name="slots">The evaluated guides.</param>
    /// <param name="width">The width of the shape in EMU.</param>
    /// <param name="height">The height of the shape in EMU.</param>
    /// <returns>The segments.</returns>
    internal static EvaluatedSegment[] EvaluatePath(CompiledPath path, ReadOnlySpan<double> slots, double width, double height)
    {
        var never = new CancellationCheckpoint(System.Threading.CancellationToken.None, int.MaxValue);
        return EvaluatePath(path, slots, width, height, ref never);
    }

    /// <summary>Evaluates one path into segments, ticking <paramref name="checkpoint"/> once for each command; the coordinates may not be finite.</summary>
    /// <param name="path">The compiled path.</param>
    /// <param name="slots">The evaluated guides.</param>
    /// <param name="width">The width of the shape in EMU.</param>
    /// <param name="height">The height of the shape in EMU.</param>
    /// <param name="checkpoint">The cancellation check of the evaluation.</param>
    /// <returns>The segments.</returns>
    /// <exception cref="OperationCanceledException">The token of the checkpoint was cancelled.</exception>
    internal static EvaluatedSegment[] EvaluatePath(CompiledPath path, ReadOnlySpan<double> slots, double width, double height, ref CancellationCheckpoint checkpoint)
    {
        ArgumentNullException.ThrowIfNull(path);
        List<EvaluatedSegment> segments = s_segments ??= new List<EvaluatedSegment>(64);
        segments.Clear();
        ReadOnlySpan<GuideOperand> operands = path.Operands;
        int next = 0;
        double x = 0.0;
        double y = 0.0;
        double startX = 0.0;
        double startY = 0.0;
        bool open = false;
        foreach (PathCommandKind command in path.Commands)
        {
            checkpoint.Tick();
            ReadOnlySpan<GuideOperand> values = operands.Slice(next, CompiledPath.OperandCountOf(command));
            next += values.Length;
            switch (command)
            {
                case PathCommandKind.MoveTo:
                    x = Read(values[0], slots);
                    y = Read(values[1], slots);
                    segments.Add(new EvaluatedSegment(SegmentKind.MoveTo, x, y, 0, 0, 0, 0));
                    startX = x;
                    startY = y;
                    open = true;
                    break;

                case PathCommandKind.LineTo:
                    Open(segments, ref open, x, y, ref startX, ref startY);
                    x = Read(values[0], slots);
                    y = Read(values[1], slots);
                    segments.Add(new EvaluatedSegment(SegmentKind.LineTo, x, y, 0, 0, 0, 0));
                    break;

                case PathCommandKind.ArcTo:
                    {
                        int mark = segments.Count;
                        (double endX, double endY) = ArcConverter.Append(
                            segments,
                            x,
                            y,
                            Read(values[0], slots),
                            Read(values[1], slots),
                            Read(values[2], slots),
                            Read(values[3], slots));
                        if (!open && segments.Count > mark)
                        {
                            segments.Insert(mark, new EvaluatedSegment(SegmentKind.MoveTo, x, y, 0, 0, 0, 0));
                            startX = x;
                            startY = y;
                            open = true;
                        }

                        x = endX;
                        y = endY;
                        break;
                    }

                case PathCommandKind.QuadraticBezierTo:
                    {
                        Open(segments, ref open, x, y, ref startX, ref startY);
                        double cx = Read(values[0], slots);
                        double cy = Read(values[1], slots);
                        x = Read(values[2], slots);
                        y = Read(values[3], slots);
                        segments.Add(new EvaluatedSegment(SegmentKind.QuadTo, cx, cy, x, y, 0, 0));
                        break;
                    }

                case PathCommandKind.CubicBezierTo:
                    {
                        Open(segments, ref open, x, y, ref startX, ref startY);
                        double c1x = Read(values[0], slots);
                        double c1y = Read(values[1], slots);
                        double c2x = Read(values[2], slots);
                        double c2y = Read(values[3], slots);
                        x = Read(values[4], slots);
                        y = Read(values[5], slots);
                        segments.Add(new EvaluatedSegment(SegmentKind.CubicTo, c1x, c1y, c2x, c2y, x, y));
                        break;
                    }

                default:
                    if (open)
                    {
                        segments.Add(new EvaluatedSegment(SegmentKind.Close, 0, 0, 0, 0, 0, 0));
                        x = startX;
                        y = startY;
                        open = false;
                    }

                    break;
            }
        }

        EvaluatedSegment[] result = ToShapeSpace(segments, path.Width > 0 ? width / path.Width : 1.0, path.Height > 0 ? height / path.Height : 1.0);
        if (segments.Capacity > MaxKeptSegments)
        {
            s_segments = null;
        }

        return result;
    }

    private static EvaluatedSegment[] ToShapeSpace(List<EvaluatedSegment> segments, double scaleX, double scaleY)
    {
        EvaluatedSegment[] result = [.. segments];
        if (scaleX == 1.0 && scaleY == 1.0)
        {
            return result;
        }

        for (int i = 0; i < result.Length; i++)
        {
            EvaluatedSegment s = result[i];

            // Adding zero turns a negative zero into zero, as in Read.
            result[i] = new EvaluatedSegment(
                s.Kind,
                (s.X1 * scaleX) + 0.0,
                (s.Y1 * scaleY) + 0.0,
                (s.X2 * scaleX) + 0.0,
                (s.Y2 * scaleY) + 0.0,
                (s.X3 * scaleX) + 0.0,
                (s.Y3 * scaleY) + 0.0);
        }

        return result;
    }

    private static double Read(GuideOperand operand, ReadOnlySpan<double> slots)
    {
        // No negative zero: the sign of a zero would show in text and hashes of the result.
        return (operand.Slot < 0 ? operand.Literal : slots[operand.Slot]) + 0.0;
    }

    // Starts a figure at the current point when none is open.
    private static void Open(List<EvaluatedSegment> segments, ref bool open, double x, double y, ref double startX, ref double startY)
    {
        if (open)
        {
            return;
        }

        segments.Add(new EvaluatedSegment(SegmentKind.MoveTo, x, y, 0, 0, 0, 0));
        startX = x;
        startY = y;
        open = true;
    }

    private static bool AllFinite(EvaluatedSegment[] segments)
    {
        foreach (EvaluatedSegment s in segments)
        {
            if (!double.IsFinite(s.X1) || !double.IsFinite(s.Y1) || !double.IsFinite(s.X2) || !double.IsFinite(s.Y2)
                || !double.IsFinite(s.X3) || !double.IsFinite(s.Y3))
            {
                return false;
            }
        }

        return true;
    }

    private static void ReportNonFinite(int dropped, int firstDropped, in GeometryEvaluationContext context)
    {
        if (context.Reporter is not { } reporter || !reporter.IsEnabled(DiagnosticDescriptors.NonFiniteGeometryResult))
        {
            return;
        }

        reporter.Report(
            DiagnosticDescriptors.NonFiniteGeometryResult,
            context.Location,
            [
                new KeyValuePair<string, string>("dropped", dropped.ToString(CultureInfo.InvariantCulture)),
                new KeyValuePair<string, string>("path", firstDropped.ToString(CultureInfo.InvariantCulture)),
                new KeyValuePair<string, string>("reason", "a coordinate of the path is not finite; the path is dropped"),
            ],
            deduplicationKey: string.Concat("PS0910:", context.ElementRef),
            elementRef: context.ElementRef);
    }

    /// <summary>Accumulates the tight bounds of segments.</summary>
    private struct BoundsBuilder
    {
        private double _left;
        private double _top;
        private double _right;
        private double _bottom;
        private bool _any;

        public void Add(EvaluatedSegment[] segments)
        {
            double x = 0.0;
            double y = 0.0;
            double startX = 0.0;
            double startY = 0.0;
            foreach (EvaluatedSegment s in segments)
            {
                switch (s.Kind)
                {
                    case SegmentKind.MoveTo:
                        Include(s.X1, s.Y1);
                        (x, y, startX, startY) = (s.X1, s.Y1, s.X1, s.Y1);
                        break;

                    case SegmentKind.LineTo:
                        Include(s.X1, s.Y1);
                        (x, y) = (s.X1, s.Y1);
                        break;

                    case SegmentKind.QuadTo:
                        Include(s.X2, s.Y2);
                        IncludeQuadExtremum(x, s.X1, s.X2, y, s.Y1, s.Y2);
                        (x, y) = (s.X2, s.Y2);
                        break;

                    case SegmentKind.CubicTo:
                        Include(s.X3, s.Y3);
                        IncludeCubicExtrema(x, s.X1, s.X2, s.X3, y, s.Y1, s.Y2, s.Y3);
                        (x, y) = (s.X3, s.Y3);
                        break;

                    default:
                        (x, y) = (startX, startY);
                        break;
                }
            }
        }

        public readonly EvaluatedRect ToRect()
        {
            return _any ? new EvaluatedRect(_left, _top, _right, _bottom) : EvaluatedRect.Empty;
        }

        private void Include(double x, double y)
        {
            if (!_any)
            {
                (_left, _top, _right, _bottom, _any) = (x, y, x, y, true);
                return;
            }

            _left = Math.Min(_left, x);
            _top = Math.Min(_top, y);
            _right = Math.Max(_right, x);
            _bottom = Math.Max(_bottom, y);
        }

        // The extremum of B(t) = (1−t)²p0 + 2(1−t)t·p1 + t²p2 is at t = (p0 − p1)/(p0 − 2p1 + p2).
        private void IncludeQuadExtremum(double x0, double x1, double x2, double y0, double y1, double y2)
        {
            double tx = QuadRoot(x0, x1, x2);
            if (tx > 0.0 && tx < 1.0)
            {
                Include(Quad(x0, x1, x2, tx), Quad(y0, y1, y2, tx));
            }

            double ty = QuadRoot(y0, y1, y2);
            if (ty > 0.0 && ty < 1.0)
            {
                Include(Quad(x0, x1, x2, ty), Quad(y0, y1, y2, ty));
            }
        }

        private void IncludeCubicExtrema(double x0, double x1, double x2, double x3, double y0, double y1, double y2, double y3)
        {
            Span<double> roots = stackalloc double[4];
            int count = CubicRoots(x0, x1, x2, x3, roots);
            count += CubicRoots(y0, y1, y2, y3, roots[count..]);
            foreach (double t in roots[..count])
            {
                Include(Cubic(x0, x1, x2, x3, t), Cubic(y0, y1, y2, y3, t));
            }
        }

        private static double QuadRoot(double p0, double p1, double p2)
        {
            double denominator = p0 - (2.0 * p1) + p2;
            return denominator == 0.0 ? -1.0 : (p0 - p1) / denominator;
        }

        private static double Quad(double p0, double p1, double p2, double t)
        {
            double u = 1.0 - t;
            return (u * u * p0) + (2.0 * u * t * p1) + (t * t * p2);
        }

        private static double Cubic(double p0, double p1, double p2, double p3, double t)
        {
            double u = 1.0 - t;
            return (u * u * u * p0) + (3.0 * u * u * t * p1) + (3.0 * u * t * t * p2) + (t * t * t * p3);
        }

        // The roots in (0, 1) of the derivative of a cubic Bézier, a·t² + b·t + c (divided by 3), into roots; returns their count.
        private static int CubicRoots(double p0, double p1, double p2, double p3, Span<double> roots)
        {
            double a = -p0 + (3.0 * p1) - (3.0 * p2) + p3;
            double b = 2.0 * (p0 - (2.0 * p1) + p2);
            double c = p1 - p0;
            int count = 0;
            if (a == 0.0)
            {
                if (b != 0.0)
                {
                    count = AddRoot(roots, count, -c / b);
                }

                return count;
            }

            double discriminant = (b * b) - (4.0 * a * c);
            if (discriminant < 0.0)
            {
                return 0;
            }

            // The stable form: q = −(b + sign(b)·√d)/2, roots q/a and c/q.
            double q = -0.5 * (b + Math.CopySign(Math.Sqrt(discriminant), b));
            count = AddRoot(roots, count, q / a);
            if (q != 0.0)
            {
                count = AddRoot(roots, count, c / q);
            }

            return count;
        }

        private static int AddRoot(Span<double> roots, int count, double t)
        {
            if (t > 0.0 && t < 1.0)
            {
                roots[count++] = t;
            }

            return count;
        }
    }
}
