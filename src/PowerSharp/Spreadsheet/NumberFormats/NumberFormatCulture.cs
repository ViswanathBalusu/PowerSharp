// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Spreadsheet;

/// <summary>
/// The conventions of the output of the number-format engine (spec 16 sections 3.17 and 6.13.12). The type has no dependency
/// on the host culture or on ICU data. T16.24.03 holds the two separators that numeric sections need; the names,
/// designators, patterns and the other conversions of T16.24.07 are added to this type by that task.
/// </summary>
public sealed record NumberFormatCulture
{
    private string _decimalSeparator = ".";
    private string _groupSeparator = ",";

    /// <summary>Gets the culture of the en-US conventions: decimal point <c>.</c> and group separator <c>,</c>. It is the default of every option that holds a culture (FR-CHM-369).</summary>
    public static NumberFormatCulture Invariant { get; } = new();

    /// <summary>Gets the text that separates the integer part from the fraction part. The default is <c>.</c>.</summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public string DecimalSeparator
    {
        get => _decimalSeparator;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            _decimalSeparator = value;
        }
    }

    /// <summary>Gets the text that separates groups of three integer digits. The default is <c>,</c>.</summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public string GroupSeparator
    {
        get => _groupSeparator;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            _groupSeparator = value;
        }
    }
}
