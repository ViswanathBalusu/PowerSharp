// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;

namespace PowerSharp.Pictures;

/// <summary>
/// A point of an image that cropping keeps in view, as fractions of the image width and height from its top-left corner
/// (spec 14 section 3.3 and section 6.4.1): (0, 0) is the top-left corner, (1, 1) the bottom-right corner and
/// <see cref="Center"/> (0.5, 0.5) the centre. The default value is the top-left corner.
/// </summary>
public readonly record struct FocalPoint
{
    private readonly double _x;
    private readonly double _y;

    /// <summary>Initializes a focal point.</summary>
    /// <param name="x">The horizontal position as a fraction of the image width, from 0 to 1.</param>
    /// <param name="y">The vertical position as a fraction of the image height, from 0 to 1.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="x"/> or <paramref name="y"/> is NaN or outside 0 to 1.</exception>
    public FocalPoint(double x, double y)
    {
        _x = Check(x, nameof(x));
        _y = Check(y, nameof(y));
    }

    /// <summary>Gets the centre of the image, (0.5, 0.5).</summary>
    public static FocalPoint Center { get; } = new(0.5, 0.5);

    /// <summary>Gets the horizontal position as a fraction of the image width, from 0 (left edge) to 1 (right edge).</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value assigned in an object initializer or <see langword="with"/> expression is NaN or outside 0 to 1.</exception>
    public double X
    {
        get => _x;
        init => _x = Check(value, nameof(value));
    }

    /// <summary>Gets the vertical position as a fraction of the image height, from 0 (top edge) to 1 (bottom edge).</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value assigned in an object initializer or <see langword="with"/> expression is NaN or outside 0 to 1.</exception>
    public double Y
    {
        get => _y;
        init => _y = Check(value, nameof(value));
    }

    /// <summary>Deconstructs the point into its two fractions.</summary>
    /// <param name="x">The horizontal position.</param>
    /// <param name="y">The vertical position.</param>
    public void Deconstruct(out double x, out double y)
    {
        x = _x;
        y = _y;
    }

    /// <summary>Formats the point as <c>FocalPoint { X = 0.5, Y = 0.5 }</c> with the invariant culture.</summary>
    /// <returns>The text form.</returns>
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"FocalPoint {{ X = {_x}, Y = {_y} }}");
    }

    private static double Check(double value, string paramName)
    {
        if (!(value >= 0.0 && value <= 1.0))
        {
            throw new ArgumentOutOfRangeException(paramName, value, "A focal point coordinate is a fraction of the image from 0 to 1.");
        }

        return value;
    }
}
