// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace PowerSharp.Spreadsheet;

/// <summary>
/// The conventions of the output of the number-format engine (spec 16 sections 3.17 and 6.13.12). The type has no dependency
/// on the host culture or on ICU data. It holds the two separators of numeric sections (T16.24.03) and the month and day names
/// and the 12-hour designators of date and time sections (T16.24.06); the patterns, the currency symbol, the built-in codes and
/// the conversions of T16.24.07 are added to this type by that task.
/// </summary>
public sealed record NumberFormatCulture
{
    // These tables precede Invariant, because its initializer reads them.
    private static readonly IReadOnlyList<string> s_monthNames = Array.AsReadOnly(
        ["January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December"]);

    private static readonly IReadOnlyList<string> s_abbreviatedMonthNames = Array.AsReadOnly(
        ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"]);

    private static readonly IReadOnlyList<string> s_dayNames = Array.AsReadOnly(
        ["Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday"]);

    private static readonly IReadOnlyList<string> s_abbreviatedDayNames = Array.AsReadOnly(
        ["Sun", "Mon", "Tue", "Wed", "Thu", "Fri", "Sat"]);

    private string _decimalSeparator = ".";
    private string _groupSeparator = ",";
    private IReadOnlyList<string> _monthNames = s_monthNames;
    private IReadOnlyList<string> _abbreviatedMonthNames = s_abbreviatedMonthNames;
    private IReadOnlyList<string> _dayNames = s_dayNames;
    private IReadOnlyList<string> _abbreviatedDayNames = s_abbreviatedDayNames;
    private string _amDesignator = "AM";
    private string _pmDesignator = "PM";

    /// <summary>Gets the culture of the en-US conventions: decimal point <c>.</c>, group separator <c>,</c>, the English month and day names and <c>AM</c> and <c>PM</c>. It is the default of every option that holds a culture (FR-CHM-369).</summary>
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

    /// <summary>Gets the 12 full month names, January first, for <c>mmmm</c>. The default is the English names. A value is copied.</summary>
    /// <exception cref="ArgumentNullException">The value or one of its names is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The value does not have 12 names.</exception>
    public IReadOnlyList<string> MonthNames
    {
        get => _monthNames;
        init => _monthNames = Copy(value, 12);
    }

    /// <summary>Gets the 12 abbreviated month names, January first, for <c>mmm</c>. The default is <c>Jan</c> to <c>Dec</c>. A value is copied.</summary>
    /// <exception cref="ArgumentNullException">The value or one of its names is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The value does not have 12 names.</exception>
    public IReadOnlyList<string> AbbreviatedMonthNames
    {
        get => _abbreviatedMonthNames;
        init => _abbreviatedMonthNames = Copy(value, 12);
    }

    /// <summary>Gets the 7 full day names, Sunday first, for <c>dddd</c>. The default is the English names. A value is copied.</summary>
    /// <exception cref="ArgumentNullException">The value or one of its names is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The value does not have 7 names.</exception>
    public IReadOnlyList<string> DayNames
    {
        get => _dayNames;
        init => _dayNames = Copy(value, 7);
    }

    /// <summary>Gets the 7 abbreviated day names, Sunday first, for <c>ddd</c>. The default is <c>Sun</c> to <c>Sat</c>. A value is copied.</summary>
    /// <exception cref="ArgumentNullException">The value or one of its names is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The value does not have 7 names.</exception>
    public IReadOnlyList<string> AbbreviatedDayNames
    {
        get => _abbreviatedDayNames;
        init => _abbreviatedDayNames = Copy(value, 7);
    }

    /// <summary>Gets the designator of the hours before noon, shown for <c>AM/PM</c>. The default is <c>AM</c>.</summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public string AMDesignator
    {
        get => _amDesignator;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            _amDesignator = value;
        }
    }

    /// <summary>Gets the designator of the hours from noon, shown for <c>AM/PM</c>. The default is <c>PM</c>.</summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public string PMDesignator
    {
        get => _pmDesignator;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            _pmDesignator = value;
        }
    }

    private static ReadOnlyCollection<string> Copy(IReadOnlyList<string> names, int count)
    {
        ArgumentNullException.ThrowIfNull(names);
        if (names.Count != count)
        {
            throw new ArgumentException("The list must have 12 month names or 7 day names.", nameof(names));
        }

        string[] copy = new string[count];
        for (int i = 0; i < count; i++)
        {
            copy[i] = names[i] ?? throw new ArgumentNullException(nameof(names), "A name must not be null.");
        }

        return Array.AsReadOnly(copy);
    }
}
