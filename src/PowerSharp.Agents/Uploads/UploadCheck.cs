// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Agents;

/// <summary>What the reader said about an uploaded deck (FR-AGT-164). A deck of which something was lost still opens: whoever works with it should know.</summary>
/// <param name="WasRepaired">Whether the file was damaged and the reader had to repair it, so that content may be missing.</param>
/// <param name="Issues">What the reader found, one entry for each code, also when nothing had to be repaired.</param>
public sealed record UploadCheck(bool WasRepaired, IReadOnlyList<UploadIssue> Issues)
{
    /// <summary>Tells whether two checks found the same.</summary>
    /// <param name="other">The other check.</param>
    /// <returns><see langword="true"/> when all is equal.</returns>
    public bool Equals(UploadCheck? other)
    {
        return other is not null && WasRepaired == other.WasRepaired && Issues.SequenceEqual(other.Issues);
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        return HashCode.Combine(WasRepaired, Issues.Count);
    }

    internal static UploadCheck Of(Presentation deck)
    {
        // The report of repairs is that of the reader for Open XML. The others say by the category of a finding that the file was damaged.
        IReadOnlyList<DiagnosticSummaryEntry> found = deck.LoadDiagnostics.Entries;
        return new UploadCheck(
            deck.LoadReport.Repairs.Count > 0 || found.Any(entry => entry.First.Category == DiagnosticCategory.SourceCorruption),
            Array.AsReadOnly<UploadIssue>([.. found.Select(entry => new UploadIssue(entry.Code.ToString(), NameOf(entry.Code), entry.Count))]));
    }

    // The message of a finding can quote the file. The name of its code is ours, so it can go to a model.
    private static string NameOf(DiagnosticCode code)
    {
        return CodeCatalog.TryGet(code, out CodeInfo? info) ? info.Name : code.ToString();
    }
}

/// <summary>Something that the reader found in a file.</summary>
/// <param name="Code">The PSA code.</param>
/// <param name="Name">The name of the code, which says in a few words what it means.</param>
/// <param name="Count">How often it was found.</param>
public sealed record UploadIssue(string Code, string Name, int Count);
