// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Provenance.Jumbf;

/// <summary>Limits that bound the work and memory <see cref="JumbfReader"/> spends on untrusted input (FR-ENH-408).</summary>
public sealed class JumbfReaderOptions
{
    /// <summary>The default maximum input size, 16 MiB.</summary>
    public const int DefaultMaxSize = 16 * 1024 * 1024;

    /// <summary>The default maximum superbox nesting depth.</summary>
    public const int DefaultMaxNestingDepth = 32;

    /// <summary>The default maximum number of boxes in the input.</summary>
    public const int DefaultMaxBoxCount = 1_000_000;

    /// <summary>The nesting depth the reader never exceeds, whatever <see cref="MaxNestingDepth"/> says, so that recursion cannot exhaust the stack.</summary>
    public const int HardMaxNestingDepth = 256;

    /// <summary>Gets a shared instance with the default limits.</summary>
    public static JumbfReaderOptions Default { get; } = new();

    /// <summary>Gets the maximum input size in bytes. Larger input is rejected before it is parsed.</summary>
    public int MaxSize { get; init; } = DefaultMaxSize;

    /// <summary>
    /// Gets the maximum nesting depth. A top-level box has depth 1; every superbox (and every private box inside a
    /// description box) adds one level.
    /// </summary>
    public int MaxNestingDepth { get; init; } = DefaultMaxNestingDepth;

    /// <summary>Gets the maximum number of boxes (description boxes and private boxes included).</summary>
    public int MaxBoxCount { get; init; } = DefaultMaxBoxCount;
}
