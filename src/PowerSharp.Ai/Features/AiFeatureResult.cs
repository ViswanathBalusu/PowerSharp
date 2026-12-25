// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.AgentInterface.Operations;

namespace PowerSharp.Ai;

/// <summary>What every feature that uses a model gives back: what it changed and what it used (spec 39 section 5).</summary>
[ModelHierarchy]
public abstract record AiFeatureResult
{
    private protected AiFeatureResult()
    {
    }

    /// <summary>Gets a value indicating whether the feature did all of its work. It is <see langword="false"/> only in <see cref="PowerSharpAiException.PartialResult"/>.</summary>
    public bool IsComplete { get; init; } = true;

    /// <summary>Gets a value indicating whether the changes were only tried, because of <see cref="AiFeatureOptions.DryRun"/>. The presentation is then as it was.</summary>
    public bool IsDryRun { get; init; }

    /// <summary>Gets every change of the presentation, with the feature, the model and the time (FR-AIS-207); empty for a feature that changes nothing.</summary>
    public IReadOnlyList<AiChangeRecord> Changes { get; init; } = [];

    /// <summary>Gets the operations that made the changes, in their order, so that a tool can make them again on the deck of a session.</summary>
    internal IReadOnlyList<DeckOperation> Operations { get; init; } = [];

    /// <summary>Gets what the run used.</summary>
    public UsageSummary Usage { get; init; } = UsageSummary.Empty;
}
