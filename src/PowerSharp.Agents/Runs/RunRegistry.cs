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
internal sealed class RunRegistry(AgentHostOptions options, WorkspaceCatalog workspaces, ThreadCatalog threads)
{
    private const string NotExecuted = """{"status":"notExecuted","note":"The run ended before the tool was called."}""";
    private const string Interrupted = """{"status":"interrupted","note":"The run ended while the tool was at work. Look at the deck before you rely on what it did."}""";

    private readonly Lock _lock = new();
    private readonly HashSet<AgentRun> _active = [];
    private bool _isClosed;

    /// <summary>Gets or sets what is called at each point where a run can be stopped. It is for tests.</summary>
    internal Action<string>? Hook { get; set; }

    /// <summary>Starts a run, and subscribes the caller before anything can be missed.</summary>
    internal async ValueTask<(AgentRun Run, RunEventLog.Subscription Events)> StartAsync(RunRequest request, CancellationToken cancellationToken)
    {
        ClientStateValidator.Validate(request.Client);
        (string text, IReadOnlyList<string> uploads) = Read(request.Input);
        using WorkspaceAccess access = await workspaces.AcquireAsync(request.Principal, request.WorkspaceId, exclusive: true, cancellationToken).ConfigureAwait(false);
        Workspace workspace = access.Workspace;
        if (workspace.Run is { IsActive: true } present)
        {
            throw present.State == RunState.Waiting ? HostErrors.InteractionPending() : HostErrors.RunInProgress();
        }

        await RequireUploadsAsync(request, uploads, cancellationToken).ConfigureAwait(false);
        lock (_lock)
        {
            // Asked before the message is in the thread, and again when the run is there.
            ObjectDisposedException.ThrowIf(_isClosed, typeof(AgentHost));
        }

        string id = EntityId.New(options.IdSource, EntityKind.Run);
        AgentThread thread = await threads.AppendAsync(
            access, request.ThreadId, (newId, now) => [new UserMessage(newId(), now, id, text, uploads)], cancellationToken).ConfigureAwait(false);

        // From here on the run exists and nothing cancels its start.
        var context = new RunContext(workspace.Owner.Principal, workspace.Id, request.ThreadId, id, request.Channel);
        var run = new AgentRun(context, options, Hook);
        lock (_lock)
        {
            ObjectDisposedException.ThrowIf(_isClosed, typeof(AgentHost));
            _ = _active.Add(run);
        }

        workspace.Run = run;
        RunEventLog.Subscription events = run.Events.Subscribe(0);
        run.Budget.Start();
        run.Events.Add(new RunStarted(request.ThreadId, request.Channel, isResumed: false));
        run.Report(access, run.Budget.Usage);
        _ = Task.Run(() => ExecuteAsync(run, thread, request.Client), CancellationToken.None);
        return (run, events);
    }

    /// <summary>Finds a run that is active, or the last one of a workspace that is in memory.</summary>
    /// <exception cref="AgentHostException">The principal has no such run (<c>PSA4101</c>).</exception>
    internal AgentRun Find(Principal principal, string runId)
    {
        return workspaces.FindRun(principal, runId) ?? throw HostErrors.NotFound();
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

    private static (string Text, IReadOnlyList<string> Uploads) Read(IReadOnlyList<UserInput> input)
    {
        var texts = new List<string>();
        var uploads = new List<string>();
        for (int i = 0; i < input.Count; i++)
        {
            string pointer = "/input/" + i.ToString(System.Globalization.CultureInfo.InvariantCulture);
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
            ? throw HostErrors.Rejected("The message is empty.", "/input")
            : (all, uploads.AsReadOnly());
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

    private async Task ExecuteAsync(AgentRun run, AgentThread thread, ClientState? client)
    {
        var transcript = new RunTranscript(thread, options.Limits.MaxMessagesPerThread);
        var telemetry = new AgentTelemetry(options, run.Context);
        using AgentTelemetry.RunSpan span = telemetry.StartRun();
        AgentHostException? failure = null;
        RunState state = RunState.Completed;
        try
        {
            await new DeckAgentLoop(options, workspaces, run, transcript, telemetry).RunAsync(client).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            (state, failure) = Judge(run, exception);
        }

        run.Budget.Pause();
        try
        {
            (state, failure) = await FinishAsync(run, transcript, state, failure).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            // The end itself failed. The run ends nevertheless, and says so.
            state = RunState.Failed;
            failure = exception as AgentHostException ?? HostErrors.Defect(exception);
            run.State = state;
            run.Finish(ToEvent(state, failure, GetUsage(run)));
        }

        span.End(state, run.Budget.Usage);
        if (failure is not null)
        {
            span.Fail(failure);
            Tell(run, failure);
        }

        lock (_lock)
        {
            _ = _active.Remove(run);
        }

        run.Release();
    }

    // Why a run was stopped counts more than the exception that came of it.
    private static (RunState State, AgentHostException? Failure) Judge(AgentRun run, Exception exception)
    {
        return run.Cancellation.Reason switch
        {
            RunStop.Cancelled => (RunState.Cancelled, null),
            RunStop.OutOfTime => (RunState.Failed, HostErrors.Budget("The run has taken as long as it may.")),
            _ => (RunState.Failed, exception as AgentHostException ?? HostErrors.Defect(exception)),
        };
    }

    // Nothing cancels the end of a run: it is what makes a cancelled run leave everything in order.
    private async ValueTask<(RunState State, AgentHostException? Failure)> FinishAsync(AgentRun run, RunTranscript transcript, RunState state, AgentHostException? failure)
    {
        using WorkspaceAccess access = await workspaces.AcquireAsync(run.Context.Principal, run.Context.WorkspaceId, exclusive: true, CancellationToken.None).ConfigureAwait(false);
        AnswerOpenCalls(run, transcript);
        List<ThreadMessage> messages = transcript.GetNewMessages();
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

        try
        {
            await workspaces.SaveAsync(access).ConfigureAwait(false);
        }
        catch (AgentHostException exception)
        {
            Note(exception);
        }

        run.State = state;
        RunUsage usage = GetUsage(run);
        run.Report(access, usage);
        run.Finish(ToEvent(state, failure, usage));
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

    // Every call in a thread has a result: a model does not take a conversation in which one is missing, and a person sees that nothing more comes.
    private void AnswerOpenCalls(AgentRun run, RunTranscript transcript)
    {
        if (transcript.Turns[^1] is not { Assistant: { } answer } turn)
        {
            return;
        }

        foreach (ThreadToolCall call in answer.ToolCalls.Where(call => turn.ResultOf(call.Id) is null))
        {
            string result = turn.IsStarted(call.Id) ? Interrupted : NotExecuted;
            turn.Add(new ToolResultMessage(EntityId.New(options.IdSource, EntityKind.Message), options.TimeProvider.GetUtcNow(), run.Id, call.Id, result, IsError: true), []);
            run.Events.Add(new ToolCallResult(call.Id, call.Name, result, isError: true));
        }
    }

    private static RunUsage GetUsage(AgentRun run)
    {
        return run.Budget.Usage with { DurationMs = (long)run.Budget.Elapsed.TotalMilliseconds };
    }

    private static AgentEvent ToEvent(RunState state, AgentHostException? failure, RunUsage usage)
    {
        return failure is null
            ? new RunFinished(state == RunState.Cancelled ? RunOutcome.Cancelled : RunOutcome.Completed, [], usage)
            : new RunFailed(failure.Code.ToString(), failure.Message, failure.Hint, usage);
    }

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
