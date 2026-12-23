// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Primitives;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Rendering.Animation;

/// <summary>One figure of an outline as curves, each of which has the same share of the way around it, however long it is (FR-ANI-572).</summary>
internal sealed class MorphContour
{
    // Two breaks that are nearer to each other than this part of the way are one.
    private const double Near = 1e-6;

    // A curve that is shorter than this, in points, is none: the straight side of a round rectangle whose corners meet, for example.
    private const float Short = 1e-3f;

    private readonly List<Piece> _pieces;

    private MorphContour(List<Piece> pieces, bool isClosed)
    {
        _pieces = pieces;
        IsClosed = isClosed;
    }

    /// <summary>Gets whether the figure ends where it starts.</summary>
    internal bool IsClosed { get; }

    /// <summary>Reads the figures of an evaluated path. Those without a length are left out.</summary>
    internal static List<MorphContour> Read(EvaluatedPath path)
    {
        var contours = new List<MorphContour>();
        var curves = new List<Curve>();
        Vector2 start = default;
        Vector2 at = default;
        foreach (EvaluatedSegment segment in path.Segments)
        {
            switch (segment.Kind)
            {
                case SegmentKind.MoveTo:
                    End(isClosed: false);
                    start = at = Point(segment.X1, segment.Y1);
                    break;
                case SegmentKind.LineTo:
                    Add(Curve.Line(at, Point(segment.X1, segment.Y1)));
                    break;
                case SegmentKind.QuadTo:
                    Vector2 control = Point(segment.X1, segment.Y1);
                    Vector2 end = Point(segment.X2, segment.Y2);
                    Add(new Curve(at, Vector2.Lerp(at, control, 2 / 3f), Vector2.Lerp(end, control, 2 / 3f), end, IsLine: false));
                    break;
                case SegmentKind.CubicTo:
                    Add(new Curve(at, Point(segment.X1, segment.Y1), Point(segment.X2, segment.Y2), Point(segment.X3, segment.Y3), IsLine: false));
                    break;
                default:
                    Add(Curve.Line(at, start));
                    End(isClosed: true);
                    at = start;
                    break;
            }
        }

        End(isClosed: false);
        return contours;

        void Add(Curve curve)
        {
            curves.Add(curve);
            at = curve.End;
        }

        void End(bool isClosed)
        {
            if (Share(curves) is { Count: > 0 } pieces)
            {
                contours.Add(new MorphContour(pieces, isClosed));
            }

            curves.Clear();
        }
    }

    /// <summary>Cuts two figures at the breaks of both, so that each has as many curves as the other one.</summary>
    internal static (List<Curve> From, List<Curve> To) Align(MorphContour from, MorphContour to)
    {
        var first = new List<Curve>();
        var second = new List<Curve>();
        double at = 0;
        int i = 0;
        int j = 0;
        while (i < from._pieces.Count && j < to._pieces.Count)
        {
            Piece own = from._pieces[i];
            Piece other = to._pieces[j];
            double end = Math.Min(own.End, other.End);
            bool endsOwn = own.End - end < Near || (i == from._pieces.Count - 1 && j == to._pieces.Count - 1);
            bool endsOther = other.End - end < Near || (i == from._pieces.Count - 1 && j == to._pieces.Count - 1);
            first.Add(own.Cut(at, endsOwn ? own.End : end));
            second.Add(other.Cut(at, endsOther ? other.End : end));
            i += endsOwn ? 1 : 0;
            j += endsOther ? 1 : 0;
            at = end;
        }

        return (first, second);
    }

    /// <summary>Gets the figure drawn toward its middle.</summary>
    /// <param name="scale">The size, 1 for that of the figure.</param>
    internal List<Curve> Scale(double scale)
    {
        var low = new Vector2(float.PositiveInfinity);
        var high = new Vector2(float.NegativeInfinity);
        foreach (Piece piece in _pieces)
        {
            low = Vector2.Min(low, piece.Curve.Start);
            high = Vector2.Max(high, piece.Curve.Start);
        }

        Vector2 center = (low + high) / 2;
        return _pieces.ConvertAll(piece => piece.Curve.Map(point => center + ((point - center) * (float)scale)));
    }

    private static List<Piece> Share(List<Curve> curves)
    {
        List<Curve> seen = curves.FindAll(static curve => !curve.IsShort(Short));
        var pieces = new List<Piece>(seen.Count);
        for (int i = 0; i < seen.Count; i++)
        {
            pieces.Add(new Piece(seen[i], i / (double)seen.Count, (i + 1) / (double)seen.Count));
        }

        return pieces;
    }

    private static Vector2 Point(double x, double y)
    {
        return new Vector2((float)(x / Length.EmuPerPoint), (float)(y / Length.EmuPerPoint));
    }

    /// <summary>A cubic curve or a line, in points.</summary>
    internal readonly record struct Curve(Vector2 Start, Vector2 Control1, Vector2 Control2, Vector2 End, bool IsLine)
    {
        internal static Curve Line(Vector2 from, Vector2 to)
        {
            return new Curve(from, Vector2.Lerp(from, to, 1 / 3f), Vector2.Lerp(from, to, 2 / 3f), to, IsLine: true);
        }

        internal static Curve Lerp(Curve from, Curve to, float s)
        {
            return new Curve(Vector2.Lerp(from.Start, to.Start, s), Vector2.Lerp(from.Control1, to.Control1, s), Vector2.Lerp(from.Control2, to.Control2, s), Vector2.Lerp(from.End, to.End, s), from.IsLine && to.IsLine);
        }

        internal Curve Map(Func<Vector2, Vector2> map)
        {
            return new Curve(map(Start), map(Control1), map(Control2), map(End), IsLine);
        }

        internal bool IsShort(float length)
        {
            return Vector2.Distance(Start, Control1) + Vector2.Distance(Control1, Control2) + Vector2.Distance(Control2, End) < length;
        }

        internal (Curve Before, Curve After) Split(float t)
        {
            var a = Vector2.Lerp(Start, Control1, t);
            var b = Vector2.Lerp(Control1, Control2, t);
            var c = Vector2.Lerp(Control2, End, t);
            var d = Vector2.Lerp(a, b, t);
            var e = Vector2.Lerp(b, c, t);
            var middle = Vector2.Lerp(d, e, t);
            return (new Curve(Start, a, d, middle, IsLine), new Curve(middle, e, c, End, IsLine));
        }
    }

    private readonly record struct Piece(Curve Curve, double Start, double End)
    {
        // The part of the curve between two parts of the way around the figure.
        internal Curve Cut(double from, double to)
        {
            float start = from - Start < Near ? 0 : (float)((from - Start) / (End - Start));
            float end = to >= End ? 1 : (float)((to - Start) / (End - Start));
            Curve head = end < 1 ? Curve.Split(end).Before : Curve;
            return start > 0 && end > 0 ? head.Split(Math.Min(1, start / end)).After : head;
        }
    }
}
