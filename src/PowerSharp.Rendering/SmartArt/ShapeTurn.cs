// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.SmartArt;

/// <summary>Places the box of a turned shape.</summary>
internal static class ShapeTurn
{
    /// <summary>
    /// Gets the size of a shape that is turned by <c>dgm:shape/@rot</c> and stays in its box: the largest rectangle by area whose corners are in the box, as
    /// PowerPoint 16.0 build 20625 has it. A quarter turn exchanges width and height.
    /// </summary>
    /// <param name="width">The width of the box.</param>
    /// <param name="height">The height of the box.</param>
    /// <param name="degrees">The rotation.</param>
    internal static (double Width, double Height) Fit(double width, double height, double degrees)
    {
        if (!double.IsFinite(degrees) || width <= 0 || height <= 0)
        {
            return (width, height);
        }

        (double sine, double cosine) = DeterministicMath.SinCosDegrees(degrees);
        (sine, cosine) = (Math.Abs(sine), Math.Abs(cosine));
        if (sine < 1e-9)
        {
            return (width, height);
        }

        if (cosine < 1e-9)
        {
            return (height, width);
        }

        double determinant = (cosine * cosine) - (sine * sine);
        if (Math.Min(width, height) <= 2 * sine * cosine * Math.Max(width, height) || Math.Abs(determinant) < 1e-9)
        {
            // Only the shorter side of the box limits the shape.
            double half = Math.Min(width, height) / 2;
            return width >= height ? (half / sine, half / cosine) : (half / cosine, half / sine);
        }

        return (((width * cosine) - (height * sine)) / determinant, ((height * cosine) - (width * sine)) / determinant);
    }
}
