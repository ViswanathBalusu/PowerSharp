// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Threading;
using PowerSharp.AgentInterface.Operations;

namespace PowerSharp.AgentInterface.History;

/// <summary>Applies an operation log to a presentation again (spec 40 EN-14, FR-ENH-262).</summary>
public static class OperationLogReplayer
{
    internal const string VersionMismatch = "PSA4001";

    /// <summary>Applies the entries of a log in their order. On the deck state that the log was recorded on, the result is the deck that the recording ended with.</summary>
    /// <param name="presentation">The presentation to change.</param>
    /// <param name="log">The entries, for example of <see cref="OperationLogJsonl.Parse"/>. They are untrusted: their operations are read and checked like any request.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="cancellationToken">Cancels the replay between two entries and inside one, which is then rolled back.</param>
    /// <returns>The entries that were applied and those that were not.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/>, <paramref name="log"/> or an entry is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException"><paramref name="presentation"/> was disposed.</exception>
    /// <exception cref="InvalidOperationException">A transaction is open on <paramref name="presentation"/>.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled. The entries that were applied before stay.</exception>
    /// <remarks>
    /// <para>
    /// Without <see cref="ReplayOptions.AllowRebase"/> the versions of the whole log are checked first: when an entry does not start at the version of the deck, or where the entry
    /// before it ended (after an undo, for example), nothing is applied and the conflict has <c>PSA4001</c> with both versions. Each entry is one batch, which applies as a whole or not
    /// at all and is one undo step; the entries before one that fails stay applied.
    /// </para>
    /// <para>When the presentation has an operation log, the entries are recorded in it with their actors and the time of the replay.</para>
    /// </remarks>
    public static ReplayResult Replay(this Presentation presentation, IEnumerable<OperationLogEntry> log, ReplayOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(log);
        ObjectDisposedException.ThrowIf(presentation.IsDisposed, presentation);
        options ??= new ReplayOptions();

        // A copy: the log can be the live one of this presentation.
        OperationLogEntry[] entries = [.. log];
        foreach (OperationLogEntry entry in entries)
        {
            ArgumentNullException.ThrowIfNull(entry, nameof(log));
        }

        long before = presentation.Version;
        var applied = new List<ReplayedEntry>();
        var conflicts = new List<ReplayConflict>();
        if (!options.AllowRebase && FindGap(entries, before) is { } gap)
        {
            return new ReplayResult(before, before, [], [gap.Conflict], entries.Length - gap.Index - 1);
        }

        OperationEngine engine = options.Engine ?? new OperationEngine(OperationRegistry.Core);
        for (int i = 0; i < entries.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            OperationLogEntry entry = entries[i];
            IReadOnlyList<OpError> errors;
            if (!options.AllowRebase && entry.VersionBefore != presentation.Version)
            {
                errors = [Mismatch(i, entry, presentation.Version)];
            }
            else
            {
                ApplyResult? result = Apply(engine, presentation, entry, options, cancellationToken, out errors);
                cancellationToken.ThrowIfCancellationRequested();
                if (result is not null)
                {
                    applied.Add(new ReplayedEntry(entry, result));
                    continue;
                }
            }

            conflicts.Add(new ReplayConflict(entry, errors));
            if (!options.AllowRebase)
            {
                return new ReplayResult(before, presentation.Version, [.. applied], [.. conflicts], entries.Length - i - 1);
            }
        }

        return new ReplayResult(before, presentation.Version, [.. applied], [.. conflicts], 0);
    }

    // The first entry that does not start where the deck or the entry before it is.
    internal static (int Index, ReplayConflict Conflict)? FindGap(OperationLogEntry[] entries, long version)
    {
        for (int i = 0; i < entries.Length; i++)
        {
            if (entries[i].VersionBefore != version)
            {
                return (i, new ReplayConflict(entries[i], [Mismatch(i, entries[i], version)]));
            }

            version = entries[i].VersionAfter;
        }

        return null;
    }

    private static OpError Mismatch(int index, OperationLogEntry entry, long version)
    {
        string expected = entry.VersionBefore.ToString(CultureInfo.InvariantCulture);
        string found = version.ToString(CultureInfo.InvariantCulture);
        return new OpError(
            VersionMismatch,
            null,
            null,
            "/log/" + index.ToString(CultureInfo.InvariantCulture),
            "Entry " + entry.Sequence.ToString(CultureInfo.InvariantCulture) + " of the log starts at version " + expected + ", and the deck is at version " + found + " there.",
            null,
            [expected],
            found,
            "Replay the log on the deck that it was recorded on, or set AllowRebase to rely on the guards of the operations.");
    }

    // Reads the operations of an entry like those of a request. The pointers of the errors begin at the entry.
    internal static IReadOnlyList<OpError> ReadOperations(OperationLogEntry entry, OperationRegistry registry, RequestLimits? limits, out IReadOnlyList<DeckOperation> operations)
    {
        operations = [];
        RequestReadResult read;
        try
        {
            read = RequestReader.Read(Envelope(entry.OperationsJson), registry, limits);
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException) // The writer refuses an empty text with the latter.
        {
            return [new OpError(PsaCodes.SchemaViolation, null, null, "/ops", PsaCodes.Format(PsaCodes.SchemaViolation, "The operations of the entry are not JSON."), null, [], null, null, exception: exception)];
        }

        if (!read.Succeeded)
        {
            return [.. read.Errors.Select(OpError.From)];
        }

        operations = read.Request.Operations;
        return [];
    }

    // Returns null when the entry changed nothing because of an error.
    private static ApplyResult? Apply(
        OperationEngine engine,
        Presentation presentation,
        OperationLogEntry entry,
        ReplayOptions options,
        CancellationToken cancellationToken,
        out IReadOnlyList<OpError> errors)
    {
        errors = ReadOperations(entry, engine.Registry, options.Limits, out IReadOnlyList<DeckOperation> operations);
        if (errors.Count > 0)
        {
            return null;
        }

        ApplyResult result = engine.Apply(
            presentation,
            operations,
            ApplyOptions.Default with { ReturnDiff = false, Lint = false, Actor = entry.Actor, Resources = options.Resources, Layout = options.Layout },
            cancellationToken);
        errors = result.Errors;
        return result.Succeeded ? result : null;
    }

    // The operations go in as one checked value, so that they cannot add members to the request.
    private static ReadOnlyMemory<byte> Envelope(string operations)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WritePropertyName("ops");
            writer.WriteRawValue(operations);
            writer.WriteEndObject();
        }

        return buffer.WrittenMemory;
    }
}
