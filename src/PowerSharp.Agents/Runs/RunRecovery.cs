// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Agents;

/// <summary>
/// Brings a run to its end that a restart of the host broke off (spec 41 section 6.8). Its open questions are gone with the memory of the host, so nobody can answer them any
/// more. The deck is the one that was saved last.
/// </summary>
internal sealed class RunRecovery(AgentHostOptions options)
{
    /// <summary>Gives the open tool calls of the run a result, so that the thread can go on, and makes the run that has failed.</summary>
    internal async ValueTask<AgentRun> BreakOffAsync(Workspace workspace, StoredRun stored)
    {
        Principal principal = workspace.Owner.Principal;
        await workspace.Owner.ThreadGate.WaitAsync(CancellationToken.None).ConfigureAwait(false);
        try
        {
            AgentThread? thread = await StoreCall.RunAsync(
                () => options.ThreadStore.GetAsync(principal, workspace.Id, stored.ThreadId, CancellationToken.None), CancellationToken.None).ConfigureAwait(false);
            if (thread is not null && Answer(thread, stored.Id) is { } answered)
            {
                await StoreCall.RunAsync(() => options.ThreadStore.SaveAsync(principal, answered, CancellationToken.None), CancellationToken.None).ConfigureAwait(false);
            }
        }
        catch (AgentHostException)
        {
            // The thread stays as it is. Who asks for it hears of the store, and the workspace can be used all the same.
        }
        finally
        {
            _ = workspace.Owner.ThreadGate.Release();
        }

        var context = new RunContext(principal, workspace.Id, stored.ThreadId, stored.Id, stored.Channel);
        return AgentRun.BrokenOff(context, options, stored, HostErrors.Store("The host ended while the run was at work or waited for a person. What was saved before stays."));
    }

    private AgentThread? Answer(AgentThread thread, string runId)
    {
        var answered = new HashSet<string>(thread.Messages.OfType<ToolResultMessage>().Select(message => message.ToolCallId), StringComparer.Ordinal);
        DateTimeOffset now = options.TimeProvider.GetUtcNow();
        ToolResultMessage[] added =
        [
            .. thread.Messages.OfType<AssistantMessage>().Where(message => message.RunId == runId).SelectMany(message => message.ToolCalls)
                .Where(call => !answered.Contains(call.Id))
                .Select(call => new ToolResultMessage(EntityId.New(options.IdSource, EntityKind.Message), now, runId, call.Id, HostResults.BrokenOff, IsError: true)),
        ];
        return added.Length == 0
            ? null
            : new AgentThread(
                thread.Info with { UpdatedAt = now, MessageCount = thread.Messages.Count + added.Length }, Array.AsReadOnly<ThreadMessage>([.. thread.Messages, .. added]));
    }
}
