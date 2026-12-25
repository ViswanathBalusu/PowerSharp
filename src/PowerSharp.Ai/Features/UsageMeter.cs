// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.AI;
using PowerSharp.AgentInterface.Views;

namespace PowerSharp.Ai;

/// <summary>Makes the calls of one run of a feature, counts them and stops them at the limits of the budget (FR-AIS-152, FR-AIS-205). Safe for calls at the same time.</summary>
internal sealed class UsageMeter : IDisposable
{
    private readonly AiBudget _budget;
    private readonly ITokenEstimator _tokens;
    private readonly TimeProvider _clock;
    private readonly long _start;
    private readonly bool _logContent;
    private readonly CancellationTokenSource _time;
    private readonly Lock _lock = new();
    private UsageSummary _usage = UsageSummary.Empty;
    private TimeSpan _waited;

    internal UsageMeter(AiFeatureOptions options)
    {
        _budget = options.Budget;
        _tokens = options.Tokens;
        _clock = options.TimeProvider;
        _start = _clock.GetTimestamp();
        _logContent = options.LogContent;
        Redaction = new RedactionMap(options.Redactor);
        _time = new CancellationTokenSource(_budget.MaxDuration, _clock);
    }

    /// <summary>Gets what the client threw at the last call that failed, or <see langword="null"/>; it tells a failure of the client from one of the feature.</summary>
    internal Exception? FailedCall { get; private set; }

    /// <summary>Gets the placeholders of the run.</summary>
    internal RedactionMap Redaction { get; }

    /// <summary>Gets the ID of the model that the last answer reports, or <see langword="null"/>.</summary>
    internal string? ReportedModelId { get; private set; }

    /// <summary>Gets what was used until now.</summary>
    internal UsageSummary Summary
    {
        get
        {
            lock (_lock)
            {
                return _usage with { Duration = _clock.GetElapsedTime(_start) - _waited };
            }
        }
    }

    /// <summary>Calls the model when the budget still has room for it.</summary>
    /// <param name="client">The client.</param>
    /// <param name="messages">The messages.</param>
    /// <param name="options">The settings of the call.</param>
    /// <param name="isRetry">Whether the call repeats or repairs another one.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The answer, or <see langword="null"/> when a limit is reached: the feature then ends with what it has. An answer that crosses a limit is still returned.</returns>
    internal async Task<ChatResponse?> CallAsync(IChatClient client, IReadOnlyList<ChatMessage> messages, ChatOptions options, bool isRetry, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!TryStart(isRetry))
        {
            return null;
        }

        using var either = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _time.Token);
        messages = Redaction.Redact(messages);
        using AiTelemetry.CallSpan span = AiTelemetry.StartChat(client, messages, options, _logContent, _clock);
        ChatResponse? response = null;
        try
        {
            response = await client.GetResponseAsync(messages, options, either.Token).ConfigureAwait(false);
            span.End(response);
            ReportedModelId = response.ModelId ?? ReportedModelId;
            return response;
        }
        catch (OperationCanceledException exception) when (_time.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            span.Fail(exception);
            Exceed(AiBudgetLimit.Duration);
            return null;
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            span.Fail(exception);
            FailedCall = exception;
            throw;
        }
        finally
        {
            // A call that failed was read by the model all the same, as far as anybody knows.
            Add(response?.Usage, () => messages.Sum(message => (long)_tokens.Count(message.Text)), () => response is null ? 0 : _tokens.Count(response.Text));
        }
    }

    /// <summary>Does work that calls no chat model, such as embedding, within the time of the budget.</summary>
    /// <typeparam name="T">The type of its result.</typeparam>
    /// <param name="work">The work.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>The result, or <see langword="null"/> when the time is over.</returns>
    internal async Task<T?> RunTimedAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken)
        where T : class
    {
        using var either = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _time.Token);
        try
        {
            return await work(either.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (_time.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            Exceed(AiBudgetLimit.Duration);
            return null;
        }
    }

    /// <summary>Waits for a person. The time does not count against the budget, which is for the model.</summary>
    /// <typeparam name="T">The type of the answer.</typeparam>
    /// <param name="ask">Asks and waits.</param>
    /// <returns>The answer.</returns>
    internal async Task<T> WaitAsync<T>(Func<ValueTask<T>> ask)
    {
        long start = _clock.GetTimestamp();
        _time.CancelAfter(Timeout.InfiniteTimeSpan);
        try
        {
            return await ask().ConfigureAwait(false);
        }
        finally
        {
            lock (_lock)
            {
                _waited += _clock.GetElapsedTime(start);
            }

            if (_budget.MaxDuration != Timeout.InfiniteTimeSpan)
            {
                TimeSpan left = _budget.MaxDuration - Summary.Duration;
                _time.CancelAfter(left > TimeSpan.Zero ? left : TimeSpan.Zero);
            }
        }
    }

    public void Dispose()
    {
        _time.Dispose();
    }

    private bool TryStart(bool isRetry)
    {
        lock (_lock)
        {
            AiBudgetLimit? limit = _usage.ExceededLimit
                ?? (_time.IsCancellationRequested ? AiBudgetLimit.Duration
                : _usage.Calls >= _budget.MaxCalls ? AiBudgetLimit.Calls
                : _usage.InputTokens >= _budget.MaxInputTokens ? AiBudgetLimit.InputTokens
                : _usage.OutputTokens >= _budget.MaxOutputTokens ? AiBudgetLimit.OutputTokens
                : null);
            _usage = limit is null
                ? _usage with { Calls = _usage.Calls + 1, Retries = _usage.Retries + (isRetry ? 1 : 0) }
                : _usage with { ExceededLimit = limit };
            return limit is null;
        }
    }

    private void Exceed(AiBudgetLimit limit)
    {
        lock (_lock)
        {
            _usage = _usage with { ExceededLimit = _usage.ExceededLimit ?? limit };
        }
    }

    private void Add(UsageDetails? reported, Func<long> estimateInput, Func<long> estimateOutput)
    {
        // No request has zero input tokens, and a client that knows nothing often says zero.
        long? input = reported?.InputTokenCount is > 0 and { } read ? read : null;
        long? output = reported?.OutputTokenCount is > 0 and { } written ? written : null;
        bool estimated = input is null || output is null;
        long inputTokens = input ?? estimateInput();
        long outputTokens = output ?? estimateOutput();
        lock (_lock)
        {
            _usage = _usage with
            {
                InputTokens = Sum(_usage.InputTokens, inputTokens),
                OutputTokens = Sum(_usage.OutputTokens, outputTokens),
                EstimatedCalls = _usage.EstimatedCalls + (estimated ? 1 : 0),
            };
        }
    }

    private static long Sum(long a, long b)
    {
        return b > long.MaxValue - a ? long.MaxValue : a + b;
    }
}
