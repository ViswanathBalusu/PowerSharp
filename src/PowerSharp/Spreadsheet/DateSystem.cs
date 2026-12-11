// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Spreadsheet;

/// <summary>The date system of a workbook: the day that serial number 0 or 1 stands for (spec 16 section 6.14.1).</summary>
public enum DateSystem
{
    /// <summary>The 1900 system. Serial 1 is 1900-01-01 and serial 60 is the non-existent 1900-02-29 (<c>date1904</c> absent or false).</summary>
    Excel1900 = 0,

    /// <summary>The 1904 system. Serial 0 is 1904-01-01 (<c>date1904</c> true).</summary>
    Excel1904 = 1,
}
