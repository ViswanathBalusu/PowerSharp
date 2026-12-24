// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Formats;
using PowerSharp.Primitives.Resources;

namespace PowerSharp.AgentInterface.History;

/// <summary>The options of <see cref="OperationLogReplayer.Replay"/> (spec 40 FR-ENH-262).</summary>
public sealed record ReplayOptions
{
    /// <summary>
    /// Gets whether the entries apply to a deck at another version than the one they were recorded on. Then only the refs and the guards of the operations (<c>expectText</c> and
    /// <c>expectValue</c>) protect the deck; an entry that they stop is a conflict, and the entries after it still apply. The default is <see langword="false"/>.
    /// </summary>
    public bool AllowRebase { get; init; }

    /// <summary>Gets the engine that reads and applies the operations, or <see langword="null"/> for the operations of the core package.</summary>
    public OperationEngine? Engine { get; init; }

    /// <summary>Gets what reads the paths that operations name, or <see langword="null"/> (the default), which makes those operations fail. A log is untrusted: no path in it is opened by itself.</summary>
    public IResourceResolver? Resources { get; init; }

    /// <summary>Gets the layout services that operations may use; they have to be those of the recording for the same result.</summary>
    public LayoutServices Layout { get => field ?? LayoutServices.None; init; }

    /// <summary>Gets the limits of one entry, or <see langword="null"/> for <see cref="RequestLimits.Default"/>.</summary>
    public RequestLimits? Limits { get; init; }
}

/// <summary>An entry of a log that was applied.</summary>
/// <param name="Entry">The entry, as it was recorded.</param>
/// <param name="Result">What it did now.</param>
public sealed record ReplayedEntry(OperationLogEntry Entry, ApplyResult Result);

/// <summary>An entry of a log that was not applied and changed nothing.</summary>
/// <param name="Entry">The entry.</param>
/// <param name="Errors">Why: <c>PSA4001</c> for another version, else the errors of its operations.</param>
public sealed record ReplayConflict(OperationLogEntry Entry, IReadOnlyList<OpError> Errors);

/// <summary>What a replay did.</summary>
public sealed class ReplayResult
{
    internal ReplayResult(long versionBefore, long versionAfter, ReplayedEntry[] applied, ReplayConflict[] conflicts, int remaining)
    {
        VersionBefore = versionBefore;
        VersionAfter = versionAfter;
        Applied = Array.AsReadOnly(applied);
        Conflicts = Array.AsReadOnly(conflicts);
        RemainingCount = remaining;
    }

    /// <summary>Gets a value indicating whether every entry was applied.</summary>
    public bool Succeeded => Conflicts.Count == 0;

    /// <summary>Gets the version of the presentation before the replay.</summary>
    public long VersionBefore { get; }

    /// <summary>Gets the version of the presentation after the replay.</summary>
    public long VersionAfter { get; }

    /// <summary>Gets the entries that were applied, in order.</summary>
    public IReadOnlyList<ReplayedEntry> Applied { get; }

    /// <summary>Gets the entries that were not applied, in order; at most one without <see cref="ReplayOptions.AllowRebase"/>, because the replay stops there.</summary>
    public IReadOnlyList<ReplayConflict> Conflicts { get; }

    /// <summary>Gets the number of entries after the conflict at which the replay stopped. They were not tried.</summary>
    public int RemainingCount { get; }
}
