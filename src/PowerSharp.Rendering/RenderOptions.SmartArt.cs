// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Rendering;

/// <content>Prompts of SmartArt diagrams (spec 18 section 10) and of layout and master previews (spec 07 RR-DOM-010).</content>
public sealed partial record RenderOptions
{
    /// <summary>
    /// Gets whether the empty nodes of SmartArt diagrams show their prompts, for example "[Text]", as in the editor of PowerPoint (spec 18 RR-SMA-008), and whether pages of layouts and masters show the text of their placeholders (spec 07 RR-DOM-010). Off by default, as in the slide show and the exports of PowerPoint.
    /// </summary>
    public bool ShowPlaceholderPrompts { get; init; }
}