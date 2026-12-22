// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Imaging;

/// <summary>The settings of an <see cref="ImageMaterializer"/> (spec 14 section 3.5).</summary>
public sealed record ImageMaterializerOptions
{
    /// <summary>Gets the store that holds the encoded images. The materializer does not dispose it.</summary>
    public required BlobStore Blobs { get; init; }

    /// <summary>Gets the limits of every decode.</summary>
    public ImageLimits Limits { get; init; } = ImageLimits.Default;

    /// <summary>
    /// Gets the budget that the returned pixels are charged to, or <see langword="null"/> (the default) for one with the limits of
    /// <see cref="ResourceLimits.Server"/> and no time limit.
    /// </summary>
    public ResourceBudget? Budget { get; init; }

    /// <summary>Gets a value indicating whether the EXIF or TIFF orientation is applied. PowerPoint ignores it, which is the default.</summary>
    public bool ApplyOrientation { get; init; }

    /// <summary>Gets the sink of the diagnostics of the decoders, or <see langword="null"/> to discard them.</summary>
    public IDiagnosticsSink? Diagnostics { get; init; }

    /// <summary>
    /// Gets a value indicating whether an image that cannot be decoded materializes as the missing-image placeholder with PS1406
    /// (FR-IMG-635), which is the default, instead of throwing. A backend that draws its own placeholder turns it off.
    /// </summary>
    public bool PlaceholderForUndecodable { get; init; } = true;

    /// <summary>Gets how far each 8-bit channel may differ from the colour that a colour change replaces; 0 by default (FR-FMT-160).</summary>
    public int ColorChangeTolerance { get; init; }

    /// <summary>
    /// Gets the pixels of the source per point of the displayed picture, which the blur effect needs, or <see langword="null"/> (the default) to
    /// leave blur out.
    /// </summary>
    public float? BlurPixelsPerPoint { get; init; }

    /// <summary>
    /// Gets the source of the paint of a fill overlay, laid out over a picture of the given size in pixels, or <see langword="null"/> to leave fill
    /// overlays out. The materializer disposes the image.
    /// </summary>
    public Func<PaintId, Size2I, RasterImage?>? OverlayPaint { get; init; }

    /// <summary>Gets the rasterizer of <see cref="ImageMaterializer.MaterializeVector"/>, or <see langword="null"/>.</summary>
    public IDisplayListRasterizer? Rasterizer { get; init; }

    /// <summary>Gets the time whose frame an animated image shows, or <see langword="null"/> (the default) for the first frame (RR-IMG-021).</summary>
    public TimeSpan? AnimationTime { get; init; }
}
