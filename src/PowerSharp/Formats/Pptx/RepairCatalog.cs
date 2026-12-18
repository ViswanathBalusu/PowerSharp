// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Threading;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats.Pptx;

/// <summary>One row of the repair catalog of spec 21 section 6.10: a repair that the reader performs, with the diagnostic that reports it.</summary>
/// <param name="Descriptor">The descriptor of the diagnostic (PS2101 to PS2121; spec 21 section 8.1).</param>
/// <param name="Trigger">What the reader found, as the "Trigger" column of the catalog words it.</param>
/// <param name="Repair">What the reader does about it, as the "Repair" column words it.</param>
/// <param name="StrictFails">Whether the row is marked "strict fails": under <see cref="RepairPolicy.Strict"/> the load throws <see cref="CorruptDocumentException"/> instead of repairing.</param>
internal sealed record RepairRow(DiagnosticDescriptor Descriptor, string Trigger, string Repair, bool StrictFails)
{
    /// <summary>Gets the code of the repair.</summary>
    public DiagnosticCode Code => Descriptor.Code;
}

/// <summary>
/// The repair catalog of spec 21 section 6.10 (FR-PPTX-240, FR-PPTX-241): the closed list of the repairs that the PPTX reader may perform, with the code
/// that reports each one and whether <see cref="RepairPolicy.Strict"/> refuses it.
/// </summary>
/// <remarks>
/// <para>
/// The catalog lists the seventeen rows of the section, in code order. PS2112 (alternate content fallback dropped), PS2115 to PS2117 and PS2122 are
/// diagnostics of the writer, not repairs of the reader, and are not rows: <see cref="RepairLog"/> refuses them, which is how "every repair the reader
/// performs is one of the repairs in section 6.10" is kept (FR-PPTX-240). All of PS2101 to PS2122 are registered in
/// <see cref="DiagnosticDescriptors"/>.
/// </para>
/// <para>
/// <b>Strict.</b> <see cref="FailsUnderStrict"/> is the "Strict fails" column: PS2101 to PS2110 and PS2119 to PS2121. The failure itself is done by
/// <see cref="RepairingDiagnosticsSink"/>, which keeps its own list of the codes of chapters 07, 08 and 21 that fail under the strict policy; the two lists
/// say the same thing for the codes of this chapter.
/// </para>
/// </remarks>
internal static class RepairCatalog
{
    private static readonly ImmutableArray<RepairRow> s_rows =
    [
        new(DiagnosticDescriptors.ContentTypeMissing, "Part without content type", "Infer from relationship type, then extension", true),
        new(DiagnosticDescriptors.ContentTypeMismatch, "Content type does not match relationship type", "Dispatch by relationship type", true),
        new(
            DiagnosticDescriptors.PartUnreadable,
            "Malformed XML in a non-main part",
            "Slide or notes slide: drop it (and its notes and comments); layout: rebind dependents to the master's first layout; master with dependents: fail; "
                + "unused master: drop; theme: default theme (PS0801); other parts: keep raw bytes, uninterpreted",
            true),
        new(DiagnosticDescriptors.RelationshipTargetMissing, "Internal relationship target missing", "Drop the relationship; owners repair referencing elements", true),
        new(DiagnosticDescriptors.PartNameConflict, "Part names equal ignoring case", "Ignore the later part", true),
        new(DiagnosticDescriptors.RelationshipIdDuplicate, "Duplicate relationship ID", "Keep the first relationship", true),
        new(DiagnosticDescriptors.RelationshipTargetInvalid, "Relationship target malformed or outside the package", "Drop the relationship", true),
        new(DiagnosticDescriptors.UnexpectedRootElement, "Unexpected root element", "Keep the part as an unknown part (fatal for the main part)", true),
        new(DiagnosticDescriptors.IdListDuplicate, "ID list entry repeats a target", "Keep the first entry", true),
        new(DiagnosticDescriptors.NonIgnorableUnknownContent, "Non-ignorable content in a non-understood namespace", "Preserve it", true),
        new(DiagnosticDescriptors.AlternateContentUnresolved, "Alternate content without an understood choice or fallback", "Preserve the block; no model content", false),
        new(DiagnosticDescriptors.UnreachablePartDropped, "Unreachable part", "Not loaded, not written", false),
        new(DiagnosticDescriptors.SettingsPartMissing, "Presentation-properties, view-properties or table-styles part missing", "Defaults", false),
        new(DiagnosticDescriptors.VariantMismatch, "Extension and main content type disagree", "Content type wins", false),
        new(DiagnosticDescriptors.SlideNotListed, "Slide related but not listed in p:sldIdLst", "Ignore it", true),
        new(DiagnosticDescriptors.LayoutNotListed, "Layout related from a slide but not listed by its master", "Attach it to that master", true),
        new(DiagnosticDescriptors.MasterWithoutLayouts, "Master without layouts", "Add a blank layout from the default content", true),
    ];

    private static readonly FrozenDictionary<DiagnosticCode, RepairRow> s_byCode = BuildIndex();

    /// <summary>Gets the rows of the catalog in code order.</summary>
    public static ImmutableArray<RepairRow> Rows => s_rows;

    /// <summary>Finds the row of a code.</summary>
    /// <param name="code">The code.</param>
    /// <param name="row">The row, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the code is a repair of the catalog.</returns>
    public static bool TryGet(DiagnosticCode code, out RepairRow? row)
    {
        if (code.IsDefault)
        {
            row = null;
            return false;
        }

        return s_byCode.TryGetValue(code, out row);
    }

    /// <summary>Tells whether a code is a repair of the catalog.</summary>
    /// <param name="code">The code.</param>
    /// <returns><see langword="true"/> for the codes of the rows of spec 21 section 6.10.</returns>
    public static bool IsRepair(DiagnosticCode code)
    {
        return TryGet(code, out _);
    }

    /// <summary>Tells whether <see cref="RepairPolicy.Strict"/> refuses the repair of a code (the "Strict fails" column).</summary>
    /// <param name="code">The code.</param>
    /// <returns><see langword="true"/> when the code is a repair marked "strict fails"; <see langword="false"/> for any other code.</returns>
    public static bool FailsUnderStrict(DiagnosticCode code)
    {
        return TryGet(code, out RepairRow? row) && row!.StrictFails;
    }

    private static FrozenDictionary<DiagnosticCode, RepairRow> BuildIndex()
    {
        var index = new Dictionary<DiagnosticCode, RepairRow>(s_rows.Length);
        foreach (RepairRow row in s_rows)
        {
            index.Add(row.Code, row);
        }

        return index.ToFrozenDictionary();
    }
}

/// <summary>
/// The repairs of one load, each reported once per (code, part) (FR-PPTX-240): a repair that the reader performs goes through <see cref="Report"/>, which
/// refuses a code that is not a row of the <see cref="RepairCatalog"/>, raises the diagnostic the first time the pair occurs and only counts the
/// repeats, and keeps the repairs in the order in which they first occurred for <see cref="LoadReport.Repairs"/> (FR-PPTX-242).
/// </summary>
/// <remarks>
/// <para>
/// <b>Strict.</b> The log does not decide whether a repair fails the load: it raises the diagnostic through the reporter of the load, and the
/// <see cref="RepairingDiagnosticsSink"/> that the reporter delivers to makes the load fail when the policy is <see cref="RepairPolicy.Strict"/> and the
/// row is marked "strict fails". <see cref="LoadRepair.StrictFails"/> carries the same flag, so that a report of a repairing load says which of its repairs
/// a strict load would have refused.
/// </para>
/// <para>The log is thread-safe, so parsers that run in parallel can report to it; the order of the entries is then the order of arrival.</para>
/// </remarks>
internal sealed class RepairLog
{
    private readonly Lock _gate = new();
    private readonly DiagnosticsReporter _diagnostics;
    private readonly Dictionary<(DiagnosticCode Code, string PartName), int> _index = [];
    private readonly List<Entry> _entries = [];

    /// <summary>Initializes an empty log that raises its diagnostics through a reporter.</summary>
    /// <param name="diagnostics">The reporter of the load.</param>
    /// <exception cref="ArgumentNullException"><paramref name="diagnostics"/> is <see langword="null"/>.</exception>
    public RepairLog(DiagnosticsReporter diagnostics)
    {
        ArgumentNullException.ThrowIfNull(diagnostics);
        _diagnostics = diagnostics;
    }

    /// <summary>Gets the number of distinct (code, part) pairs that were reported.</summary>
    public int Count
    {
        get
        {
            lock (_gate)
            {
                return _entries.Count;
            }
        }
    }

    /// <summary>Records a repair and raises its diagnostic, unless the same code was reported for the same part before.</summary>
    /// <param name="descriptor">The descriptor of the repair; its code must be a row of the <see cref="RepairCatalog"/>.</param>
    /// <param name="partName">The name of the part that is repaired (the part that holds the problem), compared ordinally.</param>
    /// <param name="arguments">The template arguments of the message, as <see cref="DiagnosticsReporter"/> takes them.</param>
    /// <param name="elementRef">The canonical element reference of the diagnostic, or <see langword="null"/>.</param>
    /// <param name="location">
    /// Where the first occurrence is inside the part (for example the XML path of a relationship), or <see langword="null"/> to name the part alone. Its part
    /// name is replaced by <paramref name="partName"/>, so that the diagnostic and the entry of the log name the same part.
    /// </param>
    /// <returns><see langword="true"/> when this was the first report of the pair and the diagnostic was raised; <see langword="false"/> when it only counted a repeat.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="descriptor"/> or <paramref name="partName"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The code of <paramref name="descriptor"/> is not a repair of spec 21 section 6.10.</exception>
    public bool Report(
        DiagnosticDescriptor descriptor,
        string partName,
        ReadOnlySpan<KeyValuePair<string, string>> arguments = default,
        string? elementRef = null,
        DiagnosticLocation? location = null)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        ArgumentNullException.ThrowIfNull(partName);
        if (!RepairCatalog.TryGet(descriptor.Code, out RepairRow? row))
        {
            throw new ArgumentException("The code " + descriptor.Code.Value + " is not a repair of the catalog of spec 21 section 6.10.", nameof(descriptor));
        }

        lock (_gate)
        {
            if (_index.TryGetValue((descriptor.Code, partName), out int existing))
            {
                _entries[existing].Occurrences++;
                return false;
            }

            _index.Add((descriptor.Code, partName), _entries.Count);
            _entries.Add(new Entry(row!, descriptor, partName));
        }

        DiagnosticLocation where = location is null ? new DiagnosticLocation(PartName: partName) : location with { PartName = partName };
        _diagnostics.Report(descriptor, where, arguments, deduplicationKey: descriptor.Code.Value, elementRef: elementRef);
        return true;
    }

    /// <summary>Gets the repairs reported so far, in the order in which each (code, part) pair first occurred.</summary>
    /// <returns>A snapshot; later reports do not change it.</returns>
    public ImmutableArray<LoadRepair> Snapshot()
    {
        lock (_gate)
        {
            ImmutableArray<LoadRepair>.Builder repairs = ImmutableArray.CreateBuilder<LoadRepair>(_entries.Count);
            foreach (Entry entry in _entries)
            {
                repairs.Add(new LoadRepair(
                    entry.Descriptor.Code,
                    entry.Descriptor.Name,
                    entry.Descriptor.DefaultSeverity,
                    entry.PartName,
                    entry.Row.Repair,
                    entry.Row.StrictFails,
                    entry.Occurrences));
            }

            return repairs.MoveToImmutable();
        }
    }

    private sealed class Entry
    {
        public Entry(RepairRow row, DiagnosticDescriptor descriptor, string partName)
        {
            Row = row;
            Descriptor = descriptor;
            PartName = partName;
            Occurrences = 1;
        }

        public RepairRow Row { get; }

        public DiagnosticDescriptor Descriptor { get; }

        public string PartName { get; }

        public int Occurrences { get; set; }
    }
}
