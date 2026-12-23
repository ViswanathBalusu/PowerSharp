// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Charts;

namespace PowerSharp.Rendering.Charts;

/// <summary>When tagged output has the data of a chart as a table that is read out but not seen.</summary>
public enum HiddenDataTableMode
{
    /// <summary>Never.</summary>
    Off = 0,

    /// <summary>In formats with structure tags, when the page has them: tagged PDF.</summary>
    Auto = 1,

    /// <summary>On every page, also on one without other tags. Formats without structure tags leave it out.</summary>
    Always = 2,
}

/// <summary>What tagged output has for people who do not see a chart (FR-CHR-195 to FR-CHR-197). Decorative charts have none of it.</summary>
public sealed record ChartAccessibilityOptions
{
    /// <summary>The least number of cells: a header and one value.</summary>
    internal const int MinDataTableCells = 4;

    /// <summary>Gets the default options.</summary>
    public static ChartAccessibilityOptions Default { get; } = new();

    /// <summary>Gets when the data follows the figure as a table that is not seen. The default is <see cref="HiddenDataTableMode.Auto"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is not defined.</exception>
    public HiddenDataTableMode DataTable
    {
        get;
        init => field = Enum.IsDefined(value) ? value : throw new ArgumentOutOfRangeException(nameof(DataTable), value, "The mode is not defined.");
    } = HiddenDataTableMode.Auto;

    /// <summary>Gets a value indicating whether a chart without alternative text gets that of its <see cref="ChartSummary"/>. The default is <see langword="true"/>.</summary>
    public bool UseSummaryAltText { get; init; } = true;

    /// <summary>Gets the most cells of the table, those of its headers included. What is left out is counted in its last row. The default is 2,000.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is below 4.</exception>
    public int MaxDataTableCells
    {
        get;
        init => field = value >= MinDataTableCells ? value : throw new ArgumentOutOfRangeException(nameof(MaxDataTableCells), value, "The table needs at least 4 cells.");
    } = 2_000;
}
