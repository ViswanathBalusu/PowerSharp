// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.AgentInterface.History;

/// <summary>
/// The memory bound of the history (spec 38 section 6.5, FR-AIX-152): when the change sets that the history holds take more than
/// <see cref="HistoryOptions.MaxBytes"/>, the oldest are discarded until the rest fit, and one <c>PS3801</c> diagnostic tells what went.
/// </summary>
/// <remarks>
/// <para>
/// The history calls <see cref="CountEvictions"/> each time it records a change set, with the sum of the <see cref="ChangeSet.SizeBytes"/>
/// of everything it holds, and discards the number of sets it answers. A set that alone takes more than the bound is discarded at once, the
/// new set included. The answer depends only on the sizes and the bound, so it is the same on every run.
/// </para>
/// <para>
/// The diagnostic goes to the reporter that edits of the presentation use for repairs and cascades, when there is one, and is not an error:
/// the presentation is not affected, only the oldest steps of the history can no longer be undone.
/// </para>
/// </remarks>
internal static class HistoryBudget
{
    /// <summary>Works out how many of the oldest change sets must be discarded for the history to fit its bound.</summary>
    /// <param name="sets">The change sets that the history holds, the oldest first. Undone sets are not in the list: recording a set ends them.</param>
    /// <param name="usedBytes">The memory that the sets take, in bytes.</param>
    /// <param name="maxBytes">The bound, in bytes.</param>
    /// <param name="remainingBytes">The memory that the sets that stay take, in bytes.</param>
    /// <returns>The number of sets to discard from the start of <paramref name="sets"/>: 0 when the history fits, at most <c>sets.Count</c>.</returns>
    internal static int CountEvictions(IReadOnlyList<ChangeSet> sets, long usedBytes, long maxBytes, out long remainingBytes)
    {
        ArgumentNullException.ThrowIfNull(sets);
        int evicted = 0;
        long used = usedBytes;
        while (used > maxBytes && evicted < sets.Count)
        {
            used -= sets[evicted].SizeBytes;
            evicted++;
        }

        remainingBytes = used;
        return evicted;
    }

    /// <summary>Reports that change sets were discarded, to the reporter of the presentation's edits when it has one and the code is wanted.</summary>
    /// <param name="presentation">The presentation whose history discarded the sets.</param>
    /// <param name="count">The number of sets discarded; at least 1.</param>
    /// <param name="lastId">The number of the newest set that was discarded.</param>
    /// <param name="maxBytes">The bound, in bytes.</param>
    internal static void Report(Presentation presentation, int count, long lastId, long maxBytes)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        DiagnosticsReporter? reporter = presentation.EditDiagnostics;
        if (reporter is null || !reporter.IsEnabled(DiagnosticDescriptors.HistoryChangeSetsEvicted))
        {
            return;
        }

        // The numbers of the discarded sets never repeat, so each discarding is its own diagnostic and none is taken for a repeat.
        string lastIdText = MessageText.Invariant(lastId);
        reporter.Report(
            DiagnosticDescriptors.HistoryChangeSetsEvicted,
            arguments:
            [
                new KeyValuePair<string, string>("count", MessageText.Invariant(count)),
                new KeyValuePair<string, string>("lastId", lastIdText),
                new KeyValuePair<string, string>("maxBytes", MessageText.Invariant(maxBytes)),
            ],
            deduplicationKey: "historyEvicted:" + lastIdText);
    }
}
