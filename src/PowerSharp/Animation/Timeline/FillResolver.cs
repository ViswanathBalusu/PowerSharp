// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Animation;

/// <summary>What stays of a node after its end (FR-ANI-409).</summary>
internal static class FillResolver
{
    /// <summary>Gets whether the value at the end stays while the container goes on, or stays as it was at its own end.</summary>
    /// <param name="fill">The fill.</param>
    /// <returns><see langword="true"/> for freeze, hold and transition. A container that is dropped takes what is frozen or held in it along.</returns>
    public static bool Keeps(TimeNodeFill fill)
    {
        return fill is TimeNodeFill.Freeze or TimeNodeFill.Hold or TimeNodeFill.Transition;
    }

    /// <summary>Gets whether the value at the end stays until the slide ends, whatever becomes of the containers.</summary>
    /// <param name="fill">The fill.</param>
    /// <returns><see langword="true"/> for transition.</returns>
    public static bool OutlivesContainer(TimeNodeFill fill)
    {
        return fill == TimeNodeFill.Transition;
    }
}
