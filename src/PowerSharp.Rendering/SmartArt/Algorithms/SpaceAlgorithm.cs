// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.SmartArt;

namespace PowerSharp.Rendering.SmartArt.Algorithms;

/// <summary>
/// The algorithm <c>sp</c>: room between other children (FR-SMA-178). An item takes its constrained size, which can be negative so that its neighbors overlap,
/// and 0 without one. It has a shape only when its definition gives it one, as the background of an accent does.
/// </summary>
internal static class SpaceAlgorithm
{
    /// <summary>Whether an item only separates its neighbors in a flow: space, and the place of a connector.</summary>
    internal static bool IsGap(LayoutItem item)
    {
        return item.Algorithm is AlgorithmType.Space or AlgorithmType.Connector;
    }
}
