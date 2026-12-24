// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Primitives;

namespace PowerSharp.Ai;

/// <summary>What a feature may spend on a model in one run, repairs included (spec 39 section 6 rule SAF6, FR-AIS-205). A feature that reaches a limit stops with a partial result.</summary>
public sealed record AiBudget : OptionsBase
{
    /// <summary>Gets the default budget: 100 calls, 1,000,000 input tokens, 200,000 output tokens and 10 minutes.</summary>
    public static AiBudget Default { get; } = new();

    /// <summary>Gets how often the model may be called.</summary>
    public int MaxCalls { get; init; } = 100;

    /// <summary>Gets how many tokens the model may read in all calls together.</summary>
    public long MaxInputTokens { get; init; } = 1_000_000;

    /// <summary>Gets how many tokens the model may write in all calls together.</summary>
    public long MaxOutputTokens { get; init; } = 200_000;

    /// <summary>Gets how long the run may take, or <see cref="Timeout.InfiniteTimeSpan"/>.</summary>
    public TimeSpan MaxDuration { get; init; } = TimeSpan.FromMinutes(10);

    /// <inheritdoc/>
    public override void Validate()
    {
        RequireAtLeast(MaxCalls, 1, nameof(MaxCalls));
        RequireAtLeast(MaxInputTokens, 1, nameof(MaxInputTokens));
        RequireAtLeast(MaxOutputTokens, 1, nameof(MaxOutputTokens));

        // The upper bound is that of a timer.
        if (MaxDuration != Timeout.InfiniteTimeSpan && (MaxDuration <= TimeSpan.Zero || MaxDuration.TotalMilliseconds > uint.MaxValue - 1))
        {
            ThrowInvalid(nameof(MaxDuration), "MaxDuration must be above zero, or Timeout.InfiniteTimeSpan.");
        }
    }
}

/// <summary>The limits of an <see cref="AiBudget"/>.</summary>
public enum AiBudgetLimit
{
    /// <summary><see cref="AiBudget.MaxCalls"/>.</summary>
    Calls = 0,

    /// <summary><see cref="AiBudget.MaxInputTokens"/>.</summary>
    InputTokens = 1,

    /// <summary><see cref="AiBudget.MaxOutputTokens"/>.</summary>
    OutputTokens = 2,

    /// <summary><see cref="AiBudget.MaxDuration"/>.</summary>
    Duration = 3,
}
