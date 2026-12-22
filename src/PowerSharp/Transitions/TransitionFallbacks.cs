// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Transitions;

/// <summary>The transition of ECMA-376 that stands in for one that only newer versions know (spec 20 section 6.12, FR-ANI-590).</summary>
/// <remarks>PowerPoint 16.0 (build 20625) writes Fade, not through black, for every kind of <c>p14</c>, <c>p15</c> and <c>p159</c>; the table holds exceptions if one is ever found.</remarks>
internal static class TransitionFallbacks
{
    public static TransitionKind Get(TransitionKind kind)
    {
        return IsEcma(kind) ? kind : TransitionKind.Fade;
    }

    public static bool IsEcma(TransitionKind kind)
    {
        return kind <= TransitionKind.Zoom;
    }
}
