// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Agents.AgUi;

/// <summary>
/// The events of the host between the start of a run, or its resumption, and its end or its next question. Whoever disposes it before the end takes the run with it: that is the
/// rule of the host for AG-UI, where the stream is the only connection that a client has (FR-AGT-211).
/// </summary>
internal sealed class Segment : IAsyncDisposable
{
    private readonly AgentHost _host;
    private readonly Principal _principal;
    private readonly string _workspaceId;
    private readonly string _threadId;
    private readonly StateEvents _state;
    private readonly EventMapper _mapper;
    private readonly ReasoningEvents _reasoning = new();
    private readonly A2uiActivities? _surfaces;
    private readonly TimeSpan _interval;
    private readonly PeriodicTimer _silence;
    private readonly CancellationTokenSource _stop;
    private readonly IAsyncEnumerator<AgentEvent> _events;
    private MessagesSnapshotEvent? _correction;
    private Task<bool>? _next;
    private Task<bool>? _tick;
    private long _sequence;

    internal Segment(
        AgentHost host,
        AgUiOptions options,
        Principal principal,
        string workspaceId,
        RunAgentInput input,
        RunUsage? before,
        Func<CancellationToken, IAsyncEnumerable<AgentEvent>> start,
        CancellationToken cancellationToken)
    {
        _host = host;
        _principal = principal;
        _workspaceId = workspaceId;
        _threadId = input.ThreadId;
        _state = new StateEvents(input.Client);
        _mapper = new EventMapper(input.ThreadId, input.RunId, _state, before);
        _surfaces = input.WantsA2ui ? new A2uiActivities() : null;

        // One timer for the stream, which begins again with each event.
        _interval = options.HeartbeatInterval;
        _silence = new PeriodicTimer(_interval, host.Options.TimeProvider);
        _stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _events = start(_stop.Token).GetAsyncEnumerator(_stop.Token);
    }

    /// <summary>Gets the ID of the run in the host.</summary>
    internal string RunId { get; private set; } = string.Empty;

    /// <summary>Starts the run and waits for its first event.</summary>
    /// <exception cref="AgentHostException">The host refused.</exception>
    internal async ValueTask BeginAsync()
    {
        if (!await _events.MoveNextAsync().ConfigureAwait(false))
        {
            throw new InvalidOperationException("The run has no events.");
        }

        RunId = _events.Current.RunId;
    }

    /// <summary>Compares what the client sent with the thread, and tells the client when it has something else (FR-AGT-206).</summary>
    internal void Correct(IReadOnlyList<ThreadMessage> stored, IReadOnlyList<InputMessage> sent)
    {
        _correction = ThreadReconciler.IsSame(stored, sent) ? null : EventMapper.Map(stored);
    }

    /// <summary>Writes the segment up to its last event.</summary>
    internal async Task WriteAsync(SseWriter writer, CancellationToken cancellationToken)
    {
        do
        {
            AgentEvent item = _events.Current;
            _sequence = item.Sequence;
            if (item is RunFinished or RunFailed)
            {
                await EndAsync(writer, item, isWhole: true, cancellationToken).ConfigureAwait(false);
                return;
            }

            foreach (AgUiEvent thought in _reasoning.Map(item))
            {
                await SendAsync(writer, thought, cancellationToken).ConfigureAwait(false);
            }

            if (_mapper.Map(item) is { } mapped)
            {
                await SendAsync(writer, mapped, cancellationToken).ConfigureAwait(false);
            }

            if (_surfaces?.Map(item) is { } activity)
            {
                await SendAsync(writer, activity, cancellationToken).ConfigureAwait(false);
            }

            if (item is RunStarted && _correction is not null)
            {
                await SendAsync(writer, _correction, cancellationToken).ConfigureAwait(false);
            }
        }
        while (await MoveNextAsync(writer, cancellationToken).ConfigureAwait(false));

        // The client has read too slowly, and the host has let go of the events that were waiting for it and of the run (FR-AGT-510). It gets how that ended.
        await EndAsync(writer, await FindEndAsync(cancellationToken).ConfigureAwait(false), isWhole: false, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Closes what is open, so that an error can end the stream.</summary>
    internal async ValueTask CloseAsync(SseWriter writer, CancellationToken cancellationToken)
    {
        foreach (AgUiEvent end in (AgUiEvent[])[.. _reasoning.Close(), .. _mapper.Close()])
        {
            await SendAsync(writer, end, cancellationToken).ConfigureAwait(false);
        }
    }

    public async ValueTask DisposeAsync()
    {
        // The enumeration of the host can only end when nobody waits for its next event.
        await _stop.CancelAsync().ConfigureAwait(false);
        if (_next is not null)
        {
            await ((Task)_next).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }

        await _events.DisposeAsync().ConfigureAwait(false);
        _silence.Dispose();
        _stop.Dispose();
    }

    private async ValueTask EndAsync(SseWriter writer, AgentEvent last, bool isWhole, CancellationToken cancellationToken)
    {
        await CloseAsync(writer, cancellationToken).ConfigureAwait(false);
        if (!isWhole || last is RunFinished { Outcome: RunOutcome.Waiting })
        {
            // While a person decides, the client may be closed and opened again. What it has then is what these two say.
            AgentUiState state = await _host.GetStateAsync(_principal, _workspaceId, cancellationToken).ConfigureAwait(false);
            AgentThread thread = await _host.Threads.GetAsync(_principal, _workspaceId, _threadId, cancellationToken).ConfigureAwait(false);
            await SendAsync(writer, _state.Snapshot(state), cancellationToken).ConfigureAwait(false);
            await SendAsync(writer, EventMapper.Map(thread.Messages), cancellationToken).ConfigureAwait(false);
        }

        if (_surfaces is not null)
        {
            LintSummary? lint = last is RunFinished { Outcome: RunOutcome.Completed } ? (await _host.GetStateAsync(_principal, _workspaceId, cancellationToken).ConfigureAwait(false)).Lint : null;
            foreach (AgUiEvent activity in A2uiActivities.End(last, lint))
            {
                await SendAsync(writer, activity, cancellationToken).ConfigureAwait(false);
            }
        }

        await SendAsync(writer, last is RunFailed failed ? _mapper.Finish(failed) : _mapper.Finish((RunFinished)last), cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<AgentEvent> FindEndAsync(CancellationToken cancellationToken)
    {
        await _host.CancelRunAsync(_principal, RunId, cancellationToken).ConfigureAwait(false);
        AgentEvent? last = null;
        await foreach (AgentEvent item in _host.AttachAsync(_principal, RunId, _sequence, cancellationToken).ConfigureAwait(false))
        {
            last = item;
        }

        return last ?? throw new InvalidOperationException("The run has no end.");
    }

    private async ValueTask SendAsync(SseWriter writer, AgUiEvent item, CancellationToken cancellationToken)
    {
        await writer.WriteAsync(item, cancellationToken).ConfigureAwait(false);
        _silence.Period = _interval;
    }

    private async ValueTask<bool> MoveNextAsync(SseWriter writer, CancellationToken cancellationToken)
    {
        _next = _events.MoveNextAsync().AsTask();
        while (!_next.IsCompleted)
        {
            _tick ??= _silence.WaitForNextTickAsync(CancellationToken.None).AsTask();
            if (await Task.WhenAny(_next, _tick).ConfigureAwait(false) == _tick)
            {
                _tick = null;
                await writer.WriteHeartbeatAsync(cancellationToken).ConfigureAwait(false);
            }
        }

        return await _next.ConfigureAwait(false);
    }
}
