// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Spreadsheet;
using PowerSharp.Spreadsheet.Formulas;
using PowerSharp.Spreadsheet.Package;

namespace PowerSharp.Charts;

/// <summary>The workbook at one point of the history of a chart. The state is taken when the workbook leaves the point.</summary>
internal sealed class ChartWorkbookRevision
{
    internal WorkbookState? State { get; set; }
}

/// <summary>An open workbook of a chart, with the revision whose content it has now.</summary>
internal sealed class ChartWorkbookHandle(ChartWorkbook workbook, OperationScope scope, ChartWorkbookRevision current)
{
    internal ChartWorkbook Workbook => workbook;

    internal OperationScope Scope => scope;

    internal ChartWorkbookRevision Current { get; set; } = current;
}

public sealed partial class ChartData
{
    private readonly Lock _gate = new();
    private Func<Stream>? _open;
    private ChartWorkbookHandle? _handle;

    // The journal restores this field; SyncWorkbook then brings the cells after it.
    private ChartWorkbookRevision? _revision;

    // What a workbook that was built from the caches needs when its cells are edited (FR-CHM-343).
    private ChartWorkbookRevision? _recoveredRevision;
    private IReadOnlyList<(ChartElement Holder, string Formula)>? _pendingRewrites;
    private bool _editedDirectly;

    // The relationship of the part no longer leads to the workbook of the chart.
    private bool _isRelinked;
    private bool _isFromFile;
    private string? _partName;

    /// <summary>Gets or sets the revision before the last edit of the workbook, for a chart outside of a presentation.</summary>
    internal ChartWorkbookRevision? PreviousRevision { get; set; }

    /// <summary>Gets the edit that is running, or <see langword="null"/>.</summary>
    internal ChartDataEditor? Editor { get; set; }

    /// <summary>Gets the reporter for what an edit finds.</summary>
    internal DiagnosticsReporter Reporter => Presentation?.EditDiagnostics ?? new DiagnosticsReporter(DiagnosticsSinks.Null);

    /// <summary>Gets a value indicating whether the workbook of the chart was built from its caches, because the presentation has none that can be read (FR-CHM-343).</summary>
    public bool IsWorkbookRecovered => _recoveredRevision is not null;

    /// <summary>Gets or sets a value indicating whether the caches are being written from the cells, which no listener takes for an edit.</summary>
    internal bool IsRefreshing { get; set; }

    /// <summary>Gets or sets a value indicating whether cells changed after the caches were written.</summary>
    internal bool HasStaleCaches { get; set; }

    /// <summary>Gets a value indicating whether a save has to make a new relationship for the workbook.</summary>
    internal bool NeedsNewRelationship => _isRelinked || IsRecoveredAndEdited;

    /// <summary>Gets the name of the chart part that the chart was read from, or <see langword="null"/>.</summary>
    internal string? PartName => _partName;

    private bool IsRecoveredAndEdited => _recoveredRevision is not null && (_editedDirectly || !ReferenceEquals(_revision, _recoveredRevision));

    /// <summary>
    /// Gets the workbook with the data of the chart (FR-CHM-270). The first call reads it; the later ones give the same one. A cell that is changed in it is saved with
    /// the presentation, but the chart shows it only after the data is set through the chart.
    /// </summary>
    /// <returns>The workbook.</returns>
    /// <remarks>
    /// A workbook that is missing, damaged or in a format that cannot be edited is rebuilt from the caches (<see cref="ChartWorkbookOptions.RecoverWorkbookFromCache"/>). It
    /// takes the place of the one in the presentation only when its cells are edited. The workbook of a link is opened through the resource resolver of the load and is read-only.
    /// </remarks>
    /// <exception cref="ChartWorkbookException">The chart has no workbook and nothing to build one from, the workbook cannot be read and recovery is off, or the link cannot be resolved.</exception>
    public ChartWorkbook GetWorkbook()
    {
        lock (_gate)
        {
            if (_handle is null)
            {
                Load();
            }

            SyncWorkbook();
            return _handle!.Workbook;
        }
    }

    /// <summary>Gets a value indicating whether the workbook of the chart was read.</summary>
    internal bool IsWorkbookLoaded => _handle is not null;

    /// <summary>Gives the function that opens the bytes of the embedded workbook.</summary>
    /// <param name="open">The function.</param>
    internal void LoadWorkbookSource(Func<Stream>? open)
    {
        _open = open;
    }

    /// <summary>Reads the bytes of the embedded workbook now, because the package that has them is about to be closed.</summary>
    internal void DetachWorkbookSource()
    {
        if (ReadWorkbookBytes() is { } bytes)
        {
            _open = () => new MemoryStream(bytes, writable: false);
        }
    }

    /// <summary>Records that the chart was read from a part.</summary>
    /// <param name="partName">The name of the part.</param>
    internal void LoadPartName(string? partName)
    {
        _isFromFile = true;
        _partName = partName;
    }

    /// <summary>Opens the workbook for an edit, whose changes to the cells an undo takes back. A chart without a workbook gets a new one.</summary>
    /// <returns>The workbook.</returns>
    internal ChartWorkbook BeginWorkbookEdit()
    {
        if (_sourceKind == ChartDataSourceKind.None && _handle is null && _open is null && !((_isFromFile || _isRelinked) && ChartOrNull is { } chart && WorkbookRecovery.HasReferences(chart)))
        {
            Create();
            return _handle!.Workbook;
        }

        ChartWorkbook workbook = GetWorkbook();
        workbook.ThrowIfReadOnly();
        ChartWorkbookHandle handle = _handle!;
        handle.Current.State = workbook.CaptureState();
        var next = new ChartWorkbookRevision();
        PreviousRevision = handle.Current;
        ModelJournal.UnversionedFieldChanging(this, ref _revision);
        _revision = next;
        handle.Current = next;
        AdoptRecovered();
        return workbook;
    }

    /// <summary>Takes back the last edit of the workbook of a chart outside of a presentation.</summary>
    internal void UndoWorkbookEdit()
    {
        _revision = PreviousRevision ?? _revision;
        SyncWorkbook();
    }

    /// <summary>Brings the cells to the revision of the model, after an undo, a redo or a rollback.</summary>
    internal void SyncWorkbook()
    {
        if (_handle is not { } handle || _revision is not { } revision || ReferenceEquals(handle.Current, revision))
        {
            return;
        }

        handle.Current.State = handle.Workbook.CaptureState();
        if (revision.State is { } state)
        {
            handle.Workbook.RestoreState(state);
        }

        handle.Current = revision;
    }

    /// <summary>Gets the bytes of the workbook when they are not those of its part.</summary>
    /// <param name="scope">The save.</param>
    /// <returns>The bytes, or <see langword="null"/>.</returns>
    internal byte[]? WriteChangedWorkbook(OperationScope scope)
    {
        SyncWorkbook();
        if (_sourceKind == ChartDataSourceKind.ExternalWorkbook || (_recoveredRevision is not null && !IsRecoveredAndEdited))
        {
            return null;
        }

        return _handle is { } handle && (_recoveredRevision is not null || WorkbookPackageWriter.IsModified(handle.Workbook)) ? Write(handle.Workbook, scope) : null;
    }

    /// <summary>Gets the bytes of the embedded workbook with the changes of its cells, as a save writes it. The chart does not change.</summary>
    /// <returns>The bytes, or <see langword="null"/> when there are none.</returns>
    internal byte[]? ReadCurrentWorkbookBytes()
    {
        using OperationScope scope = NewScope();
        byte[]? bytes = WriteChangedWorkbook(scope) ?? ReadWorkbookBytes();
        scope.Complete();
        return bytes;
    }

    /// <summary>Gets the bytes of the workbook as they were read.</summary>
    /// <returns>The bytes, or <see langword="null"/> when there are none.</returns>
    internal byte[]? ReadWorkbookBytes()
    {
        if (_open is null)
        {
            return null;
        }

        using Stream stream = _open();
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        return bytes.ToArray();
    }

    // The writer reports its own progress, so it gets a scope of its own.
    private static byte[] Write(ChartWorkbook workbook, OperationScope scope)
    {
        using OperationScope own = scope.BeginNested();
        byte[] bytes = WorkbookPackageWriter.Write(workbook, own);
        own.Complete();
        return bytes;
    }

    private void Load(bool checkDates = true)
    {
        if (_sourceKind == ChartDataSourceKind.ExternalWorkbook)
        {
            if (!TryOpenLinked())
            {
                Fail(DiagnosticDescriptors.ExternalWorkbookUnresolved, "The linked workbook could not be opened through the resource resolver.");
            }

            return;
        }

        DiagnosticDescriptor problem = DiagnosticDescriptors.WorkbookMissingOrCorrupt;
        string message = "The chart has no embedded workbook.";
        if (ReadWorkbookBytes() is { } bytes)
        {
            WorkbookReadStatus status = TryRead(bytes, out ChartWorkbookHandle? handle, out WorkbookFormat format);
            if (handle is not null)
            {
                _workbookFormat ??= format;
                _revision = handle.Current;
                Attach(handle);
                if (checkDates && ChartOrNull is { } owner && DateSystemSync.Of(owner) != handle.Workbook.DateSystem)
                {
                    Report(DiagnosticDescriptors.Date1904Mismatch, "date1904");
                }

                return;
            }

            message = "The embedded workbook cannot be read.";
            if (status == WorkbookReadStatus.NotEditable)
            {
                problem = DiagnosticDescriptors.WorkbookNotEditable;
                message = "The embedded workbook has the format " + format + ", whose cells cannot be read.";
            }
        }
        else if (_sourceKind == ChartDataSourceKind.None && !((_isFromFile || _isRelinked) && ChartOrNull is { } unbacked && WorkbookRecovery.HasReferences(unbacked)))
        {
            Fail(problem, message);
        }

        if (!Options.RecoverWorkbookFromCache || ChartOrNull is not { } chart)
        {
            Fail(problem, message);
            return;
        }

        Report(problem, "externalData");
        RecoveredWorkbook recovered = WorkbookRecovery.Build(chart, Options, includeLiterals: false);
        _revision = new ChartWorkbookRevision();
        _recoveredRevision = _revision;
        _pendingRewrites = recovered.Rewrites;
        _editedDirectly = false;
        Attach(new ChartWorkbookHandle(recovered.Workbook, NewScope(), _revision));
    }

    // The scope stays open as long as the workbook, because the worksheets are read when they are first used.
    private WorkbookReadStatus TryRead(byte[] bytes, out ChartWorkbookHandle? handle, out WorkbookFormat format)
    {
        handle = null;
        format = Spreadsheet.WorkbookFormat.Unknown;
        OperationScope scope = NewScope();
        WorkbookReadResult result;
        try
        {
            result = WorkbookPackageReader.Read(new MemoryStream(bytes, writable: false), Options, scope, new DiagnosticLocation(PartName: PartNameOrDefault, XmlPath: "/c:chartSpace/c:externalData"));
        }
        catch (CorruptDocumentException)
        {
            scope.Dispose();
            return WorkbookReadStatus.Unreadable;
        }

        format = result.Format;
        if (result.Workbook is not { } workbook)
        {
            scope.Dispose();
            return result.Status;
        }

        handle = new ChartWorkbookHandle(workbook, scope, new ChartWorkbookRevision());
        return result.Status;
    }

    // The cells of a recovered workbook were edited: it takes the place of what the presentation had.
    private void AdoptRecovered()
    {
        if (_recoveredRevision is null)
        {
            return;
        }

        if (_sourceKind != ChartDataSourceKind.EmbeddedWorkbook || _workbookFormat != Spreadsheet.WorkbookFormat.Xlsx)
        {
            ModelProperty.WillSet(this, ref _sourceKind);
            ModelProperty.WillSet(this, ref _workbookFormat);
            _sourceKind = ChartDataSourceKind.EmbeddedWorkbook;
            _workbookFormat = Spreadsheet.WorkbookFormat.Xlsx;
        }

        if (_pendingRewrites is { Count: > 0 } rewrites)
        {
            _pendingRewrites = null;
            foreach ((ChartElement holder, string formula) in rewrites)
            {
                ChartReferences.SetFormula(holder, formula);
            }
        }
    }

    // The part of a new chart has no name yet.
    private string PartNameOrDefault => _partName ?? "/ppt/charts/chart.xml";

    private void Report(DiagnosticDescriptor descriptor, string element)
    {
        ChartDiagnostics.Report(Reporter, descriptor, PartNameOrDefault, "/c:chartSpace/c:" + element, (_partName ?? GetHashCode().ToString(CultureInfo.InvariantCulture)) + "|" + descriptor.Code);
    }

    private void Create()
    {
        ChartWorkbook workbook = NewWorkbookTemplate.Create(Options, ChartOrNull is { Date1904: true } ? DateSystem.Excel1904 : DateSystem.Excel1900);
        ModelProperty.WillSet(this, ref _sourceKind);
        ModelProperty.WillSet(this, ref _workbookFormat);
        ModelProperty.WillSet(this, ref _handle);
        ModelProperty.WillSet(this, ref _revision);
        _sourceKind = ChartDataSourceKind.EmbeddedWorkbook;
        _workbookFormat = Spreadsheet.WorkbookFormat.Xlsx;
        _revision = new ChartWorkbookRevision();
        Attach(new ChartWorkbookHandle(workbook, NewScope(), _revision));
        OnChanged(ChangeKind.Property);
    }

    private void Attach(ChartWorkbookHandle handle)
    {
        var link = new WorkbookLink(this);
        handle.Workbook.AddReferenceHolder(link);
        handle.Workbook.AddChangeListener(link);
        DateSystemSync.Follow(this, handle.Workbook);
        _handle = handle;
    }

    private ChartWorkbookOptions Options => Presentation?.ChartOptions ?? ChartWorkbookOptions.Default;

    private OperationScope NewScope()
    {
        return new OperationScope(Presentation?.Slides.Limits ?? ResourceLimits.Server, Reporter);
    }

    private void Fail(DiagnosticDescriptor descriptor, string message)
    {
        Reporter.ReportAndThrow(
            new Diagnostic { Code = descriptor.Code, Severity = DiagnosticSeverity.Error, Category = descriptor.Category, Message = message },
            new ChartWorkbookException(descriptor.Code, message));
    }

    // Edits that the caller makes in the workbook itself.
    private sealed class WorkbookLink(ChartData data) : IWorkbookReferenceHolder, IWorkbookChangeListener
    {
        public void RewriteReferences(ReferenceRewriter rewriter)
        {
            if (data.ChartOrNull is not { } chart)
            {
                return;
            }

            using var batch = ChangeBatch.Begin(data);
            foreach (ChartElement holder in ChartReferences.GetAll(chart))
            {
                if (ChartReferences.GetFormula(holder) is { } formula)
                {
                    string rewritten = rewriter.RewriteChartReference(formula);
                    if (!string.Equals(rewritten, formula, StringComparison.Ordinal))
                    {
                        ChartReferences.SetFormula(holder, rewritten);
                    }
                }
            }
        }

        public void OnCellChanged(Worksheet worksheet, int row, int column, WorkbookCellChange change)
        {
            Changed(worksheet, row, column, stale: true);
        }

        public void OnWorksheetCleared(Worksheet worksheet)
        {
            Changed(null, 0, 0, stale: true);
        }

        public void OnWorksheetAdded(Worksheet worksheet)
        {
            Changed(null, 0, 0, stale: false);
        }

        public void OnWorksheetRenamed(Worksheet worksheet, string oldName)
        {
            Changed(null, 0, 0, stale: false);
        }

        public void OnDefinedNameChanged(DefinedName name, bool added)
        {
            Changed(null, 0, 0, stale: true);
        }

        public void OnWorksheetStructureChanged(Worksheet worksheet, WorksheetStructureEdit edit)
        {
            Changed(null, 0, 0, stale: true);
        }

        private void Changed(Worksheet? sheet, int row, int column, bool stale)
        {
            if (data.Editor is not null || data.IsRefreshing || data._handle is not { } handle)
            {
                return;
            }

            data._editedDirectly = true;
            data.AdoptRecovered();
            if (stale && data.ChartOrNull is { } chart && StaleCacheTracker.Mark(chart, handle.Workbook, sheet, row, column))
            {
                data.HasStaleCaches = true;
                _ = data.Presentation?.StaleChartData.Add(data);
            }

            data.MarkChanged();
            data.OnChanged(ChangeKind.Property);
        }
    }
}
