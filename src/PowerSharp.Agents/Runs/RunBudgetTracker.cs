// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using Microsoft.Extensions.AI;

namespace PowerSharp.Agents;

/// <summary>
/// Counts what a run uses and ends it when it goes beyond its <see cref="RunBudget"/> (FR-AGT-097). Calls, tool calls and time are counted by the host. Tokens are those
/// that the chat client reports; where it reports none, or a number that cannot be, the limits hold for an estimate of the host, so that no client can switch them off.
/// </summary>
internal sealed class RunBudgetTracker : IDisposable
{
    // The features of a run can call the model at the same time.
    private readonly Lock _lock = new();
    private readonly RunBudget _budget;
    private readonly TimeProvider _clock;
    private readonly ITimer _timer;
    private TimeSpan _spent;
    private long? _runningSince;
    private long _countedInput;
    private long _countedOutput;

    /// <summary>Makes a tracker whose time does not run yet.</summary>
    /// <param name="budget">The limits.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="onTimeUp">Is called when the time is up.</param>
    internal RunBudgetTracker(RunBudget budget, TimeProvider clock, Action onTimeUp)
    {
        _budget = budget;
        _clock = clock;
        _timer = clock.CreateTimer(_ => onTimeUp(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    /// <summary>Gets what the run has used, with the tokens that were reported.</summary>
    internal RunUsage Usage { get; private set; } = new();

    /// <summary>Gets the time that the run has worked.</summary>
    internal TimeSpan Elapsed => _spent + (_runningSince is { } since ? _clock.GetElapsedTime(since) : TimeSpan.Zero);

    /// <summary>Gets whether the model may be called once more.</summary>
    internal bool HasModelCall => Usage.ModelCalls < _budget.MaxModelCalls;

    /// <summary>Lets the time run.</summary>
    internal void Start()
    {
        if (_runningSince is null)
        {
            _runningSince = _clock.GetTimestamp();
            if (_budget.MaxDuration != Timeout.InfiniteTimeSpan)
            {
                TimeSpan left = _budget.MaxDuration - _spent;
                _ = _timer.Change(left > TimeSpan.Zero ? left : TimeSpan.Zero, Timeout.InfiniteTimeSpan);
            }
        }
    }

    /// <summary>Stops the time while the run waits for a person.</summary>
    internal void Pause()
    {
        _ = _timer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        _spent = Elapsed;
        _runningSince = null;
    }

    /// <summary>Counts a call of the model before it is made.</summary>
    /// <exception cref="AgentHostException">There is none left (<c>PSA4108</c>).</exception>
    internal void TakeModelCall()
    {
        lock (_lock)
        {
            if (!HasModelCall)
            {
                throw HostErrors.Budget("The run has called the model as often as it may.");
            }

            Usage = Usage with { ModelCalls = Usage.ModelCalls + 1 };
        }
    }

    /// <summary>Counts the tokens of a call, also of one that failed.</summary>
    internal void AddTokens(UsageDetails? reported, long estimatedInput, long estimatedOutput)
    {
        long? input = Valid(reported?.InputTokenCount);
        long? output = Valid(reported?.OutputTokenCount);
        lock (_lock)
        {
            Usage = Usage with { InputTokens = Add(Usage.InputTokens, input ?? 0), OutputTokens = Add(Usage.OutputTokens, output ?? 0) };
            _countedInput = Add(_countedInput, input ?? estimatedInput);
            _countedOutput = Add(_countedOutput, output ?? estimatedOutput);
        }
    }

    /// <exception cref="AgentHostException">The run has used more tokens than it may (<c>PSA4108</c>).</exception>
    internal void CheckTokens()
    {
        lock (_lock)
        {
            if (_countedInput > _budget.MaxInputTokens)
            {
                throw HostErrors.Budget("The model has read as many tokens as the run may use.");
            }

            if (_countedOutput > _budget.MaxOutputTokens)
            {
                throw HostErrors.Budget("The model has written as many tokens as the run may use.");
            }
        }
    }

    /// <summary>Counts the tool calls of an answer before the first of them is executed. Either all of them fit or none is executed.</summary>
    /// <exception cref="AgentHostException">There are not enough left (<c>PSA4108</c>).</exception>
    internal void TakeToolCalls(int count)
    {
        if (count > _budget.MaxToolCalls - Usage.ToolCalls)
        {
            throw HostErrors.Budget("The model wants more tool calls than the run may make.");
        }

        Usage = Usage with { ToolCalls = Usage.ToolCalls + count };
    }

    public void Dispose()
    {
        _timer.Dispose();
    }

    // Zero input tokens are not possible, and a client that knows nothing often says zero.
    private static long? Valid(long? tokens)
    {
        return tokens > 0 ? tokens : null;
    }

    private static long Add(long a, long b)
    {
        return b > long.MaxValue - a ? long.MaxValue : a + b;
    }
}
