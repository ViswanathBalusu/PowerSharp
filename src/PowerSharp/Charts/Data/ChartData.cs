// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Spreadsheet;

namespace PowerSharp.Charts;

/// <summary>Where the workbook of a chart is.</summary>
public enum ChartDataSourceKind
{
    /// <summary>The chart has no workbook; its values are in the chart part.</summary>
    None = 0,

    /// <summary>In the presentation.</summary>
    EmbeddedWorkbook = 1,

    /// <summary>In a file of its own.</summary>
    ExternalWorkbook = 2,
}

/// <summary>How series lie in the data range.</summary>
public enum PlotBy
{
    /// <summary>A series is a column.</summary>
    Columns = 0,

    /// <summary>A series is a row.</summary>
    Rows = 1,
}

/// <summary>The data of a chart (spec 16 section 3.15). Reading a chart does not read its workbook.</summary>
public sealed partial class ChartData : ChartElement
{
    private readonly ChartCategories _secondaryCategories;
    private ChartDataSourceKind _sourceKind;
    private WorkbookFormat? _workbookFormat;
    private Uri? _externalWorkbook;
    private bool _autoUpdate;
    private PlotBy _plotBy;

    internal ChartData()
    {
        Categories = Adopt(new ChartCategories(null));
        _secondaryCategories = Adopt(new ChartCategories(AxisGroup.Secondary));
    }

    /// <summary>Gets where the workbook is.</summary>
    public ChartDataSourceKind SourceKind => _sourceKind;

    /// <summary>Gets the format of the workbook, or <see langword="null"/>: of an embedded one as its part declares it, and of a linked one as the extension of its name says.</summary>
    public WorkbookFormat? WorkbookFormat => _workbookFormat;

    /// <summary>Gets the address of the external workbook, or <see langword="null"/>. It is never opened without being asked for.</summary>
    public Uri? ExternalWorkbook => _externalWorkbook;

    /// <summary>Gets or sets a value indicating whether an application updates the chart when it opens the presentation (<c>c:autoUpdate</c>).</summary>
    public bool AutoUpdate
    {
        get => _autoUpdate;
        set => ModelProperty.Set(this, ref _autoUpdate, value);
    }

    /// <summary>Gets a value indicating whether the presentation has the workbook.</summary>
    public bool HasWorkbook => _sourceKind == ChartDataSourceKind.EmbeddedWorkbook;

    /// <summary>Gets the categories of the first plotted series that has any.</summary>
    public ChartCategories Categories { get; }

    /// <summary>Gets the categories of the secondary axis group, or <see langword="null"/> when no series on it has any.</summary>
    public ChartCategories? SecondaryCategories => _secondaryCategories.FindValues() is null ? null : _secondaryCategories;

    /// <summary>Gets how the series lie in the data range. The references of the series decide it.</summary>
    public PlotBy PlotBy => (ChartOrNull is { } chart ? ChartDataLayout.FindPlotBy(chart) : null) ?? _plotBy;

    internal void Load(ChartDataSourceKind sourceKind, WorkbookFormat? workbookFormat, Uri? externalWorkbook, bool autoUpdate)
    {
        _sourceKind = sourceKind;
        // The file says nothing about the format of a linked workbook, which is not opened, so its name decides (SR-CHM-112).
        _workbookFormat = sourceKind == ChartDataSourceKind.ExternalWorkbook ? workbookFormat ?? FormatOfName(externalWorkbook?.OriginalString ?? string.Empty) : workbookFormat;
        _externalWorkbook = externalWorkbook;
        _autoUpdate = autoUpdate;
    }

    internal void SetPlotBy(PlotBy plotBy)
    {
        _ = ModelProperty.Set(this, ref _plotBy, plotBy);
    }

    internal override ChartElement Copy(ChartCloner cloner)
    {
        // An open workbook has its own changes, so the copy starts with its bytes; one that was not changed is read again from the same part.
        Func<System.IO.Stream>? open = _open;
        SyncWorkbook();
        if (_sourceKind == ChartDataSourceKind.EmbeddedWorkbook && _handle is { } handle && (_recoveredRevision is null || IsRecoveredAndEdited)
            && Spreadsheet.Package.WorkbookPackageWriter.IsModified(handle.Workbook))
        {
            byte[] bytes = Write(handle.Workbook, handle.Scope);
            open = () => new System.IO.MemoryStream(bytes, writable: false);
        }

        return new ChartData { _open = open, _sourceKind = _sourceKind, _workbookFormat = _workbookFormat, _externalWorkbook = _externalWorkbook, _autoUpdate = _autoUpdate, _plotBy = _plotBy, _isFromFile = _isFromFile, _isRelinked = _isRelinked };
    }
}
