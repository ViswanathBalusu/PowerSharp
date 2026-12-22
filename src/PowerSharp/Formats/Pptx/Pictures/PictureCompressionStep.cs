// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using PowerSharp.Diagnostics;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Pictures.Compression;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Formats.Pptx.Pictures;

/// <summary>What a save writes in place of an image that it recompressed.</summary>
/// <param name="Data">The encoded image.</param>
/// <param name="Format">Its format.</param>
/// <param name="State">The compression state of the blips that use it (<c>cstate</c>, FR-IMG-077).</param>
internal sealed record RecompressedImage(ReadOnlyMemory<byte> Data, ImageFormat Format, BlipCompression State);

/// <summary>What a save writes for a picture whose cropped areas it deletes.</summary>
/// <param name="Image">The image of the visible region.</param>
/// <param name="SourceRect">The crop of that image.</param>
internal sealed record RecroppedPicture(RecompressedImage Image, RelativeRect? SourceRect);

/// <summary>The changes that the compression of a save makes to what it writes.</summary>
/// <param name="Images">The images that are written in place of others.</param>
/// <param name="Frames">The pictures that are written with a cropped image of their own.</param>
internal sealed record CompressedOutput(IReadOnlyDictionary<PresentationImage, RecompressedImage> Images, IReadOnlyDictionary<PictureFrame, RecroppedPicture> Frames)
{
    /// <summary>Gets the output of a save that compresses nothing.</summary>
    internal static CompressedOutput None { get; } = new(ImmutableDictionary<PresentationImage, RecompressedImage>.Empty, ImmutableDictionary<PictureFrame, RecroppedPicture>.Empty);
}

/// <summary>
/// The save-time step of <see cref="PptxSaveOptions.PictureCompression"/> (spec 14 section 6.5, FR-IMG-132, FR-IMG-136): it plans the compression with
/// <see cref="CompressionPlanner"/> and the image processing service of <see cref="SaveOptions.Layout"/>. <see cref="ImagePartWriter"/> writes the results; the presentation keeps its images.
/// </summary>
/// <remarks>
/// Without <see cref="PptxSaveOptions.PictureCompression"/> no image is recompressed, whatever <see cref="ImageSettings.AutoCompressPictures"/> says (FR-IMG-132). Without the
/// service every image is written as it is and PS1420 is reported once (FR-IMG-136, IR-IMG-007).
/// </remarks>
internal static class PictureCompressionStep
{
    /// <summary>Recompresses the pictures of a presentation for a save.</summary>
    /// <param name="presentation">The presentation that is about to be written. It is not changed.</param>
    /// <param name="options">The options of the save, validated by the caller.</param>
    /// <param name="scope">The operation of the save.</param>
    /// <returns>What the save writes in place of what the presentation holds.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The service gave something that is not an image.</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal static CompressedOutput Run(Presentation presentation, SaveOptions options, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(scope);
        if (options.Pptx.PictureCompression is not { } compression)
        {
            return CompressedOutput.None;
        }

        if (options.Layout.Images is not { } service)
        {
            scope.Diagnostics.Report(DiagnosticDescriptors.PictureCompressionSkipped);
            return CompressedOutput.None;
        }

        BlipCompression state = CompressionPlanner.GetState(compression.GetTargetPpi(presentation.ImageSettings));
        var images = new Dictionary<PresentationImage, RecompressedImage>();
        var frames = new Dictionary<PictureFrame, RecroppedPicture>(ReferenceEqualityComparer.Instance);
        foreach (ImageChange change in CompressionPlanner.Plan(presentation, compression, service, scope: null, scope.Cancellation))
        {
            if (change.Replacement is { } replacement)
            {
                images.Add(change.Source, new RecompressedImage(replacement.Data, replacement.Format, state));
            }

            foreach (CroppedFrame cropped in change.Cropped)
            {
                frames.Add(cropped.Frame, new RecroppedPicture(new RecompressedImage(cropped.Image.Data, cropped.Image.Format, state), cropped.SourceRect));
            }
        }

        return new CompressedOutput(images, frames);
    }
}
