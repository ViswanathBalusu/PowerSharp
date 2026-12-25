// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Agents;
using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;

namespace PowerSharp.Benchmarks.Agents;

/// <summary>
/// T41.02.08: an edit of a deck of 100 slides up to the state update that leaves the host (under 20 ms, NFR-AGT-001; the time includes the edit
/// itself), and the sizes of the state snapshot of 200 slides (under 64 KiB) and of the patch for a change of one slide (under 2 KiB,
/// NFR-AGT-004). A size is in the input ID of the result, and a size over its budget fails the benchmark.
/// </summary>
internal static class StateUpdateBenchmarks
{
    private const int SnapshotBudget = 64 * 1024;

    private const int PatchBudget = 2 * 1024;

    public static IEnumerable<IBenchmark> Create()
    {
        yield return Micro.Of("agui.state.update.100", "agent", static () => new Watched(100), static watched => _ = watched.EditAndAwaitPatch(), "NFR-AGT-001");

        yield return Sized("agui.state.snapshot.200", SnapshotBudget, static () =>
        {
            var watched = new Watched(200);
            AgentUiState state = AgentBenchmarkHost.Wait(watched.Host.Host.GetStateAsync(AgentBenchmarkHost.User, watched.Host.Workspace));
            return (watched, Encoding.UTF8.GetByteCount(state.ToJson()));
        }, static watched => _ = AgentBenchmarkHost.Wait(watched.Host.Host.GetStateAsync(AgentBenchmarkHost.User, watched.Host.Workspace)).ToJson());

        yield return Sized("agui.state.patch.200", PatchBudget, static () =>
        {
            var watched = new Watched(200);
            return (watched, watched.EditAndAwaitPatch());
        }, static watched => _ = watched.EditAndAwaitPatch());
    }

    private static Case<Watched> Sized(string id, int budget, Func<(Watched State, int Bytes)> create, Action<Watched> run)
    {
        int bytes = -1;
        return new Case<Watched>(
            () => new BenchmarkDescriptor(
                id, "agent", "none", string.Create(CultureInfo.InvariantCulture, $"built:{id};{bytes}-bytes-of-{budget}"), "not-hashed", ["NFR-AGT-004"]),
            () =>
            {
                (Watched state, bytes) = create();
                return bytes < budget ? state : throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"{id} has {bytes} bytes, over {budget}."));
            },
            run);
    }

    private sealed class Watched : IDisposable
    {
        private readonly CancellationTokenSource _stop = new();
        private readonly IAsyncEnumerator<WorkspaceEvent> _events;
        private Task<bool> _next;
        private int _edits;

        public Watched(int slides)
        {
            Host = new AgentBenchmarkHost(slides);
            _events = Host.Host.WatchAsync(AgentBenchmarkHost.User, Host.Workspace, cancellationToken: _stop.Token).GetAsyncEnumerator(_stop.Token);
            _next = _events.MoveNextAsync().AsTask();

            // The first edit brings the reader up to date, whatever the subscription sends on its own.
            _ = EditAndAwaitPatch();
        }

        public AgentBenchmarkHost Host { get; }

        public int EditAndAwaitPatch()
        {
            Host.Edit(++_edits);
            while (true)
            {
                if (!_next.GetAwaiter().GetResult())
                {
                    throw new InvalidOperationException("The events ended.");
                }

                WorkspaceEvent item = _events.Current;
                _next = _events.MoveNextAsync().AsTask();
                if (item is WorkspaceUpdate { Patch: { } patch, Change: not null })
                {
                    return patch.Utf8Json.Length;
                }
            }
        }

        public void Dispose()
        {
            _stop.Cancel();
            try
            {
                _ = _next.GetAwaiter().GetResult();
            }
            catch (OperationCanceledException)
            {
            }

            _events.DisposeAsync().AsTask().GetAwaiter().GetResult();
            _stop.Dispose();
            Host.Dispose();
        }
    }
}
