// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface.History;
using PowerSharp.AgentInterface.Operations;

namespace PowerSharp.AgentInterface.Tools;

/// <summary>What <see cref="ExportOperationLogTool"/> answers: a log, or the error of the request.</summary>
public sealed class ExportOperationLogResult
{
    internal ExportOperationLogResult(string? log, int entryCount, string? errorCode, string? jsonPointer, string? errorMessage)
    {
        Log = log;
        EntryCount = entryCount;
        ErrorCode = errorCode;
        JsonPointer = jsonPointer;
        ErrorMessage = errorMessage;
    }

    /// <summary>
    /// Gets the entries as JSON Lines, each line of the schema <c>operation-log-entry</c>; empty when no batch lies in the range, and <see langword="null"/> when the request is
    /// invalid.
    /// </summary>
    public string? Log { get; }

    /// <summary>Gets the number of entries in <see cref="Log"/>.</summary>
    public int EntryCount { get; }

    /// <summary>Gets <c>PSA3805</c> when the request is invalid, else <see langword="null"/>.</summary>
    public string? ErrorCode { get; }

    /// <summary>Gets the JSON Pointer of the error in the request, such as <c>/range/to</c>.</summary>
    public string? JsonPointer { get; }

    /// <summary>Gets what is wrong with the request.</summary>
    public string? ErrorMessage { get; }
}

/// <summary>
/// The read-only, idempotent tool <c>exportOperationLog</c> (spec 40 section 12, FR-ENH-261, FR-ENH-905): gives the operation log of a deck, or the part of it between two versions, as
/// JSON Lines that <c>replayOperationLog</c> reads back. A host resolves deck handles to presentations.
/// </summary>
public static class ExportOperationLogTool
{
    /// <summary>Exports the log of a deck.</summary>
    /// <param name="presentation">The deck, which is not changed.</param>
    /// <param name="fromVersion">The least version that an entry may start at (<c>range.from</c>), or <see langword="null"/> for the beginning of the log.</param>
    /// <param name="toVersion">The greatest version that an entry may end at (<c>range.to</c>), or <see langword="null"/> for the end of the log.</param>
    /// <returns>The log, or the error of the request. A deck without a log is an error, so that nobody takes it for a deck without changes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    public static ExportOperationLogResult Run(Presentation presentation, long? fromVersion = null, long? toVersion = null)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        if (fromVersion < 0)
        {
            return Error("/range/from", "The version is negative.");
        }

        if (toVersion < (fromVersion ?? 0))
        {
            return Error("/range/to", fromVersion is null ? "The version is negative." : "The range ends before it begins.");
        }

        if (presentation.OperationLogRecorder is not { } recorder)
        {
            return Error(string.Empty, "The deck has no operation log. The host turns it on with EnableOperationLog when it creates or loads the deck.");
        }

        List<OperationLogEntry> entries =
        [
            .. recorder.Entries.Where(entry => (fromVersion is null || entry.VersionBefore >= fromVersion) && (toVersion is null || entry.VersionAfter <= toVersion)),
        ];
        return new ExportOperationLogResult(OperationLogJsonl.ToText(entries), entries.Count, null, null, null);
    }

    private static ExportOperationLogResult Error(string pointer, string message)
    {
        return new ExportOperationLogResult(null, 0, PsaCodes.SchemaViolation, pointer, PsaCodes.Format(PsaCodes.SchemaViolation, message));
    }
}
