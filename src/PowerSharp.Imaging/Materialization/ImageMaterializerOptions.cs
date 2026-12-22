// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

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
}