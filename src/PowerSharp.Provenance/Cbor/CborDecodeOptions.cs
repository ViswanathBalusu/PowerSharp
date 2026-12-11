// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Enhancements;

namespace PowerSharp.Provenance.Cbor;

/// <summary>Limits and checks for <see cref="CborCodec"/> decoding of untrusted data (FR-ENH-408).</summary>
public sealed class CborDecodeOptions
{
    /// <summary>The default maximum input size, 16 MiB.</summary>
    public const int DefaultMaxSize = 16 * 1024 * 1024;

    /// <summary>The default maximum nesting depth.</summary>
    public const int DefaultMaxDepth = 32;

    /// <summary>The default maximum number of data items.</summary>
    public const int DefaultMaxItems = 1_000_000;

    /// <summary>The nesting depth that is never exceeded, whatever <see cref="MaxDepth"/> says. It is also the nesting limit of the underlying System.Formats.Cbor reader and writer.</summary>
    public const int HardMaxDepth = 64;

    /// <summary>Gets a shared instance with the default limits.</summary>
    public static CborDecodeOptions Default { get; } = new();

    /// <summary>Creates the options that <paramref name="limits"/> configures for manifest decoding: its manifest size, CBOR nesting depth and item count.</summary>
    /// <param name="limits">The enhancement limits (FR-ENH-408).</param>
    /// <returns>Options whose <see cref="MaxSize"/> is <see cref="EnhancementLimits.MaxManifestBytes"/> (at most <see cref="int.MaxValue"/>), whose <see cref="MaxDepth"/> is <see cref="EnhancementLimits.MaxCborNestingDepth"/> and whose <see cref="MaxItems"/> is <see cref="EnhancementLimits.MaxCborItems"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="limits"/> is <see langword="null"/>.</exception>
    public static CborDecodeOptions FromEnhancementLimits(EnhancementLimits limits)
    {
        ArgumentNullException.ThrowIfNull(limits);
        return new CborDecodeOptions
        {
            MaxSize = (int)Math.Min(limits.MaxManifestBytes, int.MaxValue),
            MaxDepth = limits.MaxCborNestingDepth,
            MaxItems = limits.MaxCborItems,
        };
    }

    /// <summary>Gets the maximum input size in bytes. Larger input is rejected before it is read.</summary>
    public int MaxSize { get; init; } = DefaultMaxSize;

    /// <summary>Gets the maximum nesting depth of arrays, maps and tags. The root value has depth 1.</summary>
    public int MaxDepth { get; init; } = DefaultMaxDepth;

    /// <summary>Gets the maximum number of data items (every integer, string, array, map, tag and so on counts one).</summary>
    public int MaxItems { get; init; } = DefaultMaxItems;

    /// <summary>
    /// Gets a value indicating whether the input must already be in the deterministic encoding of RFC 8949 section
    /// 4.2.1 (shortest integer and length forms, definite lengths, sorted map keys, shortest floats). When
    /// <see langword="false"/> the decoder accepts any well-formed CBOR within the limits.
    /// </summary>
    public bool RequireDeterministic { get; init; }
}
