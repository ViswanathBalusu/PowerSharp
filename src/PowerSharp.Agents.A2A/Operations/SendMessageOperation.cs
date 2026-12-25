// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;

namespace PowerSharp.Agents.A2A;

/// <summary>
/// <c>SendMessage</c> and <c>SendStreamingMessage</c> (FR-AGT-252, FR-AGT-253, FR-AGT-256): a message begins a task in a new or a known context, or answers the questions of a task
/// that waits. What the host refuses becomes a task as the table in spec 41 section 5.5 says.
/// </summary>
internal sealed class SendMessageOperation(AgentHost host, A2AOptions options, TaskCatalog tasks)
{
    private readonly PartReader _parts = new(host, options.UrlPartResolver);

    /// <summary>Sends the message and waits until the task has ended or asks something, unless the client does not want to wait.</summary>
    internal async ValueTask<WireTask> SendAsync(Principal principal, SendMessageRequest request, HttpRequest http, CancellationToken cancellationToken)
    {
        Sent sent = await BeginAsync(principal, request.Message, http, cancellationToken).ConfigureAwait(false);
        A2ATask task = sent.Task;
        if (sent.Events is { } events)
        {
            await using (events.ConfigureAwait(false))
            {
                if (!request.ReturnImmediately)
                {
                    await WaitAsync(principal, task.Id, events, cancellationToken).ConfigureAwait(false);
                }
            }

            task = tasks.Get(principal, task.Id);
        }

        IReadOnlyList<ThreadMessage> messages = await TaskMapper.ReadThreadAsync(host, principal, task, cancellationToken).ConfigureAwait(false);
        return await TaskMapper.MapAsync(principal, task, messages, request.HistoryLength, ArtifactsFor(request, http), sent.Notice, cancellationToken, A2uiParts.IsWanted(http, request.Message)).ConfigureAwait(false);
    }

    /// <summary>Sends the message and makes the stream of its task.</summary>
    internal async ValueTask<TaskEventStream> StreamAsync(Principal principal, SendMessageRequest request, HttpRequest http, CancellationToken cancellationToken)
    {
        Sent sent = await BeginAsync(principal, request.Message, http, cancellationToken).ConfigureAwait(false);
        A2ATask task = sent.Task;
        try
        {
            ArtifactMapper artifacts = ArtifactsFor(request, http);
            bool hasSurfaces = A2uiParts.IsWanted(http, request.Message);
            IReadOnlyList<ThreadMessage> messages = await TaskMapper.ReadThreadAsync(host, principal, task, cancellationToken).ConfigureAwait(false);
            if (task.State == TaskStates.Submitted)
            {
                // The answers of the agent come as events, however fast it was.
                messages = [.. messages.Where(message => message is UserMessage)];
            }

            WireTask first = await TaskMapper.MapAsync(
                principal, task, messages, request.HistoryLength, task.State == TaskStates.Submitted ? null : artifacts, sent.Notice, cancellationToken, hasSurfaces).ConfigureAwait(false);
            return new TaskEventStream(host, options, tasks, principal, artifacts, task, first, sent.Events) { Sequence = sent.Events?.Current.Sequence ?? 0, HasSurfaces = hasSurfaces };
        }
        catch when (sent.Events is not null)
        {
            await sent.Events.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    private ArtifactMapper ArtifactsFor(SendMessageRequest request, HttpRequest http)
    {
        return new ArtifactMapper(host, options, http, request.AcceptedOutputModes);
    }

    private async ValueTask<Sent> BeginAsync(Principal principal, InputMessage message, HttpRequest http, CancellationToken cancellationToken)
    {
        DateTimeOffset? workUntil = options.WorkUntil?.Invoke(http.HttpContext);
        IDisposable? place = options.Admission?.Invoke(http.HttpContext, A2AActivity.Run);
        try
        {
            Sent sent = message.TaskId is null
                ? await StartAsync(principal, message, workUntil, cancellationToken).ConfigureAwait(false)
                : await ReplyAsync(principal, message, workUntil, cancellationToken).ConfigureAwait(false);
            if (sent.Events is not null && place is not null)
            {
                _ = HoldAsync(place, principal, sent.Task.Id);
                place = null;
            }

            return sent;
        }
        finally
        {
            place?.Dispose();
        }
    }

    // The agent has its place until it works no more, whether or not anybody waits for it.
    private async Task HoldAsync(IDisposable place, Principal principal, string runId)
    {
        using (place)
        {
            try
            {
                await host.WaitForRunAsync(principal, runId).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is AgentHostException or ObjectDisposedException)
            {
                // It has ended already.
            }
        }
    }

    // ------------------------------------------------------------------ a new task

    private async ValueTask<Sent> StartAsync(Principal principal, InputMessage message, DateTimeOffset? workUntil, CancellationToken cancellationToken)
    {
        _parts.RequireInput(message.Parts);
        string? workspace = await FindWorkspaceAsync(principal, message, cancellationToken).ConfigureAwait(false);
        string? context = message.ContextId;
        string? created = null;
        IReadOnlyList<UserInput> input = [];
        try
        {
            workspace ??= created = (await host.Workspaces.CreateAsync(principal, cancellationToken: cancellationToken).ConfigureAwait(false)).Id;
            context ??= (await host.Threads.CreateAsync(principal, workspace, cancellationToken: cancellationToken).ConfigureAwait(false)).Id;
            input = await _parts.ReadAsync(principal, workspace, message.Parts, cancellationToken).ConfigureAwait(false);
            IReadOnlyList<ClientContextEntry> references = await HistoryOptions
                .DescribeAsync(host, tasks, principal, message.ReferenceTaskIds, cancellationToken).ConfigureAwait(false);
            var request = new RunRequest(principal, workspace, context, input, Channel: ChangeChannel.A2A) { MessageId = message.MessageId, Context = references, WorkUntil = workUntil };
            EventReader events = await OpenAsync(stop => host.StartRunAsync(request, stop), cancellationToken).ConfigureAwait(false);
            AgentEvent started = events.Current;

            // The task is told as accepted, and its first event says that the agent works.
            return new Sent(tasks.Get(principal, started.RunId) with { State = TaskStates.Submitted, ChangedAt = started.Time }, events, null);
        }
        catch (Exception exception)
        {
            if (created is not null)
            {
                await DeleteAsync(principal, created).ConfigureAwait(false);
            }
            else if (workspace is not null)
            {
                await _parts.DeleteAsync(principal, workspace, input).ConfigureAwait(false);
            }

            if (exception is AgentHostException refusal)
            {
                return Refuse(principal, created is null ? context : null, refusal);
            }

            throw;
        }
    }

    // A context is a thread, and that belongs to one workspace. An ID that the principal does not have is refused, and not made: the IDs come from the host.
    private async ValueTask<string?> FindWorkspaceAsync(Principal principal, InputMessage message, CancellationToken cancellationToken)
    {
        const string Field = "message.metadata.powersharp.workspaceId";
        if (message.ContextId is { } context)
        {
            string workspace = await host.Threads.FindWorkspaceAsync(principal, context, cancellationToken).ConfigureAwait(false)
                ?? throw A2AError.InvalidParams.Because("You have no such context. Leave the member out to begin a new one.", "message.contextId");
            return message.WorkspaceId is null || message.WorkspaceId == workspace ? workspace : throw A2AError.InvalidParams.Because("The context belongs to another workspace.", Field);
        }

        if (message.WorkspaceId is not { } named)
        {
            return null;
        }

        try
        {
            return (await host.Workspaces.GetAsync(principal, named, cancellationToken).ConfigureAwait(false)).Id;
        }
        catch (AgentHostException exception) when (exception.Is(HostCodes.NotFound))
        {
            throw A2AError.InvalidParams.Because("You have no such workspace.", Field);
        }
    }

    // The door does not know why the host refuses, only whether it is about the request or about the time, a limit or a rule.
    private Sent Refuse(Principal principal, string? context, AgentHostException refusal)
    {
        switch (refusal.Code.ToString())
        {
            case HostCodes.InteractionPending when context is not null && FindWaiting(principal, context) is { } waiting:
                return new Sent(waiting, null, NoticeOf(refusal));
            case HostCodes.InteractionPending or HostCodes.RunInProgress:
            case HostCodes.InputRejected when string.IsNullOrEmpty(refusal.RequestPointer):
                return new Sent(tasks.Refuse(principal, context, TaskStates.Rejected, refusal), null, null);
            case HostCodes.BudgetExceeded or HostCodes.ModelUnavailable or HostCodes.StoreFailure:
                return new Sent(tasks.Refuse(principal, context, TaskStates.Failed, refusal), null, null);
            default:
                throw A2AErrorMapper.Map(refusal, "message");
        }
    }

    private A2ATask? FindWaiting(Principal principal, string context)
    {
        return tasks.List(principal).FirstOrDefault(task => task.ContextId == context && task.State == TaskStates.InputRequired);
    }

    private async ValueTask DeleteAsync(Principal principal, string workspace)
    {
        try
        {
            await host.Workspaces.DeleteAsync(principal, workspace, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is AgentHostException or ObjectDisposedException)
        {
            // The failure that led here is what the client has to know. The person sees an empty workspace and can delete it.
        }
    }

    // ------------------------------------------------------------------ a task that waits

    private async ValueTask<Sent> ReplyAsync(Principal principal, InputMessage message, DateTimeOffset? workUntil, CancellationToken cancellationToken)
    {
        A2ATask task = tasks.Get(principal, message.TaskId!);
        if (message.ContextId is { } context && context != task.ContextId)
        {
            throw A2AError.InvalidParams.Because("The task belongs to another context.", "message.contextId");
        }

        if (task.IsTerminal)
        {
            throw A2AError.UnsupportedOperation.Because("The task has ended. Send a message with its contextId and without a taskId to go on.");
        }

        IReadOnlyList<Interaction> questions = task.Run!.Interactions;
        IReadOnlyList<InteractionResponse> responses;
        try
        {
            responses = PartReader.ReadResponses(message.Parts, questions);
        }
        catch (AgentHostException exception)
        {
            return await RefuseReplyAsync(principal, task, exception, cancellationToken).ConfigureAwait(false);
        }

        if (responses.Count == 0)
        {
            if (task.State != TaskStates.InputRequired)
            {
                throw A2AError.UnsupportedOperation.Because("The task is at work and takes no message. Wait until it asks something or has ended.");
            }

            if (InteractionParts.OfText(questions, PartReader.ReadText(message.Parts)) is not { } response)
            {
                return new Sent(task, null, NewNotice("A text does not answer this. Send a data part of the type " + InteractionParts.ResponseType + "."));
            }

            responses = [response];
        }

        try
        {
            var request = new ResumeRequest(principal, task.Id, responses) { WorkUntil = workUntil };
            EventReader events = await OpenAsync(stop => host.ResumeRunAsync(request, stop), cancellationToken).ConfigureAwait(false);
            return new Sent(tasks.Get(principal, task.Id) with { State = TaskStates.Working, ChangedAt = events.Current.Time }, events, null);
        }
        catch (AgentHostException exception)
        {
            return await RefuseReplyAsync(principal, task, exception, cancellationToken).ConfigureAwait(false);
        }
    }

    private async ValueTask<Sent> RefuseReplyAsync(Principal principal, A2ATask task, AgentHostException exception, CancellationToken cancellationToken)
    {
        switch (exception.Code.ToString())
        {
            case HostCodes.InteractionPending or HostCodes.InteractionInvalid when tasks.Get(principal, task.Id) is { State: TaskStates.InputRequired } present:
                return new Sent(present, null, NoticeOf(exception));
            case HostCodes.InteractionExpired:
                // The run is about to end for that reason. This waits for it.
                await host.CancelRunAsync(principal, task.Id, cancellationToken).ConfigureAwait(false);
                return new Sent(tasks.Get(principal, task.Id), null, null);
            default:
                throw A2AErrorMapper.Map(exception, "message.parts");
        }
    }

    private (string Id, string Text) NoticeOf(AgentHostException exception)
    {
        return NewNotice(exception.Hint.Length == 0 ? exception.Message : exception.Message + " " + exception.Hint);
    }

    private (string Id, string Text) NewNotice(string text)
    {
        return (TaskCatalog.NewId(host.Options, EntityKind.Message), text);
    }

    // ------------------------------------------------------------------ both

    // The failures of the host come with the first event.
    private static async ValueTask<EventReader> OpenAsync(Func<CancellationToken, IAsyncEnumerable<AgentEvent>> open, CancellationToken cancellationToken)
    {
        var events = new EventReader(open, cancellationToken);
        try
        {
            return await events.MoveNextAsync().ConfigureAwait(false) ? events : throw new InvalidOperationException("The run has no events.");
        }
        catch
        {
            await events.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    private async ValueTask WaitAsync(Principal principal, string taskId, EventReader events, CancellationToken cancellationToken)
    {
        long sequence = events.Current.Sequence;
        while (await events.MoveNextAsync().ConfigureAwait(false))
        {
            sequence = events.Current.Sequence;
            if (events.Current is RunFinished or RunFailed)
            {
                return;
            }
        }

        // The host has let go of this reader because it was too slow. The task goes on.
        while (tasks.Get(principal, taskId).State == TaskStates.Working)
        {
            await foreach (AgentEvent item in host.AttachAsync(principal, taskId, sequence, cancellationToken).ConfigureAwait(false))
            {
                sequence = item.Sequence;
                if (item is RunFinished or RunFailed)
                {
                    return;
                }
            }
        }
    }

    /// <summary>What became of a message.</summary>
    /// <param name="Task">The task.</param>
    /// <param name="Events">The events of the run, of which the first has come, or <see langword="null"/> when nothing goes on.</param>
    /// <param name="Notice">Why the task still waits, with an ID for the message that says so, or <see langword="null"/>.</param>
    private sealed record Sent(A2ATask Task, EventReader? Events, (string Id, string Text)? Notice);
}
