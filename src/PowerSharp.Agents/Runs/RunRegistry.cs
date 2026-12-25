// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Agents;

/// <summary>
/// Starts the runs of a host and brings each of them to its end (FR-AGT-090, FR-AGT-091, FR-AGT-102). A run ends exactly once, whatever happens in it: its messages go to
/// the thread, the workspace is saved, the state says how it ended, and its last event is the end.
/// </summary>
internal sealed class RunRegistry(AgentHostOptions options, WorkspaceCatalog workspaces, ThreadCatalog threads, ExportService exports)
{
    private readonly Lock _lock = new();
    private readonly HashSet<AgentRun> _active = [];
    private readonly ResumeHandler _resume = new(options, workspaces);
    private readonly ClientTools _clientTools = new(options);
    private bool _isClosed;

    /// <summary>Gets or sets what is called at each point where a run can be stopped. It is for tests.</summary>
    internal Action<string>? Hook { get; set; }

    /// <summary>Starts a run, and subscribes the caller before anything can be missed.</summary>
    internal async ValueTask<(AgentRun Run, RunEventLog.Subscription Events)> StartAsync(RunRequest request, CancellationToken cancellationToken)
    {
        ClientStateValidator.Validate(request.Client);
        ClientContext.Validate(request.Context, options.Limits);
        IReadOnlyList<ClientTool> clientTools = _clientTools.Read(request.ClientTools);

        // Results of the client let the conversation go on without a word of the person.
        bool hasMessage = request.Input.Count > 0 || request.EarlierMessages.Count > 0 || request.ClientToolResults.Count == 0;
        NewMessage[] news = hasMessage ? [.. request.EarlierMessages.Select((message, i) => Read(message, i)), Read(request.Input, "/input", request.MessageId)] : [];
        using WorkspaceAccess access = await workspaces.AcquireAsync(request.Principal, request.WorkspaceId, exclusive: true, cancellationToken).ConfigureAwait(false);
        Workspace workspace = access.Workspace;
        if (workspace.Run is { IsActive: true } present)
        {
            throw present.State == RunState.Waiting ? HostErrors.InteractionPending() : HostErrors.RunInProgress();
        }

        await RequireUploadsAsync(request, [.. news.SelectMany(message => message.Uploads)], cancellationToken).ConfigureAwait(false);
        lock (_lock)
        {
            // Asked before the message is in the thread, and again when the run is there.
            ObjectDisposedException.ThrowIf(_isClosed, typeof(AgentHost));
        }

        string id = EntityId.New(options.IdSource, EntityKind.Run);
        AgentThread thread = await threads.ChangeAsync(
            access,
            request.ThreadId,
            request.Position,
            (ids, present, newId, now) =>
            {
                // An ID of the client is kept when nothing in the thread has it, and nothing before it in the request.
                var used = new HashSet<string>(ids, StringComparer.Ordinal);
                string IdOf(string? wanted)
                {
                    return HostText.IsName(wanted) && used.Add(wanted!) ? wanted! : newId();
                }

                return [.. _clientTools.Answer(present, request.ClientToolResults, hasMessage, id, IdOf, now), .. ToMessages(news, id, IdOf, now)];
            },
            cancellationToken).ConfigureAwait(false);

        // From here on the run exists and nothing cancels its start.
        var context = new RunContext(workspace.Owner.Principal, workspace.Id, request.ThreadId, id, request.Channel);
        var run = new AgentRun(context, options, Hook, request.WorkUntil);
        lock (_lock)
        {
            ObjectDisposedException.ThrowIf(_isClosed, typeof(AgentHost));
            _ = _active.Add(run);
        }

        workspaces.RunLedger.Begin(run);

        workspace.Run = run;
        RunEventLog.Subscription events = run.Events.SubscribeToSegment(0);
        run.Start();
        run.Events.Add(new RunStarted(request.ThreadId, request.Channel, isResumed: false));
        run.Report(access, run.Budget.Usage);
        try
        {
            await workspaces.SaveRunAsync(access).ConfigureAwait(false);
        }
        catch (AgentHostException)
        {
            // Without the note a restart would not tell the person that the run broke off. That is no reason not to start it, and the next try is scheduled.
        }

        _ = Task.Run(() => ExecuteAsync(run, thread, request, clientTools), CancellationToken.None);
        return (run, events);
    }

    /// <summary>Finds a run that is active, or the last one of a workspace that is in memory.</summary>
    /// <exception cref="AgentHostException">The principal has no such run (<c>PSA4101</c>).</exception>
    internal AgentRun Find(Principal principal, string runId)
    {
        return workspaces.FindRun(principal, runId) ?? throw HostErrors.NotFound();
    }

    /// <summary>Lets a run go on that waits, and subscribes the caller to what follows.</summary>
    internal async ValueTask<(AgentRun Run, RunEventLog.Subscription Events)> ResumeAsync(ResumeRequest request, CancellationToken cancellationToken)
    {
        AgentRun run = Find(request.Principal, request.RunId);
        return (run, await _resume.ResumeAsync(run, request, cancellationToken).ConfigureAwait(false));
    }

    /// <summary>Lets no run start any more, cancels those that go on and waits for their end.</summary>
    internal async Task CloseAsync()
    {
        AgentRun[] runs;
        lock (_lock)
        {
            _isClosed = true;
            runs = [.. _active];
        }

        await Task.WhenAll(runs.Select(run => run.CancelAsync(CancellationToken.None))).ConfigureAwait(false);
    }

    private static IEnumerable<ThreadMessage> ToMessages(NewMessage[] news, string runId, Func<string?, string> idOf, DateTimeOffset now)
    {
        return news.Select(message => new UserMessage(idOf(message.Id), now, runId, message.Text, message.Uploads));
    }

    private static NewMessage Read(EarlierMessage message, int index)
    {
        string pointer = "/earlierMessages/" + index.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return message is { Input: not null } ? Read(message.Input, pointer + "/input", message.MessageId) : throw HostErrors.Rejected("A message has no content.", pointer);
    }

    private static NewMessage Read(IReadOnlyList<UserInput> input, string inputPointer, string? id)
    {
        var texts = new List<string>();
        var uploads = new List<string>();
        for (int i = 0; i < input.Count; i++)
        {
            string pointer = inputPointer + "/" + i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            switch (input[i])
            {
                case TextInput { Text: { } text } when HostText.IsWellFormed(text):
                    texts.Add(text);
                    break;
                case UploadInput { UploadId: { } upload } when EntityId.Is(upload, EntityKind.Upload):
                    if (!uploads.Contains(upload))
                    {
                        uploads.Add(upload);
                    }

                    break;
                default:
                    throw HostErrors.Rejected("A part of the message is neither text nor the ID of an uploaded file.", pointer);
            }
        }

        string all = string.Join("\n\n", texts);
        return string.IsNullOrWhiteSpace(all) && uploads.Count == 0
            ? throw HostErrors.Rejected("The message is empty.", inputPointer)
            : new NewMessage(id, all, uploads.AsReadOnly());
    }

    private async ValueTask RequireUploadsAsync(RunRequest request, IReadOnlyList<string> uploads, CancellationToken cancellationToken)
    {
        if (uploads.Count == 0)
        {
            return;
        }

        IReadOnlyList<StoredFile> present = await StoreCall.RunAsync(
            () => options.ArtifactStore.ListAsync(request.Principal, request.WorkspaceId, StoredFileKind.Upload, cancellationToken), cancellationToken).ConfigureAwait(false);
        if (!uploads.All(id => present.Any(file => file.Id == id)))
        {
            throw HostErrors.Rejected("The workspace has no such uploaded file.", "/input");
        }
    }

    private async Task ExecuteAsync(AgentRun run, AgentThread thread, RunRequest request, IReadOnlyList<ClientTool> clientTools)
    {
        var transcript = new RunTranscript(thread, options.Limits.MaxMessagesPerThread);
        var recorder = new InteractionRecorder(options, run, transcript);
        var gate = new InteractionGate(options, workspaces, threads, run, transcript, recorder);
        var telemetry = new AgentTelemetry(options, run.Context);
        using AgentTelemetry.RunSpan span = telemetry.StartRun();
        AgentHostException? failure = null;
        RunState state = RunState.Completed;
        IReadOnlyList<string> pending = [];
        try
        {
            await TakeSnapshotAsync(run).ConfigureAwait(false);
            pending = await new DeckAgentLoop(options, workspaces, exports, run, transcript, gate, telemetry)
                .RunAsync(request.Client, request.Context, clientTools).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            (state, failure) = Judge(run, exception);
        }

        run.Budget.Pause();

        // Before the last event, so that who has read the run to its end finds the cause in the log, and without the lock of the workspace.
        AgentHostException? told = failure;
        if (told is not null)
        {
            Tell(run, told);
        }

        try
        {
            (state, failure) = await FinishAsync(run, transcript, recorder, span, state, failure, pending).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            // The end itself failed. The run ends nevertheless, and says so.
            state = RunState.Failed;
            failure = exception as AgentHostException ?? HostErrors.Defect(exception);
            run.State = state;
            Tell(run, failure);
            told = failure;
            EndSpan(span, run, state, failure);
            run.Finish(ToEvent(state, failure, run.Usage, []));
        }

        // The store failed at the end of a run that was in order until then.
        if (failure is not null && failure != told)
        {
            Tell(run, failure);
        }

        workspaces.RunLedger.End(run);

        lock (_lock)
        {
            _ = _active.Remove(run);
        }

        run.Release();
    }

    // After the first events, which must not wait for the store (NFR-AGT-002), and before the agent can change anything. A run without its snapshot can still be undone.
    private async ValueTask TakeSnapshotAsync(AgentRun run)
    {
        try
        {
            using WorkspaceAccess access = await workspaces.AcquireAsync(
                run.Context.Principal, run.Context.WorkspaceId, exclusive: true, run.Cancellation.Token).ConfigureAwait(false);
            _ = await workspaces.Snapshots.TakeAsync(access, SnapshotReason.Run, null, run.Id, run.Cancellation.Token).ConfigureAwait(false);
        }
        catch (AgentHostException)
        {
            // The store failed, which the state of the workspace says when it is about the deck itself.
        }
    }

    // Why a run was stopped counts more than the exception that came of it.
    private static (RunState State, AgentHostException? Failure) Judge(AgentRun run, Exception exception)
    {
        return run.Cancellation.Reason switch
        {
            RunStop.Cancelled => (RunState.Cancelled, null),
            RunStop.OutOfTime => (RunState.Failed, HostErrors.Budget("The run has taken as long as it may.")),
            RunStop.SignedOut => (RunState.Failed, HostErrors.SignedOut()),
            _ => (RunState.Failed, exception as AgentHostException ?? HostErrors.Defect(exception)),
        };
    }

    // Nothing cancels the end of a run: it is what makes a cancelled run leave everything in order.
    private async ValueTask<(RunState State, AgentHostException? Failure)> FinishAsync(
        AgentRun run, RunTranscript transcript, InteractionRecorder recorder, AgentTelemetry.RunSpan span, RunState state, AgentHostException? failure, IReadOnlyList<string> pending)
    {
        using WorkspaceAccess access = await workspaces.AcquireAsync(run.Context.Principal, run.Context.WorkspaceId, exclusive: true, CancellationToken.None).ConfigureAwait(false);
        CloseInteractions(run, recorder);
        AnswerOpenCalls(run, transcript, pending);
        List<ThreadMessage> messages = transcript.GetUnsaved();
        try
        {
            if (messages.Count > 0)
            {
                _ = await threads.AppendAsync(access, run.Context.ThreadId, (_, _) => messages, CancellationToken.None).ConfigureAwait(false);
            }
        }
        catch (AgentHostException exception)
        {
            Note(exception);
        }

        // The run is over before the save, which takes the note of an active run out of the store.
        run.State = state;
        try
        {
            await workspaces.SaveAsync(access).ConfigureAwait(false);
        }
        catch (AgentHostException exception)
        {
            Note(exception);
        }

        run.State = state;
        RunUsage usage = run.Usage;
        run.Report(access, usage);
        EndSpan(span, run, state, failure);
        run.Finish(ToEvent(state, failure, usage, pending));
        return (state, failure);

        // Only a run that would have been completed fails because of the store: what ended another one is what its owner has to know.
        void Note(AgentHostException exception)
        {
            if (state == RunState.Completed)
            {
                state = RunState.Failed;
                failure = exception;
            }
        }
    }

    // Before the last event, so that who has read the run to its end finds its span.
    private static void EndSpan(AgentTelemetry.RunSpan span, AgentRun run, RunState state, AgentHostException? failure)
    {
        span.End(state, run.Budget.Usage);
        if (failure is not null)
        {
            span.Fail(failure);
        }

        span.Dispose();
    }

    // A question that nobody has answered ends with the run, and the thread says how.
    private static void CloseInteractions(AgentRun run, InteractionRecorder recorder)
    {
        IReadOnlyList<(Interaction Interaction, bool IsExpired)> unanswered = run.Interactions.Close();
        recorder.RecordEnd(unanswered);
        foreach ((Interaction interaction, _) in unanswered)
        {
            run.Events.Add(new InteractionResolved(interaction.Id, InteractionStatus.Cancelled));
        }
    }

    // Every call in a thread has a result, except those that wait for the client: a model does not take a conversation in which one is missing, and a person sees that nothing more comes.
    private void AnswerOpenCalls(AgentRun run, RunTranscript transcript, IReadOnlyList<string> pending)
    {
        if (transcript.Turns[^1] is not { Assistant: { } answer } turn)
        {
            return;
        }

        foreach (ThreadToolCall call in answer.ToolCalls.Where(call => turn.ResultOf(call.Id) is null && !pending.Contains(call.Id, StringComparer.Ordinal)))
        {
            string result = turn.Messages.OfType<InteractionMessage>().Any(message => message.ToolCallId == call.Id && message.AnsweredBy is null)
                ? HostResults.Unanswered
                : turn.IsStarted(call.Id) ? HostResults.Interrupted : HostResults.NotExecuted;
            string id = EntityId.New(options.IdSource, EntityKind.Message);
            turn.Add(new ToolResultMessage(id, options.TimeProvider.GetUtcNow(), run.Id, call.Id, result, IsError: true), []);
            run.Events.Add(new ToolCallResult(id, call.Id, call.Name, result, isError: true));
        }
    }

    private static AgentEvent ToEvent(RunState state, AgentHostException? failure, RunUsage usage, IReadOnlyList<string> pending)
    {
        return failure is null
            ? new RunFinished(state == RunState.Cancelled ? RunOutcome.Cancelled : RunOutcome.Completed, [], usage) { PendingToolCallIds = pending.Count == 0 ? null : pending }
            : new RunFailed(failure.Code.ToString(), failure.Message, failure.Hint, usage);
    }

    private sealed record NewMessage(string? Id, string Text, IReadOnlyList<string> Uploads);

    private void Tell(AgentRun run, AgentHostException failure)
    {
        if (failure.InnerException is { } cause)
        {
            try
            {
                options.RunFailure?.Invoke(run.Context, cause);
            }
            catch (Exception)
            {
                // The log of the operator does not work. The run has ended all the same.
            }
        }
    }
}
