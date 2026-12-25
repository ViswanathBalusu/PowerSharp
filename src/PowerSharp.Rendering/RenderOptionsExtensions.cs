// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Rendering.Caching;

namespace PowerSharp.Rendering;

public sealed partial record RenderOptions
{
    /// <summary>
    /// Gets the store of rendered pictures, or <see langword="null"/> (the default) to render every time (FR-ENH-340). Pictures of slides,
    /// pictures for vision models and contact sheets are looked up in it and stored in it; a picture from it is byte-identical to a fresh one.
    /// A <see cref="RenderSession"/>, and with it every export that builds pages, keeps the drawing commands of its pages in it (FR-SCN-263).
    /// </summary>
    /// <remarks>
    /// Within a process an unchanged slide is not even built again, unless the options hold something whose content can change behind their back:
    /// an overlay, a resolver of linked resources, a diagnostics sink, an animation state, live zoom targets, custom contributors or font
    /// options, or a date or time field on the slide. Such slides are built and only their pixels are taken from the store. A picture from the
    /// store reports no diagnostics of the drawing of pixels.
    /// <para>
    /// The pages of a session are found by their content, also in another presentation or process: slides with shapes, connectors, groups, pictures,
    /// tables and slide numbers. Slides with other content, such as charts, diagrams, media, dates and links to slides, are built every time, and so
    /// are all pages with one of the options above or with <see cref="RenderEmptyPlaceholders"/> or <see cref="ShowPlaceholderPrompts"/>.
    /// </para>
    /// </remarks>
    public IRenderCacheStore? Cache { get; init; }
}
