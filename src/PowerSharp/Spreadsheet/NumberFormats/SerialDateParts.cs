// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Spreadsheet;

/// <summary>
/// The calendar date and the time of day of a serial number (spec 16 section 6.14). In the 1900 date system the
/// parts also describe the two days that have no .NET date: serial 0 gives 1900-01-00 (<see cref="Day"/> 0) and serial 60
/// gives 1900-02-29.
/// </summary>
/// <param name="Year">The year, 1900 to 9999.</param>
/// <param name="Month">The month, 1 to 12.</param>
/// <param name="Day">The day of the month, 1 to 31, or 0 for 1900-01-00.</param>
/// <param name="Hour">The hour, 0 to 23.</param>
/// <param name="Minute">The minute, 0 to 59.</param>
/// <param name="Second">The second, 0 to 59.</param>
/// <param name="Millisecond">The millisecond, 0 to 999.</param>
public readonly record struct SerialDateParts(int Year, int Month, int Day, int Hour, int Minute, int Second, int Millisecond);
