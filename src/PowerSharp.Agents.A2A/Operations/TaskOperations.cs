// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Text;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;

namespace PowerSharp.Agents.A2A;

/// <summary><c>GetTask</c>, <c>ListTasks</c>, <c>CancelTask</c> and <c>SubscribeToTask</c> (FR-AGT-252, FR-AGT-262, FR-AGT-263).</summary>
internal sealed class TaskOperations(AgentHost host, A2AOptions options, TaskCatalog tasks)
{
    internal ValueTask<WireTask> GetAsync(Principal principal, TaskRequest request, HttpRequest http, CancellationToken cancellationToken)
    {
        return MapAsync(principal, tasks.Get(principal, request.Id), request.HistoryLength, new ArtifactMapper(host, options, http, null), cancellationToken);
    }

    /// <summary>Gets a page of the tasks of the principal, the one that changed last first. The token of the next page names the last task of this one, so nothing is kept for it.</summary>
    internal async ValueTask<WireTaskPage> ListAsync(Principal principal, ListTasksRequest request, HttpRequest http, CancellationToken cancellationToken)
    {
        (DateTimeOffset Time, string Id)? after = request.PageToken is { } token ? ReadToken(token) : null;
        A2ATask[] matches =
        [
            .. tasks.List(principal).Where(task =>
                (request.ContextId is null || task.ContextId == request.ContextId)
                && (request.State is null || task.State == request.State)
                && (request.ChangedSince is not { } since || task.ChangedAt >= since)),
        ];
        A2ATask[] rest = after is { } last
            ? [.. matches.Where(task => task.ChangedAt < last.Time || (task.ChangedAt == last.Time && string.CompareOrdinal(task.Id, last.Id) < 0))]
            : matches;
        var threads = new Dictionary<string, IReadOnlyList<ThreadMessage>>(StringComparer.Ordinal);
        ArtifactMapper? artifacts = request.IncludeArtifacts ? new ArtifactMapper(host, options, http, null) : null;
        var page = new List<WireTask>();
        foreach (A2ATask task in rest.Take(request.PageSize))
        {
            if (!threads.TryGetValue(task.ContextId, out IReadOnlyList<ThreadMessage>? messages))
            {
                messages = await TaskMapper.ReadThreadAsync(host, principal, task, cancellationToken).ConfigureAwait(false);
                if (task.Run is not null)
                {
                    threads.Add(task.ContextId, messages);
                }
            }

            // A list says where the tasks are. Who wants the conversation, too, says how much of it.
            page.Add(await TaskMapper.MapAsync(principal, task, messages, request.HistoryLength ?? 0, artifacts, null, cancellationToken).ConfigureAwait(false));
        }

        return new WireTaskPage(page, rest.Length > page.Count ? WriteToken(rest[page.Count - 1]) : string.Empty, request.PageSize, matches.Length);
    }

    internal async ValueTask<WireTask> CancelAsync(Principal principal, TaskRequest request, HttpRequest http, CancellationToken cancellationToken)
    {
        if (tasks.Get(principal, request.Id).IsTerminal)
        {
            throw A2AError.TaskNotCancelable.Because();
        }

        try
        {
            await host.CancelRunAsync(principal, request.Id, cancellationToken).ConfigureAwait(false);
        }
        catch (AgentHostException exception) when (exception.Is(HostCodes.NotFound))
        {
            // It ended by itself, and its workspace has another run already.
        }

        A2ATask task = tasks.Get(principal, request.Id);
        return task.State == TaskStates.Canceled
            ? await MapAsync(principal, task, null, new ArtifactMapper(host, options, http, null), cancellationToken).ConfigureAwait(false)
            : throw A2AError.TaskNotCancelable.Because();
    }

    /// <summary>Makes a stream of a task that goes on. For one that waits for an answer it has only the task: nothing happens until somebody answers.</summary>
    internal async ValueTask<TaskEventStream> SubscribeAsync(Principal principal, TaskRequest request, HttpRequest http, CancellationToken cancellationToken)
    {
        A2ATask task = tasks.Get(principal, request.Id);
        if (task.IsTerminal)
        {
            throw A2AError.UnsupportedOperation.Because("The task has ended, so nothing more happens to it.");
        }

        IDisposable? place = options.Admission?.Invoke(http.HttpContext, A2AActivity.Stream);
        try
        {
            // Whoever follows the task answers for it from now on, as the one did who began it.
            host.ExtendRun(principal, task.Id, options.WorkUntil?.Invoke(http.HttpContext));
            var artifacts = new ArtifactMapper(host, options, http, null);
            WireTask first = await MapAsync(principal, task, request.HistoryLength, artifacts, cancellationToken).ConfigureAwait(false);

            // From the beginning, because the message that the agent is writing began before now.
            EventReader? events = task.State == TaskStates.Working ? new EventReader(stop => host.AttachAsync(principal, task.Id, 0, stop), cancellationToken) : null;
            return new TaskEventStream(host, options, tasks, principal, artifacts, task, first, events) { Sequence = task.Run!.Sequence, Place = place };
        }
        catch
        {
            place?.Dispose();
            throw;
        }
    }

    private async ValueTask<WireTask> MapAsync(Principal principal, A2ATask task, int? historyLength, ArtifactMapper artifacts, CancellationToken cancellationToken)
    {
        IReadOnlyList<ThreadMessage> messages = await TaskMapper.ReadThreadAsync(host, principal, task, cancellationToken).ConfigureAwait(false);
        return await TaskMapper.MapAsync(principal, task, messages, historyLength, artifacts, null, cancellationToken).ConfigureAwait(false);
    }

    private static string WriteToken(A2ATask task)
    {
        return Base64Url.EncodeToString(Encoding.UTF8.GetBytes(task.ChangedAt.UtcTicks.ToString(CultureInfo.InvariantCulture) + ":" + task.Id));
    }

    private static (DateTimeOffset Time, string Id) ReadToken(string token)
    {
        if (token.Length <= 256 && Base64Url.IsValid(token))
        {
            string text = Encoding.UTF8.GetString(Base64Url.DecodeFromChars(token));
            int colon = text.IndexOf(':', StringComparison.Ordinal);
            if (colon > 0
                && long.TryParse(text.AsSpan(0, colon), NumberStyles.None, CultureInfo.InvariantCulture, out long ticks)
                && ticks <= DateTimeOffset.MaxValue.UtcTicks)
            {
                return (new DateTimeOffset(ticks, TimeSpan.Zero), text[(colon + 1)..]);
            }
        }

        throw A2AError.InvalidParams.Because("The token of the page is not one of this agent.", "pageToken");
    }
}
