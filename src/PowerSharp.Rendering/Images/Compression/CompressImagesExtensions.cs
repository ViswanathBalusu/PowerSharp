// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.Formats;
using PowerSharp.Pictures;
using PowerSharp.Pictures.Compression;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Rendering.Images.Compression;

/// <summary>Picture compression of a presentation (spec 14 section 6.5, FR-IMG-130).</summary>
public static class CompressImagesExtensions
{
    /// <summary>
    /// Scales down the pictures whose pixels exceed the target resolution at the size in which they are shown, and deletes cropped areas when the options ask for it, as one
    /// change. An image is changed only when the file gets smaller by it, and never below what the picture that needs most pixels needs. Vector images and animations, and
    /// images that a fill, a background or other content shows, stay as they are. A save applies the same to the file only, with <c>PptxSaveOptions.PictureCompression</c>.
    /// </summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="scope">The slides, groups and pictures to compress, or <see langword="null"/> for all. An image that a use outside them shows is not scaled.</param>
    /// <param name="services">The services, or <see langword="null"/> for those of this package.</param>
    /// <param name="cancellationToken">Cancels the work; the presentation is then unchanged.</param>
    /// <returns>What changed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The options are invalid.</exception>
    /// <exception cref="FeatureNotSupportedException">The services have no image processing service.</exception>
    public static CompressionReport CompressImages(
        this Presentation presentation,
        PictureCompressionOptions? options = null,
        IReadOnlyCollection<ModelNode>? scope = null,
        LayoutServices? services = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        options ??= new PictureCompressionOptions();
        options.Validate();
        IImageProcessingService service = CroppedAreaRemover.Require(services);
        var cropsKept = new List<PictureFrame>();
        IReadOnlyList<ImageChange> changes = CompressionPlanner.Plan(presentation, options, service, scope, cancellationToken, cropsKept);

        var images = new List<CompressedImageReport>(changes.Count);
        long before = 0;
        long after = 0;
        foreach (ImageChange change in changes)
        {
            var made = new HashSet<NewImage>(ReferenceEqualityComparer.Instance);
            if (change.Replacement is { } replacement)
            {
                _ = made.Add(replacement);
            }

            foreach (CroppedFrame cropped in change.Cropped)
            {
                _ = made.Add(cropped.Image);
            }

            long bytes = 0;
            foreach (NewImage image in made)
            {
                bytes += image.Data.Length;
            }

            NewImage shown = change.Replacement ?? change.Cropped[0].Image;
            PresentationImage source = change.Source;
            images.Add(new CompressedImageReport(
                source, source.ByteLength, bytes, source.Info.PixelWidth, source.Info.PixelHeight, shown.Width, shown.Height, change.Cropped.Count));
            before += source.ByteLength;
            after += bytes;
        }

        CompressionPlanner.Apply(presentation, changes, CompressionPlanner.GetState(options.GetTargetPpi(presentation.ImageSettings)));
        return new CompressionReport(images, before, after) { PicturesWithKeptCrop = cropsKept };
    }
}
