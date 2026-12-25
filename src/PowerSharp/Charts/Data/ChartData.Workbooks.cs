// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using PowerSharp.Diagnostics;
using PowerSharp.Formats;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Spreadsheet;
using PowerSharp.Spreadsheet.Calculation;
using PowerSharp.Spreadsheet.Package;

namespace PowerSharp.Charts;

public sealed partial class ChartData
{
    /// <summary>
    /// Writes every cache of the chart from the cells of its workbook (FR-CHM-340, FR-CHM-341), after the formulas were recalculated as <see cref="ChartWorkbookOptions.Calculation"/> says.
    /// A reference whose text leads to no cells keeps its cache. The workbook of a link is opened through the resource resolver; when that is denied, nothing changes and PS1609 is
    /// reported.
    /// </summary>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="cancellationToken">A token.</param>
    /// <returns>What was done.</returns>
    /// <exception cref="ChartWorkbookException">The chart has no workbook and nothing to build one from, or it cannot be read and recovery is off.</exception>
    public ChartRefreshResult Refresh(ChartRefreshOptions? options = null, CancellationToken cancellationToken = default)
    {
        return RefreshFor(options ?? new ChartRefreshOptions(), CalculationTrigger.ChartRefresh, cancellationToken);
    }

    /// <summary>
    /// Puts a link to a workbook in the place of the embedded one (FR-CHM-345). The references stay, because they address the linked workbook, and the link is written as given.
    /// </summary>
    /// <param name="target">The workbook, absolute or relative to the presentation.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    public void LinkExternalWorkbook(Uri target, ExternalWorkbookLinkOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(target);
        ExternalWorkbookLinkOptions effective = options ?? new ExternalWorkbookLinkOptions();
        Change(() =>
        {
            SetSource(ChartDataSourceKind.ExternalWorkbook, FormatOfName(target.OriginalString), target, null);
            AutoUpdate = effective.AutoUpdate;
            if (effective.UpdateChartData)
            {
                _ = RefreshFor(new ChartRefreshOptions(), CalculationTrigger.ChartRefresh);
            }
        });
    }

    /// <summary>
    /// Embeds the workbook of a linked chart (FR-CHM-347): the bytes that the resource resolver returns, unchanged. When it returns none, a workbook is built from the caches and PS1609
    /// is reported. A chart that has no link stays as it is.
    /// </summary>
    /// <exception cref="ChartWorkbookException">The link cannot be resolved and recovery from the caches is off.</exception>
    public void EmbedWorkbook()
    {
        if (_sourceKind != ChartDataSourceKind.ExternalWorkbook)
        {
            return;
        }

        Change(() =>
        {
            if (ResolveLink() is { } bytes)
            {
                WorkbookReadStatus status = TryRead(bytes, out ChartWorkbookHandle? handle, out WorkbookFormat format);
                handle?.Scope.Dispose();
                if (status != WorkbookReadStatus.Unreadable)
                {
                    SetSource(ChartDataSourceKind.EmbeddedWorkbook, format, null, bytes);
                    return;
                }
            }

            if (!Options.RecoverWorkbookFromCache)
            {
                Fail(DiagnosticDescriptors.ExternalWorkbookUnresolved, "The linked workbook could not be opened, and recovery from the caches is off.");
            }

            Report(DiagnosticDescriptors.ExternalWorkbookUnresolved, "externalData");
            RecoveredWorkbook recovered = WorkbookRecovery.Build(Chart, Options, includeLiterals: false);
            byte[] built;
            using (OperationScope scope = NewScope())
            {
                built = Write(recovered.Workbook, scope);
                scope.Complete();
            }

            Apply(recovered.Rewrites);
            SetSource(ChartDataSourceKind.EmbeddedWorkbook, Spreadsheet.WorkbookFormat.Xlsx, null, built);
        });
    }

    /// <summary>Puts another workbook in the place of the one of the chart, and removes a link (FR-CHM-347).</summary>
    /// <param name="source">The package of an Xlsx, Xlsm, Xltx or Xltm workbook.</param>
    /// <param name="refreshCaches">Whether every cache is written from the new cells; a reference that leads to none then has no points. Otherwise the caches are marked stale.</param>
    /// <exception cref="UnsupportedFormatException">The stream is not such a package.</exception>
    /// <exception cref="PowerSharpException">The package is larger than the limits allow (<c>PSL</c> limit of the input bytes).</exception>
    public void ReplaceWorkbook(Stream source, bool refreshCaches = true)
    {
        ArgumentNullException.ThrowIfNull(source);
        byte[] bytes = ReadLimited(source);
        WorkbookReadStatus status = TryRead(bytes, out ChartWorkbookHandle? handle, out WorkbookFormat format);
        if (handle is null || format is not (Spreadsheet.WorkbookFormat.Xlsx or Spreadsheet.WorkbookFormat.Xlsm or Spreadsheet.WorkbookFormat.Xltx or Spreadsheet.WorkbookFormat.Xltm))
        {
            handle?.Scope.Dispose();
            string message = status == WorkbookReadStatus.Unreadable
                ? "The stream is not a workbook that can be read."
                : "A chart takes an Xlsx, Xlsm, Xltx or Xltm workbook, not " + format + ".";
            Reporter.ReportAndThrow(
                new Diagnostic { Code = DiagnosticDescriptors.WorkbookNotEditable.Code, Severity = DiagnosticSeverity.Error, Category = DiagnosticCategory.Compatibility, Message = message },
                new UnsupportedFormatException(DiagnosticDescriptors.WorkbookNotEditable.Code, message));
            return;
        }

        Change(() =>
        {
            SetSource(ChartDataSourceKind.EmbeddedWorkbook, format, null, bytes);
            ModelProperty.WillSet(this, ref _handle);
            ModelProperty.WillSet(this, ref _revision);
            _revision = handle.Current;
            Attach(handle);
            if (refreshCaches)
            {
                _ = ChartRefresher.Refresh(Chart, handle.Workbook, recalculate: true, CalculationTrigger.ChartRefresh, clearUnresolved: true);
                HasStaleCaches = false;
            }
            else if (StaleCacheTracker.Mark(Chart, handle.Workbook, null, 0, 0))
            {
                HasStaleCaches = true;
                _ = Presentation?.StaleChartData.Add(this);
            }
        });
    }

    /// <summary>Writes the workbook of the chart to a stream: the bytes as they were read when nothing changed (FR-CHM-347).</summary>
    /// <param name="destination">The stream.</param>
    /// <exception cref="ChartWorkbookException">The chart has no workbook, or its link cannot be resolved.</exception>
    public void CopyWorkbookTo(Stream destination)
    {
        ArgumentNullException.ThrowIfNull(destination);
        SyncWorkbook();
        byte[]? bytes;
        if (_sourceKind == ChartDataSourceKind.ExternalWorkbook)
        {
            bytes = ResolveLink();
            if (bytes is null)
            {
                Fail(DiagnosticDescriptors.ExternalWorkbookUnresolved, "The linked workbook could not be opened through the resource resolver.");
                return;
            }
        }
        else
        {
            bytes = WriteChangedWorkbook(NewScope()) ?? ReadWorkbookBytes();
            if (bytes is null)
            {
                ChartWorkbook workbook = GetWorkbook();
                using OperationScope scope = NewScope();
                bytes = Write(workbook, scope);
                scope.Complete();
            }
        }

        destination.Write(bytes);
    }

    /// <summary>
    /// Builds a workbook from the caches and literal values of a chart that has none that can be used (FR-CHM-255). Literal values are then references to the cells that hold them.
    /// A chart with a readable workbook stays as it is.
    /// </summary>
    /// <exception cref="InvalidOperationException">The workbook of the chart is linked.</exception>
    public void CreateWorkbookFromCaches()
    {
        if (_sourceKind == ChartDataSourceKind.ExternalWorkbook)
        {
            throw new InvalidOperationException("The workbook of the chart is linked. Embed it instead.");
        }

        if (_sourceKind == ChartDataSourceKind.EmbeddedWorkbook && _recoveredRevision is null && (_handle is not null || IsReadable(ReadWorkbookBytes())))
        {
            return;
        }

        Change(() =>
        {
            RecoveredWorkbook recovered = WorkbookRecovery.Build(Chart, Options, includeLiterals: true);
            byte[] built;
            using (OperationScope scope = NewScope())
            {
                built = Write(recovered.Workbook, scope);
                scope.Complete();
            }

            Apply(recovered.Rewrites);
            SetSource(ChartDataSourceKind.EmbeddedWorkbook, Spreadsheet.WorkbookFormat.Xlsx, null, built);
        });
    }

    /// <summary>
    /// Takes the workbook or the link to one away from the chart. The caches keep what the chart shows, after stale ones were written from the cells, and the references keep their
    /// cells but lose the names of linked files. The next save writes the chart without a workbook, so nothing that was only in the cells is in the file.
    /// </summary>
    /// <returns><see langword="false"/> when the chart has neither, or when its part could not be read and is kept as it is.</returns>
    internal bool RemoveWorkbook()
    {
        if (_sourceKind == ChartDataSourceKind.None || !Chart.IsReadable)
        {
            return false;
        }

        Change(() =>
        {
            if (HasStaleCaches && _handle is not null)
            {
                _ = RefreshFor(new ChartRefreshOptions(), CalculationTrigger.SaveRefresh);
            }

            foreach (ChartElement holder in ChartReferences.GetAll(Chart))
            {
                if (ChartReferences.GetFormula(holder) is { } formula && WorkbookQualifiers.Remove(formula) is var local && !string.Equals(local, formula, StringComparison.Ordinal))
                {
                    ChartReferences.SetFormula(holder, local);
                }
            }

            AutoUpdate = false;
            SetSource(ChartDataSourceKind.None, null, null, null);
        });
        return true;
    }

    /// <summary>Gives the chart an embedded workbook whose cells its caches show already: nothing is refreshed and nothing becomes stale.</summary>
    /// <param name="package">The bytes of an xlsx package.</param>
    internal void AttachWorkbook(byte[] package)
    {
        Change(() =>
        {
            AutoUpdate = false;
            SetSource(ChartDataSourceKind.EmbeddedWorkbook, Spreadsheet.WorkbookFormat.Xlsx, null, package);
        });
    }

    /// <summary>Gives the chart the date system that was set on it, so that the workbook agrees (FR-CHM-348).</summary>
    internal void ApplyDateSystem()
    {
        if (IsRefreshing || _sourceKind != ChartDataSourceKind.EmbeddedWorkbook || ChartOrNull is not { } chart || (_handle is null && _open is null))
        {
            return;
        }

        if (_handle is null)
        {
            if (!IsReadable(ReadWorkbookBytes()))
            {
                return;
            }

            Load(checkDates: false);
        }

        SyncWorkbook();
        ChartWorkbook workbook = _handle!.Workbook;
        DateSystem system = DateSystemSync.Of(chart);
        if (workbook.DateSystem != system && !workbook.IsReadOnly)
        {
            // An edit of the workbook, so that an undo takes it back with the flag of the chart.
            BeginWorkbookEdit().DateSystem = system;
            _editedDirectly = true;
        }
    }

    /// <summary>Writes the stale caches before a save.</summary>
    internal void RefreshForSave()
    {
        if (_handle is not null)
        {
            _ = RefreshFor(new ChartRefreshOptions(), CalculationTrigger.SaveRefresh);
        }
    }

    private ChartRefreshResult RefreshFor(ChartRefreshOptions options, CalculationTrigger trigger, CancellationToken cancellationToken = default)
    {
        Chart chart = Chart;
        if (!chart.IsReadable)
        {
            throw new InvalidOperationException("The chart was not read, so its data cannot be refreshed.");
        }

        var result = new ChartRefreshResult(0, false);
        if (_sourceKind == ChartDataSourceKind.ExternalWorkbook)
        {
            SyncWorkbook();
            if (_handle is null && !TryOpenLinked())
            {
                return result;
            }
        }
        else if (!WorkbookRecovery.HasReferences(chart))
        {
            return result;
        }

        ChartWorkbook workbook = GetWorkbook();
        Change(() => result = ChartRefresher.Refresh(chart, workbook, options.Recalculate, trigger, cancellationToken: cancellationToken));
        HasStaleCaches = false;
        _ = Presentation?.StaleChartData.Remove(this);
        return result;
    }

    // One change of the presentation; an exception leaves everything as it was.
    private void Change(Action change)
    {
        void Run()
        {
            using var batch = ChangeBatch.Begin(this);
            change();
        }

        if (Presentation is { } presentation)
        {
            ImportTransaction.Run(presentation, _ => Run());
        }
        else
        {
            Run();
        }
    }

    private static void Apply(IReadOnlyList<(ChartElement Holder, string Formula)> rewrites)
    {
        foreach ((ChartElement holder, string formula) in rewrites)
        {
            ChartReferences.SetFormula(holder, formula);
        }
    }

    // Another workbook takes the place of the one of the chart.
    private void SetSource(ChartDataSourceKind kind, WorkbookFormat? format, Uri? external, byte[]? bytes)
    {
        ModelProperty.WillSet(this, ref _sourceKind);
        ModelProperty.WillSet(this, ref _workbookFormat);
        ModelProperty.WillSet(this, ref _externalWorkbook);
        ModelProperty.WillSet(this, ref _open);
        ModelProperty.WillSet(this, ref _handle);
        ModelProperty.WillSet(this, ref _revision);
        ModelProperty.WillSet(this, ref _recoveredRevision);
        ModelProperty.WillSet(this, ref _isRelinked);
        _sourceKind = kind;
        _workbookFormat = format;
        _externalWorkbook = external;
        _open = bytes is null ? null : () => new MemoryStream(bytes, writable: false);
        _handle = null;
        _revision = null;
        _recoveredRevision = null;
        _pendingRewrites = null;
        _isRelinked = true;
        MarkChanged();
        OnChanged(ChangeKind.Property);
    }

    private byte[]? ResolveLink()
    {
        if (_externalWorkbook is not { } target)
        {
            return null;
        }

        using OperationScope scope = NewScope();
        return ExternalWorkbookLink.Resolve(Presentation, target.OriginalString, _partName, scope);
    }

    // Opens the linked workbook read-only. A link that cannot be resolved is reported once for the chart, whose caches stay (FR-CHM-344).
    private bool TryOpenLinked()
    {
        if (ResolveLink() is { } bytes)
        {
            _ = TryRead(bytes, out ChartWorkbookHandle? handle, out WorkbookFormat format);
            if (handle is not null)
            {
                handle.Workbook.IsReadOnly = true;
                _workbookFormat ??= format;
                _revision = handle.Current;
                Attach(handle);
                return true;
            }
        }

        Report(DiagnosticDescriptors.ExternalWorkbookUnresolved, "externalData");
        return false;
    }

    private bool IsReadable(byte[]? bytes)
    {
        if (bytes is null)
        {
            return false;
        }

        _ = TryRead(bytes, out ChartWorkbookHandle? handle, out _);
        handle?.Scope.Dispose();
        return handle is not null;
    }

    private byte[] ReadLimited(Stream source)
    {
        ResourceLimits limits = Presentation?.Slides.Limits ?? ResourceLimits.Server;
        using var bytes = new MemoryStream();
        byte[] buffer = new byte[81920];
        int read;
        while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
        {
            if (bytes.Length + read > limits.MaxInputBytes)
            {
                Reporter.ThrowLimitExceeded(LimitIds.MaxInputBytes, limits.MaxInputBytes, bytes.Length + read);
            }

            bytes.Write(buffer, 0, read);
        }

        return bytes.ToArray();
    }

    private static WorkbookFormat? FormatOfName(string target)
    {
        int dot = target.LastIndexOf('.');
        return (dot < 0 ? string.Empty : target[(dot + 1)..].ToUpperInvariant()) switch
        {
            "XLSX" => Spreadsheet.WorkbookFormat.Xlsx,
            "XLSM" => Spreadsheet.WorkbookFormat.Xlsm,
            "XLTX" => Spreadsheet.WorkbookFormat.Xltx,
            "XLTM" => Spreadsheet.WorkbookFormat.Xltm,
            "XLSB" => Spreadsheet.WorkbookFormat.Xlsb,
            "XLS" => Spreadsheet.WorkbookFormat.LegacyBiff,
            _ => Spreadsheet.WorkbookFormat.Unknown,
        };
    }
}
