// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.AI;
using PowerSharp.AgentInterface.Views;

namespace PowerSharp.Agents;

/// <summary>
/// The chat client of a run as its features get it (FR-AGT-097, FR-AGT-106): each of their calls uses up the budget of the run, next to the budget that the feature has itself. A call that the
/// run may not make any more ends the run with <c>PSA4108</c>, and not only the tool.
/// </summary>
internal sealed class JoinedBudget(IChatClient inner, RunBudgetTracker budget, ITokenEstimator tokens) : IChatClient
{
    /// <summary>Estimates the tokens of messages for limits that hold where a client reports nothing.</summary>
    internal static long Estimate(IEnumerable<ChatMessage> messages, ITokenEstimator tokens)
    {
        return messages.Sum(message => message.Contents.Sum(content => content switch
        {
            TextContent text => (long)tokens.Count(text.Text),
            FunctionResultContent { Result: string result } => tokens.Count(result),
            FunctionCallContent call => 16 + tokens.Count(call.Name),
            DataContent => HistoryBudget.TokensPerImage,
            _ => 0,
        }));
    }

    public async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<ChatMessage> request = [.. messages];
        Take();
        ChatResponse? response = null;
        try
        {
            // A client that does not react to a cancellation, or blocks its thread, does not hold up the run.
            response = await Task.Run(() => inner.GetResponseAsync(request, options, cancellationToken), cancellationToken).WaitAsync(cancellationToken).ConfigureAwait(false);
            return response;
        }
        finally
        {
            budget.AddTokens(response?.Usage, Estimate(request, tokens), response is null ? 0 : tokens.Count(response.Text));
        }
    }

    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        // No feature streams. One that did would get past the budget here.
        throw new NotSupportedException();
    }

    public object? GetService(Type serviceType, object? serviceKey = null)
    {
        ArgumentNullException.ThrowIfNull(serviceType);
        return serviceKey is null && serviceType.IsInstanceOfType(this) ? this : inner.GetService(serviceType, serviceKey);
    }

    // The client belongs to the host.
    public void Dispose()
    {
    }

    private void Take()
    {
        try
        {
            budget.CheckTokens();
            budget.TakeModelCall();
        }
        catch (AgentHostException exception)
        {
            throw new RunBrokenException(exception);
        }
    }
}
