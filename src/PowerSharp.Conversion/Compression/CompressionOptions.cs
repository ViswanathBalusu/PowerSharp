// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Conversion;

/// <summary>How the images of a presentation are made smaller (spec 34 sections 3.2 and 6.4).</summary>
/// <param name="TargetDpi">The pixels per inch that an image keeps where it is shown largest, from 72 to 1200.</param>
/// <param name="JpegQuality">The quality of JPEG images that are written again, from 1 to 100.</param>
/// <param name="DeleteCroppedAreas">Whether the parts of an image go that every use of it crops away.</param>
/// <param name="ConvertOpaquePngToJpeg">Whether PNG images without transparency become JPEG images when that is smaller. JPEG loses detail.</param>
/// <param name="MinBytes">Smaller images are left alone.</param>
/// <param name="Scope">The slides whose images are compressed, or <see langword="null"/> for the whole presentation. An image that is used outside them too stays as it is.</param>
public sealed record ImageCompressionOptions(
    int TargetDpi = 220,
    int JpegQuality = 85,
    bool DeleteCroppedAreas = true,
    bool ConvertOpaquePngToJpeg = false,
    long MinBytes = 32_768,
    IReadOnlyList<Slide>? Scope = null)
{
    /// <summary>Checks the options.</summary>
    /// <exception cref="ArgumentOutOfRangeException">A number is out of its range.</exception>
    /// <exception cref="ArgumentException">A slide of the scope is <see langword="null"/>.</exception>
    public void Validate()
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(TargetDpi, 72);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(TargetDpi, 1200);
        ArgumentOutOfRangeException.ThrowIfLessThan(JpegQuality, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(JpegQuality, 100);
        ArgumentOutOfRangeException.ThrowIfNegative(MinBytes);
        if (Scope?.Any(static slide => slide is null) == true)
        {
            throw new ArgumentException("A slide of the scope is null.", nameof(Scope));
        }
    }
}

/// <summary>Which steps a compression has (spec 34 section 4.4, FR-LOW-060). They run in the order of the members; by default all of them.</summary>
public sealed record CompressionOptions
{
    /// <summary>Gets a value indicating whether masters go that no slide uses.</summary>
    public bool RemoveUnusedMasters { get; init; } = true;

    /// <summary>Gets a value indicating whether <see cref="RemoveUnusedMasters"/> takes the masters too that are marked to be preserved.</summary>
    public bool IgnorePreserve { get; init; }

    /// <summary>Gets a value indicating whether layouts go that no slide uses and that are not marked to be preserved.</summary>
    public bool RemoveUnusedLayouts { get; init; } = true;

    /// <summary>Gets a value indicating whether images and media go that nothing uses.</summary>
    public bool RemoveUnusedMedia { get; init; } = true;

    /// <summary>Gets a value indicating whether images are made smaller.</summary>
    public bool CompressImages { get; init; } = true;

    /// <summary>Gets how images are made smaller, or <see langword="null"/> for the defaults.</summary>
    public ImageCompressionOptions? Images { get; init; }

    /// <summary>Gets a value indicating whether embedded fonts keep only the characters that the presentation uses.</summary>
    public bool SubsetFonts { get; init; } = true;

    /// <summary>Gets what receives the reasons why an image or a font stayed as it is (PS3402, PS3403), or <see langword="null"/>.</summary>
    public IDiagnosticsSink? Diagnostics { get; init; }

    /// <summary>Checks the options.</summary>
    /// <exception cref="ArgumentException">An option has a value that it cannot have.</exception>
    public void Validate()
    {
        Images?.Validate();
    }
}
