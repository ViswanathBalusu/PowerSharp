// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Threading;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Resources;
using PowerSharp.Imaging.Codecs.Png;
using PowerSharp.Primitives.Blobs;

namespace PowerSharp.Imaging.Svg.Filters;

/// <summary>
/// The sink of evaluated filter images that stores them as PNG files in the blob store of the document (the same store that every
/// other encoded image of the display list lives in), so that the image resource names its bytes by identity (spec 03 section 4.6).
/// </summary>
internal sealed class BlobStoreFilterImageSink : ISvgFilterImageSink
{
    private readonly BlobStore _store;

    /// <summary>Initializes the sink.</summary>
    /// <param name="store">The blob store that receives the encoded images.</param>
    /// <exception cref="ArgumentNullException"><paramref name="store"/> is <see langword="null"/>.</exception>
    internal BlobStoreFilterImageSink(BlobStore store)
    {
        ArgumentNullException.ThrowIfNull(store);
        _store = store;
    }

    /// <inheritdoc/>
    public ImageId AddImage(DisplayListBuilder builder, RasterImage image, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(image);
        using var stream = new MemoryStream();
        new PngEncoder().Encode(image, stream, new PngEncoderOptions(), ct);
        BlobId id = _store.Add(stream.GetBuffer().AsSpan(0, checked((int)stream.Length)));
        return builder.AddImage(ImageResource.CreateRaster(id, ImageFormat.Png, new Size2I(image.Width, image.Height)));
    }
}
