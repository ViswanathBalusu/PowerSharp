// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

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

    /// <summary>Gets every change of the presentation, with the feature, the model and the time (FR-AIS-207); empty for a feature that changes nothing.</summary>
    public IReadOnlyList<AiChangeRecord> Changes { get; init; } = [];

    /// <summary>Gets what the run used.</summary>
    public UsageSummary Usage { get; init; } = UsageSummary.Empty;
}
