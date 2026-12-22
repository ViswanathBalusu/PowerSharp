// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.SmartArt;

/// <summary>What a <see cref="SmartArtNode"/> is.</summary>
public enum SmartArtNodeKind
{
    /// <summary>The root of the tree, which stands for the diagram.</summary>
    Document = 0,

    /// <summary>A node.</summary>
    Node = 1,

    /// <summary>An assistant, which hierarchy layouts place beside the line from its parent to the other children.</summary>
    Assistant = 2,
}
