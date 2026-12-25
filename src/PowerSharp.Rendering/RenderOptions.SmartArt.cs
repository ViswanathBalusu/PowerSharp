// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Rendering;

/// <summary>How a SmartArt diagram is tagged.</summary>
public enum SmartArtTagging
{
    /// <summary>A <c>Figure</c> with the alternative text of the frame, or the one of its summary, with the node texts in it.</summary>
    Figure = 0,

    /// <summary>A list <c>L</c> with the alternative text as its caption and an <c>LI</c> with an <c>LBody</c> for each node, nested as the nodes are.</summary>
    StructuredList = 1,
}

/// <content>Prompts of SmartArt diagrams (spec 18 section 10) and of layout and master previews (spec 07 RR-DOM-010).</content>
public sealed partial record RenderOptions
{
    /// <summary>
    /// Gets whether the empty nodes of SmartArt diagrams show their prompts, for example "[Text]", as in the editor of PowerPoint (spec 18 RR-SMA-008), and whether pages of layouts and masters show the text of their placeholders (spec 07 RR-DOM-010). Off by default, as in the slide show and the exports of PowerPoint.
    /// </summary>
    public bool ShowPlaceholderPrompts { get; init; }

    /// <summary>
    /// Gets how the SmartArt diagrams of a tagged page are structured (spec 18 section 6.15, FR-SMA-272): as one figure, the default, or as nested lists of
    /// their nodes, whose texts then lie above all shapes of the diagram.
    /// </summary>
    public SmartArtTagging SmartArtTagging { get; init; }
}
