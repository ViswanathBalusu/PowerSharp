// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing.Imaging;

namespace PowerSharp.Testing.Visual;

/// <summary>
/// Renders the pages of the visual harness. The epic that owns a kind of page supplies the renderer and passes it to the <see cref="VisualHarness"/> (T36.04.05);
/// the harness itself knows nothing about presentations.
/// </summary>
public interface IPageRenderer
{
    /// <summary>Gets a value that tells whether this renderer draws a page. The harness uses the first renderer that does.</summary>
    /// <param name="page">The page.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    bool CanRender(VisualPage page);

    /// <summary>Renders a page.</summary>
    /// <param name="page">The page.</param>
    /// <param name="settings">The settings, which are those of the baseline.</param>
    /// <returns>The image with straight alpha.</returns>
    RgbaImage Render(VisualPage page, VisualSettings settings);
}
