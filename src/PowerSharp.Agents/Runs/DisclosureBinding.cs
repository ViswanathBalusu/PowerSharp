// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Microsoft.Extensions.AI;
using PowerSharp.AgentInterface;
using PowerSharp.Ai;
using PowerSharp.Disclosure;

namespace PowerSharp.Agents;

/// <summary>
/// Reports every change that a run makes to the disclosure hook of the application (FR-AGT-103, FR-AIS-207), in the transaction of the change: what the hook does to the deck, such as its
/// marks, comes and goes with the change. Only the way of a run to its deck leads here, so what a person does is never reported. An undo makes nothing, and takes the marks back too.
/// </summary>
/// <param name="hook">The hook.</param>
/// <param name="clock">The clock.</param>
/// <param name="runId">The run.</param>
internal sealed class DisclosureBinding(IAiDisclosureHook hook, TimeProvider clock, string runId)
{
    /// <summary>What the name of the feature begins with. The ID of the run comes after it.</summary>
    internal const string FeaturePrefix = "agentRun:";

    private string?[] _models = [];

    /// <summary>Notes which model has answered: what it calls for now is its work.</summary>
    internal void Observe(IChatClient chat, ModelAnswer answer)
    {
        Volatile.Write(ref _models, [answer.ModelId, chat.GetService<ChatClientMetadata>()?.DefaultModelId]);
    }

    /// <summary>Reports a change that is about to be committed.</summary>
    internal void OnCommitting(Presentation presentation, CommitRefs refs)
    {
        AiChange[] changes =
        [
            .. refs.Created.Select(static item => new AiChange(item, AiChangeKind.Generated)),
            .. refs.Changed.Select(static item => new AiChange(item, AiChangeKind.Edited)),
        ];

        // What the batch has deleted later on is not there to be marked.
        AiChange[] present = [.. changes.Where(change => RefResolver.Default.TryResolve(presentation, change.Ref, out _, out _))];
        if (present.Length > 0)
        {
            hook.OnChanged(presentation, AiChangeRecords.CreateSet(FeaturePrefix + runId, Volatile.Read(ref _models), clock.GetUtcNow(), present));
        }
    }
}
