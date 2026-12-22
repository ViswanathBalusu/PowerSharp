// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Scene;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.Vision;

/// <summary>Renders a slide, or a part of it, for a vision model (FR-AIX-060): a scene, marks as its overlay, pixels and an encoded image.</summary>
internal static class VisionRenderer
{
    /// <summary>Renders a slide.</summary>
    /// <param name="slide">The slide.</param>
    /// <param name="options">The options.</param>
    /// <param name="fonts">The fonts, or <see langword="null"/> for those of the system.</param>
    /// <param name="ct">A token that cancels the rendering.</param>
    internal static VisionImage Render(Slide slide, VisionRenderOptions options, IFontProvider? fonts, CancellationToken ct)
    {
        (Presentation presentation, PageRef page) = SlidePages.Find(slide);
        options.Validate();
        MarkOverlay? overlay = options.Marks ? new MarkOverlay(options.Render.Overlay) : null;
        RenderOptions scene = overlay is null ? options.Render : options.Render with { Overlay = overlay };
        using var dispatch = new RasterDispatch(presentation, RasterOf(options.Format, options.JpegQuality), scene, fonts);
        ScenePage built = dispatch.Session.BuildPage(page, ct);
        var view = VisionView.Create(built, options);
        IReadOnlyList<MarkMapEntry> entries = MarkSelector.Select(slide, built.Metrics, options.MarkScope, view);
        if (overlay is not null && entries.Count > 0)
        {
            List<PixelBounds> text = TextAreas.Find(built.DisplayList, view);
            entries = MarkPlacer.Place(entries, text, view.Width, view.Height);
            overlay.SetMarks(entries, view, options.MarkOutlines ? text : null);

            // The session kept the layout of the text and the shared content of the first build.
            built = dispatch.Session.BuildPage(page, ct);
        }

        using RenderedImage image = dispatch.Render(built, view.Region, view.Width, view.Height, ct);
        return new VisionImage(image, options.Format, view.ScaleX, view.Region, ElementRef.Of(slide), new MarkMap(options.MarkScope, view.Width, view.Height, entries))
        {
            Fingerprints = options.Marks ? null : SlideFingerprint.Of(slide),
        };
    }

    /// <summary>Gets the options of the pixels.</summary>
    internal static RasterOptions RasterOf(VisionImageFormat format, int jpegQuality)
    {
        return new RasterOptions { Format = format == VisionImageFormat.Jpeg ? RasterFormat.Jpeg : RasterFormat.Png, JpegQuality = jpegQuality };
    }
}
