// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text.Json;
using PowerSharp.AgentInterface.Operations;

namespace PowerSharp.AgentInterface.History;

/// <summary>
/// The recorder of the operation log of one presentation (spec 40 EN-14, FR-ENH-260): the operations engine reports each batch it applied and
/// committed, and the recorder stores it as an <see cref="OperationLogEntry"/> with the time from its <see cref="TimeProvider"/>.
/// </summary>
/// <remarks>
/// <para>
/// Only a batch that changed the presentation is reported: a dry run, a rejected batch, an empty batch and a batch of operations that changed
/// nothing leave no entry, because they do not move the version. A batch that was partly applied (<c>atomic</c> false) is recorded with the
/// operations that were applied. Entries are kept in memory, in the order of their <see cref="OperationLogEntry.Sequence"/>, until the
/// presentation is disposed; export them with the JSON Lines writer to keep them.
/// </para>
/// <para>Like every mutation, recording is single-threaded (spec 01 section 8): read the log on the thread that mutates the presentation.</para>
/// </remarks>
internal sealed class OperationLogRecorder
{
    private readonly List<OperationLogEntry> _entries = [];
    private readonly TimeProvider _clock;
    private long _nextSequence = 1;

    /// <summary>Creates a recorder.</summary>
    /// <param name="options">The settings of the log.</param>
    /// <param name="clock">The clock of the timestamps.</param>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> or <paramref name="clock"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="options"/> is invalid.</exception>
    internal OperationLogRecorder(OperationLogOptions options, TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(clock);
        options.Validate();
        Options = options;
        _clock = clock;
        Entries = _entries.AsReadOnly();
    }

    /// <summary>Gets the settings the log was enabled with.</summary>
    internal OperationLogOptions Options { get; }

    /// <summary>Gets the entries, the oldest first. The list is live: it follows the log as batches are recorded.</summary>
    internal IReadOnlyList<OperationLogEntry> Entries { get; }

    /// <summary>
    /// Writes the operations of a batch as the compact JSON array of an entry, with the contracts of <paramref name="registry"/>. The engine calls
    /// it before it commits, so that a batch that cannot be written is not committed unlogged.
    /// </summary>
    /// <param name="registry">The registry of the engine that applied the batch.</param>
    /// <param name="operations">The operations that were applied, in batch order.</param>
    /// <returns>The JSON array.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="registry"/> or <paramref name="operations"/> is <see langword="null"/>.</exception>
    /// <exception cref="NotSupportedException">An operation cannot be written with the contracts of the registry.</exception>
    /// <exception cref="InvalidOperationException">An operation record passes another name to its base constructor than its descriptor's.</exception>
    internal static string WriteOperations(OperationRegistry registry, IReadOnlyList<DeckOperation> operations)
    {
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(operations);
        return JsonSerializer.Serialize(operations, registry.OperationListTypeInfo);
    }

    /// <summary>Stores an entry for a batch that was committed, with the time of now and the next sequence number.</summary>
    /// <param name="actor">The actor of the call, or <see langword="null"/> to use <see cref="OperationLogOptions.DefaultActor"/>.</param>
    /// <param name="versionBefore">The presentation version before the batch.</param>
    /// <param name="versionAfter">The presentation version after the batch.</param>
    /// <param name="operationsJson">The operations, from <see cref="WriteOperations"/>.</param>
    /// <returns>The entry.</returns>
    internal OperationLogEntry Record(string? actor, long versionBefore, long versionAfter, string operationsJson)
    {
        var entry = new OperationLogEntry(
            _nextSequence,
            new DateTimeOffset(_clock.GetUtcNow().UtcDateTime),
            actor ?? Options.DefaultActor,
            versionBefore,
            versionAfter,
            operationsJson);
        _nextSequence++;
        _entries.Add(entry);
        return entry;
    }

    /// <summary>Makes an empty log with the same settings that takes the place of this one. One number is left out for the batch that removed the log, which is not recorded.</summary>
    /// <returns>The new recorder.</returns>
    internal OperationLogRecorder Restart()
    {
        return new OperationLogRecorder(Options, _clock) { _nextSequence = _nextSequence == long.MaxValue ? _nextSequence : _nextSequence + 1 };
    }

    /// <summary>Puts the entries of an earlier session in front of an empty log; the next entry gets the number after theirs.</summary>
    /// <param name="entries">The entries, the oldest first.</param>
    internal void Restore(IReadOnlyList<OperationLogEntry> entries)
    {
        _entries.AddRange(entries);
        foreach (OperationLogEntry entry in entries)
        {
            _nextSequence = Math.Max(_nextSequence, entry.Sequence == long.MaxValue ? entry.Sequence : entry.Sequence + 1);
        }
    }
}
