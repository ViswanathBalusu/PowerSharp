// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Charts;
using PowerSharp.Formats;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Tables;

namespace PowerSharp.Spreadsheet.Import;

/// <summary>How a range of a workbook becomes a table (spec 31 section 3.7).</summary>
public sealed record WorkbookTableImportOptions
{
    /// <summary>Gets the default options.</summary>
    public static WorkbookTableImportOptions Default { get; } = new();

    /// <summary>
    /// Gets where the table goes, or <see langword="null"/> for the size that the range has in the workbook at the top left of the content area of the slide. A width or height of
    /// zero does not bound the table.
    /// </summary>
    public Rect2D? Bounds { get; init; }

    /// <summary>Gets a value that tells whether the cells get the fonts, colors, fills, borders and alignments of the workbook.</summary>
    public bool ApplyCellStyles { get; init; } = true;

    /// <summary>Gets the style of a table without <see cref="ApplyCellStyles"/>, or <see langword="null"/> for the default table style of the presentation.</summary>
    public TableStyleReference? TableStyle { get; init; }

    /// <summary>
    /// Gets a value that tells whether the first row names the columns, or <see langword="null"/> to find out: it does when it is bold or has a bottom border and the second row does
    /// not.
    /// </summary>
    public bool? FirstRowIsHeader { get; init; }

    /// <summary>Gets a value that tells whether hidden rows and columns are imported too.</summary>
    public bool IncludeHidden { get; init; }

    /// <summary>
    /// Gets a value that tells whether the table is made larger or smaller, with its text, until it fits into <see cref="Bounds"/>. Otherwise it keeps the size that it has in the
    /// workbook.
    /// </summary>
    public bool ScaleToFitBounds { get; init; } = true;

    /// <summary>Gets the culture of separators and names in formatted numbers, or <see langword="null"/> for the invariant one with English names.</summary>
    public CultureInfo? Culture { get; init; }

    /// <summary>Gets how many cells the table may have.</summary>
    public int MaxCells { get; init; } = 10_000;

    /// <summary>
    /// Gets a value that tells whether the table keeps where it came from: the hash of the workbook, the range and the version of the importer. <see cref="WorkbookImporter"/> needs it
    /// to read the range again.
    /// </summary>
    public bool RecordProvenance { get; init; }

    internal void Validate()
    {
        if (MaxCells < 1)
        {
            throw new ArgumentException("MaxCells is less than 1.", nameof(WorkbookTableImportOptions));
        }

        WorkbookImportChecks.CheckBounds(Bounds, nameof(WorkbookTableImportOptions));
    }
}

/// <summary>Which workbook an imported chart keeps for editing its data.</summary>
public enum EmbeddedWorkbookPolicy
{
    /// <summary>The whole workbook, without macros and links to other workbooks. Its sheets and its formulas stay as they are.</summary>
    Full = 0,

    /// <summary>A new workbook with only the cells that the chart refers to, as values, on worksheets with the same names.</summary>
    ReferencedRangesOnly = 1,

    /// <summary>None: the chart shows the values that it has and its data cannot be edited.</summary>
    None = 2,
}

/// <summary>Which theme an imported chart takes its colors and fonts from.</summary>
public enum ThemeColorPolicy
{
    /// <summary>The theme of the presentation, so that the chart looks like the slides around it.</summary>
    UseDestinationTheme = 0,

    /// <summary>The theme of the workbook, whose colors and fonts are written into the chart.</summary>
    KeepSourceColors = 1,
}

/// <summary>How a chart of a workbook is imported (spec 31 section 3.7).</summary>
public sealed record WorkbookChartImportOptions
{
    /// <summary>Gets the default options.</summary>
    public static WorkbookChartImportOptions Default { get; } = new();

    /// <summary>
    /// Gets where the chart goes, or <see langword="null"/> for the size that it has in the workbook at the top left of the content area of the slide. A width or height of zero stands
    /// for that size.
    /// </summary>
    public Rect2D? Bounds { get; init; }

    /// <summary>
    /// Gets which workbook the chart keeps for editing its data, or <see langword="null"/> for <see cref="EmbeddedWorkbookPolicy.Full"/>, and
    /// <see cref="EmbeddedWorkbookPolicy.ReferencedRangesOnly"/> when the workbook was encrypted. The workbook in the presentation is never encrypted by itself, so all of an encrypted
    /// one is passed on only when <see cref="EmbeddedWorkbookPolicy.Full"/> is asked for.
    /// </summary>
    public EmbeddedWorkbookPolicy? EmbedWorkbook { get; init; }

    /// <summary>Gets which theme the chart takes its colors and fonts from.</summary>
    public ThemeColorPolicy ThemeColors { get; init; } = ThemeColorPolicy.UseDestinationTheme;

    /// <summary>Gets a value that tells whether the chart shows the present values of the cells instead of those that were saved with it.</summary>
    public bool RefreshCaches { get; init; } = true;

    /// <summary>Gets a value that tells whether the chart keeps where it came from: the hash of the workbook, the place and name of the chart, and the version of the importer.</summary>
    public bool RecordProvenance { get; init; }

    internal void Validate()
    {
        if (EmbedWorkbook is { } policy && !Enum.IsDefined(policy))
        {
            throw new ArgumentException("EmbedWorkbook is not one of the policies.", nameof(WorkbookChartImportOptions));
        }

        if (!Enum.IsDefined(ThemeColors))
        {
            throw new ArgumentException("ThemeColors is not one of the policies.", nameof(WorkbookChartImportOptions));
        }

        WorkbookImportChecks.CheckBounds(Bounds, nameof(WorkbookChartImportOptions));
    }
}

/// <summary>How a table or chart is read again from the workbook that it came from (spec 31 section 3.7).</summary>
public sealed record WorkbookRefreshOptions
{
    /// <summary>Gets the default options.</summary>
    public static WorkbookRefreshOptions Default { get; } = new();

    /// <summary>Gets a value that tells whether the cells of a table get the fonts, colors, fills, borders and alignments of the workbook again. Otherwise those on the slide stay.</summary>
    public bool ReapplyStyles { get; init; }

    /// <summary>Gets a value that tells whether a chart shows the present values of the cells. Otherwise only its references and its workbook are renewed.</summary>
    public bool RefreshCaches { get; init; } = true;

    /// <summary>Gets a value that tells whether a table has the hidden rows and columns too. It should be what it was for the import.</summary>
    public bool IncludeHidden { get; init; }

    /// <summary>Gets the culture of separators and names in formatted numbers, or <see langword="null"/> for the invariant one with English names.</summary>
    public CultureInfo? Culture { get; init; }

    /// <summary>Gets how many cells a table may get. A name in the workbook can stand for more cells than it did.</summary>
    public int MaxCells { get; init; } = 10_000;

    /// <summary>
    /// Gets which workbook a chart keeps, or <see langword="null"/> for the kind that it has: none, only the cells that the chart refers to, or the whole one when the whole one was
    /// imported and is still there. Without a policy a chart never gets more than it has, and only the cells that it refers to when the workbook is encrypted now.
    /// </summary>
    public EmbeddedWorkbookPolicy? EmbedWorkbook { get; init; }

    internal void Validate()
    {
        if (MaxCells < 1)
        {
            throw new ArgumentException("MaxCells is less than 1.", nameof(WorkbookRefreshOptions));
        }

        if (EmbedWorkbook is { } policy && !Enum.IsDefined(policy))
        {
            throw new ArgumentException("EmbedWorkbook is not one of the policies.", nameof(WorkbookRefreshOptions));
        }
    }
}

/// <summary>A table that was made of a range.</summary>
/// <param name="Table">The table.</param>
/// <param name="Report">What was imported and what was approximated.</param>
public sealed record WorkbookTableImportResult(Table Table, ImportReport Report);

/// <summary>A chart that was imported.</summary>
/// <param name="Chart">The frame of the chart.</param>
/// <param name="Report">What was imported and what was approximated.</param>
public sealed record WorkbookChartImportResult(ChartFrame Chart, ImportReport Report);

/// <summary>Checks that both kinds of options share.</summary>
internal static class WorkbookImportChecks
{
    internal static void CheckBounds(Rect2D? bounds, string parameter)
    {
        if (bounds is { } b && (b.Width.Emu < 0 || b.Height.Emu < 0))
        {
            throw new ArgumentException("Bounds has a negative width or height.", parameter);
        }
    }
}
