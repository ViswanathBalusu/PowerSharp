// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Shapes;

/// <summary>
/// Where one end of a connector that <see cref="ShapeCollection.AddConnector"/> adds is: at a point, or glued to a connection site of a shape (spec 09 section 3.4, FR-SHP-183). The default
/// value is the point (0, 0).
/// </summary>
/// <remarks>One end of a connector: a connection site of a shape, written as <c>a:stCxn</c> or <c>a:endCxn</c> (ECMA-376 Part 1, DrawingML), or a free point of <c>a:xfrm</c>.</remarks>
public readonly record struct ConnectorEndpoint
{
    private ConnectorEndpoint(Point2D point, Shape? shape, int siteIndex)
    {
        Point = point;
        Shape = shape;
        SiteIndex = siteIndex;
    }

    /// <summary>Gets the shape the end is glued to, or <see langword="null"/> for a free end.</summary>
    public Shape? Shape { get; }

    /// <summary>Gets the zero-based index of the connection site of <see cref="Shape"/>.</summary>
    public int SiteIndex { get; }

    /// <summary>Gets the point of a free end, in the coordinates of the parent of the connector.</summary>
    public Point2D Point { get; }

    /// <summary>Gives a free end.</summary>
    /// <param name="point">The point, in the coordinates of the parent of the connector.</param>
    /// <returns>The end.</returns>
    public static ConnectorEndpoint At(Point2D point)
    {
        return new ConnectorEndpoint(point, null, 0);
    }

    /// <summary>Gives an end glued to a connection site.</summary>
    /// <param name="shape">The shape, of the same page as the connector.</param>
    /// <param name="siteIndex">The zero-based index of the site.</param>
    /// <returns>The end.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="shape"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="siteIndex"/> is negative.</exception>
    public static ConnectorEndpoint To(Shape shape, int siteIndex)
    {
        ArgumentNullException.ThrowIfNull(shape);
        ArgumentOutOfRangeException.ThrowIfNegative(siteIndex);
        return new ConnectorEndpoint(default, shape, siteIndex);
    }
}
