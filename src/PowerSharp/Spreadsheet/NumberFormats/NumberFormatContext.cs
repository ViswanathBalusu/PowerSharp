// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Spreadsheet;

/// <summary>
/// What the number-format engine needs besides the code and the value: the culture of the output, the date system that
/// serials are read in and the mode of the <c>General</c> format (spec 16 section 3.17).
/// </summary>
/// <param name="Culture">The culture of the output: separators, names and designators.</param>
/// <param name="DateSystem">The date system of the workbook.</param>
/// <param name="GeneralMode">How <c>General</c> shows numbers: <see cref="GeneralFormatMode.Chart"/> (at most 10 significant digits) or <see cref="GeneralFormatMode.Cell"/> (the 11-character rule).</param>
public sealed record NumberFormatContext(
    NumberFormatCulture Culture,
    DateSystem DateSystem = DateSystem.Excel1900,
    GeneralFormatMode GeneralMode = GeneralFormatMode.Chart)
{
    /// <summary>Initializes a new instance of the <see cref="NumberFormatContext"/> class with the invariant culture, the 1900 date system and the <see cref="GeneralFormatMode.Chart"/> mode.</summary>
    public NumberFormatContext()
        : this(NumberFormatCulture.Invariant)
    {
    }

    /// <summary>Gets the context of the invariant culture, the 1900 date system and the <see cref="GeneralFormatMode.Chart"/> mode.</summary>
    public static NumberFormatContext Default { get; } = new();
}
