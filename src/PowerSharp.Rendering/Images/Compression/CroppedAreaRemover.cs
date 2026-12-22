// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Formats;
using PowerSharp.Pictures;
using PowerSharp.Pictures.Compression;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Rendering.Images.Compression;

/// <summary>Deleting the cropped areas of one picture (spec 14 sections 6.5.2 and 3.3, FR-IMG-133, FR-IMG-136).</summary>
public static class CroppedAreaRemover
{
    /// <summary>
    /// Replaces the image of a picture with a new image of only the part that its crop leaves visible, sets the positive crop parts to zero and keeps the negative ones.
    /// Other uses of the old image are not changed. A frame with <see cref="PictureLocks.NoCrop"/>, a vector image, an animation and a picture with an SVG image or an image
    /// layer stay as they are.
    /// </summary>
    /// <param name="frame">The picture.</param>
    /// <param name="services">The services, or <see langword="null"/> for those of this package.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns><see langword="true"/> when the picture has a new image.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="frame"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The picture is not part of a presentation.</exception>
    /// <exception cref="FeatureNotSupportedException">The services have no image processing service.</exception>
    public static bool DeleteCroppedAreas(this PictureFrame frame, LayoutServices? services = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(frame);
        IImageProcessingService service = Require(services);
        Presentation presentation = frame.Presentation ?? throw new InvalidOperationException("The picture is not part of a presentation, so it has no image collection.");
        return !frame.Locks.NoCrop && CroppedAreas.Delete(presentation, frame, service, new RecodeOptions(), cancellationToken);
    }

    /// <summary>Gets the image processing service of a set of services, which is that of this package when the set is <see langword="null"/>.</summary>
    /// <param name="services">The services.</param>
    /// <returns>The service.</returns>
    /// <exception cref="FeatureNotSupportedException">The set has none.</exception>
    internal static IImageProcessingService Require(LayoutServices? services)
    {
        return (services ?? RenderingLayoutServices.Default).Images
            ?? throw new FeatureNotSupportedException(
                global::PowerSharp.Diagnostics.DiagnosticDescriptors.PictureCompressionSkipped.Code,
                "Changing the pixels of pictures needs the image processing service of PowerSharp.Rendering, for example RenderingLayoutServices.Default.");
    }
}
