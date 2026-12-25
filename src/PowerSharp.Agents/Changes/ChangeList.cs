// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.History;

namespace PowerSharp.Agents;

/// <summary>
/// Lists what was changed in a workspace, from the operation log in the store and the entries of the deck in memory that are not stored yet (FR-AGT-171). The caller holds the
/// workspace for reading, so that nothing is stored or changed meanwhile.
/// </summary>
internal sealed class ChangeList(IWorkspaceStore store)
{
    /// <summary>The most changes of one part of the list.</summary>
    internal const int MaxLimit = 200;

    internal async ValueTask<ChangePage> ReadAsync(WorkspaceAccess access, int offset, int limit, CancellationToken cancellationToken)
    {
        if (offset < 0)
        {
            throw HostErrors.Rejected("The offset is not negative.", "/offset");
        }

        if (limit is < 1 or > MaxLimit)
        {
            throw HostErrors.Rejected("One part of the list has 1 to 200 changes.", "/limit");
        }

        Workspace workspace = access.Workspace;
        (long version, OperationLogEntry[] live, Dictionary<long, ChangePlace> places) = await access.ReadAsync(
            deck => (deck.Version, deck.OperationLog.ToArray(), PlacesOf(deck.History!)), cancellationToken).ConfigureAwait(false);

        // The entries of the deck in memory are the last ones of the log, and only their versions are those of the present deck.
        long takenSequence = workspace.Log?.TakenSequence ?? 0;
        int taken = live.Count(entry => entry.Sequence <= takenSequence);
        int unsaved = live.Length - taken;
        (int stored, long last, List<string> lines) = await ReadStoredAsync(
            workspace.Owner.Principal, workspace.Id, Math.Max(0, offset - unsaved) + limit, cancellationToken).ConfigureAwait(false);
        var changes = new List<ChangeEntry>();
        int total = stored + unsaved;
        for (int i = offset; i < total && changes.Count < limit; i++)
        {
            if (i < unsaved)
            {
                OperationLogEntry entry = live[live.Length - 1 - i];
                changes.Add(ToChange(entry with { Sequence = last + unsaved - i }, places));
                continue;
            }

            int back = i - unsaved;
            OperationLogEntry old = Parse(lines[lines.Count - 1 - back]);
            changes.Add(ToChange(old, back < taken ? places : null));
        }

        return new ChangePage(version, total, changes.AsReadOnly());
    }

    private static Dictionary<long, ChangePlace> PlacesOf(PresentationHistory history)
    {
        var places = new Dictionary<long, ChangePlace>();
        bool isReachable = true;
        for (int i = history.ChangeSets.Count - 1; i >= 0; i--)
        {
            ChangeSet set = history.ChangeSets[i];
            isReachable &= set.IsReversible;
            int steps = history.ChangeSets.Count - i;
            places[set.VersionAfter] = new ChangePlace(set.VersionBefore, ChangeStatus.Present, isReachable && steps <= AgentHost.MaxHistorySteps ? steps : null);
        }

        foreach (ChangeSet set in history.UndoneChangeSets)
        {
            places[set.VersionAfter] = new ChangePlace(set.VersionBefore, ChangeStatus.Undone, null);
        }

        return places;
    }

    private static ChangeEntry ToChange(OperationLogEntry entry, Dictionary<long, ChangePlace>? places)
    {
        (IReadOnlyList<ChangeKind> kinds, string summary, IReadOnlyList<ElementRef> slides, int? snapshot) = ChangeSummaryWriter.Read(entry.OperationsJson);
        var origin = OriginScope.Parse(entry.Actor);
        ChangePlace? place = places is not null && places.TryGetValue(entry.VersionAfter, out ChangePlace? found) && found.VersionBefore == entry.VersionBefore ? found : null;
        return new ChangeEntry(entry.Sequence, entry.Timestamp, origin.Kind, origin.Channel, entry.VersionBefore, entry.VersionAfter, kinds, summary)
        {
            RunId = origin.RunId,
            Slides = slides,
            Snapshot = snapshot,
            Status = place?.Status ?? ChangeStatus.Unknown,
            UndoSteps = place?.UndoSteps,
        };
    }

    private static OperationLogEntry Parse(string line)
    {
        try
        {
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(line + "\n"));
            return OperationLogJsonl.Read(stream).Single();
        }
        catch (Exception exception) when (exception is InvalidDataException or FormatException or System.Text.Json.JsonException or InvalidOperationException
            or Primitives.Diagnostics.PowerSharpException)
        {
            throw HostErrors.Store("The log of the changes is damaged.", exception);
        }
    }

    // The log is read once from its start, because it has no index. It is at most as large as AgentHostLimits.MaxOperationLogBytes, and only the lines that can be shown are kept.
    private async ValueTask<(int Count, long LastSequence, List<string> Lines)> ReadStoredAsync(
        Principal principal, string workspaceId, int most, CancellationToken cancellationToken)
    {
        Stream? log = await StoreCall.RunAsync(() => store.OpenLogAsync(principal, workspaceId, cancellationToken), cancellationToken).ConfigureAwait(false);
        if (log is null)
        {
            return (0, 0, []);
        }

        var last = new Queue<string>();
        int count = 0;
        await using (log.ConfigureAwait(false))
        {
            using var reader = new StreamReader(log, Encoding.UTF8);
            while (await StoreCall.RunAsync(() => reader.ReadLineAsync(cancellationToken), cancellationToken).ConfigureAwait(false) is { } line)
            {
                if (line.Length == 0)
                {
                    continue;
                }

                count++;
                last.Enqueue(line);
                if (last.Count > most)
                {
                    _ = last.Dequeue();
                }
            }
        }

        List<string> lines = [.. last];
        return (count, lines.Count == 0 ? 0 : Parse(lines[^1]).Sequence, lines);
    }

    /// <summary>Where a change stands in the undo history.</summary>
    private sealed record ChangePlace(long VersionBefore, ChangeStatus Status, int? UndoSteps);
}
