// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Export.Pdf.Navigation;
using PowerSharp.Export.Pdf.Structure;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Export;

namespace PowerSharp.Export.Pdf;

/// <summary>
/// The pages of one export on their way from scene construction to the writer (spec 27 section 6.2, FR-PDF-430 to FR-PDF-434). Up to
/// <see cref="ExportRuntimeOptions.MaxDegreeOfParallelism"/> pages are built ahead in a bounded queue while the pages are written strictly
/// in order, and a display list is not referred to after its page is written.
/// </summary>
internal sealed class PdfExportPipeline : IDisposable
{
    private readonly IEnumerator<PdfSourcePage> _pages;
    private readonly ExportRuntimeOptions _runtime;
    private readonly int _pageCount;
    private readonly CancellationToken _ct;
    private readonly IReadOnlyList<PageRef> _refs;
    private readonly bool _gatherNotes;
    private readonly PdfPageExtras _extras;
    private PdfSourcePage _current;

    /// <summary>Initializes a new instance and builds the first page.</summary>
    /// <param name="source">The pages.</param>
    /// <param name="options">The options of the export.</param>
    /// <param name="extras">The files and annotations of the pages.</param>
    /// <param name="ct">A token that cancels the work.</param>
    public PdfExportPipeline(PdfPageSource source, PdfExportOptions options, PdfPageExtras extras, CancellationToken ct)
    {
        _extras = extras;
        _runtime = options.Runtime;
        _refs = source.Pages;
        _gatherNotes = options.Accessibility.TagNotesAsAside;
        _pageCount = source.Pages.Count;
        _ct = ct;
        _pages = source.Build(ct).GetEnumerator();
        HasPage = MoveNext();
    }

    /// <summary>Gets a value that tells whether a page is to be written.</summary>
    public bool HasPage { get; private set; }

    /// <summary>Gets the number of pages written.</summary>
    public int Written { get; private set; }

    /// <summary>Writes the current page and builds the next one.</summary>
    /// <param name="writer">The open writer.</param>
    /// <param name="navigation">The links of the document.</param>
    /// <param name="planner">The settings of the fallback planner.</param>
    /// <returns>Whether another page is to be written.</returns>
    public bool WriteNext(PdfDocumentWriter writer, PdfNavigation navigation, PlannerOptions planner)
    {
        _ct.ThrowIfCancellationRequested();
        Write(writer, navigation, planner);
        _current = default;
        Written++;
        if (Written == 1)
        {
            // NFR-PDF-010: the header and the first page reach the output before the next page is built.
            writer.Flush();
        }

        Report(Written, ExportProgress.WritePhase);
        HasPage = MoveNext();
        return HasPage;
    }

    /// <summary>Reports progress.</summary>
    /// <param name="pagesDone">The pages that have completed the phase.</param>
    /// <param name="phase">The phase.</param>
    public void Report(int pagesDone, string phase)
    {
        _runtime.Progress?.Report(new ExportProgress(pagesDone, _pageCount, phase));
    }

    public void Dispose()
    {
        _current = default;
        _pages.Dispose();
    }

    private void Write(PdfDocumentWriter writer, PdfNavigation navigation, PlannerOptions planner)
    {
        PdfSourcePage page = _current;
        long timer = PowerSharpTelemetry.StartOperationTimer();
        using Activity? activity = PdfTelemetry.StartPage(Written);
        int islands = writer.RasterIslandCount;

        // The resolution is per inch of the page, which has UserUnit points to the unit.
        PlannerOptions scaled = page.UserUnit == 1 ? planner : planner with { IslandDpi = (float)(planner.EffectiveIslandDpi * page.UserUnit) };
        DisplayList list = writer.PrepareForProfile(page.DisplayList, scaled.EffectiveIslandDpi, scaled.Limits, _ct);
        DisplayList planned = FallbackRewriter.Rewrite(FallbackPlanner.Plan(list, writer.Capabilities), scaled);
        writer.NextPageLinks = navigation.GetLinks(writer, page, Written);
        navigation.SetTransition(writer, Written);
        writer.NextPageIsArtifact = _refs[Written].IsBeforeLastStep;
        _extras.Prepare(writer, Written, planned.PageSize.Height, page.UserUnit);
        writer.RenderScaledPage(planned, page.UserUnit, _ct);
        if (_gatherNotes && writer.Structure is { } structure && _refs[Written].Kind == ScenePageKind.NotesPage)
        {
            LayoutPageTagging.GatherNotes(structure);
        }

        PdfTelemetry.PageWritten(activity, timer, writer.RasterIslandCount - islands);
    }

    private bool MoveNext()
    {
        _ct.ThrowIfCancellationRequested();
        if (!_pages.MoveNext())
        {
            return false;
        }

        _current = _pages.Current;
        Report(Written + 1, ExportProgress.ScenePhase);
        return true;
    }
}

/// <summary>
/// The stream of an asynchronous export: the writer writes synchronously into a buffer that goes to the stream of the caller with
/// <see cref="Stream.WriteAsync(ReadOnlyMemory{byte}, CancellationToken)"/> only, between the pages and whenever it would hold more than
/// <see cref="Limit"/> bytes (FR-PDF-006, FR-PDF-434). The writer runs on the thread pool, which may wait for a write.
/// </summary>
/// <param name="output">The stream of the caller. It is not closed.</param>
/// <param name="ct">A token that cancels the writes.</param>
internal sealed class PdfAsyncBridgeStream(Stream output, CancellationToken ct) : Stream
{
    /// <summary>The largest number of bytes that wait for the stream of the caller.</summary>
    public const int Limit = 1 << 20;

    private readonly MemoryStream _buffer = new();

    public override bool CanRead => false;

    public override bool CanSeek => false;

    public override bool CanWrite => true;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override void Write(ReadOnlySpan<byte> buffer)
    {
        if (_buffer.Length + buffer.Length > Limit)
        {
            Drain();
        }

        _buffer.Write(buffer);
        if (_buffer.Length >= Limit)
        {
            Drain();
        }
    }

    public override void Write(byte[] buffer, int offset, int count)
    {
        Write(buffer.AsSpan(offset, count));
    }

    /// <summary>Does nothing: <see cref="DrainAsync"/> hands the bytes on.</summary>
    public override void Flush()
    {
    }

    /// <summary>Writes the waiting bytes to the stream of the caller.</summary>
    /// <returns>A task of the write.</returns>
    public async ValueTask DrainAsync()
    {
        if (_buffer.Length > 0)
        {
            await output.WriteAsync(_buffer.GetBuffer().AsMemory(0, (int)_buffer.Length), ct).ConfigureAwait(false);
            _buffer.SetLength(0);
        }
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        throw new NotSupportedException();
    }

    public override long Seek(long offset, SeekOrigin origin)
    {
        throw new NotSupportedException();
    }

    public override void SetLength(long value)
    {
        throw new NotSupportedException();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _buffer.Dispose();
        }

        base.Dispose(disposing);
    }

    private void Drain()
    {
        DrainAsync().AsTask().GetAwaiter().GetResult();
    }
}
