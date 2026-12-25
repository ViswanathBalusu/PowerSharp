// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Ai;

/// <summary>What a run of a feature has used, retries and repairs included (FR-AIS-152). It has numbers only, and nothing of the texts.</summary>
public sealed record UsageSummary
{
    /// <summary>Gets the summary of a run that used nothing.</summary>
    public static UsageSummary Empty { get; } = new();

    /// <summary>Gets how often the model was called, failed calls and <see cref="Retries"/> included.</summary>
    public int Calls { get; init; }

    /// <summary>Gets how many of the calls repeated or repaired another one.</summary>
    public int Retries { get; init; }

    /// <summary>Gets the number of tokens that the model read.</summary>
    public long InputTokens { get; init; }

    /// <summary>Gets the number of tokens that the model wrote.</summary>
    public long OutputTokens { get; init; }

    /// <summary>Gets for how many calls the client reported no tokens, so that the numbers have estimates in them.</summary>
    public int EstimatedCalls { get; init; }

    /// <summary>Gets how long the run took from its start on, without the time that somebody needed for an approval.</summary>
    public TimeSpan Duration { get; init; }

    /// <summary>Gets the limit that ended the run, or <see langword="null"/> when it stayed within its budget (FR-AIS-205).</summary>
    public AiBudgetLimit? ExceededLimit { get; init; }
}
