// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics.Geometry;
using PowerSharp.Imaging;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// Carries the image options of a session to chapter 14 (FR-SCN-364): <see cref="RenderOptions.ApplyImageOrientation"/> to the materializer that turns
/// pictures into pixels, and to the size of a picture that the scene draws. <see cref="RenderOptions.PreferSvg"/> is read by the choice of the vector image
/// (<c>VectorImageSelector</c>).
/// </summary>
internal static class ImageOptionsBridge
{
    /// <summary>Gets the settings of the materializer of a session.</summary>
    internal static ImageMaterializerOptions ToMaterializerOptions(SessionSnapshot snapshot)
    {
        return new ImageMaterializerOptions
        {
            Blobs = snapshot.Presentation.Blobs,
            Diagnostics = snapshot.Options.Diagnostics,
            PlaceholderForUndecodable = false,
            ApplyOrientation = snapshot.Options.ApplyImageOrientation,
        };
    }

    /// <summary>
    /// Gets the size and the resolution of the picture as the materializer gives it: when orientation is applied and the file turns the picture by a
    /// quarter (Exif orientation 5 to 8), the width and the height change places.
    /// </summary>
    internal static (Size2I Size, double DpiX, double DpiY) Oriented(PageBuildState page, ImageInfo info)
    {
        (double dpiX, double dpiY) = ImageNaturalSize.Resolution(info);
        bool turned = page.Options.ApplyImageOrientation && (int)info.Orientation is >= 5 and <= 8;
        return turned
            ? (new Size2I(info.PixelHeight, info.PixelWidth), dpiY, dpiX)
            : (new Size2I(info.PixelWidth, info.PixelHeight), dpiX, dpiY);
    }
}
