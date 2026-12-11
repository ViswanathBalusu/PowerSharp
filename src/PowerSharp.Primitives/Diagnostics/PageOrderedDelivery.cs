// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.ComponentModel;
using System.Threading;

namespace PowerSharp.Primitives.Diagnostics;

/// <summary>
/// Delivers the diagnostics of parallel page workers to a <see cref="DiagnosticsReporter"/> in a deterministic order: by page index,
/// then by raise order within the page, each page's batch at the end of the page once every earlier page has finished
/// (spec 05 section 6.1, FR-DIA-047, FR-DIA-050, TR-DIA-002).
/// </summary>
/// <remarks>
/// <para>
/// A worker that renders (or exports, or lints) page <c>i</c> calls <see cref="BeginPage"/> and raises its diagnostics on the
/// returned <see cref="Page"/>, which only buffers them; disposing the page ends it. The delivery runs the pipeline of the reporter
/// (suppression, severity override, minimum severity, de-duplication, per-code cap, total cap, telemetry, sink) on the buffered
/// diagnostics in page order, so what the sink receives, what is de-duplicated or capped, and the final
/// <see cref="DiagnosticSummary"/> are the same as in a sequential run that visits the pages in index order, whatever order the
/// threads finish in. Caps and de-duplication are therefore global and deterministic, and they run on the delivering thread, not on
/// the workers.
/// </para>
/// <para>
/// A page that has not been begun, or that is slow, holds back the delivery of the later pages, which stay buffered. A page that
/// will never be rendered (a hidden slide, a page outside the requested range) is passed to <see cref="Skip"/>. When the operation
/// ends early (cancellation, a failed page), <see cref="Complete"/> delivers every finished or open page that is left, in page
/// order. The delivery happens on the thread whose <see cref="Page.Complete"/>, <see cref="Skip"/> or <see cref="Complete"/> call
/// finished the earlier pages, one batch at a time under one lock, so the sink sees one diagnostic at a time.
/// </para>
/// <para>
/// Buffering is bounded: a page keeps at most <c>maxBufferedPerPage</c> diagnostics. Raises beyond that are merged into one
/// diagnostic per code and severity whose <see cref="Diagnostic.Occurrences"/> is their number, which keeps the counts of the
/// summary and bounds the memory to the limit per page plus a few diagnostics. The pages that wait for an earlier page hold their
/// buffers until it finishes.
/// </para>
/// <para>
/// The reporter's abort flag (<see cref="DiagnosticsReporter.IsAborted"/>) changes when a page's batch is delivered, not when the
/// worker raises, so a worker sees an abort only after the pages before it have finished.
/// </para>
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed class PageOrderedDelivery
{
    /// <summary>The default number of diagnostics that one page buffers before it merges further ones.</summary>
    public const int DefaultMaxBufferedPerPage = 10_000;

    private readonly Lock _gate = new();
    private readonly Lock _deliveryGate = new();
    private readonly DiagnosticsReporter _reporter;
    private readonly int _maxBufferedPerPage;
    private readonly PageState[] _states;
    private readonly Page?[] _pages;
    private int _next;
    private bool _closed;

    /// <summary>Initializes the delivery of the pages <c>0</c> to <c>pageCount - 1</c> to a reporter.</summary>
    /// <param name="reporter">The reporter of the operation; it receives the diagnostics in page order.</param>
    /// <param name="pageCount">How many pages the operation has; not negative.</param>
    /// <param name="maxBufferedPerPage">How many diagnostics a page buffers before it merges further ones; at least 1.</param>
    /// <exception cref="ArgumentNullException"><paramref name="reporter"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="pageCount"/> is negative or <paramref name="maxBufferedPerPage"/> is below 1.</exception>
    public PageOrderedDelivery(DiagnosticsReporter reporter, int pageCount, int maxBufferedPerPage = DefaultMaxBufferedPerPage)
    {
        ArgumentNullException.ThrowIfNull(reporter);
        ArgumentOutOfRangeException.ThrowIfNegative(pageCount);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxBufferedPerPage, 1);
        _reporter = reporter;
        _maxBufferedPerPage = maxBufferedPerPage;
        PageCount = pageCount;
        _states = new PageState[pageCount];
        _pages = new Page?[pageCount];
    }

    private enum PageState : byte
    {
        Pending,
        Open,
        Finished,
    }

    /// <summary>Gets how many pages the operation has.</summary>
    public int PageCount { get; }

    /// <summary>Gets how many pages, counted from page 0 without a gap, were delivered to the reporter.</summary>
    public int DeliveredPages => Volatile.Read(ref _next);

    /// <summary>Begins a page: the returned buffer collects the diagnostics that the worker of the page raises.</summary>
    /// <param name="pageIndex">The zero-based page index.</param>
    /// <returns>The page; dispose it (or call <see cref="Page.Complete"/>) when the worker is done with the page, also when it failed.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="pageIndex"/> is not in [0, <see cref="PageCount"/>).</exception>
    /// <exception cref="InvalidOperationException">The page was begun or skipped before, or <see cref="Complete"/> was called.</exception>
    public Page BeginPage(int pageIndex)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(pageIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(pageIndex, PageCount);
        lock (_gate)
        {
            if (_closed)
            {
                throw new InvalidOperationException("The page delivery was completed; no page can begin.");
            }

            if (_states[pageIndex] != PageState.Pending)
            {
                throw new InvalidOperationException("The page was already begun or skipped.");
            }

            var page = new Page(this, pageIndex);
            _states[pageIndex] = PageState.Open;
            _pages[pageIndex] = page;
            return page;
        }
    }

    /// <summary>Marks a page as having no diagnostics, so that the later pages need not wait for it.</summary>
    /// <param name="pageIndex">The zero-based page index.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="pageIndex"/> is not in [0, <see cref="PageCount"/>).</exception>
    /// <exception cref="InvalidOperationException">The page was begun or skipped before, or <see cref="Complete"/> was called.</exception>
    public void Skip(int pageIndex)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(pageIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(pageIndex, PageCount);
        lock (_gate)
        {
            if (_closed)
            {
                throw new InvalidOperationException("The page delivery was completed; no page can be skipped.");
            }

            if (_states[pageIndex] != PageState.Pending)
            {
                throw new InvalidOperationException("The page was already begun or skipped.");
            }

            _states[pageIndex] = PageState.Finished;
        }

        Drain();
    }

    /// <summary>
    /// Ends the delivery after all workers stopped: delivers the pages that are left, finished or still open, in page order, and
    /// rejects further pages. Pages that were never begun contribute nothing. Calling it again does nothing. Use it when the
    /// operation ended early; after a complete run every page was delivered already.
    /// </summary>
    /// <remarks>A worker that raises on an open page after this call gets an <see cref="ObjectDisposedException"/>.</remarks>
    public void Complete()
    {
        lock (_deliveryGate)
        {
            DrainLocked();
            lock (_gate)
            {
                _closed = true;
            }

            for (int index = _next; index < PageCount; index++)
            {
                Page? page;
                lock (_gate)
                {
                    page = _pages[index];
                    _pages[index] = null;
                    _states[index] = PageState.Finished;
                }

                if (page is not null)
                {
                    page.Deliver(_reporter);
                }
            }

            Volatile.Write(ref _next, PageCount);
        }
    }

    private void Finish(Page page)
    {
        lock (_gate)
        {
            if (_states[page.Index] == PageState.Open)
            {
                _states[page.Index] = PageState.Finished;
            }
        }

        Drain();
    }

    private void Drain()
    {
        lock (_deliveryGate)
        {
            DrainLocked();
        }
    }

    // Must hold _deliveryGate. Delivers the finished pages from the next undelivered one on, one at a time and outside _gate so that
    // workers keep raising while a sink runs; _next advances even when the reporter throws, so a batch is never delivered twice.
    private void DrainLocked()
    {
        while (true)
        {
            Page? page;
            lock (_gate)
            {
                if (_next >= PageCount || _states[_next] != PageState.Finished)
                {
                    return;
                }

                page = _pages[_next];
                _pages[_next] = null;
            }

            try
            {
                page?.Deliver(_reporter);
            }
            finally
            {
                Volatile.Write(ref _next, _next + 1);
            }
        }
    }

    /// <summary>
    /// The buffer of one page: raises are collected in raise order and handed to the reporter when the page's turn comes. A page
    /// belongs to the worker of the page, but it is safe to raise on it from several threads, which then interleave in some order.
    /// </summary>
    public sealed class Page : IDisposable
    {
        private readonly PageOrderedDelivery _owner;
        private readonly Lock _pageGate = new();
        private readonly List<Entry> _entries = [];
        private List<Overflow>? _overflow;
        private Dictionary<(DiagnosticCode Code, DiagnosticSeverity Severity), int>? _overflowIndex;
        private bool _sealed;

        internal Page(PageOrderedDelivery owner, int index)
        {
            _owner = owner;
            Index = index;
        }

        /// <summary>Gets the zero-based page index.</summary>
        public int Index { get; }

        /// <summary>Tells whether the reporter would deliver a diagnostic with a code and severity (FR-DIA-049); see <see cref="DiagnosticsReporter.IsEnabled(DiagnosticCode, DiagnosticSeverity)"/>.</summary>
        /// <param name="code">The code the raise site is about to report.</param>
        /// <param name="severity">The severity the raise site is about to report, before any override.</param>
        /// <returns><see langword="true"/> when the raise site should build and report the diagnostic.</returns>
        public bool IsEnabled(DiagnosticCode code, DiagnosticSeverity severity)
        {
            return _owner._reporter.IsEnabled(code, severity);
        }

        /// <summary>Tells whether the reporter would deliver a diagnostic of a descriptor at its default severity (FR-DIA-049).</summary>
        /// <param name="descriptor">The descriptor of the diagnostic the raise site is about to report.</param>
        /// <returns><see langword="true"/> when the raise site should build and report the diagnostic.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="descriptor"/> is <see langword="null"/>.</exception>
        public bool IsEnabled(DiagnosticDescriptor descriptor)
        {
            return _owner._reporter.IsEnabled(descriptor);
        }

        /// <summary>Buffers a diagnostic, de-duplicated by its message text when it is delivered.</summary>
        /// <param name="diagnostic">The diagnostic.</param>
        /// <exception cref="ArgumentNullException"><paramref name="diagnostic"/> is <see langword="null"/>.</exception>
        /// <exception cref="ObjectDisposedException">The page ended.</exception>
        public void Report(Diagnostic diagnostic)
        {
            Report(diagnostic, null);
        }

        /// <summary>Buffers a diagnostic with a raise-site de-duplication key (FR-DIA-042).</summary>
        /// <param name="diagnostic">The diagnostic.</param>
        /// <param name="deduplicationKey">The key that identifies repeats of the same problem, or <see langword="null"/> to use the message text.</param>
        /// <exception cref="ArgumentNullException"><paramref name="diagnostic"/> is <see langword="null"/>.</exception>
        /// <exception cref="ObjectDisposedException">The page ended.</exception>
        public void Report(Diagnostic diagnostic, string? deduplicationKey)
        {
            ArgumentNullException.ThrowIfNull(diagnostic);
            Add(new Entry(diagnostic, null, null, null, null, deduplicationKey));
        }

        /// <summary>
        /// Buffers a diagnostic of a descriptor at its default severity; the message is formatted only when the page is delivered
        /// and the reporter needs it.
        /// </summary>
        /// <param name="descriptor">The descriptor of the code.</param>
        /// <param name="location">Where the problem is, or <see langword="null"/>.</param>
        /// <param name="arguments">The template arguments, by placeholder name, as invariant strings; they are copied.</param>
        /// <param name="deduplicationKey">The raise-site de-duplication key, or <see langword="null"/> to use the message text.</param>
        /// <param name="elementRef">The canonical element reference, or <see langword="null"/>.</param>
        /// <exception cref="ArgumentNullException"><paramref name="descriptor"/> is <see langword="null"/>.</exception>
        /// <exception cref="ObjectDisposedException">The page ended.</exception>
        public void Report(
            DiagnosticDescriptor descriptor,
            DiagnosticLocation? location = null,
            ReadOnlySpan<KeyValuePair<string, string>> arguments = default,
            string? deduplicationKey = null,
            string? elementRef = null)
        {
            ArgumentNullException.ThrowIfNull(descriptor);
            Add(new Entry(null, descriptor, location, arguments.IsEmpty ? null : arguments.ToArray(), elementRef, deduplicationKey));
        }

        /// <summary>
        /// Ends the page: its diagnostics are delivered to the reporter as soon as every earlier page has ended, on this thread or
        /// on the thread that ends the last earlier page. Calling it again does nothing.
        /// </summary>
        public void Complete()
        {
            lock (_pageGate)
            {
                if (_sealed)
                {
                    return;
                }

                _sealed = true;
            }

            _owner.Finish(this);
        }

        /// <summary>Ends the page like <see cref="Complete"/>; it is safe in cleanup, so a page that failed still delivers what it raised.</summary>
        public void Dispose()
        {
            Complete();
        }

        // Called by the owner with the page's turn: seals the page (a raise after that throws) and runs its entries through the reporter.
        internal void Deliver(DiagnosticsReporter reporter)
        {
            Entry[] entries;
            Overflow[] overflow;
            lock (_pageGate)
            {
                _sealed = true;
                entries = [.. _entries];
                overflow = _overflow is null ? [] : [.. _overflow];
                _entries.Clear();
                _overflow = null;
                _overflowIndex = null;
            }

            foreach (Entry entry in entries)
            {
                Send(reporter, entry);
            }

            foreach (Overflow merged in overflow)
            {
                Diagnostic representative = ToDiagnostic(merged.First) with { Occurrences = ClampToInt(merged.Count) };
                reporter.Report(representative, merged.First.Key);
            }
        }

        private static void Send(DiagnosticsReporter reporter, Entry entry)
        {
            if (entry.Diagnostic is { } diagnostic)
            {
                reporter.Report(diagnostic, entry.Key);
            }
            else
            {
                reporter.Report(entry.Descriptor!, entry.Location, entry.Arguments, entry.Key, entry.ElementRef);
            }
        }

        private static Diagnostic ToDiagnostic(Entry entry)
        {
            if (entry.Diagnostic is { } diagnostic)
            {
                return diagnostic;
            }

            DiagnosticDescriptor descriptor = entry.Descriptor!;
            ImmutableArray<KeyValuePair<string, string>> arguments = entry.Arguments is { Length: > 0 } copied
                ? ImmutableArray.Create(copied)
                : ImmutableArray<KeyValuePair<string, string>>.Empty;
            return new Diagnostic
            {
                Code = descriptor.Code,
                Severity = descriptor.DefaultSeverity,
                Category = descriptor.Category,
                Message = descriptor.MessageTemplate.Format(arguments),
                Location = entry.Location,
                Arguments = arguments,
                ElementRef = entry.ElementRef,
                Occurrences = 1,
            };
        }

        private static int ClampToInt(long value)
        {
            return value > int.MaxValue ? int.MaxValue : (int)value;
        }

        private void Add(Entry entry)
        {
            lock (_pageGate)
            {
                ObjectDisposedException.ThrowIf(_sealed, this);
                if (_entries.Count < _owner._maxBufferedPerPage)
                {
                    _entries.Add(entry);
                    return;
                }

                // Beyond the limit: merge by code and severity, keeping the first raise as the representative.
                (DiagnosticCode Code, DiagnosticSeverity Severity) key = entry.Diagnostic is { } diagnostic
                    ? (diagnostic.Code, diagnostic.Severity)
                    : (entry.Descriptor!.Code, entry.Descriptor.DefaultSeverity);
                int occurrences = entry.Diagnostic?.Occurrences ?? 1;
                _overflow ??= [];
                _overflowIndex ??= [];
                if (_overflowIndex.TryGetValue(key, out int index))
                {
                    Overflow existing = _overflow[index];
                    _overflow[index] = existing with { Count = existing.Count > long.MaxValue / 2 ? existing.Count : existing.Count + occurrences };
                }
                else
                {
                    _overflowIndex[key] = _overflow.Count;
                    _overflow.Add(new Overflow(entry, occurrences));
                }
            }
        }

        private readonly record struct Entry(
            Diagnostic? Diagnostic,
            DiagnosticDescriptor? Descriptor,
            DiagnosticLocation? Location,
            KeyValuePair<string, string>[]? Arguments,
            string? ElementRef,
            string? Key);

        private readonly record struct Overflow(Entry First, long Count);
    }
}
