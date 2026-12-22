// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics.Building;
using PowerSharp.Objects;

namespace PowerSharp.Rendering;

/// <summary>Draws ink (FR-SCN-234).</summary>
/// <remarks>The rules of <see cref="IGraphicFrameRenderer"/> apply.</remarks>
public interface IInkRenderer
{
    /// <summary>Tells whether the renderer draws an ink object.</summary>
    /// <param name="ink">The ink object.</param>
    /// <returns><see langword="true"/> when <see cref="Render"/> can draw it.</returns>
    bool CanRender(InkShape ink);

    /// <summary>Draws an ink object.</summary>
    /// <param name="ink">The ink object.</param>
    /// <param name="context">What the drawing depends on.</param>
    /// <param name="builder">The builder of the page. Its current space is the box of the object.</param>
    void Render(InkShape ink, SceneContext context, DisplayListBuilder builder);
}
