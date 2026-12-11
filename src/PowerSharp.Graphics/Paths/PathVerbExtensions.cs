// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Graphics.Paths;

/// <summary>Queries on <see cref="PathVerb"/> values.</summary>
public static class PathVerbExtensions
{
    /// <summary>Gets the number of points a verb consumes from the path's point array.</summary>
    /// <param name="verb">The verb.</param>
    /// <returns>1 for <see cref="PathVerb.MoveTo"/> and <see cref="PathVerb.LineTo"/>, 2 for <see cref="PathVerb.QuadTo"/>,
    /// 3 for <see cref="PathVerb.CubicTo"/> and 0 for <see cref="PathVerb.Close"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="verb"/> is not a defined verb.</exception>
    public static int PointCount(this PathVerb verb)
    {
        return verb switch
        {
            PathVerb.MoveTo or PathVerb.LineTo => 1,
            PathVerb.QuadTo => 2,
            PathVerb.CubicTo => 3,
            PathVerb.Close => 0,
            _ => throw new ArgumentOutOfRangeException(nameof(verb), verb, "The value is not a defined path verb."),
        };
    }
}
