// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Diagnostics;

namespace PowerSharp.Rendering.Raster.Images;

/// <summary>
/// The materialized images of one page (spec 25 section 4.8, FR-RAS-171, FR-RAS-178, T25.04.06): each image is materialized once per
/// size bucket (<see cref="MaterializationCache.GetBucket"/>), or a vector image once per size, and kept, with its mip levels, until the page ends. A materialization that
/// fails is reported once as <c>PS2504</c> and remembered, so that it is not repeated.
/// </summary>
internal sealed class ImageSource : IDisposable
{
    private readonly Dictionary<(ImageResource Image, Size2I Bucket), PageImage?> _images = [];

    /// <summary>
    /// Gets the pixels of an image for a target size, or <see langword="null"/> when there is no materializer or it failed.
    /// Cancellation is not a failure and propagates.
    /// </summary>
    internal PageImage? Get(RenderContext context, ImageResource image, ImageId id, Size2I target)
    {
        // A vector image is drawn again for every size: nothing is gained from the pixels of another one, and the core does the same.
        (ImageResource, Size2I) key = (image, image.IsVector ? target : MaterializationCache.GetBucket(image, target));
        if (_images.TryGetValue(key, out PageImage? known))
        {
            return known;
        }

        PageImage? result = null;
        if (context.ImageMaterializer is null && !image.IsVector)
        {
            Report(context, id, "no image materializer");
        }
        else
        {
            try
            {
                result = new PageImage(ImageOverlays.Materialize(context, context.ImageMaterializer, image, target));
            }
            catch (Exception exception) when (exception is not (OperationCanceledException or DiagnosticAbortedException or OutOfMemoryException))
            {
                Report(context, id, exception.GetType().Name);
            }
        }

        _images.Add(key, result);
        return result;
    }

    public void Dispose()
    {
        foreach (PageImage? image in _images.Values)
        {
            image?.Dispose();
        }

        _images.Clear();
    }

    private static void Report(RenderContext context, ImageId id, string reason)
    {
        DiagnosticDescriptor descriptor = DiagnosticDescriptors.ImageMaterializationFailed;
        DiagnosticsReporter reporter = context.Diagnostics;
        if (!reporter.IsEnabled(descriptor))
        {
            return;
        }

        string image = MessageText.Invariant(id.Index);
        reporter.Report(
            descriptor,
            context.Location,
            [
                new KeyValuePair<string, string>("image", image),
                new KeyValuePair<string, string>("reason", reason),
                new KeyValuePair<string, string>("command", MessageText.Invariant(context.CommandIndex)),
            ],
            deduplicationKey: string.Concat(MessageText.Invariant(context.Page!.Info.Index), "|Image|", image),
            elementRef: context.State.ElementRef);
    }
}

/// <summary>A materialized image of a page and the mip levels of the rectangles of it that were sampled.</summary>
internal sealed class PageImage : IDisposable
{
    private Dictionary<(int Column, int Row, int Width, int Height), MipPyramid>? _pyramids;

    internal PageImage(MaterializedImage pixels)
    {
        Pixels = pixels;
    }

    internal MaterializedImage Pixels { get; }

    /// <summary>Gets the pyramid of a rectangle of texels, which lies inside the image.</summary>
    internal MipPyramid Pyramid(RenderContext context, int column, int row, int width, int height)
    {
        _pyramids ??= [];
        if (!_pyramids.TryGetValue((column, row, width, height), out MipPyramid? pyramid))
        {
            pyramid = new MipPyramid(context.Budget.Buffers, Pixels, column, row, width, height);
            _pyramids.Add((column, row, width, height), pyramid);
        }

        return pyramid;
    }

    public void Dispose()
    {
        if (_pyramids is not null)
        {
            foreach (MipPyramid pyramid in _pyramids.Values)
            {
                pyramid.Dispose();
            }

            _pyramids = null;
        }

        Pixels.Dispose();
    }
}
