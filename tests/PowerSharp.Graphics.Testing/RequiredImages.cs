// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;

namespace PowerSharp.Graphics.Testing;

/// <summary>
/// An image materializer for reference pictures: it remembers each image that could not be made. A renderer draws a placeholder for such an image and goes on, which is right for
/// a user's deck and wrong for a golden. Call <see cref="ThrowIfAnyFailed"/> after each render.
/// </summary>
/// <param name="inner">The materializer that does the work. Turn its own placeholder for undecodable images off.</param>
public sealed class RequiredImages(IImageMaterializer inner) : IImageMaterializer
{
    private readonly Lock _lock = new();
    private readonly List<string> _failures = [];

    /// <inheritdoc/>
    public MaterializedImage Materialize(ImageResource image, Size2I targetPixelSize, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(image);
        try
        {
            return inner.Materialize(image, targetPixelSize, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            lock (_lock)
            {
                _failures.Add($"{image.Source}: {exception.Message}");
            }

            throw;
        }
    }

    /// <summary>Fails when an image was missing or could not be decoded since the last call.</summary>
    /// <param name="name">What was rendered.</param>
    /// <exception cref="InvalidDataException">The picture holds a placeholder.</exception>
    public void ThrowIfAnyFailed(string name)
    {
        lock (_lock)
        {
            if (_failures.Count > 0)
            {
                string message = $"{name}: the picture holds a placeholder instead of an image. {string.Join("; ", _failures)}";
                _failures.Clear();
                throw new InvalidDataException(message);
            }
        }
    }
}
