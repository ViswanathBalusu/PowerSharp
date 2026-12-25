// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using PowerSharp.Formats;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Spreadsheet.Package;

/// <summary>How far the read of a workbook got (spec 16 FR-CHM-270, FR-CHM-906).</summary>
internal enum WorkbookReadStatus
{
    /// <summary>The workbook part was read and <see cref="WorkbookReadResult.Workbook"/> is set.</summary>
    Loaded = 0,

    /// <summary>The workbook is Xlsb, legacy BIFF or encrypted: it is recognized and not read, and PS1608 was reported.</summary>
    NotEditable = 1,

    /// <summary>The workbook is missing, damaged or not a workbook, and PS1607 was reported.</summary>
    Unreadable = 2,
}

/// <summary>
/// The result of <see cref="WorkbookPackageReader"/>: the format that was recognized and, for a workbook that can be read, the workbook.
/// </summary>
/// <param name="Format">The format; <see cref="WorkbookFormat.Unknown"/> when nothing was recognized.</param>
/// <param name="Status">How far the read got.</param>
/// <param name="Workbook">The workbook when <paramref name="Status"/> is <see cref="WorkbookReadStatus.Loaded"/>, otherwise <see langword="null"/>.</param>
internal sealed record WorkbookReadResult(WorkbookFormat Format, WorkbookReadStatus Status, ChartWorkbook? Workbook)
{
    /// <summary>Gets a value that tells whether the package is sound and its main part is that of another kind of document.</summary>
    internal bool IsOtherDocument { get; init; }

    /// <summary>Gets where the reader reported why the workbook is not read, or <see langword="null"/>.</summary>
    internal DiagnosticLocation? Location { get; init; }
}

/// <summary>
/// What a loaded <see cref="ChartWorkbook"/> keeps of its package so that worksheets, shared strings, styles and tables can be read when they are
/// first needed, and so that the writer can copy what it did not change (spec 16 FR-CHM-270, FR-CHM-271, SR-CHM-120).
/// </summary>
/// <remarks>
/// <para>
/// The source owns the package, the compound file of an OLE embedding and the streams it opened. They stay readable while the operation scope that
/// the reader was given is open: the source is registered with the scope and is disposed when the scope ends, after which a part that was not read
/// yet cannot be read. A stream that the caller passed in is never closed.
/// </para>
/// </remarks>
internal sealed class WorkbookPackageSource : IDisposable
{
    private readonly List<IDisposable> _owned = [];
    private readonly List<WorkbookSheetEntry> _sheets = [];
    private SharedStringTable? _sharedStrings;
    private DynamicArrayMetadata? _dynamicArrays;
    private WorkbookStyles? _styles;
    private bool _disposed;

    /// <summary>Initializes a source whose package is set later.</summary>
    /// <param name="scope">The operation that reads the workbook; its limits, diagnostics and cancellation apply to every lazy read.</param>
    /// <exception cref="ArgumentNullException"><paramref name="scope"/> is <see langword="null"/>.</exception>
    internal WorkbookPackageSource(OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        Scope = scope;
        Sheets = new ReadOnlyCollection<WorkbookSheetEntry>(_sheets);
    }

    /// <summary>Gets the operation that the lazy reads run in.</summary>
    internal OperationScope Scope { get; }

    /// <summary>Gets the element that has the workbook in the file around it, or <see langword="null"/>: the place of a report that the workbook cannot be read (FR-CHM-907).</summary>
    internal DiagnosticLocation? Owner { get; init; }

    /// <summary>Gets the OOXML package, which is not the compound file for an OLE embedding but the package inside its <c>Package</c> stream.</summary>
    internal OpcPackage? Package { get; set; }

    /// <summary>
    /// Gets the stream that the workbook was read from, from offset 0: the OOXML package, or the compound file of an OLE embedding. An unmodified
    /// workbook is written as these bytes (FR-CHM-281).
    /// </summary>
    internal Stream? OriginalStream { get; set; }

    /// <summary>Gets the stream of the OOXML package: <see cref="OriginalStream"/>, or the <c>Package</c> stream of an OLE embedding.</summary>
    internal Stream? PackageStream { get; set; }

    /// <summary>Gets what was edited since the read, which the writer of edited workbooks asks (FR-CHM-280, FR-CHM-281).</summary>
    internal WorkbookChangeTracker? Changes { get; set; }

    /// <summary>Gets the workbook part (<c>/xl/workbook.xml</c>).</summary>
    internal OpcPart? WorkbookPart { get; set; }

    /// <summary>Gets the format that the content type of the workbook part gave.</summary>
    internal WorkbookFormat Format { get; set; } = WorkbookFormat.Unknown;

    /// <summary>Gets a value indicating whether the package is ISO/IEC 29500 Strict, so that it is written back in Strict form (SR-CHM-120).</summary>
    internal bool IsStrict { get; set; }

    /// <summary>Gets a value indicating whether the package came out of the <c>Package</c> stream of a compound file.</summary>
    internal bool IsWrapped { get; set; }

    /// <summary>Gets the count of loaded cells and the limit on it (<see cref="ChartWorkbookOptions.MaxCells"/>), charged by the worksheet reader.</summary>
    internal WorkbookCellBudget? CellBudget { get; set; }

    /// <summary>Gets or sets a value that tells whether the worksheets keep their <see cref="SheetLayout"/>, which the import of ranges needs.</summary>
    internal bool KeepLayout { get; set; }

    /// <summary>Gets or sets the most entries of the shared strings, or <see langword="null"/> for no limit besides those of the XML.</summary>
    internal ImportLimit? SharedStringLimit { get; set; }

    /// <summary>Gets or sets the most cell formats of the styles, or <see langword="null"/> for no limit besides those of the XML.</summary>
    internal ImportLimit? StyleLimit { get; set; }

    /// <summary>
    /// Gets the shared strings, read from the package the first time a cell names one (FR-CHM-272); the empty table when the workbook has no
    /// shared-strings part or the part is damaged (PS1607).
    /// </summary>
    internal SharedStringTable SharedStrings => _sharedStrings ??= SharedStringsReader.Load(this);

    /// <summary>Gets which cell-metadata blocks mark a dynamic-array anchor, read from the package the first time a cell has <c>cm</c> (FR-CHM-273, SR-CHM-128).</summary>
    internal DynamicArrayMetadata DynamicArrays => _dynamicArrays ??= SheetMetadataReader.Load(this);

    /// <summary>Gets the culture whose built-in number formats the styles of the workbook resolve to (<see cref="ChartWorkbookOptions.FormatCulture"/>).</summary>
    internal NumberFormatCulture FormatCulture { get; set; } = NumberFormatCulture.Invariant;

    /// <summary>
    /// Gets the number formats and indexed colors of the styles part, read from the package the first time a cell is loaded (FR-CHM-274); the
    /// styles of a workbook without cell formats when there is no styles part or it is damaged (PS1607).
    /// </summary>
    internal WorkbookStyles Styles => _styles ??= StylesReader.Load(this);

    /// <summary>Finds a part that the workbook part relates to.</summary>
    /// <param name="relationshipType">The Transitional relationship type.</param>
    /// <returns>The part of the first internal relationship of that type, or <see langword="null"/> when there is none or the part is missing.</returns>
    internal OpcPart? FindWorkbookRelatedPart(string relationshipType)
    {
        ArgumentNullException.ThrowIfNull(relationshipType);
        if (Package is null || WorkbookPart is null)
        {
            return null;
        }

        foreach (Relationship relationship in WorkbookPart.Relationships.GetByType(relationshipType))
        {
            if (relationship.TargetMode == TargetMode.Internal && relationship.ResolvedTarget is { } target)
            {
                return Package.GetPart(target);
            }
        }

        return null;
    }

    /// <summary>Gets every sheet of <c>x:sheets</c> in document order, with chart, dialog and macro sheets included.</summary>
    internal IReadOnlyList<WorkbookSheetEntry> Sheets { get; }

    /// <summary>Gets the entry of a worksheet by its index in <see cref="ChartWorkbook.Worksheets"/>.</summary>
    /// <param name="worksheetIndex">The zero-based worksheet index.</param>
    /// <returns>The entry, or <see langword="null"/> when there is no such worksheet.</returns>
    internal WorkbookSheetEntry? FindWorksheet(int worksheetIndex)
    {
        foreach (WorkbookSheetEntry entry in _sheets)
        {
            if (entry.WorksheetIndex == worksheetIndex)
            {
                return entry;
            }
        }

        return null;
    }

    /// <summary>Adds a sheet entry in document order.</summary>
    /// <param name="entry">The entry.</param>
    internal void AddSheet(WorkbookSheetEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        _sheets.Add(entry);
    }

    /// <summary>Takes ownership of a resource that the source disposes, newest first.</summary>
    /// <typeparam name="T">The type of the resource.</typeparam>
    /// <param name="resource">The resource.</param>
    /// <returns><paramref name="resource"/>.</returns>
    internal T Own<T>(T resource)
        where T : class, IDisposable
    {
        ArgumentNullException.ThrowIfNull(resource);
        _owned.Add(resource);
        return resource;
    }

    /// <summary>Disposes what the source owns. Calling it again has no effect.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        for (int i = _owned.Count - 1; i >= 0; i--)
        {
            _owned[i].Dispose();
        }

        _owned.Clear();
    }
}
