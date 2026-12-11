// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Spreadsheet;

/// <summary>When a workbook recalculates its formulas (spec 16 sections 3.19 and 6.12).</summary>
public enum CalculationMode
{
    /// <summary>The workbook recalculates only when the caller asks for it.</summary>
    Manual = 0,

    /// <summary>The workbook recalculates when a chart refreshes its caches and when the caller asks for it. This is the default.</summary>
    OnRefresh = 1,

    /// <summary>The workbook recalculates after every edit of a cell.</summary>
    OnEdit = 2,
}
