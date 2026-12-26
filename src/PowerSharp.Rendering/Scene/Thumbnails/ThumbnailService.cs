// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Formats.Pptx;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Raster;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.Scene;

/// <summary>Renders the thumbnail that a PPTX save stores (FR-SCN-385, SR-SCN-017).</summary>
/// <param name="fonts">The fonts, or <see langword="null"/> for those that the presentation was loaded with (<see cref="LoadOptions.Fonts"/>).</param>
internal sealed class ThumbnailService(IFontProvider? fonts = null) : IThumbnailService
{
    private static readonly Rgba32 s_white = new(255, 255, 255, 255);

    /// <inheritdoc/>
    public ValueTask<ReadOnlyMemory<byte>> RenderThumbnailAsync(Slide slide, ThumbnailRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        using RenderedImage image = ThumbnailRenderer.Render(slide, request.MaxLongEdge, fonts, cancellationToken);
        var options = new JpegEncoderOptions(request.JpegQuality, EmbedProfile: false, Background: s_white);
        using var output = new MemoryStream();
        image.Pixels.Encode(output, options, cancellationToken);
        return ValueTask.FromResult<ReadOnlyMemory<byte>>(output.ToArray());
    }
}
