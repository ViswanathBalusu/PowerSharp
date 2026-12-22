// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Charts;

/// <summary>
/// The diagnostic codes of the chart model, the chart reader and the chart writer (spec 16 section 8.1, FR-CHM-907, T16.04.01): the descriptors
/// that the code registry generates, gathered under the names of the chapter, and the one way to raise them with their part name and element path.
/// </summary>
/// <remarks>
/// <para>
/// The registry (<c>eng/diagnostics/registry.json</c>) is the source of truth for every code, severity and message; the descriptors are generated
/// from it, so nothing here repeats one. The registry messages have no placeholders: the part and the element a diagnostic is about go in its
/// <see cref="DiagnosticLocation"/> (<see cref="DiagnosticLocation.PartName"/> and <see cref="DiagnosticLocation.XmlPath"/>), as FR-CHM-907 requires.
/// </para>
/// <para>
/// The codes of the workbook model and the formula engine (PS1610, PS1611, PS1614, PS1620, PS1622 and PS1623) are gathered by
/// <c>SpreadsheetDiagnostics</c>, which T16.19.01 added; they are not repeated here. PS1619, PS1621 and PS1626 to PS1699 are reserved for the chapter
/// and are not registered yet.
/// </para>
/// </remarks>
internal static class ChartDiagnostics
{
    private static readonly DiagnosticDescriptor[] s_descriptors =
    [
        DiagnosticDescriptors.ChartPartMissing,
        DiagnosticDescriptors.InvalidChartValue,
        DiagnosticDescriptors.DuplicateSeriesIndex,
        DiagnosticDescriptors.DanglingAxisReference,
        DiagnosticDescriptors.CacheIndexOutOfRange,
        DiagnosticDescriptors.CacheValueNotNumeric,
        DiagnosticDescriptors.WorkbookMissingOrCorrupt,
        DiagnosticDescriptors.WorkbookNotEditable,
        DiagnosticDescriptors.ExternalWorkbookUnresolved,
        DiagnosticDescriptors.StaleCacheOnSave,
        DiagnosticDescriptors.Date1904Mismatch,
        DiagnosticDescriptors.ExtendedFallbackRetained,
        DiagnosticDescriptors.UnknownExtendedLayout,
        DiagnosticDescriptors.InvalidLabelPositionForKind,
        DiagnosticDescriptors.StyleOutOfRange,
        DiagnosticDescriptors.LegendEntryIndexOutOfRange,
        DiagnosticDescriptors.ChartLimitExceeded,
    ];

    /// <summary>Gets PS1601: a chart frame's relationship target is missing or is not a chart part (FR-CHM-906). The frame is kept with its graphic data.</summary>
    internal static DiagnosticDescriptor ChartPartMissing => DiagnosticDescriptors.ChartPartMissing;

    /// <summary>Gets PS1602: an attribute value is unparseable or out of range. The value is preserved verbatim; the effective default is used or the value is clamped.</summary>
    internal static DiagnosticDescriptor InvalidChartValue => DiagnosticDescriptors.InvalidChartValue;

    /// <summary>Gets PS1603: two series share <c>c:idx</c> (FR-CHM-041). The later duplicate is renumbered.</summary>
    internal static DiagnosticDescriptor DuplicateSeriesIndex => DiagnosticDescriptors.DuplicateSeriesIndex;

    /// <summary>Gets PS1604: a group or <c>c:crossAx</c> references a missing axis (FR-CHM-101). The pairing is repaired or a deleted axis is created.</summary>
    internal static DiagnosticDescriptor DanglingAxisReference => DiagnosticDescriptors.DanglingAxisReference;

    /// <summary>Gets PS1605: a point index is at or above <c>ptCount</c>, or duplicated (FR-CHM-061). The point is ignored; the first occurrence wins.</summary>
    internal static DiagnosticDescriptor CacheIndexOutOfRange => DiagnosticDescriptors.CacheIndexOutOfRange;

    /// <summary>Gets PS1606: a number cache holds non-numeric text (FR-CHM-063). The point reads as blank.</summary>
    internal static DiagnosticDescriptor CacheValueNotNumeric => DiagnosticDescriptors.CacheValueNotNumeric;

    /// <summary>Gets PS1607: the embedded workbook is missing or unreadable (FR-CHM-343). The caches are used; the workbook is recovered on edit.</summary>
    internal static DiagnosticDescriptor WorkbookMissingOrCorrupt => DiagnosticDescriptors.WorkbookMissingOrCorrupt;

    /// <summary>Gets PS1608: the workbook is Xlsb, legacy BIFF or encrypted (FR-CHM-343). It is preserved and recovered on edit.</summary>
    internal static DiagnosticDescriptor WorkbookNotEditable => DiagnosticDescriptors.WorkbookNotEditable;

    /// <summary>Gets PS1609: no resolver is configured for an external workbook, or resolution failed (FR-CHM-902). The caches are kept.</summary>
    internal static DiagnosticDescriptor ExternalWorkbookUnresolved => DiagnosticDescriptors.ExternalWorkbookUnresolved;

    /// <summary>Gets PS1612: stale caches were written because <see cref="ChartSaveOptions.RefreshStaleCaches"/> is <see langword="false"/> (FR-CHM-342). Reported once per chart.</summary>
    internal static DiagnosticDescriptor StaleCacheOnSave => DiagnosticDescriptors.StaleCacheOnSave;

    /// <summary>Gets PS1613: the chart and workbook date systems differ at load (FR-CHM-348). The chart flag is used until the first refresh.</summary>
    internal static DiagnosticDescriptor Date1904Mismatch => DiagnosticDescriptors.Date1904Mismatch;

    /// <summary>Gets PS1615: a chartEx was saved with its original fallback or a placeholder because no snapshot service was available (SR-CHM-013). Reported once per chart and save.</summary>
    internal static DiagnosticDescriptor ExtendedFallbackRetained => DiagnosticDescriptors.ExtendedFallbackRetained;

    /// <summary>Gets PS1616: a <c>cx:series@layoutId</c> is not known (FR-CHM-213). The series is preserved verbatim and not modeled.</summary>
    internal static DiagnosticDescriptor UnknownExtendedLayout => DiagnosticDescriptors.UnknownExtendedLayout;

    /// <summary>Gets PS1617: <c>c:dLblPos</c> is not allowed for the group kind (FR-CHM-143). The value is preserved and ignored for effective values.</summary>
    internal static DiagnosticDescriptor InvalidLabelPositionForKind => DiagnosticDescriptors.InvalidLabelPositionForKind;

    /// <summary>Gets PS1618: <c>c:style</c> or <c>c14:style</c> is outside its range (FR-CHM-004). The value is preserved; style 2 is used.</summary>
    internal static DiagnosticDescriptor StyleOutOfRange => DiagnosticDescriptors.StyleOutOfRange;

    /// <summary>Gets PS1624: a <c>c:legendEntry@idx</c> lies beyond the entry enumeration (SR-CHM-071). The override is preserved and ignored.</summary>
    internal static DiagnosticDescriptor LegendEntryIndexOutOfRange => DiagnosticDescriptors.LegendEntryIndexOutOfRange;

    /// <summary>Gets PS1625: a chart has more content than a limit allows (FR-CHM-900). The chart stays unread, and its part is kept.</summary>
    internal static DiagnosticDescriptor ChartLimitExceeded => DiagnosticDescriptors.ChartLimitExceeded;

    /// <summary>Gets the descriptors of the seventeen codes of the chart model in the order of their numbers.</summary>
    internal static IReadOnlyList<DiagnosticDescriptor> Descriptors => s_descriptors;

    /// <summary>
    /// Gets the code that <see cref="ChartCombinationException"/> carries: PSA1603 (<c>CombinationNotAllowed</c>), the code that the agent operations
    /// (<c>setChartType</c>, <c>setSeriesType</c>, <c>addSeries</c>) report for the same violation (spec 16 section 12.4).
    /// </summary>
    internal static DiagnosticCode CombinationNotAllowedCode { get; } = DiagnosticCode.Parse("PSA1603", CultureInfo.InvariantCulture);

    /// <summary>
    /// Builds the location of a chart diagnostic: the part and the path of the element in it (FR-CHM-907).
    /// </summary>
    /// <param name="partName">The name of the part, for example <c>/ppt/charts/chart1.xml</c>. It must not be empty.</param>
    /// <param name="elementPath">The path of the element in the part, for example <c>/c:chartSpace/c:chart/c:plotArea/c:barChart/c:ser[2]</c>. It must not be empty.</param>
    /// <returns>The location, with <see cref="DiagnosticLocation.PartName"/> and <see cref="DiagnosticLocation.XmlPath"/> set.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="partName"/> or <paramref name="elementPath"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="partName"/> or <paramref name="elementPath"/> is empty.</exception>
    internal static DiagnosticLocation CreateLocation(string partName, string elementPath)
    {
        ArgumentException.ThrowIfNullOrEmpty(partName);
        ArgumentException.ThrowIfNullOrEmpty(elementPath);
        return new DiagnosticLocation(PartName: partName, XmlPath: elementPath);
    }

    /// <summary>
    /// Reports a chart diagnostic with its stable code, the part name and the element path (FR-CHM-907).
    /// </summary>
    /// <param name="reporter">The reporter of the operation.</param>
    /// <param name="descriptor">The descriptor of the code, normally one of the properties of this class.</param>
    /// <param name="partName">The name of the part the diagnostic is about. It must not be empty.</param>
    /// <param name="elementPath">The path of the element in the part. It must not be empty.</param>
    /// <param name="deduplicationKey">
    /// The raise-site key that decides which raises count as the same diagnostic, or <see langword="null"/> to use <paramref name="elementPath"/>: the
    /// registry messages carry no placeholders, so without a key two elements of one part would collapse into one diagnostic. A code that is reported
    /// once per chart (PS1612, PS1615) passes a key that names the chart.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="reporter"/>, <paramref name="descriptor"/>, <paramref name="partName"/> or <paramref name="elementPath"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="partName"/> or <paramref name="elementPath"/> is empty.</exception>
    internal static void Report(
        DiagnosticsReporter reporter,
        DiagnosticDescriptor descriptor,
        string partName,
        string elementPath,
        string? deduplicationKey = null)
    {
        ArgumentNullException.ThrowIfNull(reporter);
        ArgumentNullException.ThrowIfNull(descriptor);
        DiagnosticLocation location = CreateLocation(partName, elementPath);
        reporter.Report(descriptor, location, deduplicationKey: deduplicationKey ?? elementPath);
    }
}
