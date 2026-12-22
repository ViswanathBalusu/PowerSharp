// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics.Building;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering;

/// <summary>Draws a view of a 3D model (FR-SCN-236).</summary>
/// <remarks>The rules of <see cref="IGraphicFrameRenderer"/> apply.</remarks>
public interface IModel3DRenderer
{
    /// <summary>Tells whether the renderer draws a 3D model.</summary>
    /// <param name="model">The shape of the model.</param>
    /// <returns><see langword="true"/> when <see cref="Render"/> can draw it.</returns>
    bool CanRender(Shape model);

    /// <summary>Draws a 3D model.</summary>
    /// <param name="model">The shape of the model.</param>
    /// <param name="context">What the drawing depends on.</param>
    /// <param name="builder">The builder of the page. Its current space is the box of the shape.</param>
    void Render(Shape model, SceneContext context, DisplayListBuilder builder);
}
