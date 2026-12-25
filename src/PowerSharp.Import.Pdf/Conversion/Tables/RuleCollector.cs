// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Import.Pdf.Conversion.Tables;

/// <summary>A straight line of a path: a stroked segment, or a filled rectangle that is thin. All values are in slide points.</summary>
/// <param name="Source">The path.</param>
/// <param name="From">One end.</param>
/// <param name="To">The other end.</param>
/// <param name="Thickness">The thickness; 0 for a hairline.</param>
/// <param name="Stroke">The line, or <see langword="null"/> for a filled rectangle.</param>
internal sealed record RuleSegment(RuledPath Source, PdfPoint From, PdfPoint To, double Thickness, PdfStroke? Stroke)
{
    /// <summary>Gets the paint.</summary>
    public PdfPaint Paint => Stroke?.Paint ?? Source.Mark.Fill ?? PdfPaint.Black;

    /// <summary>Gets the opacity.</summary>
    public double Alpha => Stroke?.Alpha ?? Source.Mark.Alpha;
}

/// <summary>A filled rectangle that is no line, with sides along the axes of the slide.</summary>
/// <param name="Source">The path.</param>
/// <param name="Bounds">The rectangle in slide points.</param>
internal sealed record FilledArea(RuledPath Source, PdfRectangle Bounds);

/// <summary>A path that has lines or filled rectangles.</summary>
/// <param name="mark">The mark.</param>
/// <param name="order">Its index in the content.</param>
internal sealed class RuledPath(PathMark mark, int order)
{
    /// <summary>Gets the mark.</summary>
    public PathMark Mark { get; } = mark;

    /// <summary>Gets the index in the content.</summary>
    public int Order { get; } = order;

    /// <summary>Gets the lines.</summary>
    public List<RuleSegment> Segments { get; } = [];

    /// <summary>Gets the filled rectangles.</summary>
    public List<FilledArea> Areas { get; } = [];

    /// <summary>Gets or sets a value that tells whether the path has other parts, so that it always stays a shape.</summary>
    public bool HasOther { get; set; }
}

/// <summary>Lines at the same place that touch or nearly do (spec 31 section 6.9 step 1).</summary>
/// <param name="IsHorizontal">Whether the rule is horizontal; else it is vertical.</param>
/// <param name="Position">Where its middle is: the y-coordinate of a horizontal rule.</param>
/// <param name="From">Where it starts.</param>
/// <param name="To">Where it ends.</param>
/// <param name="Thickness">The distance between its edges; 0 for a hairline.</param>
/// <param name="Segments">The lines it was made of.</param>
internal sealed record Rule(bool IsHorizontal, double Position, double From, double To, double Thickness, ImmutableArray<RuleSegment> Segments);

/// <summary>Finds the lines of a page (T31.18.01, spec 31 FR-IMP-330).</summary>
internal static class RuleCollector
{
    /// <summary>The distance within which rules touch (section 6.9).</summary>
    public const double Tolerance = 1;

    // Section 6.9 step 1.
    private const double MaxSlope = 0.5;
    private const double MaxFilledThickness = 2;

    // Two sides at an angle whose cosine is larger make no rectangle.
    private const double MaxCornerCosine = 0.01;

    // The points of a rectangle that is closed twice: by a line and by the operator.
    private const int MaxCorners = 5;

    private static readonly double s_slope = DeterministicMath.Tan(MaxSlope * Math.PI / 180);

    /// <summary>Finds the lines and filled rectangles, of any direction.</summary>
    /// <param name="marks">The marks in painting order.</param>
    /// <param name="toSlide">The matrix from page space to slide points.</param>
    /// <returns>The paths that have some.</returns>
    public static IReadOnlyList<RuledPath> FindPaths(IReadOnlyList<PageMark> marks, in PdfMatrix toSlide)
    {
        ArgumentNullException.ThrowIfNull(marks);
        List<RuledPath> paths = [];
        for (int i = 0; i < marks.Count; i++)
        {
            // What is blended or masked does not look like a border or an underline.
            if (marks[i] is not PathMark { BlendMode: PdfBlendMode.Normal, SoftMask: null } mark || (mark.Fill is null && mark.Stroke is null))
            {
                continue;
            }

            var path = new RuledPath(mark, i);
            AddParts(path, toSlide);
            if (path.Segments.Count + path.Areas.Count != 0 && !IsClipped(mark))
            {
                paths.Add(path);
            }
        }

        return paths;
    }

    /// <summary>Tells whether a line is horizontal or vertical.</summary>
    /// <param name="segment">The line.</param>
    /// <returns><see langword="true"/> when it is one of the two.</returns>
    public static bool IsAligned(RuleSegment segment)
    {
        ArgumentNullException.ThrowIfNull(segment);
        double x = Math.Abs(segment.To.X - segment.From.X);
        double y = Math.Abs(segment.To.Y - segment.From.Y);
        return Math.Min(x, y) <= s_slope * Math.Max(x, y);
    }

    /// <summary>Makes the horizontal and vertical rules of paths.</summary>
    /// <param name="paths">The paths.</param>
    /// <returns>The rules; those that lie on each other or continue each other are one.</returns>
    public static IReadOnlyList<Rule> Collect(IEnumerable<RuledPath> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        List<Rule> horizontal = [];
        List<Rule> vertical = [];
        foreach (RuleSegment segment in paths.SelectMany(static path => path.Segments))
        {
            double x = Math.Abs(segment.To.X - segment.From.X);
            double y = Math.Abs(segment.To.Y - segment.From.Y);
            if (y <= s_slope * x)
            {
                horizontal.Add(new Rule(
                    true, (segment.From.Y + segment.To.Y) / 2, Math.Min(segment.From.X, segment.To.X), Math.Max(segment.From.X, segment.To.X), segment.Thickness, [segment]));
            }
            else if (x <= s_slope * y)
            {
                vertical.Add(new Rule(
                    false, (segment.From.X + segment.To.X) / 2, Math.Min(segment.From.Y, segment.To.Y), Math.Max(segment.From.Y, segment.To.Y), segment.Thickness, [segment]));
            }
        }

        return [.. Merge(horizontal), .. Merge(vertical)];
    }

    // Rules are first separated into bands at the same place, and each band into rules that touch.
    private static IEnumerable<Rule> Merge(List<Rule> rules)
    {
        Rule[] sorted = [.. rules.OrderBy(static rule => rule.Position).ThenBy(static rule => rule.From)];
        int first = 0;
        for (int i = 1; i <= sorted.Length; i++)
        {
            // No band is wider than the tolerance, so that many rules that are close to each other do not become one.
            if (i < sorted.Length && sorted[i].Position - sorted[first].Position <= Tolerance)
            {
                continue;
            }

            foreach (Rule rule in MergeBand([.. sorted[first..i].OrderBy(static rule => rule.From)]))
            {
                yield return rule;
            }

            first = i;
        }
    }

    private static IEnumerable<Rule> MergeBand(Rule[] band)
    {
        int first = 0;
        double end = band[0].To;
        for (int i = 1; i <= band.Length; i++)
        {
            if (i < band.Length && band[i].From <= end + Tolerance)
            {
                end = Math.Max(end, band[i].To);
                continue;
            }

            ReadOnlySpan<Rule> parts = band.AsSpan(first, i - first);
            double low = double.PositiveInfinity;
            double high = double.NegativeInfinity;
            ImmutableArray<RuleSegment>.Builder segments = ImmutableArray.CreateBuilder<RuleSegment>(parts.Length);
            foreach (Rule part in parts)
            {
                low = Math.Min(low, part.Position - (part.Thickness / 2));
                high = Math.Max(high, part.Position + (part.Thickness / 2));
                segments.AddRange(part.Segments);
            }

            yield return new Rule(band[first].IsHorizontal, (low + high) / 2, band[first].From, end, high - low, segments.ToImmutable());
            if (i < band.Length)
            {
                first = i;
                end = band[i].To;
            }
        }
    }

    // A line that a clip cuts off is not where the path says it is.
    private static bool IsClipped(PathMark mark)
    {
        if (mark.Clip is null)
        {
            return false;
        }

        PdfRectangle clip = mark.Clip.Bounds;
        PdfRectangle bounds = mark.Path.Bounds;
        return bounds.X0 < clip.X0 - Tolerance || bounds.Y0 < clip.Y0 - Tolerance || bounds.X1 > clip.X1 + Tolerance || bounds.Y1 > clip.Y1 + Tolerance;
    }

    private static void AddParts(RuledPath path, in PdfMatrix toSlide)
    {
        PathMark mark = path.Mark;
        double thickness = mark.Stroke is { } stroke ? stroke.Width * (stroke.Matrix * toSlide).MeanScale : 0;
        List<PdfPoint> part = [];
        bool hasCurve = false;
        bool isClosed = false;
        int point = 0;
        foreach (PdfPathVerb verb in mark.Path.Verbs)
        {
            switch (verb)
            {
                case PdfPathVerb.Move:
                    Finish();
                    part.Add(toSlide.Transform(mark.Path.Points[point++]));
                    break;
                case PdfPathVerb.Line:
                    part.Add(toSlide.Transform(mark.Path.Points[point++]));
                    break;
                case PdfPathVerb.Cubic:
                    hasCurve = true;
                    point += 3;
                    break;
                default:
                    isClosed = true;
                    break;
            }
        }

        Finish();

        // Rectangles inside of each other make a frame, whose inside is not filled.
        path.HasOther |= path.Areas.Count > 1 && mark.Rule == PdfFillRule.EvenOdd;

        void Finish()
        {
            if (hasCurve)
            {
                path.HasOther = true;
            }
            else if (part.Count > 1)
            {
                if (mark.Fill is not null)
                {
                    AddFilled(path, part);
                }

                if (mark.Stroke is not null)
                {
                    AddStroked(path, part, isClosed, thickness);
                }
            }

            part.Clear();
            hasCurve = false;
            isClosed = false;
        }
    }

    private static void AddStroked(RuledPath path, List<PdfPoint> points, bool isClosed, double thickness)
    {
        for (int i = 1; i <= points.Count; i++)
        {
            PdfPoint from = points[i - 1];
            PdfPoint to = points[i % points.Count];
            if ((i < points.Count || (isClosed && points.Count > 2)) && from != to)
            {
                path.Segments.Add(new RuleSegment(path, from, to, thickness, path.Mark.Stroke));
            }
        }
    }

    private static void AddFilled(RuledPath path, List<PdfPoint> points)
    {
        int count = points.Count == MaxCorners && points[0] == points[^1] ? points.Count - 1 : points.Count;
        if (count != 4)
        {
            path.HasOther = true;
            return;
        }

        PdfPoint a = points[0];
        PdfPoint b = points[1];
        PdfPoint c = points[2];
        PdfPoint d = points[3];
        double width = DeterministicMath.Hypot(b.X - a.X, b.Y - a.Y);
        double height = DeterministicMath.Hypot(c.X - b.X, c.Y - b.Y);
        double corner = ((b.X - a.X) * (c.X - b.X)) + ((b.Y - a.Y) * (c.Y - b.Y));
        double open = DeterministicMath.Hypot(a.X + c.X - b.X - d.X, a.Y + c.Y - b.Y - d.Y);
        if (Math.Abs(corner) > MaxCornerCosine * width * height || open > MaxCornerCosine * (width + height))
        {
            path.HasOther = true;
        }
        else if (Math.Min(width, height) <= MaxFilledThickness)
        {
            // The middle of the long direction.
            (PdfPoint from, PdfPoint to) = width >= height ? (Middle(a, d), Middle(b, c)) : (Middle(a, b), Middle(d, c));
            path.Segments.Add(new RuleSegment(path, from, to, Math.Min(width, height), null));
        }
        else if (Math.Min(Math.Abs(b.X - a.X), Math.Abs(b.Y - a.Y)) <= MaxCornerCosine * width)
        {
            path.Areas.Add(new FilledArea(path, PdfRectangle.Around([a, b, c, d])));
        }
        else
        {
            path.HasOther = true;
        }

        static PdfPoint Middle(PdfPoint first, PdfPoint second)
        {
            return new PdfPoint((first.X + second.X) / 2, (first.Y + second.Y) / 2);
        }
    }
}
