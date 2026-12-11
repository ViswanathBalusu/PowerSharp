// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Graphics.Paths;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Graphics.Tests.Paths;

/// <summary>
/// Reference tools for the geometry tests: dense sampling of the true curves in double precision, random paths and random
/// affine matrices. Nothing here uses the code under test other than <see cref="PathBuilder"/> to assemble random paths.
/// </summary>
internal static class PathSampling
{
    /// <summary>Returns every point of the path sampled <paramref name="samplesPerSegment"/> + 1 times per segment, in double precision.</summary>
    public static IEnumerable<(double X, double Y)> Samples(Path path, int samplesPerSegment)
    {
        Vector2[] points = path.Points.ToArray();
        PathVerb[] verbs = path.Verbs.ToArray();
        int next = 0;
        (double X, double Y) current = default;
        (double X, double Y) start = default;
        foreach (PathVerb verb in verbs)
        {
            switch (verb)
            {
                case PathVerb.MoveTo:
                    current = (points[next].X, points[next].Y);
                    start = current;
                    next++;
                    yield return current;
                    break;
                case PathVerb.LineTo:
                    {
                        (double X, double Y) end = (points[next].X, points[next].Y);
                        next++;
                        for (int i = 1; i <= samplesPerSegment; i++)
                        {
                            double t = i / (double)samplesPerSegment;
                            yield return (current.X + ((end.X - current.X) * t), current.Y + ((end.Y - current.Y) * t));
                        }

                        current = end;
                        break;
                    }

                case PathVerb.QuadTo:
                    {
                        var c = (X: (double)points[next].X, Y: (double)points[next].Y);
                        var end = (X: (double)points[next + 1].X, Y: (double)points[next + 1].Y);
                        next += 2;
                        for (int i = 1; i <= samplesPerSegment; i++)
                        {
                            double t = i / (double)samplesPerSegment;
                            double u = 1 - t;
                            yield return (
                                (u * u * current.X) + (2 * u * t * c.X) + (t * t * end.X),
                                (u * u * current.Y) + (2 * u * t * c.Y) + (t * t * end.Y));
                        }

                        current = end;
                        break;
                    }

                case PathVerb.CubicTo:
                    {
                        var c1 = (X: (double)points[next].X, Y: (double)points[next].Y);
                        var c2 = (X: (double)points[next + 1].X, Y: (double)points[next + 1].Y);
                        var end = (X: (double)points[next + 2].X, Y: (double)points[next + 2].Y);
                        next += 3;
                        for (int i = 1; i <= samplesPerSegment; i++)
                        {
                            double t = i / (double)samplesPerSegment;
                            double u = 1 - t;
                            yield return (
                                (u * u * u * current.X) + (3 * u * u * t * c1.X) + (3 * u * t * t * c2.X) + (t * t * t * end.X),
                                (u * u * u * current.Y) + (3 * u * u * t * c1.Y) + (3 * u * t * t * c2.Y) + (t * t * t * end.Y));
                        }

                        current = end;
                        break;
                    }

                default:
                    current = start;
                    yield return current;
                    break;
            }
        }
    }

    /// <summary>Returns the extent (min x, min y, max x, max y) of the sampled path.</summary>
    public static (double MinX, double MinY, double MaxX, double MaxY) Extent(IEnumerable<(double X, double Y)> samples)
    {
        double minX = double.PositiveInfinity;
        double minY = double.PositiveInfinity;
        double maxX = double.NegativeInfinity;
        double maxY = double.NegativeInfinity;
        foreach ((double x, double y) in samples)
        {
            minX = Math.Min(minX, x);
            minY = Math.Min(minY, y);
            maxX = Math.Max(maxX, x);
            maxY = Math.Max(maxY, y);
        }

        return (minX, minY, maxX, maxY);
    }

    /// <summary>Builds a random path of lines, quadratic and cubic curves, closed and open subpaths, with coordinates in ±<paramref name="range"/>.</summary>
    public static Path RandomPath(Random random, double range)
    {
        var builder = new PathBuilder();
        int subpaths = random.Next(1, 4);
        for (int s = 0; s < subpaths; s++)
        {
            builder.MoveTo(RandomPoint(random, range));
            int segments = random.Next(1, 6);
            for (int i = 0; i < segments; i++)
            {
                switch (random.Next(3))
                {
                    case 0:
                        builder.LineTo(RandomPoint(random, range));
                        break;
                    case 1:
                        builder.QuadTo(RandomPoint(random, range), RandomPoint(random, range));
                        break;
                    default:
                        builder.CubicTo(RandomPoint(random, range), RandomPoint(random, range), RandomPoint(random, range));
                        break;
                }
            }

            if (random.Next(2) == 0)
            {
                builder.Close();
            }
        }

        return builder.ToPath();
    }

    /// <summary>Returns a random affine matrix mixing scale, skew, rotation and translation; singular matrices do not occur.</summary>
    public static Matrix3x2 RandomMatrix(Random random)
    {
        float sx = (float)(0.2 + (random.NextDouble() * 2.8)) * (random.Next(4) == 0 ? -1f : 1f);
        float sy = (float)(0.2 + (random.NextDouble() * 2.8));
        float skew = (float)((random.NextDouble() * 1.6) - 0.8);
        float angle = (float)((random.NextDouble() * 2 * Math.PI) - Math.PI);
        float tx = (float)((random.NextDouble() * 100) - 50);
        float ty = (float)((random.NextDouble() * 100) - 50);
        return Matrix3x2.CreateScale(sx, sy) * Matrix3x2.CreateSkew(skew, 0f) * Matrix3x2.CreateRotation(angle) * Matrix3x2.CreateTranslation(tx, ty);
    }

    private static Vector2 RandomPoint(Random random, double range)
    {
        return new Vector2((float)(((random.NextDouble() * 2) - 1) * range), (float)(((random.NextDouble() * 2) - 1) * range));
    }
}
