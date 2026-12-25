// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.AI;
using PowerSharp.Ai;

namespace PowerSharp.Agents;

/// <summary>
/// The features of spec 39 section 5 as tools of a run (FR-AGT-105): generate, alternative texts, notes, translate, summarize, review and ask. They run on the chat client of the run, use up its
/// budget, hide what the redactor of the host finds, and make their changes like every other tool: after the approval that the policy of the host asks for, on the version that was shown.
/// </summary>
internal static class FeatureToolSet
{
    /// <summary>Gets the names of the tools, also when the settings of the host have switched them off.</summary>
    internal static IReadOnlyList<string> Names => PowerSharp.Ai.FeatureTools.Names;

    /// <summary>Lets the toolset of a run have them, unless <see cref="ToolsetOptions.IncludeFeatureTools"/> says no.</summary>
    internal static ToolsetOptions AddTo(ToolsetOptions tools, AgentHostOptions options, AgentRun run, IChatClient chat)
    {
        return tools with
        {
            Features = new FeatureToolSettings
            {
                Client = new JoinedBudget(chat, run.Budget, options.Tools.Tokens),
                Redactor = options.Redactor,
                BeginStep = new FeatureProgress(run.Events).Begin,
            },
        };
    }

    /// <summary>Lets a toolset have them that is only looked at: before a run there is no model.</summary>
    internal static ToolsetOptions AddTo(ToolsetOptions tools)
    {
        return tools with { Features = new FeatureToolSettings { Client = NoClient.Instance } };
    }

    private sealed class NoClient : IChatClient
    {
        internal static NoClient Instance { get; } = new();

        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException();
        }

        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
            IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException();
        }

        public object? GetService(Type serviceType, object? serviceKey = null)
        {
            return null;
        }

        public void Dispose()
        {
            // There is nothing to release.
        }
    }
}
