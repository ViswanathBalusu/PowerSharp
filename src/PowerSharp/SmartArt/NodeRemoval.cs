// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.SmartArt;

/// <summary>What removing a node does with its children (spec 18 section 6.2).</summary>
public enum NodeRemoval
{
    /// <summary>The node and all its descendants are removed (FR-SMA-042).</summary>
    DeleteSubtree = 0,

    /// <summary>Only the node is removed; its children take its place (FR-SMA-043).</summary>
    PromoteChildren = 1,
}
