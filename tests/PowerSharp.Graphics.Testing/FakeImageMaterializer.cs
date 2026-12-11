// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Graphics.Testing;

/// <summary>One call of <see cref="FakeImageMaterializer.Materialize"/>.</summary>
/// <param name="Image">The image that was asked for.</param>
/// <param name="TargetPixelSize">The target size that the caller passed.</param>
public readonly record struct MaterializeRequest(ImageResource Image, Size2I TargetPixelSize);

/// <summary>
/// An <see cref="IImageMaterializer"/> for tests of backends and of <see cref="MaterializationCache"/> that never decodes anything
/// (T03.06.03, FR-DLS-053).
/// </summary>
/// <remarks>
/// <para>
/// The result of a call has exactly the requested size and one color in every pixel, which <see cref="PixelOf"/> derives from the
/// source of the image (the first three bytes of its <see cref="ImageResource.Source"/> as red, green and blue, opaque), so a test can tell
/// from the pixels which image an <see cref="MaterializedImage"/> shows without a decoder. The buffer is rented from the pool that the test
/// passes, so tests also prove that buffers go back. Every call is recorded in <see cref="Requests"/> and counted in <see cref="CallCount"/>.
/// </para>
/// <para>
/// The fake is thread-safe. <see cref="OnMaterialize"/> runs at the start of each call, outside any lock, and lets a test hold a call to
/// make requests overlap, fail a call, or cancel one.
/// </para>
/// </remarks>
public sealed class FakeImageMaterializer : IImageMaterializer
{
    private readonly BudgetedBufferPool _pool;
    private readonly Lock _gate = new();
    private readonly List<MaterializeRequest> _requests = [];

    /// <summary>Initializes a fake that rents its pixel buffers from a pool.</summary>
    /// <param name="pool">The pool to rent from.</param>
    /// <exception cref="ArgumentNullException"><paramref name="pool"/> is <see langword="null"/>.</exception>
    public FakeImageMaterializer(BudgetedBufferPool pool)
    {
        ArgumentNullException.ThrowIfNull(pool);
        _pool = pool;
    }

    /// <summary>Gets or sets an action that runs at the start of every call, before the buffer is rented; it may block, throw or cancel. Set it before the first call.</summary>
    public Action<MaterializeRequest, CancellationToken>? OnMaterialize { get; set; }

    /// <summary>Gets the number of calls that were made, including those that failed.</summary>
    public int CallCount
    {
        get
        {
            lock (_gate)
            {
                return _requests.Count;
            }
        }
    }

    /// <summary>Gets a snapshot of the calls in the order in which they started.</summary>
    public IReadOnlyList<MaterializeRequest> Requests
    {
        get
        {
            lock (_gate)
            {
                return [.. _requests];
            }
        }
    }

    /// <summary>Gets the color that every pixel of the fake result for an image has: the first three bytes of its source as red, green and blue, with alpha 255.</summary>
    /// <param name="image">The image.</param>
    /// <returns>The color of the pixels, straight and premultiplied alike because it is opaque.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="image"/> is <see langword="null"/>.</exception>
    public static (byte Red, byte Green, byte Blue, byte Alpha) PixelOf(ImageResource image)
    {
        ArgumentNullException.ThrowIfNull(image);
        Span<byte> digest = stackalloc byte[BlobId.ByteLength];
        image.Source.CopyTo(digest);
        return (digest[0], digest[1], digest[2], 255);
    }

    /// <inheritdoc />
    public MaterializedImage Materialize(ImageResource image, Size2I targetPixelSize, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(image);
        if (targetPixelSize.IsEmpty)
        {
            throw new ArgumentOutOfRangeException(nameof(targetPixelSize), targetPixelSize, "The target size must be greater than zero in both directions.");
        }

        var request = new MaterializeRequest(image, targetPixelSize);
        lock (_gate)
        {
            _requests.Add(request);
        }

        OnMaterialize?.Invoke(request, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        int stride = checked(targetPixelSize.Width * 4);
        RentedBuffer<byte> buffer = _pool.Rent<byte>(checked(stride * targetPixelSize.Height));
        try
        {
            (byte red, byte green, byte blue, byte alpha) = PixelOf(image);
            Span<byte> pixels = buffer.Span;
            for (int i = 0; i < pixels.Length; i += 4)
            {
                pixels[i] = red;
                pixels[i + 1] = green;
                pixels[i + 2] = blue;
                pixels[i + 3] = alpha;
            }

            return new MaterializedImage(buffer, targetPixelSize, stride);
        }
        catch
        {
            buffer.Dispose();
            throw;
        }
    }
}
