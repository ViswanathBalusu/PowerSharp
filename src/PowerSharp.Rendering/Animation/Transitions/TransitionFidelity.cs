// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Rendering.Animation;

/// <summary>How close the frames of a transition are to those of PowerPoint (FR-ANI-504).</summary>
public enum TransitionFidelity
{
    /// <summary>The transition has an algorithm that follows its definition.</summary>
    Exact = 0,

    /// <summary>The transition has an algorithm of its own that is like it: the frames are recognizable and not the same, for example flat strips for a page that turns in space.</summary>
    Approximate = 1,

    /// <summary>The transition is drawn as a fade.</summary>
    Fallback = 2,
}
