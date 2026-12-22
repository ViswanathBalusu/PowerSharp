// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Numerics;
using System.Text;
using PowerSharp.Graphics.Paths;
using PowerSharp.Rendering.Raster.Strokes;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Tests.NativeFixtures;

/// <content>Stroke outlines (T26.06.01); <c>native/crates/ps-geom/tests/stroke.rs</c> reads the inputs from the file.</content>
internal static partial class KernelFixtureWriter
{
    private const int RandomStrokes = 200;

    private static readonly StrokeJoin[] s_joins = [StrokeJoin.Miter, StrokeJoin.Round, StrokeJoin.Bevel];

    private static readonly StrokeCap[] s_caps = [StrokeCap.Flat, StrokeCap.Square, StrokeCap.Round];

    /// <summary><c>stroke.txt</c>.</summary>
    public static string Strokes()
    {
        var text = new StringBuilder(128 * 1024);
        for (int i = 0; i < s_transforms.Length; i++)
        {
            text.Append(CultureInfo.InvariantCulture, $"tolerance.{i} {Hex(s_transforms[i])} => {Hex([StrokeTolerance.For(s_transforms[i])])}\n");
        }

        Path[] paths =
        [
            OpenPolyline(0, 20, 20, 0, 40, 20),
            OpenPolyline(0, 0, 40, 0, 2, 6, 30, 18),
            Polygon(0, 0, 30, 0, 30, 20, 0, 20),
            Polygon(0, 0, 40, 4, 0, 8),
            new PathBuilder().MoveTo(new Vector2(0, 0)).CubicTo(new Vector2(30, 0), new Vector2(-10, 20), new Vector2(20, 20)).QuadTo(new Vector2(40, 20), new Vector2(20, 5)).ToPath(),
            new PathBuilder().MoveTo(new Vector2(5, 5)).LineTo(new Vector2(5, 5)).MoveTo(new Vector2(9, 5)).LineTo(new Vector2(9, 5)).Close().ToPath(),
        ];
        int index = 0;
        foreach (Path path in paths)
        {
            foreach (StrokeJoin join in s_joins)
            {
                foreach (StrokeCap cap in s_caps)
                {
                    foreach (float miterLimit in new[] { 1f, 2f, 4f, 10f })
                    {
                        AppendStroke(text, index++, path, new StrokeStyle(6, cap, join, miterLimit), 0.1f);
                    }
                }
            }
        }

        // The miter limit of an angle of exactly 90 degrees is the square root of 2, that of 60 degrees is 2.
        foreach (float miterLimit in new[] { 1.4142134f, 1.4142135f, 1.4142137f, 1.9999999f, 2f, 2.0000002f })
        {
            AppendStroke(text, index++, OpenPolyline(0, 0, 10, 0, 10, 10), new StrokeStyle(2, StrokeCap.Flat, StrokeJoin.Miter, miterLimit), 0.1f);
            AppendStroke(text, index++, OpenPolyline(0, 0, 10, 0, 5, 8.660254f), new StrokeStyle(2, StrokeCap.Flat, StrokeJoin.Miter, miterLimit), 0.1f);
        }

        // Reversals, repeated points, a segment shorter than the width, a wide stroke with many chords and a coarse tolerance.
        AppendStroke(text, index++, OpenPolyline(0, 0, 10, 0, 0, 0), new StrokeStyle(4, StrokeCap.Round, StrokeJoin.Round, 4), 0.1f);
        AppendStroke(text, index++, OpenPolyline(0, 0, 10, 0, 3, 0), new StrokeStyle(4, StrokeCap.Square, StrokeJoin.Miter, 4), 0.1f);
        AppendStroke(text, index++, OpenPolyline(0, 0, 0, 0, 10, 0, 10, 0, 10, 5, 10, 5), new StrokeStyle(3), 0.1f);
        AppendStroke(text, index++, Polygon(0, 0, 10, 0, 10, 0.5f, 0, 0.5f, 0, 0), new StrokeStyle(8, StrokeCap.Flat, StrokeJoin.Round), 0.1f);
        AppendStroke(text, index++, Polygon(0, 0, 500, 0, 250, 400), new StrokeStyle(900, StrokeCap.Round, StrokeJoin.Round), 0.001f);
        AppendStroke(text, index++, paths[4], new StrokeStyle(5, StrokeCap.Round, StrokeJoin.Round), 30f);

        var sequence = new Sequence(41);
        for (int i = 0; i < RandomStrokes; i++)
        {
            Path path = RandomStrokePath(sequence);
            var style = new StrokeStyle(
                (float)sequence.Between(0.05, 25),
                s_caps[sequence.Below(3)],
                s_joins[sequence.Below(3)],
                (float)sequence.Between(1, 12));
            AppendStroke(text, index++, path, style, (float)sequence.Between(0.01, 0.5));
        }

        return text.ToString();
    }

    private static void AppendStroke(StringBuilder text, int index, Path path, StrokeStyle style, float tolerance)
    {
        Path outline = Stroker.Stroke(path, style, tolerance);
        ulong sum = FnvOffset;
        foreach (Vector2 point in outline.Points)
        {
            sum = Fnv(Fnv(sum, (ulong)BitConverter.SingleToUInt32Bits(point.X)), (ulong)BitConverter.SingleToUInt32Bits(point.Y));
        }

        int[] counts = [.. ContourLengths(outline)];
        text.Append(CultureInfo.InvariantCulture, $"stroke.{index} {style.Join} {style.Cap} {Hex([style.Width, style.MiterLimit, tolerance])} {Describe(path)} => {string.Join('+', counts.DefaultIfEmpty(0))} {sum:x16}\n");
    }

    private static IEnumerable<int> ContourLengths(Path outline)
    {
        PathVerb[] verbs = outline.Verbs.ToArray();
        int count = 0;
        foreach (PathVerb verb in verbs)
        {
            if (verb == PathVerb.Close)
            {
                yield return count;
                count = 0;
            }
            else
            {
                count++;
            }
        }
    }

    private static Path RandomStrokePath(Sequence r)
    {
        double extent = r.Below(4) == 0 ? 2000 : 60;
        Vector2 Point()
        {
            return new Vector2((float)r.Between(-extent, extent), (float)r.Between(-extent, extent));
        }

        PathBuilder path = new();
        ulong subpaths = 1 + r.Below(2);
        for (ulong subpath = 0; subpath < subpaths; subpath++)
        {
            Vector2 last = Point();
            path = path.MoveTo(last);
            ulong segments = 1 + r.Below(4);
            for (ulong segment = 0; segment < segments; segment++)
            {
                switch (r.Below(5))
                {
                    case 0:
                        path = path.QuadTo(Point(), last = Point());
                        break;
                    case 1:
                        // The first control point on the start: the tangent comes from the second one.
                        path = path.CubicTo(last, Point(), last = Point());
                        break;
                    case 2:
                        path = path.CubicTo(Point(), Point(), last = Point());
                        break;
                    default:
                        path = path.LineTo(last = Point());
                        break;
                }
            }

            if (r.Below(2) == 0)
            {
                path = path.Close();
            }
        }

        return path.ToPath();
    }

    private static Path OpenPolyline(params float[] points)
    {
        PathBuilder path = new PathBuilder().MoveTo(new Vector2(points[0], points[1]));
        for (int i = 2; i < points.Length; i += 2)
        {
            path = path.LineTo(new Vector2(points[i], points[i + 1]));
        }

        return path.ToPath();
    }
}