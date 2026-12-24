// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Charts;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Charts;

/// <summary>A place on the earth in degrees.</summary>
/// <param name="Longitude">The degrees east; a line that crosses the antimeridian goes on beyond 180.</param>
/// <param name="Latitude">The degrees north, from -90 to 90.</param>
internal readonly record struct MapPoint(double Longitude, double Latitude);

/// <summary>
/// The projections of region maps (T17.21.05, spec 17 section 6.11.7) on a sphere with the radius 1: Mercator, Miller (1942), Robinson (1974) and the equal-area conic of Albers. X grows to the
/// east and Y to the north. The formulas are those of J. P. Snyder, "Map Projections: A Working Manual", U.S. Geological Survey Professional Paper 1395 (1987), a work in the public domain.
/// </summary>
internal sealed class MapProjection
{
    // Mercator has no place for the poles; here its world is a square.
    private const double MercatorLimit = 85.051128779806604;
    private const double Radians = Math.PI / 180;

    // Robinson's table: the length of each parallel and its distance from the equator, every 5 degrees.
    private static readonly double[] s_length = [1, 0.9986, 0.9954, 0.99, 0.9822, 0.973, 0.96, 0.9427, 0.9216, 0.8962, 0.8679, 0.835, 0.7986, 0.7597, 0.7186, 0.6732, 0.6213, 0.5722, 0.5322];
    private static readonly double[] s_distance = [0, 0.062, 0.124, 0.186, 0.248, 0.31, 0.372, 0.434, 0.4958, 0.5571, 0.6176, 0.6769, 0.7346, 0.7903, 0.8435, 0.8936, 0.9394, 0.9761, 1];

    private readonly RegionMapProjection _kind;
    private readonly double _middle;
    private readonly double _cone;
    private readonly double _constant;
    private readonly double _cosine;

    /// <summary>Makes a projection for a part of the earth.</summary>
    /// <param name="kind">The kind; the automatic one is Mercator.</param>
    /// <param name="west">The longitude of the left edge of the part.</param>
    /// <param name="south">The latitude of its lower edge.</param>
    /// <param name="east">The longitude of its right edge.</param>
    /// <param name="north">The latitude of its upper edge.</param>
    internal MapProjection(RegionMapProjection kind, double west, double south, double east, double north)
    {
        _kind = kind;
        _middle = (west + east) / 2;

        // The usual choice: the parallels with the true length are a sixth of the height away from the edges.
        double first = (south + ((north - south) / 6)) * Radians;
        double second = (north - ((north - south) / 6)) * Radians;
        _cone = (DeterministicMath.Sin(first) + DeterministicMath.Sin(second)) / 2;
        _cosine = DeterministicMath.Cos(first);
        _constant = (_cosine * _cosine) + (2 * _cone * DeterministicMath.Sin(first));
    }

    /// <summary>Gets the place of a point on the plane.</summary>
    internal (double X, double Y) Project(MapPoint point)
    {
        double longitude = (point.Longitude - _middle) * Radians;
        double latitude = Math.Clamp(point.Latitude, -90, 90);
        switch (_kind)
        {
            case RegionMapProjection.Miller:
                return (longitude, 1.25 * GetMercator(0.8 * latitude * Radians));
            case RegionMapProjection.Robinson:
                double step = Math.Abs(latitude) / 5;
                int row = Math.Min((int)step, s_length.Length - 2);
                double rest = step - row;
                double length = s_length[row] + (rest * (s_length[row + 1] - s_length[row]));
                double distance = s_distance[row] + (rest * (s_distance[row + 1] - s_distance[row]));
                return (0.8487 * length * longitude, 1.3523 * Math.CopySign(distance, latitude));
            case RegionMapProjection.Albers:
                double sine = DeterministicMath.Sin(latitude * Radians);

                // Parallels at the same distance from the equator make the cone a cylinder.
                if (Math.Abs(_cone) < 1e-6)
                {
                    return (longitude * _cosine, sine / Math.Max(_cosine, 1e-6));
                }

                double radius = Math.Sqrt(Math.Max(0, _constant - (2 * _cone * sine))) / _cone;
                (double sin, double cos) = DeterministicMath.SinCos(_cone * longitude);
                return (radius * sin, (Math.Sqrt(Math.Max(0, _constant)) / _cone) - (radius * cos));
            default:
                return (longitude, GetMercator(Math.Clamp(latitude, -MercatorLimit, MercatorLimit) * Radians));
        }
    }

    private static double GetMercator(double latitude)
    {
        return DeterministicMath.Log(DeterministicMath.Tan((Math.PI / 4) + (latitude / 2)));
    }
}
