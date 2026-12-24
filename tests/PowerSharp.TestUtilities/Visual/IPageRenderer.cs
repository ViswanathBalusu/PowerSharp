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

    /// <summary>Gives the display list of a page as the text of the debug serializer (spec 03 section 9), which the harness compares before the images (FR-TST-149).</summary>
    /// <param name="page">The page.</param>
    /// <param name="settings">The settings.</param>
    /// <returns>The text with LF line ends, or <see langword="null"/> when the renderer has no display list.</returns>
    string? GetDisplayList(VisualPage page, VisualSettings settings)
    {
        return null;
    }

    /// <summary>
    /// Names the fonts of a page that were not there, so that others were drawn (RR-TST-001). PowerPoint drew its reference with them, so the comparison with it would measure the fonts of the
    /// computer: the harness does not make it and says why. Both pictures of a regression comparison have the same fonts.
    /// </summary>
    /// <param name="page">The page.</param>
    /// <param name="settings">The settings.</param>
    /// <returns>The font families, sorted; empty when all were there.</returns>
    IReadOnlyList<string> GetMissingFonts(VisualPage page, VisualSettings settings)
    {
        return [];
    }

    /// <summary>Gives where the elements of a page are, as the mark map of an image for a vision model does (spec 38 section 8). The harness asks only for pages that differ (FR-TST-151).</summary>
    /// <param name="page">The page.</param>
    /// <param name="settings">The settings.</param>
    /// <returns>The elements back to front, so that the last one that contains a point is the one on top; empty when the renderer does not know.</returns>
    IReadOnlyList<PageElement> GetElements(VisualPage page, VisualSettings settings)
    {
        return [];
    }
}

/// <summary>Where an element is in the image of a page. The rectangle may reach over the edges of the image.</summary>
/// <param name="Ref">The element ref, for example <c>slide:256/shape:4</c>.</param>
/// <param name="X">The left column in pixels.</param>
/// <param name="Y">The top row in pixels.</param>
/// <param name="Width">The width in pixels.</param>
/// <param name="Height">The height in pixels.</param>
public sealed record PageElement(string Ref, int X, int Y, int Width, int Height);
