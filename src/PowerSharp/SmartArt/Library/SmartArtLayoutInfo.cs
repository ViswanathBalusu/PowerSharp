// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.SmartArt;

/// <summary>The kind of a layout: the part of the gallery that PowerPoint shows it in.</summary>
public enum SmartArtCategory
{
    /// <summary>Items without an order between them.</summary>
    List = 0,

    /// <summary>Steps of a process or a timeline.</summary>
    Process = 1,

    /// <summary>A process that returns to its start.</summary>
    Cycle = 2,

    /// <summary>A hierarchy or an organization.</summary>
    Hierarchy = 3,

    /// <summary>Ideas and how they relate.</summary>
    Relationship = 4,

    /// <summary>Parts of a whole in quadrants.</summary>
    Matrix = 5,

    /// <summary>Proportions or levels from a base to a top.</summary>
    Pyramid = 6,

    /// <summary>Pictures with text.</summary>
    Picture = 7,

    /// <summary>Any other category, which only a custom layout has.</summary>
    Other = 8,
}

/// <summary>What the library knows about a layout (FR-SMA-101).</summary>
/// <param name="Layout">The layout; <see cref="SmartArtLayout.Custom"/> for a definition that <see cref="SmartArtLibrary.With"/> added.</param>
/// <param name="UniqueId">The identifier (<c>dgm:layoutDef@uniqueId</c>).</param>
/// <param name="Title">The English title in the gallery of PowerPoint.</param>
/// <param name="Category">The category.</param>
/// <param name="Priority">The order in which PowerSharp gets definitions: <c>P0</c> is first.</param>
/// <param name="DefaultNodeCount">The number of top-level nodes of a new diagram.</param>
/// <param name="RecommendedMaxNodes">The largest number of top-level nodes whose short texts stay readable, at 12 pt or more in a frame of 480 by 320 pt; no more than 12, the largest number measured.</param>
/// <param name="DisplayedDepth">The number of node levels that the layout shows; 0 when it shows all.</param>
/// <param name="SupportsAssistants">Whether the layout gives assistants a place of their own.</param>
/// <param name="PictureShapes">The number of picture placeholders of one node.</param>
/// <param name="IsAvailable">Whether the library has a definition, so that a diagram with the layout can be created.</param>
public sealed record SmartArtLayoutInfo(
    SmartArtLayout Layout,
    string UniqueId,
    string Title,
    SmartArtCategory Category,
    string Priority,
    int DefaultNodeCount,
    int RecommendedMaxNodes,
    int DisplayedDepth,
    bool SupportsAssistants,
    int PictureShapes,
    bool IsAvailable);
