// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Numerics;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Graphics.Paints;

/// <summary>Argument checks and invariant formatting shared by the paint classes and <see cref="GradientStops"/>.</summary>
internal static class PaintChecks
{
    internal static void RequireFinite(float value, string paramName)
    {
        if (!float.IsFinite(value))
        {
            throw new ArgumentOutOfRangeException(paramName, value, "The value must be a finite number.");
        }
    }

    internal static void RequireNonNegative(float value, string paramName)
    {
        if (!float.IsFinite(value) || value < 0f)
        {
            throw new ArgumentOutOfRangeException(paramName, value, "The value must be a finite number that is not negative.");
        }
    }

    internal static void RequirePositive(float value, string paramName)
    {
        if (!float.IsFinite(value) || value <= 0f)
        {
            throw new ArgumentOutOfRangeException(paramName, value, "The value must be a finite number greater than zero.");
        }
    }

    internal static void RequireFinite(PointF point, string paramName)
    {
        if (!point.IsFinite)
        {
            throw new ArgumentOutOfRangeException(paramName, point, "The point must have finite coordinates.");
        }
    }

    internal static void RequireFinite(ColorF color, string paramName)
    {
        if (!(float.IsFinite(color.R) && float.IsFinite(color.G) && float.IsFinite(color.B) && float.IsFinite(color.A)))
        {
            throw new ArgumentOutOfRangeException(paramName, Format(color), "The color must have finite components.");
        }
    }

    // A rectangle needs finite fields and a size that is not negative; a tile also needs a size greater than zero.
    internal static void RequireRectangle(RectangleF rectangle, string paramName, bool positiveSize)
    {
        if (!rectangle.IsFinite)
        {
            throw new ArgumentOutOfRangeException(paramName, rectangle, "The rectangle must have finite coordinates and size.");
        }

        bool sizeValid = positiveSize ? rectangle.Width > 0f && rectangle.Height > 0f : rectangle.Width >= 0f && rectangle.Height >= 0f;
        if (!sizeValid)
        {
            throw new ArgumentOutOfRangeException(
                paramName,
                rectangle,
                positiveSize ? "The width and height of the rectangle must be greater than zero." : "The width and height of the rectangle must not be negative.");
        }
    }

    // The transform is optional: null means the identity. A singular transform is accepted on purpose, because the display-list
    // builder drops the command that uses it and reports PS0304 (FR-DLS-037); NaN and infinite entries are not.
    internal static Matrix3x2 ResolveTransform(Matrix3x2? transform, string paramName)
    {
        if (transform is not { } matrix)
        {
            return Matrix3x2.Identity;
        }

        if (!(float.IsFinite(matrix.M11) && float.IsFinite(matrix.M12) && float.IsFinite(matrix.M21)
            && float.IsFinite(matrix.M22) && float.IsFinite(matrix.M31) && float.IsFinite(matrix.M32)))
        {
            throw new ArgumentOutOfRangeException(paramName, "The transform must have finite entries.");
        }

        return matrix;
    }

    internal static void RequireResourceIndex(int index, string paramName)
    {
        if (index < 0)
        {
            throw new ArgumentOutOfRangeException(paramName, index, "A resource ID must not have a negative index.");
        }
    }

    internal static void RequireDefined(ExtendMode value, string paramName)
    {
        if ((uint)value > (uint)ExtendMode.Reflect)
        {
            throw UndefinedValue(paramName, (int)value);
        }
    }

    internal static void RequireDefined(GradientSpace value, string paramName)
    {
        if ((uint)value > (uint)GradientSpace.LinearSrgb)
        {
            throw UndefinedValue(paramName, (int)value);
        }
    }

    internal static void RequireDefined(AlphaInterpolation value, string paramName)
    {
        if ((uint)value > (uint)AlphaInterpolation.Straight)
        {
            throw UndefinedValue(paramName, (int)value);
        }
    }

    internal static void RequireDefined(ImageTileMode value, string paramName)
    {
        if ((uint)value > (uint)ImageTileMode.FlipXY)
        {
            throw UndefinedValue(paramName, (int)value);
        }
    }

    internal static void RequireDefined(ImageAlignment value, string paramName)
    {
        if ((uint)value > (uint)ImageAlignment.BottomRight)
        {
            throw UndefinedValue(paramName, (int)value);
        }
    }

    internal static string Format(ColorF color)
    {
        return string.Create(CultureInfo.InvariantCulture, $"({color.R}, {color.G}, {color.B}, {color.A})");
    }

    internal static string Format(Matrix3x2 matrix)
    {
        return string.Create(CultureInfo.InvariantCulture, $"[{matrix.M11}, {matrix.M12}, {matrix.M21}, {matrix.M22}, {matrix.M31}, {matrix.M32}]");
    }

    internal static string Format(RectangleF rectangle)
    {
        return string.Create(CultureInfo.InvariantCulture, $"({rectangle.X}, {rectangle.Y}, {rectangle.Width}, {rectangle.Height})");
    }

    // The text of the transform for ToString: empty for the identity, so that the common case stays short.
    internal static string FormatTransform(Matrix3x2 transform)
    {
        return transform.IsIdentity ? string.Empty : ", transform " + Format(transform);
    }

    private static ArgumentOutOfRangeException UndefinedValue(string paramName, int value)
    {
        return new ArgumentOutOfRangeException(paramName, value, "The value is not defined by the enumeration.");
    }
}
