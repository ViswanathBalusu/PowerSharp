// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace PowerSharp.Primitives.Diagnostics;

/// <summary>
/// A sink that keeps the diagnostics it receives, in delivery order, up to a capacity (FR-DIA-022). It is thread-safe, so one
/// instance can serve parallel workers or several operations.
/// </summary>
/// <remarks>
/// <para>
/// Diagnostics that arrive after the capacity is reached are not kept but counted: <see cref="DroppedCount"/> and
/// <see cref="DiagnosticSummary.Dropped"/> say how many, and <see cref="Summarize"/> still counts them under their code, so the
/// summary stays right however many diagnostics the operation reported. Memory is bounded by the capacity and by the number of
/// distinct codes.
/// </para>
/// <para>
/// A report does not allocate beyond the growth of the list that keeps the diagnostic. The sink never asks the operation to
/// abort.
/// </para>
/// </remarks>
public sealed class CollectingDiagnosticsSink : IDiagnosticsSink
{
    /// <summary>The default capacity of <see cref="CollectingDiagnosticsSink(int)"/>.</summary>
    public const int DefaultCapacity = 10_000;

    private readonly object _gate = new();
    private readonly List<Diagnostic> _kept = [];
    private readonly Dictionary<DiagnosticCode, Aggregate> _aggregates = [];
    private long _dropped;

    /// <summary>Initializes a sink that keeps up to <paramref name="maxCount"/> diagnostics.</summary>
    /// <param name="maxCount">The capacity; 0 keeps nothing and only counts.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxCount"/> is negative.</exception>
    public CollectingDiagnosticsSink(int maxCount = DefaultCapacity)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maxCount);
        Capacity = maxCount;
    }

    /// <summary>Gets the most diagnostics the sink keeps.</summary>
    public int Capacity { get; }

    /// <summary>Gets the number of diagnostics kept.</summary>
    public int Count
    {
        get
        {
            lock (_gate)
            {
                return _kept.Count;
            }
        }
    }

    /// <summary>Gets the number of diagnostics received after the sink was full, counted by <see cref="Diagnostic.Occurrences"/> and capped at <see cref="int.MaxValue"/>.</summary>
    public int DroppedCount
    {
        get
        {
            lock (_gate)
            {
                return Clamp(_dropped);
            }
        }
    }

    /// <summary>Gets a snapshot of the diagnostics kept, in the order they were reported.</summary>
    public IReadOnlyList<Diagnostic> Diagnostics
    {
        get
        {
            lock (_gate)
            {
                return _kept.ToArray();
            }
        }
    }

    /// <inheritdoc />
    public DiagnosticAction Report(Diagnostic diagnostic)
    {
        ArgumentNullException.ThrowIfNull(diagnostic);
        lock (_gate)
        {
            if (_kept.Count < Capacity)
            {
                _kept.Add(diagnostic);
            }
            else
            {
                _dropped = Math.Min(_dropped + diagnostic.Occurrences, long.MaxValue / 2);
            }

            ref Aggregate aggregate = ref CollectionsMarshal.GetValueRefOrAddDefault(_aggregates, diagnostic.Code, out bool exists);
            if (!exists)
            {
                aggregate = new Aggregate(diagnostic, diagnostic.Severity, 0);
            }

            aggregate = aggregate with
            {
                Severity = diagnostic.Severity > aggregate.Severity ? diagnostic.Severity : aggregate.Severity,
                Count = Math.Min(aggregate.Count + diagnostic.Occurrences, long.MaxValue / 2),
            };
        }

        return DiagnosticAction.Continue;
    }

    /// <summary>Groups everything received so far by code.</summary>
    /// <returns>A summary with one entry per code in ordinal order of the code, counting the diagnostics that were dropped too.</returns>
    public DiagnosticSummary Summarize()
    {
        DiagnosticSummaryEntry[] entries;
        int dropped;
        lock (_gate)
        {
            entries = new DiagnosticSummaryEntry[_aggregates.Count];
            int index = 0;
            foreach (KeyValuePair<DiagnosticCode, Aggregate> pair in _aggregates)
            {
                entries[index++] = new DiagnosticSummaryEntry(pair.Key, pair.Value.Severity, Clamp(pair.Value.Count), pair.Value.First);
            }

            dropped = Clamp(_dropped);
        }

        Array.Sort(entries, static (a, b) => string.CompareOrdinal(a.Code.Value, b.Code.Value));
        return new DiagnosticSummary(entries, dropped);
    }

    private static int Clamp(long value)
    {
        return value > int.MaxValue ? int.MaxValue : (int)value;
    }

    private readonly record struct Aggregate(Diagnostic First, DiagnosticSeverity Severity, long Count);
}
