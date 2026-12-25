// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Agents.AgUi;

/// <summary>
/// Takes one request to the host and brings one segment of a run back (FR-AGT-203): it starts a run for a new message of the person, or lets one go on that waits for an answer.
/// All decisions are those of the host; this finds the thread, asks for the run and puts the events of the host into the stream.
/// </summary>
internal sealed class SegmentRunner(AgentHost host, AgUiOptions options)
{
    /// <summary>Starts the segment and waits for its first event. When this fails, the client has nothing yet and the thread is as it was.</summary>
    /// <param name="principal">Who asks.</param>
    /// <param name="input">The request.</param>
    /// <param name="workUntil">When the sign-in ends, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">Cancels the start, and later the run.</param>
    internal ValueTask<Segment> StartAsync(Principal principal, RunAgentInput input, DateTimeOffset? workUntil, CancellationToken cancellationToken)
    {
        return input.Resume.Count == 0 ? RunAsync(principal, input, workUntil, cancellationToken) : ResumeAsync(principal, input, workUntil, cancellationToken);
    }

    private async ValueTask<Segment> RunAsync(Principal principal, RunAgentInput input, DateTimeOffset? workUntil, CancellationToken cancellationToken)
    {
        string? workspace = await FindAsync(principal, input, cancellationToken).ConfigureAwait(false);
        IReadOnlyList<ThreadMessage> stored = workspace is null
            ? []
            : (await host.Threads.GetAsync(principal, workspace, input.ThreadId, cancellationToken).ConfigureAwait(false)).Messages;
        Reconciliation wanted = ThreadReconciler.Reconcile(stored, input.Messages);
        IReadOnlyList<InputMessage> news = await KeepUploadsAsync(principal, workspace ?? input.WorkspaceId, wanted.News, cancellationToken).ConfigureAwait(false);
        bool takesTools = host.Options.AllowClientTools;
        IReadOnlyList<ClientToolResult> results = takesTools ? wanted.Results : [];
        if (news.Count == 0 && results.Count == 0)
        {
            throw workspace is not null && await IsWaitingAsync(principal, workspace, input.ThreadId, cancellationToken).ConfigureAwait(false)
                ? AgUiErrors.OpenInterrupts()
                : AgUiErrors.NothingToDo();
        }

        string? created = null;
        try
        {
            if (workspace is null)
            {
                (workspace, created) = await CreateThreadAsync(principal, input, cancellationToken).ConfigureAwait(false);
            }

            InputMessage? last = news.Count == 0 ? null : news[^1];
            var request = new RunRequest(principal, workspace, input.ThreadId, last?.Content ?? [], input.Client, ChangeChannel.AgUi, takesTools ? input.Tools : null)
            {
                MessageId = last?.Id,
                EarlierMessages = [.. news.SkipLast(1).Select(message => new EarlierMessage(message.Content, message.Id))],
                Position = wanted.Position,
                Context = input.Context,
                ClientToolResults = results,
                WorkUntil = workUntil,
            };
            Segment segment = await OpenAsync(principal, workspace, input, null, stop => host.StartRunAsync(request, stop), cancellationToken).ConfigureAwait(false);
            try
            {
                AgentThread thread = await host.Threads.GetAsync(principal, workspace, input.ThreadId, cancellationToken).ConfigureAwait(false);
                segment.Correct(UpToMessageOf(thread, segment.RunId), input.Messages);
            }
            catch
            {
                await segment.DisposeAsync().ConfigureAwait(false);
                throw;
            }

            return segment;
        }
        catch (Exception exception)
        {
            if (created is not null)
            {
                // The workspace was made for this request alone, nobody knows of it, and nothing is in it.
                await DeleteAsync(principal, created).ConfigureAwait(false);
            }

            if (exception is AgentHostException failure && ClientToolMapping.ToRequest(failure) is { } same)
            {
                throw same;
            }

            throw;
        }
    }

    private async ValueTask<Segment> ResumeAsync(Principal principal, RunAgentInput input, DateTimeOffset? workUntil, CancellationToken cancellationToken)
    {
        string workspace = await FindAsync(principal, input, cancellationToken).ConfigureAwait(false) ?? throw AgUiErrors.UnknownThread();
        AgentThread thread = await host.Threads.GetAsync(principal, workspace, input.ThreadId, cancellationToken).ConfigureAwait(false);
        if (ThreadReconciler.HasNews(thread.Messages, input.Messages))
        {
            throw AgUiErrors.Malformed("/resume", "A request answers questions or brings a new message, and not both.");
        }

        AgentUiState state = await host.GetStateAsync(principal, workspace, cancellationToken).ConfigureAwait(false);
        if (state.Run is not { } run || run.ThreadId != input.ThreadId)
        {
            throw AgUiErrors.UnknownInterrupt();
        }

        IReadOnlyList<Interaction> questions = input.WantsA2ui ? host.GetRuns(principal).FirstOrDefault(record => record.Id == run.Id)?.Interactions ?? [] : [];

        // Whether the run waits, and whether the answers fit its questions, the host finds out under its lock.
        var request = new ResumeRequest(principal, run.Id, [.. input.Resume.Select(entry => ToResponse(entry, questions))], input.Client) { WorkUntil = workUntil };
        Segment segment = await OpenAsync(principal, workspace, input, run.Usage, stop => host.ResumeRunAsync(request, stop), cancellationToken).ConfigureAwait(false);
        segment.Correct(thread.Messages, input.Messages);
        return segment;
    }

    // Who shows the surface of a question may send what its form has. Everybody else sends what the schema of the question says.
    private static InteractionResponse ToResponse(ResumeEntry entry, IReadOnlyList<Interaction> questions)
    {
        InteractionResponse response = entry.ToResponse();
        return response.Payload is { } payload && questions.FirstOrDefault(question => question.Id == entry.InterruptId) is { } interaction
            ? response with { Payload = A2uiSurface.ReadResponse(interaction, payload) }
            : response;
    }

    private async ValueTask<Segment> OpenAsync(
        Principal principal,
        string workspace,
        RunAgentInput input,
        RunUsage? before,
        Func<CancellationToken, IAsyncEnumerable<AgentEvent>> start,
        CancellationToken cancellationToken)
    {
        var segment = new Segment(host, options, principal, workspace, input, before, start, cancellationToken);
        try
        {
            await segment.BeginAsync().ConfigureAwait(false);
            return segment;
        }
        catch
        {
            await segment.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    // A thread belongs to one workspace. A request that names another one is about something else than its client thinks.
    private async ValueTask<string?> FindAsync(Principal principal, RunAgentInput input, CancellationToken cancellationToken)
    {
        string? workspace = await host.Threads.FindWorkspaceAsync(principal, input.ThreadId, cancellationToken).ConfigureAwait(false);
        if (input.WorkspaceId is not { } named || named == workspace)
        {
            return workspace;
        }

        _ = await host.Workspaces.GetAsync(principal, named, cancellationToken).ConfigureAwait(false);
        return workspace is null
            ? null
            : throw AgUiErrors.Malformed("/forwardedProps/" + RunAgentInputReader.PowerSharp + "/workspaceId", "The thread belongs to another workspace.");
    }

    private async ValueTask<(string Workspace, string? Created)> CreateThreadAsync(Principal principal, RunAgentInput input, CancellationToken cancellationToken)
    {
        string? created = input.WorkspaceId is null ? (await host.Workspaces.CreateAsync(principal, cancellationToken: cancellationToken).ConfigureAwait(false)).Id : null;
        string workspace = input.WorkspaceId ?? created!;
        try
        {
            _ = await host.Threads.CreateAsync(principal, workspace, input.ThreadId, cancellationToken).ConfigureAwait(false);
            return (workspace, created);
        }
        catch (Exception exception)
        {
            if (created is not null)
            {
                await DeleteAsync(principal, created).ConfigureAwait(false);
            }

            // The client may have sent the request twice, and the other one was faster.
            if (exception is AgentHostException && await FindAsync(principal, input, cancellationToken).ConfigureAwait(false) is { } other)
            {
                return (other, null);
            }

            throw;
        }
    }

    private async ValueTask DeleteAsync(Principal principal, string workspace)
    {
        try
        {
            await host.Workspaces.DeleteAsync(principal, workspace, CancellationToken.None).ConfigureAwait(false);
        }
        catch (AgentHostException)
        {
            // The failure that led here is what the client has to know. The person sees an empty workspace and can delete it.
        }
    }

    // A file that the workspace does not have is a part that cannot be used. The protocol wants it skipped.
    private async ValueTask<IReadOnlyList<InputMessage>> KeepUploadsAsync(
        Principal principal, string? workspace, IReadOnlyList<InputMessage> news, CancellationToken cancellationToken)
    {
        if (!news.Any(message => message.Content.Any(part => part is UploadInput)))
        {
            return news;
        }

        IReadOnlyList<UploadRecord> uploads = workspace is null ? [] : await host.Artifacts.ListUploadsAsync(principal, workspace, cancellationToken).ConfigureAwait(false);
        return
        [
            .. news.Select(message => message with { Content = [.. message.Content.Where(part => part is not UploadInput file || uploads.Any(upload => upload.Id == file.UploadId))] })
                .Where(message => message.Content.Count > 0),
        ];
    }

    private async ValueTask<bool> IsWaitingAsync(Principal principal, string workspace, string threadId, CancellationToken cancellationToken)
    {
        AgentUiState state = await host.GetStateAsync(principal, workspace, cancellationToken).ConfigureAwait(false);
        return state.Run is { State: RunState.Waiting } run && run.ThreadId == threadId;
    }

    // The run may have added messages already. The client gets those as events.
    private static IReadOnlyList<ThreadMessage> UpToMessageOf(AgentThread thread, string runId)
    {
        int count = thread.Messages.Count;
        while (count > 0 && !(thread.Messages[count - 1] is UserMessage message && message.RunId == runId))
        {
            count--;
        }

        if (count == 0)
        {
            // Results of the client began the run, without a word of the person. They stand before everything that the run adds itself.
            count = thread.Messages.TakeWhile(message => message.RunId != runId).Count();
            count += thread.Messages.Skip(count).TakeWhile(message => message is ToolResultMessage && message.RunId == runId).Count();
        }

        return [.. thread.Messages.Take(count)];
    }
}
