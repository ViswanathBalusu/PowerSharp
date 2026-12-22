// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Animation;

// What an effect consists of (T20.11.07, FR-ANI-155, FR-ANI-180).
public sealed partial class AnimationEffect
{
    /// <summary>Gets the behaviors, in document order. A change of them leaves <see cref="Preset"/> as it is.</summary>
    public BehaviorList Behaviors => Node.Timing.Behaviors;

    /// <summary>
    /// Gets whether the effect consists of what its preset has in the catalog. The IDs, the target, and the values that can be chosen (duration, color, angle, amount and path) do not count, and
    /// neither do the settings of the effect itself, such as its repeats. It is <see langword="false"/> for a preset without a template.
    /// </summary>
    public bool MatchesTemplate => TemplateExpander.Matches(Node);
}
