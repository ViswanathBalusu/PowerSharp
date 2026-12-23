// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.Diagnostics;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Pictures;

/// <content>SVG images with their raster fallbacks, and the blips of inserted images (FR-IMG-078, FR-IMG-091 to FR-IMG-093).</content>
public sealed partial class ImageCollection
{
    // The most pixels of a side of a rendered fallback (FR-IMG-092).
    private const int MaxFallbackPixels = 4096;

    // EMU of a pixel at 96 DPI.
    private const double EmuPerPixel = Length.EmuPerInch / 96.0;

    // A PNG image of one transparent pixel: 8-bit RGBA, one stored DEFLATE block (FR-IMG-093).
    private static readonly byte[] s_transparentPixel =
    [
        0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52,
        0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x01, 0x08, 0x06, 0x00, 0x00, 0x00, 0x1F, 0x15, 0xC4,
        0x89, 0x00, 0x00, 0x00, 0x10, 0x49, 0x44, 0x41, 0x54, 0x78, 0x01, 0x01, 0x05, 0x00, 0xFA, 0xFF,
        0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x05, 0x00, 0x01, 0x64, 0x78, 0x95, 0x38, 0x00, 0x00, 0x00,
        0x00, 0x49, 0x45, 0x4E, 0x44, 0xAE, 0x42, 0x60, 0x82,
    ];

    // The fallback of each SVG image that was added as a pair, and whether it is the placeholder.
    private readonly Dictionary<PresentationImage, (PresentationImage Fallback, bool IsPlaceholder)> _svgFallbacks = [];

    /// <summary>
    /// Adds an SVG image together with the raster image that applications without SVG support show for it (FR-IMG-091): the one that the caller gives, or one that the image processing service of
    /// the options renders at the size of the SVG image at 96 DPI times <see cref="AddSvgOptions.FallbackScale"/>, at most 4096 pixels on a side. When neither gives one the fallback is a
    /// transparent image of one pixel, so that the file stays valid for those applications, and PS1413 is reported (FR-IMG-093).
    /// </summary>
    /// <remarks>
    /// The service is called at most once for an image: an image that has a fallback keeps it when it is added again, unless the call gives another one or can replace the placeholder by a
    /// rendered one. Pictures that were made before keep the fallback they have.
    /// </remarks>
    /// <param name="svg">The SVG image.</param>
    /// <param name="options">Where the fallback comes from, or <see langword="null"/> for the defaults, which have no service and give the placeholder.</param>
    /// <returns>The two images. <see cref="CreateBlip"/> makes a blip of them.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="svg"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><see cref="AddSvgOptions.Fallback"/> is an SVG image.</exception>
    /// <exception cref="UnsupportedFormatException"><see cref="AddSvgOptions.Fallback"/> is not an image of a format that is recognized (PS1404).</exception>
    /// <exception cref="ResourceLimitExceededException">The bytes do not fit the blob store of the presentation.</exception>
    /// <exception cref="ObjectDisposedException">The presentation has been disposed.</exception>
    public SvgImagePair AddSvg(SvgImage svg, AddSvgOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(svg);
        options ??= AddSvgOptions.Default;
        if (options.Fallback is { } given)
        {
            if (ImageSniffer.DetectFormat(given.Span) == ImageFormat.Svg)
            {
                throw new ArgumentException("The fallback of an SVG image must be a raster image.", nameof(options));
            }

            // The fallback is added first, so that a rejected one leaves nothing behind.
            PresentationImage own = Add(given);
            return Pair(Add(svg.Data), own, isPlaceholder: false);
        }

        PresentationImage image = Add(svg.Data);
        IImageProcessingService? service = options.Policy == SvgFallbackPolicy.GenerateIfServiceAvailable ? options.Service : null;
        if (GetFallback(image) is { IsPlaceholder: false } known)
        {
            return Pair(image, known.Fallback, isPlaceholder: false);
        }

        if (service is not null && Render(service, image, svg, options.FallbackScale) is { } rendered)
        {
            return Pair(image, rendered, isPlaceholder: false);
        }

        (options.Diagnostics ?? DiagnosticsOptions.Default).CreateReporter().Report(DiagnosticDescriptors.SvgFallbackPlaceholder);
        return Pair(image, Add(s_transparentPixel), isPlaceholder: true);
    }

    /// <summary>
    /// Makes the blip of an inserted image, with <see cref="Blip.UseLocalDpi"/> <see langword="false"/> as PowerPoint writes it (FR-IMG-078). For an SVG image, <see cref="Blip.SvgImage"/> is the
    /// image and <see cref="Blip.Image"/> the fallback that <see cref="AddSvg"/> gave it; an SVG image that was not added by <see cref="AddSvg"/> has no fallback.
    /// </summary>
    /// <param name="image">An image of this collection.</param>
    /// <returns>The blip.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="image"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="image"/> belongs to another presentation.</exception>
    public Blip CreateBlip(PresentationImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        ThrowIfForeign(image, nameof(image));
        return image.Format == ImageFormat.Svg
            ? new Blip(GetFallback(image)?.Fallback.Reference, svgImage: image.Reference, useLocalDpi: false)
            : new Blip(image.Reference, useLocalDpi: false);
    }

    // Renders the fallback of an SVG image of this collection again, or gives null when the service cannot (refreshSvgFallbacks).
    internal PresentationImage? RefreshSvgFallback(PresentationImage svg, double scale, IImageProcessingService service, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (Render(service, svg, SvgImage.FromBytes(svg.ReadAllBytes()), scale) is not { } rendered)
        {
            return null;
        }

        _ = Pair(svg, rendered, isPlaceholder: false);
        return rendered;
    }

    private (PresentationImage Fallback, bool IsPlaceholder)? GetFallback(PresentationImage image)
    {
        lock (_gate)
        {
            return _svgFallbacks.TryGetValue(image, out (PresentationImage Fallback, bool IsPlaceholder) known) ? known : null;
        }
    }

    private SvgImagePair Pair(PresentationImage svg, PresentationImage fallback, bool isPlaceholder)
    {
        lock (_gate)
        {
            _svgFallbacks[svg] = (fallback, isPlaceholder);

            // A fallback of an earlier call may have been removed in the meantime.
            RegisterLocked(fallback);
        }

        return new SvgImagePair(svg, fallback);
    }

    // The fallback that the service renders, or null when it cannot: an SVG image that does not render is still added, with the placeholder (FR-IMG-093).
    private PresentationImage? Render(IImageProcessingService service, PresentationImage image, SvgImage svg, double scale)
    {
        Size2D size = svg.IntrinsicSize ?? default;
        double width = size.Width.Emu / EmuPerPixel * scale;
        double height = size.Height.Emu / EmuPerPixel * scale;
        double shrink = Math.Min(1.0, MaxFallbackPixels / Math.Max(width, height));
        ReadOnlyMemory<byte> data;
        try
        {
            data = service.RenderSvgFallback(image, ToPixels(width * shrink), ToPixels(height * shrink), CancellationToken.None);
        }
        catch (PowerSharpException exception) when (exception is not ResourceLimitExceededException)
        {
            return null;
        }

        return ImageSniffer.DetectFormat(data.Span) == ImageFormat.Png ? Add(data) : null;
    }

    private static int ToPixels(double size)
    {
        return (int)Math.Clamp(Math.Round(size, MidpointRounding.AwayFromZero), 1.0, MaxFallbackPixels);
    }
}
