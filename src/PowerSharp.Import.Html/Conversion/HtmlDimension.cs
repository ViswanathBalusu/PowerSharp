// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;

namespace PowerSharp.Import.Html;

/// <summary>Reads the numbers in the attributes of images and tables by the rules of WHATWG HTML section 2.3.4.</summary>
internal static class HtmlDimension
{
    private const double PointsPerPixel = 0.75;
    private const double MaxPixels = 1_000_000;

    /// <summary>Reads a dimension: a number of pixels or, with a percent sign, a percentage. Whatever follows is ignored.</summary>
    /// <param name="text">The value of the attribute.</param>
    /// <param name="size">The size, in points or as a ratio.</param>
    /// <returns><see langword="true"/> when the value starts with a positive number.</returns>
    internal static bool TryParse(string text, out CssSize size)
    {
        size = default;
        ReadOnlySpan<char> rest = text.AsSpan().TrimStart(" \t\n\f\r");
        int length = CountDigits(rest);
        if (length == 0)
        {
            return false;
        }

        if (length < rest.Length && rest[length] == '.')
        {
            length += 1 + CountDigits(rest[(length + 1)..]);
        }

        if (!double.TryParse(rest[..length], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double value) || value <= 0)
        {
            return false;
        }

        value = Math.Min(value, MaxPixels);
        size = length < rest.Length && rest[length] == '%' ? new CssSize(CssSizeKind.Percentage, value / 100) : new CssSize(CssSizeKind.Points, value * PointsPerPixel);
        return true;
    }

    /// <summary>Reads a number of rows or columns.</summary>
    /// <param name="text">The value of the attribute, or <see langword="null"/>.</param>
    /// <param name="most">The largest number.</param>
    /// <returns>The number, at least 1; 1 when the value is no number.</returns>
    internal static int ReadSpan(string? text, int most)
    {
        ReadOnlySpan<char> rest = text.AsSpan().TrimStart(" \t\n\f\r");
        int length = CountDigits(rest);
        if (length == 0)
        {
            return 1;
        }

        return int.TryParse(rest[..length], NumberStyles.None, CultureInfo.InvariantCulture, out int value) ? Math.Clamp(value, 1, most) : most;
    }

    private static int CountDigits(ReadOnlySpan<char> text)
    {
        int end = text.IndexOfAnyExceptInRange('0', '9');
        return end < 0 ? text.Length : end;
    }
}
