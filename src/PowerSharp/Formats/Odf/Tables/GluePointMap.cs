// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Formats.Odf.Tables;

/// <summary>Maps the glue points of ODF to connection sites (spec 23 table 5.3, FR-ODP-130).</summary>
/// <remarks>
/// Every shape of ODF has the points 0 top, 1 right, 2 bottom and 3 left at the centers of its edges. The sites of a rectangle run the other way around: 0 top,
/// 1 left, 2 bottom, 3 right. For any other geometry the site nearest to the center of the edge is taken.
/// </remarks>
internal static class GluePointMap
{
    /// <summary>The number of default glue points.</summary>
    public const int DefaultCount = 4;

    private static readonly int[] s_rectangleSites = [0, 3, 2, 1];
    private static readonly (double X, double Y)[] s_edges = [(0.5, 0), (1, 0.5), (0.5, 1), (0, 0.5)];

    /// <summary>Gets the sites of geometry made from an ODF element: those of a rectangle, which the default glue points need.</summary>
    public static IReadOnlyList<ConnectionSite> DefaultSites { get; } =
    [
        Site("hc", "t", 16_200_000),
        Site("l", "vc", 10_800_000),
        Site("hc", "b", 5_400_000),
        Site("r", "vc", 0),
    ];

    /// <summary>Gets the site of a rectangle for a default glue point.</summary>
    /// <param name="gluePoint">The glue point, 0 to 3.</param>
    /// <returns>The site.</returns>
    public static int ToRectangleSite(int gluePoint)
    {
        return s_rectangleSites[gluePoint];
    }

    /// <summary>Gets the default glue point for a site of a rectangle.</summary>
    /// <param name="site">The site, 0 to 3.</param>
    /// <returns>The glue point.</returns>
    public static int FromRectangleSite(int site)
    {
        // The map is its own inverse.
        return s_rectangleSites[site];
    }

    /// <summary>Finds the site for a default glue point.</summary>
    /// <param name="gluePoint">The glue point, 0 to 3.</param>
    /// <param name="geometry">The geometry of the shape.</param>
    /// <param name="width">The width of the shape.</param>
    /// <param name="height">The height of the shape.</param>
    /// <returns>The site, or <see langword="null"/> when the geometry has none.</returns>
    public static int? FindSite(int gluePoint, ShapeGeometry geometry, Length width, Length height)
    {
        (double x, double y) = s_edges[gluePoint];
        return FindNearest(geometry, width, height, x, y);
    }

    /// <summary>Finds the site nearest to a place in the box of a shape.</summary>
    /// <param name="geometry">The geometry of the shape.</param>
    /// <param name="width">The width of the shape.</param>
    /// <param name="height">The height of the shape.</param>
    /// <param name="x">The place across, as a fraction of the width.</param>
    /// <param name="y">The place down, as a fraction of the height.</param>
    /// <returns>The first of the nearest sites, or <see langword="null"/> when the geometry has none.</returns>
    public static int? FindNearest(ShapeGeometry geometry, Length width, Length height, double x, double y)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        double targetX = x * width.Emu;
        double targetY = y * height.Emu;
        int? best = null;
        double least = double.PositiveInfinity;
        IReadOnlyList<EvaluatedConnectionSite> sites = GeometryEvaluator.Evaluate(geometry, width, height).ConnectionSites;
        for (int i = 0; i < sites.Count; i++)
        {
            double dx = sites[i].X - targetX;
            double dy = sites[i].Y - targetY;
            double distance = (dx * dx) + (dy * dy);

            // Places are whole EMU after rounding, so a site must be nearer by more than that.
            if (distance < least - 1)
            {
                least = distance;
                best = i;
            }
        }

        return best;
    }

    private static ConnectionSite Site(string x, string y, long angle)
    {
        return new ConnectionSite(GeometryValue.Of(angle), new GeometryPoint(GeometryValue.Guide(x), GeometryValue.Guide(y)));
    }
}
