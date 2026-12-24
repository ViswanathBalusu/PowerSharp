// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.AgentInterface.Views;

namespace PowerSharp.Ai;

/// <summary>How large the prompts of a feature may be: the instructions and the view of the deck that goes with them (spec 39 FR-AIS-151).</summary>
/// <remarks>Choose it for each feature with <see cref="AiFeatureOptions.Profile"/>. A caller can make its own with a <see langword="with"/> expression.</remarks>
public sealed record AiPromptProfile
{
    /// <summary>The most tokens that the instructions of any prompt have, by the estimate of <see cref="HeuristicTokenEstimator"/>.</summary>
    public const int MaxInstructionTokens = 1500;

    private AiPromptProfile(DescribeOptions view)
    {
        View = view;
    }

    /// <summary>Gets the profile for models with a large context, which is the default: views at the detail level of the feature, without a limit of their own.</summary>
    public static AiPromptProfile Standard { get; } = new(DescribeOptions.Default);

    /// <summary>Gets the profile for small and local models: views within <see cref="PromptProfiles.CompactTokens"/> tokens, which leave optional fields out before they cut content.</summary>
    public static AiPromptProfile Compact { get; } = new(PromptProfiles.Compact);

    /// <summary>Gets the options of the views of the deck that go into the prompts. A feature sets the scope itself.</summary>
    /// <exception cref="ArgumentNullException">The value set is <see langword="null"/>.</exception>
    public DescribeOptions View
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value, nameof(View));
            field = value;
        }
    }
}
