// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Primitives.Imaging;

/// <summary>
/// Bounds for header sniffing (FR-IMG-172). The defaults are the chapter 14 limits <c>MaxImageFrames</c>,
/// <c>MaxTiffPages</c> and <c>MaxTiffIfdEntries</c>, plus the 16 MiB scan bound for JPEG segment skipping.
/// </summary>
public sealed record SniffOptions
{
    private int _maxFrames = 1_000;
    private int _maxTiffPages = 10_000;
    private int _maxIfdEntries = 4_096;
    private long _maxScanBytes = 16L * 1024 * 1024;

    /// <summary>Gets the options with every limit at its default.</summary>
    public static SniffOptions Default { get; } = new();

    /// <summary>
    /// Gets the most frames a reader counts (GIF images, APNG and WebP frames, ICO entries); larger counts are reported as this value.
    /// The default is 1000.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is zero or negative.</exception>
    public int MaxFrames
    {
        get => _maxFrames;
        init => _maxFrames = Positive(value);
    }

    /// <summary>Gets the most TIFF pages (image file directories along the chain) counted. The default is 10000.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is zero or negative.</exception>
    public int MaxTiffPages
    {
        get => _maxTiffPages;
        init => _maxTiffPages = Positive(value);
    }

    /// <summary>Gets the most entries an image file directory may declare before it is treated as malformed. The default is 4096.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is zero or negative.</exception>
    public int MaxIfdEntries
    {
        get => _maxIfdEntries;
        init => _maxIfdEntries = Positive(value);
    }

    /// <summary>
    /// Gets the furthest offset, in bytes from the start of the image, that a reader walks while skipping JPEG segments, GIF
    /// blocks and chunks. Stream reads of other formats are additionally limited to 64 KiB. The default is 16 MiB.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is below 64 KiB.</exception>
    public long MaxScanBytes
    {
        get => _maxScanBytes;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 64L * 1024);
            _maxScanBytes = value;
        }
    }

    private static int Positive(int value)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
        return value;
    }
}
