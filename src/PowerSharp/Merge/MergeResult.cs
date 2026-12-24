// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.AgentInterface;

namespace PowerSharp.Diffing;

/// <summary>An element of theirs that has another ref in the merged deck, because ours uses the ID for something else (spec 40 FR-ENH-011).</summary>
/// <param name="TheirsRef">The ref in theirs.</param>
/// <param name="MergedRef">The ref in the merged deck.</param>
public sealed record RemappedRef(ElementRef TheirsRef, ElementRef MergedRef);

/// <summary>The result of <see cref="Presentation.Merge"/> (spec 40 FR-ENH-006).</summary>
/// <remarks>The elements of ours keep their refs in the merged deck. Dispose the result to dispose the merged deck with it.</remarks>
public sealed class MergeResult : IDisposable
{
    internal MergeResult(
        Presentation? merged, IReadOnlyList<DiffChange> fromOurs, IReadOnlyList<DiffChange> fromTheirs, IReadOnlyList<MergeConflict> conflicts, IReadOnlyList<RemappedRef> remapped)
    {
        Merged = merged;
        FromOurs = fromOurs;
        FromTheirs = fromTheirs;
        Conflicts = conflicts;
        Remapped = remapped;
    }

    /// <summary>Gets the merged deck, or <see langword="null"/> when there are conflicts and the policy is <see cref="MergePolicy.Fail"/>.</summary>
    public Presentation? Merged { get; }

    /// <summary>Gets the changes of ours against the base that the merged deck has; empty without a merged deck.</summary>
    public IReadOnlyList<DiffChange> FromOurs { get; }

    /// <summary>Gets the changes of theirs against the base that the merged deck has; empty without a merged deck.</summary>
    public IReadOnlyList<DiffChange> FromTheirs { get; }

    /// <summary>Gets the conflicts with both values, in the document order of the merge. Every change of theirs that the merged deck does not have is one of them.</summary>
    public IReadOnlyList<MergeConflict> Conflicts { get; }

    /// <summary>Gets the elements of theirs that have another ref in the merged deck.</summary>
    public IReadOnlyList<RemappedRef> Remapped { get; }

    /// <summary>Gets the code of the error, <c>PSA4011</c>, or <see langword="null"/> when there is a merged deck.</summary>
    public string? ErrorCode => Merged is null ? "PSA4011" : null;

    /// <summary>Writes the result without the deck as compact JSON of the schema <c>merge-report</c>.</summary>
    /// <returns>The JSON.</returns>
    public string ToJson()
    {
        return MergeReportContract.ToJson(this);
    }

    /// <summary>Disposes the merged deck.</summary>
    public void Dispose()
    {
        Merged?.Dispose();
    }
}
