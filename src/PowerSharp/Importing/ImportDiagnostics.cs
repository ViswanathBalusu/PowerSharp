// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats;

/// <summary>
/// The diagnostic codes of the importers, <c>PS3101</c> to <c>PS3157</c> (spec 31 section 8.4, FR-IMP-004, FR-IMP-505), as the code
/// registry holds them: name, default severity, category, message and remediation text.
/// </summary>
/// <remarks>
/// The registry (<c>eng/diagnostics/registry.json</c>) is the source of truth and <see cref="CodeCatalog"/> is the view of it that the
/// library embeds, so the members here read the catalog and never repeat a code. The codes of the PDF importer are <c>PS3101</c> to
/// <c>PS3122</c>, those of the HTML importer <c>PS3130</c> to <c>PS3137</c>, and those of the workbook importer <c>PS3150</c> to
/// <c>PS3157</c>. Repeated diagnostics of one page are reported once with a count by <see cref="ImportDiagnosticAggregator"/>.
/// </remarks>
public static class ImportDiagnostics
{
    /// <summary>The number of the registry block, which is the number of the chapter that owns the import codes.</summary>
    private const int Block = 31;

    private static readonly Lazy<ReadOnlyCollection<CodeInfo>> s_codes = new(Read, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>Gets the import diagnostic codes in ordinal order of the code text, each with its severity and remediation text.</summary>
    public static IReadOnlyList<CodeInfo> Codes => s_codes.Value;

    /// <summary>Tells whether a code is one of the import diagnostics, <c>PS3101</c> to <c>PS3157</c>, and not a code of another area.</summary>
    /// <param name="code">The code.</param>
    /// <returns><see langword="true"/> when the code is a diagnostic of block 31; the answer does not depend on whether the registry lists it.</returns>
    public static bool IsImportCode(DiagnosticCode code)
    {
        return !code.IsDefault && code.Kind == DiagnosticCodeKind.Diagnostic && code.Block == Block;
    }

    /// <summary>Looks up an import diagnostic code.</summary>
    /// <param name="code">The code, for example <c>PS3109</c>.</param>
    /// <param name="info">The registry entry, or <see langword="null"/> when the code is not an import code that is registered.</param>
    /// <returns><see langword="true"/> when the code is registered and is an import code.</returns>
    public static bool TryGet(DiagnosticCode code, [NotNullWhen(true)] out CodeInfo? info)
    {
        if (IsImportCode(code) && CodeCatalog.TryGet(code, out info))
        {
            return true;
        }

        info = null;
        return false;
    }

    private static ReadOnlyCollection<CodeInfo> Read()
    {
        var codes = new List<CodeInfo>();
        foreach (CodeInfo info in CodeCatalog.All)
        {
            if (!info.IsRetired && IsImportCode(info.Code))
            {
                codes.Add(info);
            }
        }

        return new ReadOnlyCollection<CodeInfo>(codes);
    }
}

/// <summary>
/// Collects the diagnostics of one page, range or chart of an import and reports each code once with the number of times it was raised
/// (spec 31 FR-IMP-505, FR-IMP-004). The same totals go to the <see cref="ImportReport.DiagnosticCounts"/> of the import report.
/// </summary>
/// <remarks>
/// <para>
/// An importer creates one aggregator per unit and calls <see cref="Report"/> wherever it finds a problem; nothing reaches the reporter
/// until <see cref="Complete"/>. Then each code that was raised is delivered once, in ordinal order of the code, as a diagnostic whose
/// <see cref="Diagnostic.Occurrences"/> is the count and whose message and arguments are those of the first occurrence. The delivery is
/// keyed by the unit, so the same code on two pages is two diagnostics and not one that the reporter de-duplicates. Suppression, severity
/// overrides, caps and the sink are the business of the <see cref="DiagnosticsReporter"/>; the counts here are not affected by them, so the
/// report matches what was created even when the diagnostics are suppressed.
/// </para>
/// <para>The type is not thread-safe: one unit is converted by one thread.</para>
/// </remarks>
public sealed class ImportDiagnosticAggregator
{
    private readonly DiagnosticsReporter _reporter;
    private readonly DiagnosticLocation? _location;
    private readonly SortedDictionary<DiagnosticCode, Entry> _entries = [];
    private ReadOnlyDictionary<string, int>? _completed;

    /// <summary>Initializes an aggregator for one unit.</summary>
    /// <param name="reporter">The reporter that receives the aggregated diagnostics at <see cref="Complete"/>.</param>
    /// <param name="unit">The name of the unit, for example <c>page:3</c>; it keys the de-duplication, so it differs between units.</param>
    /// <param name="location">Where the unit is in the source, copied to each diagnostic, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="reporter"/> or <paramref name="unit"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="unit"/> is empty.</exception>
    public ImportDiagnosticAggregator(DiagnosticsReporter reporter, string unit, DiagnosticLocation? location = null)
    {
        ArgumentNullException.ThrowIfNull(reporter);
        ArgumentException.ThrowIfNullOrEmpty(unit);
        _reporter = reporter;
        _location = location;
        Unit = unit;
    }

    /// <summary>Gets the name of the unit.</summary>
    public string Unit { get; }

    /// <summary>Gets the number of times each code was raised so far, keyed by code text in ordinal order; a code that was not raised has no entry.</summary>
    public IReadOnlyDictionary<string, int> Counts => _completed ?? BuildCounts();

    /// <summary>Gets a value that tells whether <see cref="Complete"/> was called.</summary>
    public bool IsCompleted => _completed is not null;

    /// <summary>Records occurrences of a diagnostic.</summary>
    /// <param name="descriptor">The descriptor of the code, from the <c>DiagnosticDescriptors</c> of an importer assembly.</param>
    /// <param name="arguments">
    /// The template arguments by placeholder name, as invariant strings with document text sanitized (<see cref="MessageText"/>). They are copied
    /// only for the first occurrence of the code, which is the one whose message is reported.
    /// </param>
    /// <param name="count">How many occurrences this call stands for, for example the number of unmapped glyphs found on the page.</param>
    /// <exception cref="ArgumentNullException"><paramref name="descriptor"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="count"/> is less than one.</exception>
    /// <exception cref="InvalidOperationException">The aggregator was completed.</exception>
    public void Report(DiagnosticDescriptor descriptor, ReadOnlySpan<KeyValuePair<string, string>> arguments = default, int count = 1)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);
        if (_completed is not null)
        {
            throw new InvalidOperationException("The diagnostics of the unit '" + Unit + "' were already reported.");
        }

        if (_entries.TryGetValue(descriptor.Code, out Entry? entry))
        {
            entry.Count = entry.Count > int.MaxValue - count ? int.MaxValue : entry.Count + count;
            return;
        }

        _entries.Add(descriptor.Code, new Entry(descriptor, arguments.IsEmpty ? ImmutableArray<KeyValuePair<string, string>>.Empty : ImmutableArray.Create(arguments), count));
    }

    /// <summary>Gets how many times a code was raised so far.</summary>
    /// <param name="code">The code.</param>
    /// <returns>The count, 0 when the code was not raised.</returns>
    public int GetCount(DiagnosticCode code)
    {
        return _entries.TryGetValue(code, out Entry? entry) ? entry.Count : 0;
    }

    /// <summary>
    /// Delivers each code that was raised to the reporter once, in ordinal order of the code, with its count, and closes the aggregator.
    /// Calling it again delivers nothing and returns the same counts.
    /// </summary>
    /// <returns>The counts per code, the same as <see cref="Counts"/>.</returns>
    public IReadOnlyDictionary<string, int> Complete()
    {
        if (_completed is not null)
        {
            return _completed;
        }

        ReadOnlyDictionary<string, int> counts = BuildCounts();
        foreach (KeyValuePair<DiagnosticCode, Entry> pair in _entries)
        {
            Entry entry = pair.Value;
            _reporter.Report(
                new Diagnostic
                {
                    Code = entry.Descriptor.Code,
                    Severity = entry.Descriptor.DefaultSeverity,
                    Category = entry.Descriptor.Category,
                    Message = entry.Descriptor.MessageTemplate.Format(entry.Arguments),
                    Location = _location,
                    Arguments = entry.Arguments,
                    Occurrences = entry.Count,
                },
                Unit);
        }

        _completed = counts;
        return counts;
    }

    private ReadOnlyDictionary<string, int> BuildCounts()
    {
        var counts = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (KeyValuePair<DiagnosticCode, Entry> pair in _entries)
        {
            counts.Add(pair.Key.Value, pair.Value.Count);
        }

        return new ReadOnlyDictionary<string, int>(counts);
    }

    private sealed class Entry(DiagnosticDescriptor descriptor, ImmutableArray<KeyValuePair<string, string>> arguments, int count)
    {
        public DiagnosticDescriptor Descriptor { get; } = descriptor;

        public ImmutableArray<KeyValuePair<string, string>> Arguments { get; } = arguments;

        public int Count { get; set; } = count;
    }
}
