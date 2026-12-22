// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics.Building;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering;

/// <summary>Draws the content of a graphic frame: a table, a chart or a SmartArt diagram (spec 24 section 6.10, FR-SCN-230, FR-SCN-238).</summary>
/// <remarks>One instance serves all pages on several threads, so it keeps no state between calls and only reads the model.</remarks>
public interface IGraphicFrameRenderer
{
    /// <summary>Tells whether the renderer draws a frame.</summary>
    /// <param name="frame">The frame.</param>
    /// <returns><see langword="true"/> when <see cref="Render"/> can draw it.</returns>
    bool CanRender(GraphicFrame frame);

    /// <summary>Draws a frame. Every scope that is opened has to be closed again.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="context">What the drawing depends on, and where sub-element metrics go.</param>
    /// <param name="builder">The builder of the page. Its current space is the box of the frame: the origin is the corner and a unit is a point.</param>
    void Render(GraphicFrame frame, SceneContext context, DisplayListBuilder builder);
}
