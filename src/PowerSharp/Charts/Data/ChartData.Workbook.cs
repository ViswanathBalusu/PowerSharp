// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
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

    /// <summary>Gets or sets the revision before the last edit of the workbook, for a chart outside of a presentation.</summary>
    internal ChartWorkbookRevision? PreviousRevision { get; set; }

    /// <summary>Gets the edit that is running, or <see langword="null"/>.</summary>
    internal ChartDataEditor? Editor { get; set; }

    /// <summary>Gets the reporter for what an edit finds.</summary>
    internal DiagnosticsReporter Reporter => Presentation?.EditDiagnostics ?? new DiagnosticsReporter(DiagnosticsSinks.Null);

    /// <summary>
    /// Gets the workbook with the data of the chart (FR-CHM-270). The first call reads it; the later ones give the same one. A cell that is changed in it is saved with
    /// the presentation, but the chart shows it only after the data is set through the chart.
    /// </summary>
    /// <returns>The workbook.</returns>
    /// <exception cref="ChartWorkbookException">The chart has no workbook in the presentation, or it cannot be read: it is damaged, encrypted or in a binary format.</exception>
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

    /// <summary>Gives the function that opens the bytes of the embedded workbook.</summary>
    /// <param name="open">The function.</param>
    internal void LoadWorkbookSource(Func<Stream>? open)
    {
        _open = open;
    }

    /// <summary>Opens the workbook for an edit, whose changes to the cells an undo takes back. A chart without a workbook gets a new one.</summary>
    /// <returns>The workbook.</returns>
    internal ChartWorkbook BeginWorkbookEdit()
    {
        if (_sourceKind == ChartDataSourceKind.None && _handle is null && _open is null)
        {
            Create();
            return _handle!.Workbook;
        }

        ChartWorkbook workbook = GetWorkbook();
        ChartWorkbookHandle handle = _handle!;
        handle.Current.State = workbook.CaptureState();
        var next = new ChartWorkbookRevision();
        PreviousRevision = handle.Current;
        ModelJournal.UnversionedFieldChanging(this, ref _revision);
        _revision = next;
        handle.Current = next;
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
        return _handle is { } handle && WorkbookPackageWriter.IsModified(handle.Workbook) ? Write(handle.Workbook, scope) : null;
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

    private void Load()
    {
        if (_sourceKind == ChartDataSourceKind.ExternalWorkbook)
        {
            Fail(DiagnosticDescriptors.ExternalWorkbookUnresolved, "The workbook of the chart is linked, not embedded, and linked workbooks are not opened.");
        }

        if (ReadWorkbookBytes() is not { } bytes)
        {
            Fail(DiagnosticDescriptors.WorkbookMissingOrCorrupt, "The chart has no embedded workbook.");
            return;
        }

        // The worksheets are read when they are first used, so the scope stays open as long as the workbook.
        OperationScope scope = NewScope();
        WorkbookReadResult result = WorkbookPackageReader.Read(new MemoryStream(bytes, writable: false), Options, scope);
        if (result.Workbook is not { } workbook)
        {
            scope.Dispose();
            if (result.Status == WorkbookReadStatus.NotEditable)
            {
                Fail(DiagnosticDescriptors.WorkbookNotEditable, "The embedded workbook has the format " + result.Format + ", whose cells cannot be read.");
            }

            Fail(DiagnosticDescriptors.WorkbookMissingOrCorrupt, "The embedded workbook cannot be read.");
            return;
        }

        _workbookFormat ??= result.Format;
        _revision = new ChartWorkbookRevision();
        Attach(new ChartWorkbookHandle(workbook, scope, _revision));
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
            Changed();
        }

        public void OnWorksheetCleared(Worksheet worksheet)
        {
            Changed();
        }

        public void OnWorksheetAdded(Worksheet worksheet)
        {
            Changed();
        }

        public void OnWorksheetRenamed(Worksheet worksheet, string oldName)
        {
            Changed();
        }

        public void OnDefinedNameChanged(DefinedName name, bool added)
        {
            Changed();
        }

        public void OnWorksheetStructureChanged(Worksheet worksheet, WorksheetStructureEdit edit)
        {
            Changed();
        }

        private void Changed()
        {
            if (data.Editor is null)
            {
                data.MarkChanged();
                data.OnChanged(ChangeKind.Property);
            }
        }
    }
}
