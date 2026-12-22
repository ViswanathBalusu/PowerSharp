// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics.Building;

namespace PowerSharp.Rendering;

/// <summary>Draws something of its own over finished pages, for example marks for a reviewer (FR-SCN-432).</summary>
/// <remarks>
/// Set it as <see cref="RenderOptions.Overlay"/>. Pages can be built on several threads, so an implementation must be safe for that, and it should draw
/// the same for the same page.
/// </remarks>
public interface ISceneOverlay
{
    /// <summary>Draws over one page. It is called once per page, after all of its content.</summary>
    /// <remarks>What it draws is left out, and PS2405 is reported, when it throws or leaves a scope open.</remarks>
    /// <param name="builder">Takes what is drawn, in points from the top left corner of the page.</param>
    /// <param name="metrics">Where the elements of the page are.</param>
    /// <param name="page">The page.</param>
    void Render(DisplayListBuilder builder, SceneMetrics metrics, PageRef page);
}
