// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Numerics;
using System.Threading;
using PowerSharp.Charts;
using PowerSharp.Graphics.Paths;

namespace PowerSharp.Rendering.Charts;

/// <summary>A region with an outline.</summary>
/// <param name="Region">The outline.</param>
/// <param name="Point">The point of the data, or -1 for a region without one.</param>
/// <param name="Style">Its fill and line.</param>
/// <param name="Name">Its name as a label, or <see langword="null"/> when it has none.</param>
internal sealed record MapRegionInput(MapRegion Region, int Point, ChartElementStyle Style, ChartTextInput? Name);

/// <summary>What the group of a region map with known outlines draws.</summary>
/// <param name="Regions">The regions, those without data first.</param>
/// <param name="Projection">The projection.</param>
/// <param name="ShowsOnlyData">Whether the map shows the part of the world with data, and not all regions of the file.</param>
/// <param name="ShowsAllNames">Whether a name is drawn that does not fit into its region.</param>
internal sealed record RegionMapOptions(ImmutableArray<MapRegionInput> Regions, RegionMapProjection Projection, bool ShowsOnlyData, bool ShowsAllNames);

/// <summary>A region at its place.</summary>
/// <param name="Input">The region.</param>
/// <param name="Path">All lines around it; what an even number of them surrounds is not part of it.</param>
/// <param name="Outline">The line around its largest part.</param>
/// <param name="Middle">A place inside of the largest part.</param>
internal sealed record PlottedRegion(MapRegionInput Input, Path Path, Vector2[] Outline, ChartPlace Middle);

/// <summary>The outlines of a region map in the plot area (T17.21.05, spec 17 section 6.11.7).</summary>
/// <param name="Regions">The regions in the order in which they are drawn.</param>
/// <param name="Names">The names that are drawn.</param>
internal sealed record PlottedRegionMap(ImmutableArray<PlottedRegion> Regions, ImmutableArray<ChartPlacedText> Names);

/// <summary>Projects the regions of a map and fits them into the plot area.</summary>
internal static class RegionMapGeometry
{
    /// <summary>Lays out the regions.</summary>
    /// <param name="options">The regions.</param>
    /// <param name="plot">The plot area.</param>
    /// <param name="ct">Cancels the work between two regions.</param>
    internal static ImmutableArray<PlottedRegion> LayOut(RegionMapOptions options, ChartRect plot, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        MapRegionInput[] framed = [.. options.Regions.Where(region => !options.ShowsOnlyData || region.Point >= 0)];
        if (framed.Length == 0 || plot.IsEmpty)
        {
            return [];
        }

        (double west, double south, double east, double north) = GetBounds(framed.SelectMany(static region => region.Region.Rings).SelectMany(static ring => ring).Select(static point => (point.Longitude, point.Latitude)));
        var projection = new MapProjection(options.Projection, west, south, east, north);
        (double left, double bottom, double right, double top) = GetBounds(framed.SelectMany(static region => region.Region.Rings).SelectMany(static ring => ring).Select(projection.Project));

        // The same scale in both directions; the map is in the middle.
        double scale = Math.Min(plot.Width / (right - left), plot.Height / (top - bottom));
        if (!double.IsFinite(scale))
        {
            return [];
        }

        ImmutableArray<PlottedRegion>.Builder regions = ImmutableArray.CreateBuilder<PlottedRegion>(options.Regions.Length);
        foreach (MapRegionInput input in options.Regions)
        {
            ct.ThrowIfCancellationRequested();
            var path = new PathBuilder();
            Vector2[] largest = [];
            double most = -1;
            foreach (MapPoint[] ring in input.Region.Rings)
            {
                Vector2[] points = [.. ring.Select(ToPlot)];
                _ = path.MoveTo(points[0]);
                for (int i = 1; i < points.Length; i++)
                {
                    _ = path.LineTo(points[i]);
                }

                _ = path.Close();
                double area = Math.Abs(GetArea(points).Area);
                if (area > most)
                {
                    (largest, most) = (points, area);
                }
            }

            regions.Add(new PlottedRegion(input, path.ToPath(), largest, GetMiddle(largest)));
        }

        return regions.MoveToImmutable();

        Vector2 ToPlot(MapPoint point)
        {
            (double x, double y) = projection.Project(point);
            return new Vector2((float)(plot.CenterX + ((x - ((left + right) / 2)) * scale)), (float)(plot.CenterY - ((y - ((bottom + top) / 2)) * scale)));
        }
    }

    /// <summary>Tells whether a box is inside of a line around an area and no part of the line is in the box.</summary>
    internal static bool Contains(Vector2[] outline, ChartRect box)
    {
        ArgumentNullException.ThrowIfNull(outline);
        return outline.Length > 2
            && GetCrossings(outline, box.CenterY).Count(x => x < box.CenterX) % 2 == 1
            && !Enumerable.Range(0, outline.Length).Any(i => Touches(outline[i], outline[(i + 1) % outline.Length], box));
    }

    /// <summary>Gets the center of an area, or the middle of its widest part at that height when the center is outside.</summary>
    internal static ChartPlace GetMiddle(Vector2[] outline)
    {
        ArgumentNullException.ThrowIfNull(outline);
        if (outline.Length == 0)
        {
            return default;
        }

        (double area, double x, double y) = GetArea(outline);
        if (!(Math.Abs(area) > 1e-9))
        {
            return new ChartPlace(outline[0].X, outline[0].Y);
        }

        double[] crossings = [.. GetCrossings(outline, y).Order()];
        if (crossings.Count(crossing => crossing < x) % 2 == 1 || crossings.Length < 2)
        {
            return new ChartPlace(x, y);
        }

        int widest = Enumerable.Range(0, crossings.Length / 2).MaxBy(i => crossings[(2 * i) + 1] - crossings[2 * i]);
        return new ChartPlace((crossings[2 * widest] + crossings[(2 * widest) + 1]) / 2, y);
    }

    private static (double Left, double Low, double Right, double High) GetBounds(IEnumerable<(double X, double Y)> points)
    {
        (double left, double low, double right, double high) = (double.PositiveInfinity, double.PositiveInfinity, double.NegativeInfinity, double.NegativeInfinity);
        foreach ((double x, double y) in points)
        {
            (left, low, right, high) = (Math.Min(left, x), Math.Min(low, y), Math.Max(right, x), Math.Max(high, y));
        }

        return (left, low, right, high);
    }

    // The area is negative for a line that turns to the left; X and Y are its center. The first point is the origin, which keeps the products small.
    private static (double Area, double X, double Y) GetArea(Vector2[] points)
    {
        (double area, double x, double y) = (0, 0, 0);
        Vector2 origin = points[0];
        for (int i = 1; i + 1 < points.Length; i++)
        {
            (Vector2 a, Vector2 b) = (points[i] - origin, points[i + 1] - origin);
            double cross = ((double)a.X * b.Y) - ((double)a.Y * b.X);
            area += cross;
            x += cross * (a.X + b.X) / 3;
            y += cross * (a.Y + b.Y) / 3;
        }

        return area == 0 ? (0, origin.X, origin.Y) : (area / 2, origin.X + (x / area), origin.Y + (y / area));
    }

    private static IEnumerable<double> GetCrossings(Vector2[] outline, double y)
    {
        for (int i = 0; i < outline.Length; i++)
        {
            (Vector2 a, Vector2 b) = (outline[i], outline[(i + 1) % outline.Length]);
            if (a.Y > y != b.Y > y)
            {
                yield return a.X + ((y - a.Y) / ((double)b.Y - a.Y) * ((double)b.X - a.X));
            }
        }
    }

    // Cuts the line at the edges of the box (Liang and Barsky); something is left when it goes through.
    private static bool Touches(Vector2 from, Vector2 to, ChartRect box)
    {
        (double start, double end) = (0, 1);
        (double x, double y) = ((double)to.X - from.X, (double)to.Y - from.Y);
        return Cut(-x, from.X - box.X) && Cut(x, box.Right - from.X) && Cut(-y, from.Y - box.Y) && Cut(y, box.Bottom - from.Y) && start < end;

        bool Cut(double step, double room)
        {
            if (step == 0)
            {
                return room > 0;
            }

            (start, end) = step < 0 ? (Math.Max(start, room / step), end) : (start, Math.Min(end, room / step));
            return true;
        }
    }
}
