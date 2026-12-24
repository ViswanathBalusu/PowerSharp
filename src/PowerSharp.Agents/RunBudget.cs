// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Primitives;

namespace PowerSharp.Agents;

/// <summary>What one run may use before it ends with <c>PSA4108</c> (FR-AGT-097, FR-AGT-099, FR-AGT-100). Changes that the run made before stay and can be undone.</summary>
public sealed record RunBudget : OptionsBase
{
    /// <summary>The default of <see cref="MaxModelCalls"/>.</summary>
    public const int DefaultMaxModelCalls = 40;

    /// <summary>The default of <see cref="MaxToolCalls"/>.</summary>
    public const int DefaultMaxToolCalls = 120;

    /// <summary>The default of <see cref="MaxModelRetries"/>.</summary>
    public const int DefaultMaxModelRetries = 2;

    /// <summary>The default of <see cref="MaxRepeatedFailures"/>.</summary>
    public const int DefaultMaxRepeatedFailures = 3;

    /// <summary>Gets the defaults.</summary>
    public static RunBudget Default { get; } = new();

    /// <summary>Gets the most calls of the model.</summary>
    public int MaxModelCalls { get; init; } = DefaultMaxModelCalls;

    /// <summary>Gets the most calls of tools.</summary>
    public int MaxToolCalls { get; init; } = DefaultMaxToolCalls;

    /// <summary>Gets the most time, 10 minutes by default, or <see cref="Timeout.InfiniteTimeSpan"/>. The time in which the run waits for a person does not count.</summary>
    public TimeSpan MaxDuration { get; init; } = TimeSpan.FromMinutes(10);

    /// <summary>Gets the most input tokens, or <see langword="null"/>, the default, for no limit. For a call whose usage the chat client does not report, the host counts an estimate.</summary>
    public long? MaxInputTokens { get; init; }

    /// <summary>Gets the most output tokens, or <see langword="null"/>, the default, for no limit. For a call whose usage the chat client does not report, the host counts an estimate.</summary>
    public long? MaxOutputTokens { get; init; }

    /// <summary>Gets how often a failed call of the model is made again, as long as nothing of it was shown.</summary>
    public int MaxModelRetries { get; init; } = DefaultMaxModelRetries;

    /// <summary>Gets how often the same failing tool call may be repeated.</summary>
    public int MaxRepeatedFailures { get; init; } = DefaultMaxRepeatedFailures;

    /// <inheritdoc/>
    public override void Validate()
    {
        RequireAtLeast(MaxModelCalls, 1, nameof(MaxModelCalls));
        RequireAtLeast(MaxToolCalls, 0, nameof(MaxToolCalls));
        if (!AgentHostLimits.IsDuration(MaxDuration))
        {
            ThrowInvalid(nameof(MaxDuration), AgentHostLimits.DurationMessage);
        }

        RequireAtLeast(MaxInputTokens ?? 1, 1, nameof(MaxInputTokens));
        RequireAtLeast(MaxOutputTokens ?? 1, 1, nameof(MaxOutputTokens));
        RequireAtLeast(MaxModelRetries, 0, nameof(MaxModelRetries));
        RequireAtLeast(MaxRepeatedFailures, 1, nameof(MaxRepeatedFailures));
    }
}
