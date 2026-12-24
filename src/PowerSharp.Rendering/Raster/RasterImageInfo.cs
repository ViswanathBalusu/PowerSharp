// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text.Json;
using PowerSharp.Rendering.Raster.Contracts;

namespace PowerSharp.Rendering.Raster;

/// <summary>What a program or a model needs to know of a rendered image besides its bytes (FR-RAS-403). <see cref="ToJson"/> is the form for the results of tools.</summary>
/// <param name="Width">The width in pixels.</param>
/// <param name="Height">The height in pixels.</param>
/// <param name="Dpi">The resolution in dots per inch at which the page has its own size.</param>
/// <param name="Format">The file format of the options that the image was rendered with.</param>
/// <param name="PixelFormat">The pixel format of the image.</param>
/// <param name="Backend">The raster backend that drew the page.</param>
/// <param name="PresentationVersion">The version of the presentation that the image shows, or 0 when it was rendered from a display list.</param>
/// <example>
/// <code>
/// using RenderedImage image = presentation.Slides[0].RenderToImage();
/// string json = image.Info.ToJson(); // {"width":1280,"height":720,"dpi":96,"format":"png","pixelFormat":"rgba32","backend":"managed","presentationVersion":1}
/// </code>
/// </example>
public sealed record RasterImageInfo(int Width, int Height, float Dpi, RasterFormat Format, RasterPixelFormat PixelFormat, RasterBackendKind Backend, long PresentationVersion)
{
    /// <summary>Reads what <see cref="ToJson"/> wrote.</summary>
    /// <param name="json">The JSON text.</param>
    /// <returns>The information.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="json"/> is <see langword="null"/>.</exception>
    /// <exception cref="JsonException">The text is not JSON of such information, or a member is missing.</exception>
    public static RasterImageInfo FromJson(string json)
    {
        return RasterJson.Read(json, RasterJsonContext.Default.RasterImageInfo, static info => info);
    }

    /// <summary>Returns the information as compact JSON with every member.</summary>
    /// <returns>The JSON text.</returns>
    public string ToJson()
    {
        return JsonSerializer.Serialize(this, RasterJsonContext.Default.RasterImageInfo);
    }
}
