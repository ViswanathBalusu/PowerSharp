// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Agents;

/// <summary>
/// Deletes the artifacts whose time is over (FR-AGT-167), also those of principals who do not come back. Between two rounds nobody can read such a file any more: the catalog does
/// not give it.
/// </summary>
internal sealed class RetentionSweeper : IDisposable
{
    private static readonly TimeSpan s_longestPeriod = TimeSpan.FromHours(1);
    private static readonly TimeSpan s_shortestPeriod = TimeSpan.FromSeconds(1);

    private readonly AgentHostOptions _options;
    private readonly WorkspaceLoader _loader;
    private readonly ITimer? _timer;
    private int _isRunning;

    internal RetentionSweeper(AgentHostOptions options, WorkspaceLoader loader, BackgroundTasks tasks)
    {
        _options = options;
        _loader = loader;
        TimeSpan retention = options.Limits.ArtifactRetention;
        if (retention != Timeout.InfiniteTimeSpan)
        {
            var period = TimeSpan.FromTicks(Math.Clamp(retention.Ticks / 4, s_shortestPeriod.Ticks, s_longestPeriod.Ticks));
            _timer = options.TimeProvider.CreateTimer(_ => tasks.Start(RunAsync), null, period, period);
        }
    }

    public void Dispose()
    {
        _timer?.Dispose();
    }

    private async Task RunAsync()
    {
        if (Interlocked.Exchange(ref _isRunning, 1) != 0)
        {
            return;
        }

        try
        {
            await StoreCall.RunAsync(
                () => _options.ArtifactStore.DeleteArtifactsBeforeAsync(ExportService.GetExpiry(_options), CancellationToken.None), CancellationToken.None).ConfigureAwait(false);
            foreach (Workspace workspace in _loader.GetAll())
            {
                await UpdateStateAsync(workspace).ConfigureAwait(false);
            }
        }
        catch (AgentHostException)
        {
            // The store does not work at present. The next round tries again.
        }
        finally
        {
            Volatile.Write(ref _isRunning, 0);
        }
    }

    private async ValueTask UpdateStateAsync(Workspace workspace)
    {
        if (workspace.State is not { } state || state.Current.Artifacts is not { Count: > 0 } shown)
        {
            return;
        }

        // Asked after the state, so that a file that is made in the meantime is not taken for one that is gone.
        IReadOnlyList<StoredFile> present = await StoreCall.RunAsync(
            () => _options.ArtifactStore.ListAsync(workspace.Owner.Principal, workspace.Id, StoredFileKind.Artifact, CancellationToken.None), CancellationToken.None).ConfigureAwait(false);
        var gone = shown.Select(static item => item.Id).Except(present.Select(static item => item.Id), StringComparer.Ordinal).ToHashSet(StringComparer.Ordinal);
        if (gone.Count > 0)
        {
            state.Update(current => current with { Artifacts = Array.AsReadOnly<ArtifactSummary>([.. current.Artifacts.Where(item => !gone.Contains(item.Id))]) });
        }
    }
}
