// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using PowerSharp.Graphics.Paths;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Graphics.Tests.Paths;

/// <summary>
/// Property tests of <see cref="PathGeometry.Union"/> with fixed seeds (FR-DLS-100, TR-DLS-003): the coverage of the union is
/// compared with a rasterized nonzero reference of the inputs on a grid of four samples per unit, computed by a scanline filler
/// of this test project (no native rasterizer, no library geometry).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-100")]
[Requirement("TR-DLS-003")]
public sealed class PathUnionPropertyTests
{
    private const int CaseCount = 500;

    // The reference raster has four samples per unit of the path space, so one reference pixel is 1/4 x 1/4 units.
    private const double Scale = 4d;
    private const double PixelSize = 1d / Scale;
    private const double Origin = -1d;
    private const int Size = 88;

    // The samples sit a little off the pixel centers so that no sample lies exactly on an edge between integer vertices.
    private const double OffsetX = 0.00173d;
    private const double OffsetY = 0.00131d;

    // Every tolerance is a power of two, so the grid step of the union is exactly tolerance / 16 (FR-DLS-100).
    private static readonly float[] s_tolerances = [1f / 16f, 1f / 64f, 1f / 256f];

    private sealed record CaseData(string Name, Path[] Paths, float Tolerance, bool Curved);

    [TestMethod]
    public void Union_CoversTheSameSamplesAsTheNonzeroReference_In500SeededCases()
    {
        int covered = 0;
        int differing = 0;
        for (int index = 0; index < CaseCount; index++)
        {
            CaseData data = MakeCase(index);
            Path union = PathGeometry.Union(data.Paths, data.Tolerance);

            bool[] expected = new bool[Size * Size];
            List<(double X, double Y)[]>[] reference = data.Paths.Select(SampledPolygons).ToArray();
            foreach (List<(double X, double Y)[]> polygons in reference)
            {
                bool[] one = Rasterize(polygons, evenOdd: false);
                for (int i = 0; i < expected.Length; i++)
                {
                    expected[i] |= one[i];
                }
            }

            (double X, double Y)[][] result = ContoursOf(union);
            bool[] actual = Rasterize(result, evenOdd: false);
            string context = $"{data.Name} (tolerance {data.Tolerance})";

            // Winding 1 inside and 0 outside, so the even-odd fill of the union is the same raster.
            Assert.IsTrue(actual.AsSpan().SequenceEqual(Rasterize(result, evenOdd: true)), $"{context}: the union is not a winding-1 outline");

            // The coverage differs from the reference only along the input edges: a sample may differ only where an input edge
            // passes within the snapping drift (two sweeps move an edge by less than two grid steps) plus the flattening tolerance
            // of curves, and that distance is less than one reference pixel.
            double step = data.Tolerance / 16d;
            double bound = (2d * step) + (data.Curved ? data.Tolerance : 0d);
            Assert.IsLessThan(PixelSize, bound, context);
            (double X, double Y)[][] edges = reference.SelectMany(r => r).ToArray();
            for (int i = 0; i < expected.Length; i++)
            {
                covered += expected[i] ? 1 : 0;
                if (actual[i] == expected[i])
                {
                    continue;
                }

                differing++;
                double x = SampleX(i % Size);
                double y = SampleY(i / Size);
                double distance = Distance(edges, x, y);
                Assert.IsLessThanOrEqualTo(bound, distance, $"{context}: sample ({x}, {y}) differs from the reference {distance} away from an input edge");
            }
        }

        // The reference is not trivial, and the differences are rare: fewer than one sample in 500 of the covered area.
        Assert.IsGreaterThan(100_000, covered);
        Assert.IsLessThan(covered / 500, differing);
    }

    [TestMethod]
    public void Union_IsIdempotentAndIndependentOfThePathOrder_In200SeededCases()
    {
        for (int index = 0; index < 200; index++)
        {
            CaseData data = MakeCase(1000 + index);
            Path union = PathGeometry.Union(data.Paths, data.Tolerance);
            string context = $"{data.Name} (tolerance {data.Tolerance})";

            Assert.AreEqual(union, PathGeometry.Union(data.Paths.Reverse().ToArray(), data.Tolerance), $"{context}: path order");
            Assert.AreEqual(union, PathGeometry.Union([union], data.Tolerance), $"{context}: union of the union");
        }
    }

    [TestMethod]
    public void Union_OfInputsOfEitherDirectionIsTheSame_In100SeededCases()
    {
        for (int index = 0; index < 100; index++)
        {
            CaseData data = MakeCase(2000 + index);
            if (data.Curved)
            {
                continue;
            }

            Path union = PathGeometry.Union(data.Paths, data.Tolerance);
            Path[] flipped = data.Paths.Select(Reversed).ToArray();

            Assert.AreEqual(union, PathGeometry.Union(flipped, data.Tolerance), $"{data.Name}: reversed contours");
        }
    }

    // ---- Seeded inputs --------------------------------------------------------------------------------------------------

    private static CaseData MakeCase(int index)
    {
        var random = new Random(0x50A1_0000 + index);
        float tolerance = s_tolerances[random.Next(s_tolerances.Length)];
        Path[] paths;
        string kind;
        switch (index % 5)
        {
            case 0:
                kind = "random polygons";
                paths = RandomPolygons(random, integer: false);
                break;
            case 1:
                kind = "integer polygons";
                paths = RandomPolygons(random, integer: true);
                break;
            case 2:
                kind = "rectangles";
                paths = RandomRectangles(random);
                break;
            case 3:
                kind = "curves";
                paths = RandomCurves(random);
                break;
            default:
                kind = "stroked polylines";
                paths = RandomStrokes(random);
                break;
        }

        bool curved = paths.Any(p => p.Verbs.ToArray().Any(v => v is PathVerb.QuadTo or PathVerb.CubicTo));
        return new CaseData($"case {index}: {kind}", paths, tolerance, curved);
    }

    private static Vector2 RandomPoint(Random random, float low, float high)
    {
        return new Vector2((float)(low + (random.NextDouble() * (high - low))), (float)(low + (random.NextDouble() * (high - low))));
    }

    // One to four paths of one to three self-intersecting polygons each, of either direction.
    private static Path[] RandomPolygons(Random random, bool integer)
    {
        var paths = new Path[random.Next(1, 5)];
        for (int p = 0; p < paths.Length; p++)
        {
            var builder = new PathBuilder();
            int subpaths = random.Next(1, 4);
            for (int s = 0; s < subpaths; s++)
            {
                int count = random.Next(3, 9);
                for (int i = 0; i < count; i++)
                {
                    Vector2 point = integer
                        ? new Vector2(random.Next(0, 17), random.Next(0, 17))
                        : RandomPoint(random, 0f, 20f);
                    if (i == 0)
                    {
                        builder.MoveTo(point);
                    }
                    else
                    {
                        builder.LineTo(point);
                    }
                }

                builder.Close();
            }

            paths[p] = builder.ToPath();
        }

        return paths;
    }

    // Two to six paths of an axis-aligned rectangle, sometimes with a second rectangle inside it, on integer coordinates: edges
    // are shared, touch and overlap on purpose.
    private static Path[] RandomRectangles(Random random)
    {
        var paths = new Path[random.Next(2, 7)];
        for (int p = 0; p < paths.Length; p++)
        {
            var builder = new PathBuilder();
            int x0 = random.Next(0, 14);
            int y0 = random.Next(0, 14);
            int x1 = x0 + random.Next(1, 17 - x0);
            int y1 = y0 + random.Next(1, 17 - y0);
            AddRectangle(builder, x0, y0, x1, y1, random.Next(2) == 0);
            if (x1 - x0 >= 3 && y1 - y0 >= 3 && random.Next(3) == 0)
            {
                AddRectangle(builder, x0 + 1, y0 + 1, x1 - 1, y1 - 1, random.Next(2) == 0);
            }

            paths[p] = builder.ToPath();
        }

        return paths;
    }

    private static void AddRectangle(PathBuilder builder, float x0, float y0, float x1, float y1, bool counterClockwise)
    {
        builder.MoveTo(new Vector2(x0, y0));
        if (counterClockwise)
        {
            builder.LineTo(new Vector2(x1, y0)).LineTo(new Vector2(x1, y1)).LineTo(new Vector2(x0, y1));
        }
        else
        {
            builder.LineTo(new Vector2(x0, y1)).LineTo(new Vector2(x1, y1)).LineTo(new Vector2(x1, y0));
        }

        builder.Close();
    }

    // One to three closed paths of two to four straight, quadratic or cubic segments.
    private static Path[] RandomCurves(Random random)
    {
        var paths = new Path[random.Next(1, 4)];
        for (int p = 0; p < paths.Length; p++)
        {
            var builder = new PathBuilder();
            builder.MoveTo(RandomPoint(random, 2f, 18f));
            int segments = random.Next(2, 5);
            for (int i = 0; i < segments; i++)
            {
                switch (random.Next(3))
                {
                    case 0:
                        builder.LineTo(RandomPoint(random, 2f, 18f));
                        break;
                    case 1:
                        builder.QuadTo(RandomPoint(random, 2f, 18f), RandomPoint(random, 2f, 18f));
                        break;
                    default:
                        builder.CubicTo(RandomPoint(random, 2f, 18f), RandomPoint(random, 2f, 18f), RandomPoint(random, 2f, 18f));
                        break;
                }
            }

            paths[p] = builder.Close().ToPath();
        }

        return paths;
    }

    // The compound line of FR-DLS-100: the outlines of the strokes of one to three random polylines.
    private static Path[] RandomStrokes(Random random)
    {
        var paths = new Path[random.Next(1, 4)];
        for (int p = 0; p < paths.Length; p++)
        {
            var builder = new PathBuilder();
            builder.MoveTo(RandomPoint(random, 3f, 17f));
            int segments = random.Next(1, 5);
            for (int i = 0; i < segments; i++)
            {
                builder.LineTo(RandomPoint(random, 3f, 17f));
            }

            var style = new StrokeStyle(
                (float)(0.25d + (random.NextDouble() * 2.5d)),
                random.Next(2) == 0 ? StrokeCap.Round : StrokeCap.Square,
                random.Next(2) == 0 ? StrokeJoin.Round : StrokeJoin.Bevel);
            paths[p] = Stroker.Stroke(builder.ToPath(), style, 1f / 64f);
        }

        return paths;
    }

    // The same polygons in reverse order of their points.
    private static Path Reversed(Path path)
    {
        var builder = new PathBuilder();
        foreach ((double X, double Y)[] polygon in SampledPolygons(path))
        {
            builder.MoveTo(new Vector2((float)polygon[^1].X, (float)polygon[^1].Y));
            for (int i = polygon.Length - 2; i >= 0; i--)
            {
                builder.LineTo(new Vector2((float)polygon[i].X, (float)polygon[i].Y));
            }

            builder.Close();
        }

        return builder.ToPath();
    }

    // ---- Reference rasterizer -------------------------------------------------------------------------------------------

    private static double SampleX(int column)
    {
        return Origin + ((column + 0.5d) / Scale) + OffsetX;
    }

    private static double SampleY(int row)
    {
        return Origin + ((row + 0.5d) / Scale) + OffsetY;
    }

    // Fills closed polygons with a scanline per row of samples: the crossings of every edge with the row are sorted by x and the
    // samples between them take the winding number (or, with evenOdd, its parity).
    private static bool[] Rasterize(IEnumerable<(double X, double Y)[]> polygons, bool evenOdd)
    {
        (double X, double Y)[][] all = polygons.ToArray();
        bool[] cells = new bool[Size * Size];
        var crossings = new List<(double X, int Direction)>();
        for (int row = 0; row < Size; row++)
        {
            double y = SampleY(row);
            crossings.Clear();
            foreach ((double X, double Y)[] polygon in all)
            {
                for (int i = 0; i < polygon.Length; i++)
                {
                    (double ax, double ay) = polygon[i];
                    (double bx, double by) = polygon[(i + 1) % polygon.Length];
                    if ((ay <= y) != (by <= y))
                    {
                        crossings.Add((ax + ((y - ay) * (bx - ax) / (by - ay)), by > ay ? 1 : -1));
                    }
                }
            }

            crossings.Sort(static (a, b) => a.X.CompareTo(b.X));
            int next = 0;
            int winding = 0;
            for (int column = 0; column < Size; column++)
            {
                double x = SampleX(column);
                while (next < crossings.Count && crossings[next].X < x)
                {
                    winding += crossings[next].Direction;
                    next++;
                }

                cells[(row * Size) + column] = evenOdd ? (next & 1) == 1 : winding != 0;
            }
        }

        return cells;
    }

    private static double Distance(IEnumerable<(double X, double Y)[]> polygons, double x, double y)
    {
        double best = double.PositiveInfinity;
        foreach ((double X, double Y)[] polygon in polygons)
        {
            for (int i = 0; i < polygon.Length; i++)
            {
                (double ax, double ay) = polygon[i];
                (double bx, double by) = polygon[(i + 1) % polygon.Length];
                double dx = bx - ax;
                double dy = by - ay;
                double lengthSquared = (dx * dx) + (dy * dy);
                double t = lengthSquared > 0 ? Math.Clamp((((x - ax) * dx) + ((y - ay) * dy)) / lengthSquared, 0d, 1d) : 0d;
                double fx = x - ax - (dx * t);
                double fy = y - ay - (dy * t);
                best = Math.Min(best, Math.Sqrt((fx * fx) + (fy * fy)));
            }
        }

        return best;
    }

    // The contours of a union result (straight segments only).
    private static (double X, double Y)[][] ContoursOf(Path path)
    {
        foreach (PathVerb verb in path.Verbs)
        {
            Assert.IsTrue(verb is PathVerb.MoveTo or PathVerb.LineTo or PathVerb.Close, $"Unexpected verb {verb} in a union.");
        }

        return SampledPolygons(path).ToArray();
    }

    // The polygons that a fill of the path draws: every subpath sampled densely along its true curves, closed implicitly.
    private static List<(double X, double Y)[]> SampledPolygons(Path path)
    {
        const int Samples = 128;
        var result = new List<(double X, double Y)[]>();
        var current = new List<(double X, double Y)>();
        Vector2[] points = path.Points.ToArray();
        int next = 0;
        foreach (PathVerb verb in path.Verbs)
        {
            (double X, double Y) last = current.Count > 0 ? current[^1] : default;
            switch (verb)
            {
                case PathVerb.MoveTo:
                    if (current.Count > 0)
                    {
                        result.Add(current.ToArray());
                    }

                    current.Clear();
                    current.Add((points[next].X, points[next].Y));
                    next++;
                    break;
                case PathVerb.LineTo:
                    current.Add((points[next].X, points[next].Y));
                    next++;
                    break;
                case PathVerb.QuadTo:
                    {
                        Vector2 c = points[next];
                        Vector2 e = points[next + 1];
                        next += 2;
                        for (int i = 1; i <= Samples; i++)
                        {
                            double t = i / (double)Samples;
                            double u = 1 - t;
                            current.Add((
                                (u * u * last.X) + (2 * u * t * c.X) + (t * t * e.X),
                                (u * u * last.Y) + (2 * u * t * c.Y) + (t * t * e.Y)));
                        }

                        break;
                    }

                case PathVerb.CubicTo:
                    {
                        Vector2 c1 = points[next];
                        Vector2 c2 = points[next + 1];
                        Vector2 e = points[next + 2];
                        next += 3;
                        for (int i = 1; i <= Samples; i++)
                        {
                            double t = i / (double)Samples;
                            double u = 1 - t;
                            current.Add((
                                (u * u * u * last.X) + (3 * u * u * t * c1.X) + (3 * u * t * t * c2.X) + (t * t * t * e.X),
                                (u * u * u * last.Y) + (3 * u * u * t * c1.Y) + (3 * u * t * t * c2.Y) + (t * t * t * e.Y)));
                        }

                        break;
                    }

                default:
                    break;
            }
        }

        if (current.Count > 0)
        {
            result.Add(current.ToArray());
        }

        return result;
    }
}
