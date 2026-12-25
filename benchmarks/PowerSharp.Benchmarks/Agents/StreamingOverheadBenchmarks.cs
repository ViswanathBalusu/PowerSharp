// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Runtime.CompilerServices;
using System.Text;
using Microsoft.Extensions.AI;
using PowerSharp.Agents;
using PowerSharp.Agents.A2A;
using PowerSharp.Agents.AgUi;
using PowerSharp.Agents.TestKit;
using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;

namespace PowerSharp.Benchmarks.Agents;

/// <summary>
/// T41.17.02: what the host and an adapter together add to each streamed text delta (under 0.5 ms, NFR-AGT-003). An operation is a whole run in which a model that needs no time streams
/// <see cref="Deltas"/> deltas, from the request to the end of the event stream that a client reads in memory. So the start and the end of a run, which are not of a delta, are in the time too, and a delta
/// costs less than the time divided by <see cref="Deltas"/>. A run over the budget fails the benchmark.
/// </summary>
internal static class StreamingOverheadBenchmarks
{
    /// <summary>The number of deltas of a run.</summary>
    public const int Deltas = 1000;

    /// <summary>The time that a run may take: 0.5 ms for each delta.</summary>
    public static readonly TimeSpan Budget = TimeSpan.FromMilliseconds(0.5 * Deltas);

    public static IEnumerable<IBenchmark> Create()
    {
        yield return Of("agui.stream.x1000", static () => new Door(isA2A: false));
        yield return Of("a2a.stream.x1000", static () => new Door(isA2A: true));
    }

    private static Case<Door> Of(string id, Func<Door> create)
    {
        return new Case<Door>(
            () => new BenchmarkDescriptor(id, "agent", "none", "built:" + id, "not-hashed", ["NFR-AGT-003"]), create, static door => door.Stream(), after: static door => door.CheckAndForget());
    }

    /// <summary>A host behind one of the two adapters, and a client of it.</summary>
    private sealed class Door : IDisposable
    {
        private static readonly Principal s_user = new("bench-subject");

        private readonly bool _isA2A;
        private readonly AgentTestHost _kit;
        private readonly InMemoryHttpServer _server;
        private readonly string _workspace;
        private int _runs;
        private TimeSpan _time;
        private string _answer = string.Empty;

        // The clock is the real one, because the A2A adapter sends a few updates a second. No real model writes a thousand words at once, and a client that is a thousand events behind is
        // disconnected (FR-AGT-510), so the queue has room for the whole run.
        public Door(bool isA2A)
        {
            _isA2A = isA2A;
            _kit = new AgentTestHost(new Talker(), static options => options with { TimeProvider = TimeProvider.System, Limits = options.Limits with { MaxQueuedEvents = 4 * Deltas } });
            _workspace = Wait(_kit.Host.Workspaces.CreateAsync(s_user, "Bench").AsTask()).Id;
            var options = new A2AOptions { ArtifactUrl = static (request, workspace, artifact) => new Uri($"{request.Scheme}://{request.Host}/files/{workspace}/{artifact}") };
            _server = Wait(InMemoryHttpServer.StartAsync(application => _ = isA2A
                ? application.MapPowerSharpA2A("/a2a", _kit.Host, options)
                : application.MapPowerSharpAgUi("/agui", _kit.Host)));
        }

        public void Stream()
        {
            string number = (++_runs).ToString(CultureInfo.InvariantCulture);
            string body = _isA2A
                ? $$$$$"""{"message":{"messageId":"m-{{{{{number}}}}}","role":"ROLE_USER","parts":[{"text":"Talk."}],"metadata":{"powersharp":{"workspaceId":"{{{{{_workspace}}}}}"}}}}"""
                : $$$$$"""{"protocolVersion":"1.0","threadId":"t-{{{{{number}}}}}","runId":"r-{{{{{number}}}}}","messages":[{"id":"m-{{{{{number}}}}}","role":"user","content":"Talk."}],"forwardedProps":{"powersharp":{"workspaceId":"{{{{{_workspace}}}}}"}}}""";
            using var request = new HttpRequestMessage(HttpMethod.Post, _isA2A ? "/a2a/message:stream" : "/agui") { Content = new StringContent(body, Encoding.UTF8, _isA2A ? "application/a2a+json" : "application/json") };
            _ = request.Headers.TryAddWithoutValidation("Accept", "text/event-stream");
            if (_isA2A)
            {
                request.Headers.Add("A2A-Version", "1.0");
            }

            request.Options.Set(InMemoryHttpServer.User, InMemoryHttpServer.SignedIn(s_user.Id));
            long start = Stopwatch.GetTimestamp();
            using HttpResponseMessage response = Wait(_server.Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead));
            _answer = Wait(response.Content.ReadAsStringAsync());
            _time = Stopwatch.GetElapsedTime(start);
            if (response.StatusCode != HttpStatusCode.OK)
            {
                throw new InvalidOperationException("The benchmark was refused: " + _answer);
            }
        }

        /// <summary>Checks the last run, and removes its thread, so that every run finds the same host.</summary>
        public void CheckAndForget()
        {
            // AG-UI has an event for each delta. A2A sends the text up to now a few times a second, and the whole one at the end.
            bool isWhole = _isA2A ? _answer.Contains(Talker.Text, StringComparison.Ordinal) : _answer.Split("TEXT_MESSAGE_CONTENT").Length == Deltas + 1;
            if (!isWhole || _kit.Failures.Count > 0)
            {
                throw new InvalidOperationException("The run of the benchmark did not stream every delta: " + _answer[^Math.Min(_answer.Length, 1000)..]);
            }

            // The first runs are compiled while they run.
            if (_runs > 5 && _time > Budget)
            {
                throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"A delta took {_time.TotalMilliseconds / Deltas:F3} ms, and the budget is {Budget.TotalMilliseconds / Deltas:F3} ms."));
            }

            foreach (ThreadInfo thread in Wait(_kit.Host.Threads.ListAsync(s_user, _workspace).AsTask()))
            {
                _kit.Host.Threads.DeleteAsync(s_user, _workspace, thread.Id).AsTask().GetAwaiter().GetResult();
            }
        }

        public void Dispose()
        {
            _server.DisposeAsync().AsTask().GetAwaiter().GetResult();
            _kit.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }

        private static T Wait<T>(Task<T> task)
        {
            return task.GetAwaiter().GetResult();
        }
    }

    /// <summary>A model that says the same words every time, without a pause.</summary>
    private sealed class Talker : IChatClient
    {
        private const string Word = "word ";

        public static string Text { get; } = string.Concat(Enumerable.Repeat(Word, Deltas)).TrimEnd();

        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, Text)));
        }

        public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
            IEnumerable<ChatMessage> messages, ChatOptions? options = null, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            for (int i = 0; i < Deltas; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                yield return new ChatResponseUpdate(ChatRole.Assistant, Word);
            }

            yield return new ChatResponseUpdate { Role = ChatRole.Assistant, FinishReason = ChatFinishReason.Stop };
            await Task.CompletedTask;
        }

        public object? GetService(Type serviceType, object? serviceKey = null)
        {
            return null;
        }

        public void Dispose()
        {
        }
    }
}
