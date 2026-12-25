// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;
using PowerSharp.Spreadsheet.Package;

namespace PowerSharp.Spreadsheet.Import;

/// <summary>Turns the widths of columns, which a workbook counts in digits of its default font, into lengths (spec 31 section 6.11, FR-IMP-419).</summary>
internal static class ColumnWidths
{
    /// <summary>The width of the widest digit in pixels when the default font was not measured: that of Calibri at 11 points and Arial at 10 points.</summary>
    internal const int DefaultDigitWidth = 7;

    /// <summary>The height of a row in points when the workbook does not say one.</summary>
    internal const double DefaultRowHeight = 15;

    // The padding on both sides of the characters and the line of the grid.
    private const int PaddingPixels = 5;

    /// <summary>Gets the pixels at 96 DPI of a column by the formula of ECMA-376-1:2016 section 18.3.1.13.</summary>
    /// <param name="characters">The width in characters, as <c>x:col@width</c> has it.</param>
    /// <param name="digitWidth">The width of the widest digit in pixels.</param>
    internal static int ToPixels(double characters, int digitWidth)
    {
        return (int)Math.Truncate(((256 * characters) + Math.Truncate(128d / digitWidth)) / 256 * digitWidth);
    }

    /// <summary>Gets the length of a column.</summary>
    internal static Length ToLength(double characters, int digitWidth)
    {
        return new Length(ToPixels(characters, digitWidth) * Length.EmuPerPixelAt96Dpi);
    }

    /// <summary>Gets the length of the columns that have no width of their own.</summary>
    internal static Length DefaultOf(SheetLayout? layout, int digitWidth)
    {
        if (layout?.DefaultColumnWidth is { } width)
        {
            return ToLength(width, digitWidth);
        }

        return new Length((((layout?.BaseColumnWidth ?? 8) * digitWidth) + PaddingPixels) * Length.EmuPerPixelAt96Dpi);
    }
}
