// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Agents;
using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;

namespace PowerSharp.Benchmarks.Agents;

/// <summary>
/// T41.03.10: a run request up to <c>RunStarted</c> and the state snapshot, with a model that never answers (under 100 ms for a loaded
/// workspace, NFR-AGT-002). The run is cancelled after each measurement.
/// </summary>
internal static class RunStartBenchmarks
{
    public static IEnumerable<IBenchmark> Create()
    {
        yield return new Case<Started>(
            static () => Micro.Describe("agui.run.first-events.100", "agent", "NFR-AGT-002"),
            static () => new Started(),
            static started => started.Start(),
            // A new thread for each run, because a thread holds a limited number of messages and a workspace of threads.
            before: static started => started.NewThread(),
            after: static started => started.Cancel());
    }

    private sealed class Started : IDisposable
    {
        private readonly AgentBenchmarkHost _host = new(100);
        private string _thread = "";
        private IAsyncEnumerator<AgentEvent>? _events;
        private string? _run;

        public void NewThread()
        {
            if (_thread.Length > 0)
            {
                _host.Host.Threads.DeleteAsync(AgentBenchmarkHost.User, _host.Workspace, _thread).AsTask().GetAwaiter().GetResult();
            }

            _thread = AgentBenchmarkHost.Wait(_host.Host.Threads.CreateAsync(AgentBenchmarkHost.User, _host.Workspace)).Id;
        }

        public void Start()
        {
            var request = new RunRequest(AgentBenchmarkHost.User, _host.Workspace, _thread, [new TextInput("Please help.")]);
            _events = _host.Host.StartRunAsync(request).GetAsyncEnumerator();
            _run = Next() is RunStarted started ? started.RunId : throw new InvalidOperationException("The run did not start.");
            if (Next() is not StateSnapshot)
            {
                throw new InvalidOperationException("The state did not follow the start.");
            }
        }

        public void Cancel()
        {
            _host.Host.CancelRunAsync(AgentBenchmarkHost.User, _run!).AsTask().GetAwaiter().GetResult();
            while (AgentBenchmarkHost.Wait(_events!.MoveNextAsync()))
            {
            }

            _events.DisposeAsync().AsTask().GetAwaiter().GetResult();
            _host.Host.WaitForRunAsync(AgentBenchmarkHost.User, _run!).AsTask().GetAwaiter().GetResult();
        }

        public void Dispose()
        {
            _host.Dispose();
        }

        private AgentEvent Next()
        {
            return AgentBenchmarkHost.Wait(_events!.MoveNextAsync()) ? _events.Current : throw new InvalidOperationException("The events ended.");
        }
    }
}
