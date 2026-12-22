// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.Export.Svg;
using PowerSharp.Export.Web.Html;
using PowerSharp.Rendering.Raster;

namespace PowerSharp.Export.Web.Visual;

/// <summary>Writes a slide as a PNG or JPEG picture (T30.04.02, FR-WEB-052).</summary>
internal sealed class BitmapSlideWriter
{
    private const float ScreenDpi = 96f;

    // Above this scale a picture is sharp on every screen, and one of twice the size would only be large.
    private const float LargestDoubledScale = 2f;

    private readonly HtmlExportSession _session;
    private readonly SlideImageFormat.BitmapImage _format;
    private readonly ManagedRasterBackend _backend;

    /// <summary>Creates the writer of an export.</summary>
    /// <param name="session">The export.</param>
    /// <param name="format">The scale and the format.</param>
    public BitmapSlideWriter(HtmlExportSession session, SlideImageFormat.BitmapImage format)
    {
        _session = session;
        _format = format;
        _backend = new ManagedRasterBackend(new RasterBackendOptions
        {
            ImageMaterializer = session.Svg.Session.ImageMaterializer,
            Diagnostics = session.Svg.Sink,
        });
    }

    /// <summary>Writes the picture and, when it is a file, a second one with twice the resolution.</summary>
    public void Write(HtmlWriter writer, RenderedSlide slide, string alternateText, string pagePath, CancellationToken ct)
    {
        bool embed = _session.Options.SlideEmbedding == HtmlSlideEmbedding.Inline || !_session.Registry.CanLink;
        (WebResource resource, int width, int height) = Render(slide, _format.Scale, ct);
        WebResource? twice = embed || _format.Scale > LargestDoubledScale ? null : Render(slide, _format.Scale * 2f, ct).Resource;
        SlideImageElement.Write(writer, _session, resource, twice, pagePath, width, height, alternateText, embed, ct);
    }

    private (WebResource Resource, int Width, int Height) Render(RenderedSlide slide, float scale, CancellationToken ct)
    {
        var options = new RasterOptions { Dpi = ScreenDpi * scale, Format = _format.Format, JpegQuality = _session.Options.Images.JpegQuality };
        using RenderedImage image = _backend.Render(slide.Scene.DisplayList, options, ct);
        ReadOnlyMemory<byte> file = image.Encode();
        string mediaType = _format.Format == RasterFormat.Jpeg ? "image/jpeg" : "image/png";
        return (_session.Registry.Register(WebResourceKind.SlideImage, mediaType, file, source: ElementRef.Of(slide.Entry.Slide), slideNumber: slide.Entry.Position), image.Width, image.Height);
    }
}
