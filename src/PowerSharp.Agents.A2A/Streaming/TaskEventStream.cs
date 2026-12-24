// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Agents.A2A;

/// <summary>
/// The stream of a task (FR-AGT-255): the task as it is, then each change, up to the state in which it ends or waits for somebody. The host holds a bounded number of events for
/// each reader and lets go of one that falls behind (FR-AGT-510). Its stream ends then without such a state, and the client subscribes again.
/// </summary>
internal sealed class TaskEventStream : IAsyncDisposable
{
    private readonly AgentHost _host;
    private readonly TaskCatalog _tasks;
    private readonly Principal _principal;
    private readonly ArtifactMapper _artifacts;
    private readonly A2ATask _task;
    private readonly WireTask _first;
    private readonly EventReader? _events;
    private readonly HashSet<string> _sent = new(StringComparer.Ordinal);
    private readonly TextCoalescer _text;
    private readonly PeriodicTimer _silence;
    private readonly TimeSpan _interval;
    private readonly CancellationTokenSource _stop = new();
    private Task<bool>? _tick;
    private Task? _due;

    /// <summary>Makes the stream.</summary>
    /// <param name="host">The host.</param>
    /// <param name="options">The settings.</param>
    /// <param name="tasks">The tasks.</param>
    /// <param name="principal">Who reads.</param>
    /// <param name="artifacts">What makes the artifacts.</param>
    /// <param name="task">The task as <paramref name="first"/> shows it.</param>
    /// <param name="first">What the stream begins with.</param>
    /// <param name="events">The events after that, which the stream disposes, or <see langword="null"/> when there are none.</param>
    internal TaskEventStream(
        AgentHost host, A2AOptions options, TaskCatalog tasks, Principal principal, ArtifactMapper artifacts, A2ATask task, WireTask first, EventReader? events)
    {
        _host = host;
        _tasks = tasks;
        _principal = principal;
        _artifacts = artifacts;
        _task = task;
        _first = first;
        _events = events;
        _sent.UnionWith((first.Artifacts ?? []).Select(artifact => artifact.ArtifactId));
        _text = new TextCoalescer(TimeSpan.FromSeconds(1) / options.TextUpdatesPerSecond, host.Options.TimeProvider);

        // One timer for the stream, which begins again with each event.
        _interval = options.HeartbeatInterval;
        _silence = new PeriodicTimer(_interval, host.Options.TimeProvider);
    }

    /// <summary>Gets or sets the number of the last event that <c>first</c> has already. Those up to it are read, because a message can go on in later ones, and not told.</summary>
    internal long Sequence { get; init; }

    /// <summary>Gets or sets what counts the stream, or <see langword="null"/>. It is disposed with it.</summary>
    internal IDisposable? Place { get; init; }

    /// <summary>Gets whether questions come as A2UI surfaces as well.</summary>
    internal bool HasSurfaces { get; init; }

    /// <summary>Writes the stream up to its end.</summary>
    internal async Task WriteAsync(SseWriter writer, CancellationToken cancellationToken)
    {
        await SendAsync(writer, new WireStreamResponse { Task = _first }, cancellationToken).ConfigureAwait(false);
        if (_events is null)
        {
            return;
        }

        if (_task.State == TaskStates.Submitted)
        {
            await SendAsync(writer, new WireStatus(TaskStates.Working, _first.Status.Timestamp), cancellationToken).ConfigureAwait(false);
        }

        while (await MoveNextAsync(writer, cancellationToken).ConfigureAwait(false))
        {
            switch (_events.Current)
            {
                case RunFinished or RunFailed when _events.Current.Sequence > Sequence:
                    await EndAsync(writer, _events.Current, cancellationToken).ConfigureAwait(false);
                    return;
                case TextStarted started:
                    _text.Begin(started.MessageId);
                    break;
                case TextDelta delta:
                    _text.Add(delta.MessageId, delta.Text, isNews: delta.Sequence > Sequence);
                    break;
                case ArtifactCreated created:
                    await SendAsync(writer, created.Artifact, cancellationToken).ConfigureAwait(false);
                    break;
                default:
                    break;
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync().ConfigureAwait(false);
        if (_events is not null)
        {
            await _events.DisposeAsync().ConfigureAwait(false);
        }

        _silence.Dispose();
        _stop.Dispose();
        Place?.Dispose();
    }

    // What the events have told already is told here only if some of them were lost, and the last status says the rest.
    private async ValueTask EndAsync(SseWriter writer, AgentEvent last, CancellationToken cancellationToken)
    {
        if (_tasks.Find(_principal, _task.Id) is not { Run: { } run } task)
        {
            // The workspace was deleted, and the task with it.
            return;
        }

        foreach (ArtifactSummary artifact in run.Artifacts)
        {
            await SendAsync(writer, artifact, cancellationToken).ConfigureAwait(false);
        }

        if (last is RunFinished { Outcome: RunOutcome.Waiting } waiting)
        {
            // Somebody may have answered through another door in the meantime. This part of the task ended with the question all the same.
            task = task with { State = TaskStates.InputRequired, ChangedAt = last.Time, Run = run with { Interactions = waiting.Interactions } };
        }

        IReadOnlyList<ThreadMessage> messages = await TaskMapper.ReadThreadAsync(_host, _principal, task, cancellationToken).ConfigureAwait(false);
        await SendAsync(writer, TaskMapper.MapStatus(task, messages, hasSurfaces: HasSurfaces), cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<bool> MoveNextAsync(SseWriter writer, CancellationToken cancellationToken)
    {
        Task<bool> next = _events!.MoveNextAsync();
        while (true)
        {
            // Looked at also when events come one after the other without a pause.
            if (_text.TryTake(out string? id, out string? text))
            {
                var status = new WireStatus(TaskStates.Working, A2AJson.Write(_host.Options.TimeProvider.GetUtcNow())) { Message = MessageMapper.OfAgent(id, _task, text) };
                await SendAsync(writer, status, cancellationToken).ConfigureAwait(false);
            }

            if (next.IsCompleted)
            {
                return await next.ConfigureAwait(false);
            }

            _tick ??= _silence.WaitForNextTickAsync(CancellationToken.None).AsTask();
            if (_due is null or { IsCompleted: true })
            {
                _due = _text.Wait is { } wait ? Task.Delay(wait, _host.Options.TimeProvider, _stop.Token) : null;
            }

            Task first = await Task.WhenAny(_due is null ? [next, _tick] : [next, _tick, _due]).ConfigureAwait(false);
            if (first == _tick)
            {
                _tick = null;
                await writer.WriteHeartbeatAsync(cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private async ValueTask SendAsync(SseWriter writer, ArtifactSummary artifact, CancellationToken cancellationToken)
    {
        if (_sent.Add(artifact.Id))
        {
            WireArtifact mapped = await _artifacts.MapAsync(_principal, _task.Run!.WorkspaceId, artifact, cancellationToken).ConfigureAwait(false);
            await SendAsync(
                writer,
                new WireStreamResponse { ArtifactUpdate = new WireArtifactUpdate(_task.Id, _task.ContextId, mapped, Append: false, LastChunk: true) },
                cancellationToken).ConfigureAwait(false);
        }
    }

    private ValueTask SendAsync(SseWriter writer, WireStatus status, CancellationToken cancellationToken)
    {
        return SendAsync(writer, new WireStreamResponse { StatusUpdate = new WireStatusUpdate(_task.Id, _task.ContextId, status) }, cancellationToken);
    }

    private async ValueTask SendAsync(SseWriter writer, WireStreamResponse response, CancellationToken cancellationToken)
    {
        _silence.Period = _interval;
        await writer.WriteAsync(A2AJson.Write(response), cancellationToken).ConfigureAwait(false);
    }
}
