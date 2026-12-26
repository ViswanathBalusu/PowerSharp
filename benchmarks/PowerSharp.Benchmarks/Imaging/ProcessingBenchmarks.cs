// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using PowerSharp.Benchmarks.DocumentModel;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Resources;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Blobs;
using StoredFormat = PowerSharp.Graphics.Images.ImageFormat;

namespace PowerSharp.Benchmarks.Imaging;

/// <summary>A picture that the image materializer has already decoded and resized (T14.28.02, NFR-IMG-009). The resizing itself is <see cref="ResampleBenchmarks"/> (NFR-IMG-005).</summary>
public sealed class ProcessingBenchmarks : IDisposable
{
    /// <summary>The time that NFR-IMG-009 allows for one hit, in milliseconds.</summary>
    public const double HitMilliseconds = 0.05;

    /// <summary>The hits of one measurement.</summary>
    public const int Hits = 1000;

    private static readonly Size2I s_target = new(480, 270);

    private readonly BlobStore _store = new();
    private readonly MaterializationCache _materializer;
    private readonly ImageResource _image;

    /// <summary>Initializes a new instance of the <see cref="ProcessingBenchmarks"/> class: stores the picture and asks for it once, so that the cache has it.</summary>
    public ProcessingBenchmarks()
    {
        using (RasterImage photo = CodecBenchmarks.CreatePhoto(1920, 1080))
        {
            byte[] file = CodecBenchmarks.Encode(photo, new JpegEncoderOptions());
            _image = ImageResource.CreateRaster(_store.Add(file), StoredFormat.Jpeg, new Size2I(photo.Width, photo.Height));
        }

        _materializer = new MaterializationCache(new ImageMaterializer(new ImageMaterializerOptions { Blobs = _store }), 64 * 1024 * 1024);
        _materializer.Materialize(_image, s_target).Dispose();
    }

    /// <summary>Times <see cref="Hit"/>.</summary>
    /// <param name="runs">The timed runs, of which the fastest counts.</param>
    /// <returns>The time of <see cref="Hits"/> hits.</returns>
    public static BudgetResult Measure(int runs = 20)
    {
        using var state = new ProcessingBenchmarks();
        (double milliseconds, long bytes) = BudgetResult.Best(runs, () => state, static state => state.Hit(), dispose: false);
        return new BudgetResult($"NFR-IMG-009 materializer, {Hits} cache hits", milliseconds, bytes, HitMilliseconds * Hits, 0);
    }

    /// <summary>Asks for the picture <see cref="Hits"/> times.</summary>
    public void Hit()
    {
        for (int i = 0; i < Hits; i++)
        {
            _materializer.Materialize(_image, s_target).Dispose();
        }

        if (_materializer.MissCount != 1)
        {
            throw new InvalidOperationException("The cache did not keep the picture.");
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _materializer.Dispose();
        _store.Dispose();
    }
}
