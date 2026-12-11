// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Spreadsheet;

/// <summary>
/// The built-in number formats: the format codes that the IDs of a <c>numFmt</c> reference without defining them. The IDs are those of
/// ECMA-376-1:2016 section 18.8.30 (<c>numFmt</c>, "Number Format"); the codes are those that Office uses (spec 16 section 6.13.11).
/// </summary>
public static class BuiltInNumberFormats
{
    /// <summary>
    /// Gets the code of a built-in number format ID (FR-CHM-368).
    /// IDs 0 to 4, 9 to 13, 15 to 21, 37 to 40 and 45 to 49 have fixed codes. IDs 5 to 8, 14, 22 and 41 to 44 have culture codes
    /// from <paramref name="culture"/>. IDs 27 to 36 and 50 to 81 have a code only when <see cref="NumberFormatCulture.BuiltInCodes"/> of
    /// the culture defines one. Every other ID, including 23 to 26 and all IDs above 81, has none.
    /// </summary>
    /// <param name="id">The built-in ID.</param>
    /// <param name="culture">The culture that supplies the culture codes. <see cref="NumberFormatCulture.Invariant"/> gives the en-US codes.</param>
    /// <returns>The format code, or <see langword="null"/> when the ID has no code for the culture.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="culture"/> is <see langword="null"/>.</exception>
    public static string? GetCode(int id, NumberFormatCulture culture)
    {
        ArgumentNullException.ThrowIfNull(culture);
        return id switch
        {
            0 => "General",
            1 => "0",
            2 => "0.00",
            3 => "#,##0",
            4 => "#,##0.00",
            9 => "0%",
            10 => "0.00%",
            11 => "0.00E+00",
            12 => "# ?/?",
            13 => "# ??/??",
            15 => "d-mmm-yy",
            16 => "d-mmm",
            17 => "mmm-yy",
            18 => "h:mm AM/PM",
            19 => "h:mm:ss AM/PM",
            20 => "h:mm",
            21 => "h:mm:ss",

            // The standard gives "#,##0 ;(#,##0)" and "#,##0 ;[Red](#,##0)" for 37 and 38, which show the same text. IDs 39 and 40 have no
            // trailing space after positive numbers in the standard, but Office aligns them like 37 and 38 (spec 16 section 6.13.11).
            37 => "#,##0_);(#,##0)",
            38 => "#,##0_);[Red](#,##0)",
            39 => "#,##0.00_);(#,##0.00)",
            40 => "#,##0.00_);[Red](#,##0.00)",
            45 => "mm:ss",
            46 => "[h]:mm:ss",

            // The standard gives "mmss.0"; Excel shows "mm:ss.0".
            47 => "mm:ss.0",
            48 => "##0.0E+0",
            49 => "@",
            _ when CulturePatternConverter.IsCultureCodeId(id) => culture.GetCultureCode(id),
            _ => null,
        };
    }
}
