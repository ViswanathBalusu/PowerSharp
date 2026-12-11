// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.Spreadsheet;

/// <summary>
/// The values <see cref="NumberFormatCulture.FromCultureInfo"/> reads from a <c>CultureInfo</c>, as plain data. The conversion
/// of T16.24.07 starts from this record, so that it can be tested without culture data.
/// </summary>
/// <param name="DecimalSeparator">The decimal separator.</param>
/// <param name="GroupSeparator">The group separator.</param>
/// <param name="MonthNames">The full month names, at least 12.</param>
/// <param name="AbbreviatedMonthNames">The abbreviated month names, at least 12.</param>
/// <param name="DayNames">The 7 full day names, Sunday first.</param>
/// <param name="AbbreviatedDayNames">The 7 abbreviated day names, Sunday first.</param>
/// <param name="AMDesignator">The designator of the hours before noon.</param>
/// <param name="PMDesignator">The designator of the hours from noon.</param>
/// <param name="CurrencySymbol">The currency symbol.</param>
/// <param name="CurrencyPositivePattern">The .NET <c>CurrencyPositivePattern</c>, 0 to 3.</param>
/// <param name="CurrencyNegativePattern">The .NET <c>CurrencyNegativePattern</c>, 0 to 15.</param>
/// <param name="ShortDatePattern">The .NET short date pattern.</param>
/// <param name="LongDatePattern">The .NET long date pattern.</param>
/// <param name="LongTimePattern">The .NET long time pattern.</param>
/// <param name="DateSeparator">The text that the <c>/</c> of a .NET date pattern stands for.</param>
/// <param name="TimeSeparator">The text that the <c>:</c> of a .NET time pattern stands for.</param>
internal sealed record DotNetCultureData(
    string DecimalSeparator,
    string GroupSeparator,
    IReadOnlyList<string> MonthNames,
    IReadOnlyList<string> AbbreviatedMonthNames,
    IReadOnlyList<string> DayNames,
    IReadOnlyList<string> AbbreviatedDayNames,
    string AMDesignator,
    string PMDesignator,
    string CurrencySymbol,
    int CurrencyPositivePattern,
    int CurrencyNegativePattern,
    string ShortDatePattern,
    string LongDatePattern,
    string LongTimePattern,
    string DateSeparator,
    string TimeSeparator);
