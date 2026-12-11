// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Graphics.Paints.Evaluation;

/// <summary>
/// An <see cref="ITileSource"/> for patterns whose tile is an image (<see cref="PatternPaint.TileImage"/>): the image is stretched over
/// the tile rectangle, as <see cref="PatternPaint"/> says, and sampled with an <see cref="IImageMaterializer"/>.
/// </summary>
/// <remarks>
/// <para>
/// The position within the tile is a fraction of <see cref="PatternPaint.TileRect"/> and the pixels are sampled by
/// <see cref="ImageSampler"/> with the same rules as <see cref="ImagePaintEvaluator"/>. The tiles of a pattern are not flipped, so
/// the pixels beyond a tile edge are those of the opposite edge (<see cref="TileAddressing.Wrap"/>), which makes a bilinear pattern
/// seamless. Each image is materialized once, at the size of <see cref="ImagePaintEvaluator.GetMaterializedSize"/>, on first use;
/// <see cref="Dispose"/> returns the pixels. A pattern with a sub-list tile is not an image pattern and raises
/// <see cref="NotSupportedException"/>. Sampling is safe to call from several threads.
/// </para>
/// </remarks>
internal sealed class ImageTileSource : ITileSource, IDisposable
{
    private readonly ResourceTable<ImageId, ImageResource> _images;
    private readonly IImageMaterializer _materializer;
    private readonly ImageInterpolation _interpolation;
    private readonly CancellationToken _cancellationToken;
    private readonly Lock _gate = new();
    private readonly Dictionary<int, MaterializedImage> _materialized = [];
    private bool _disposed;

    /// <summary>Initializes a source over the image table of a display list.</summary>
    /// <param name="images">The image table.</param>
    /// <param name="materializer">The source of the pixels.</param>
    /// <param name="interpolation"><see cref="ImageInterpolation.Bilinear"/> or <see cref="ImageInterpolation.Nearest"/>.</param>
    /// <param name="cancellationToken">A token that cancels a materialization.</param>
    /// <exception cref="ArgumentNullException"><paramref name="images"/> or <paramref name="materializer"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="interpolation"/> is not nearest or bilinear.</exception>
    internal ImageTileSource(
        ResourceTable<ImageId, ImageResource> images,
        IImageMaterializer materializer,
        ImageInterpolation interpolation = ImageInterpolation.Bilinear,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(images);
        ArgumentNullException.ThrowIfNull(materializer);
        ImageSampler.RequireSupported(interpolation, nameof(interpolation));
        _images = images;
        _materializer = materializer;
        _interpolation = interpolation;
        _cancellationToken = cancellationToken;
    }

    /// <inheritdoc/>
    public ColorF Sample(PatternPaint pattern, double x, double y)
    {
        ArgumentNullException.ThrowIfNull(pattern);
        if (pattern.TileImage is not { } id)
        {
            throw new NotSupportedException("The tile of this pattern is a sub-list; an image tile source draws image tiles only.");
        }

        MaterializedImage pixels = Get(id);
        double u = (x - pattern.TileRect.X) / pattern.TileRect.Width;
        double v = (y - pattern.TileRect.Y) / pattern.TileRect.Height;
        return ImageSampler.Sample(pixels, u, v, TileAddressing.Wrap, TileAddressing.Wrap, _interpolation);
    }

    /// <summary>Returns the pixels of every image to their pool.</summary>
    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            foreach (MaterializedImage pixels in _materialized.Values)
            {
                pixels.Dispose();
            }

            _materialized.Clear();
        }
    }

    private MaterializedImage Get(ImageId id)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (!_materialized.TryGetValue(id.Index, out MaterializedImage? pixels))
            {
                ImageResource image = _images[id];
                pixels = _materializer.Materialize(image, ImagePaintEvaluator.GetMaterializedSize(image), _cancellationToken);
                _materialized.Add(id.Index, pixels);
            }

            return pixels;
        }
    }
}
