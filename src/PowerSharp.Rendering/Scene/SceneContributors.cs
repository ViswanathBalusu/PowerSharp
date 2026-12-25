// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics.Backends;
using PowerSharp.Rendering.Equations;

namespace PowerSharp.Rendering;

/// <summary>
/// The renderers that draw what scene construction does not draw itself (spec 24 section 3.3). They are composed explicitly; nothing is
/// discovered. An entry that is <see langword="null"/> is replaced by the fallback of FR-SCN-231.
/// </summary>
/// <remarks>
/// One renderer serves all pages, on several threads at a time. When one fails, its content is replaced by the fallback and PS2405 is reported.
/// </remarks>
/// <param name="Tables">Draws tables instead of the built-in drawing, which <see langword="null"/> selects.</param>
/// <param name="Charts">Draws charts instead of the built-in drawing, which <see langword="null"/> selects.</param>
/// <param name="SmartArt">Draws SmartArt diagrams.</param>
/// <param name="Math">Draws equations in text.</param>
/// <param name="Ink">Draws ink.</param>
/// <param name="Models3D">Draws 3D models.</param>
public sealed record SceneContributors(
    IGraphicFrameRenderer? Tables,
    IGraphicFrameRenderer? Charts,
    IGraphicFrameRenderer? SmartArt,
    IInlineMathRenderer? Math,
    IInkRenderer? Ink,
    IModel3DRenderer? Models3D)
{
    /// <summary>Gets what gives the frames of videos (FR-SCN-431), or <see langword="null"/> (the default) to draw their posters. PowerSharp has no video decoder.</summary>
    public IVideoFrameSource? VideoFrames { get; init; }

    /// <summary>
    /// Gets what makes pixels of the shapes that a perspective camera sees, which are drawn as a picture with the exact view of the camera (FR-SCN-185), for example a
    /// <see cref="Raster.ManagedRasterBackend"/> that reads the pictures of the presentation. With <see langword="null"/>, the default, every export and every method that renders to
    /// pixels uses such a backend, and a page that a <see cref="RenderSession"/> or <c>BuildScene</c> gives has them as vectors with the nearest parallel view.
    /// </summary>
    public IRasterIslandRenderer? Islands { get; init; }

    /// <summary>Gets the renderers of PowerSharp.Rendering. An entry that is <see langword="null"/> here selects the drawing that is built into scene construction.</summary>
    public static SceneContributors Default { get; } = new(Tables: null, Charts: null, SmartArt: null, Math: MathInlineRenderer.Instance, Ink: null, Models3D: null);
}
