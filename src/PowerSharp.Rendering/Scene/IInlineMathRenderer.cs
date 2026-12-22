// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Equations;
using PowerSharp.Graphics.Building;

namespace PowerSharp.Rendering;

/// <summary>Draws an equation that stands in a text (FR-SCN-148).</summary>
/// <remarks>The rules of <see cref="IGraphicFrameRenderer"/> apply.</remarks>
public interface IInlineMathRenderer
{
    /// <summary>Tells whether the renderer draws an equation.</summary>
    /// <param name="math">The equation.</param>
    /// <returns><see langword="true"/> when <see cref="Render"/> can draw it.</returns>
    bool CanRender(MathContent math);

    /// <summary>Draws an equation.</summary>
    /// <param name="math">The equation.</param>
    /// <param name="context">What the drawing depends on.</param>
    /// <param name="builder">The builder of the page. Its current space is the box of the equation.</param>
    void Render(MathContent math, SceneContext context, DisplayListBuilder builder);
}
