// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Graphics.Testing;

/// <summary>
/// A small image of an analytic paint fixture: its resource and its pixels, so that a test can materialize it without a decoder
/// (T03.04.06).
/// </summary>
/// <remarks>
/// The fixture file lists the pixels as straight-alpha RGBA8 in row-major order. <see cref="CreateMaterializer"/> returns them
/// premultiplied, as <see cref="IImageMaterializer"/> specifies, at their own size whatever size is requested.
/// </remarks>
public sealed class PaintFixtureImage
{
    private readonly byte[] _straightPixels;

    internal PaintFixtureImage(string name, int width, int height, float dpi, byte[] straightPixels)
    {
        Name = name;
        Width = width;
        Height = height;
        _straightPixels = straightPixels;
        Resource = ImageResource.CreateRaster(BlobId.Compute(Encoding.UTF8.GetBytes(name)), ImageFormat.Png, new Size2I(width, height), dpi, dpi);
    }

    /// <summary>Gets the name of the image in the fixture file.</summary>
    public string Name { get; }

    /// <summary>Gets the width in pixels.</summary>
    public int Width { get; }

    /// <summary>Gets the height in pixels.</summary>
    public int Height { get; }

    /// <summary>Gets the image resource that a builder would hold; the paint of the case refers to it as image 0.</summary>
    public ImageResource Resource { get; }

    /// <summary>Gets the straight-alpha RGBA8 pixels in row-major order, <c>4 * Width * Height</c> bytes.</summary>
    public ReadOnlySpan<byte> StraightPixels => _straightPixels;

    /// <summary>Creates a materializer that returns the pixels of this image for any request.</summary>
    /// <param name="pool">The pool that the pixel buffers are rented from; the caller disposes each result.</param>
    /// <returns>The materializer.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="pool"/> is <see langword="null"/>.</exception>
    public IImageMaterializer CreateMaterializer(BudgetedBufferPool pool)
    {
        ArgumentNullException.ThrowIfNull(pool);
        return new Materializer(this, pool);
    }

    private sealed class Materializer(PaintFixtureImage image, BudgetedBufferPool pool) : IImageMaterializer
    {
        public MaterializedImage Materialize(ImageResource resource, Size2I targetPixelSize, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(resource);
            cancellationToken.ThrowIfCancellationRequested();
            int stride = image.Width * 4;
            RentedBuffer<byte> buffer = pool.Rent<byte>(stride * image.Height);
            try
            {
                Span<byte> pixels = buffer.Span;
                for (int i = 0; i < image._straightPixels.Length; i += 4)
                {
                    int alpha = image._straightPixels[i + 3];
                    pixels[i] = Premultiply(image._straightPixels[i], alpha);
                    pixels[i + 1] = Premultiply(image._straightPixels[i + 1], alpha);
                    pixels[i + 2] = Premultiply(image._straightPixels[i + 2], alpha);
                    pixels[i + 3] = (byte)alpha;
                }

                return new MaterializedImage(buffer, new Size2I(image.Width, image.Height), stride);
            }
            catch
            {
                buffer.Dispose();
                throw;
            }
        }

        // round(c * a / 255) with ties up: integer arithmetic only.
        private static byte Premultiply(byte component, int alpha)
        {
            return (byte)(((component * alpha) + 127) / 255);
        }
    }
}
