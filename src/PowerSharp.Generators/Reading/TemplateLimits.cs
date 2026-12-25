// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Generators.Reading;

/// <summary>What the reader accepts of a file at most (NFR-NFR-172). Sizes are of bytes that were really read, not of the lengths that the file gives.</summary>
/// <param name="Entries">The number of entries.</param>
/// <param name="PartBytes">The bytes of one part.</param>
/// <param name="TotalBytes">The bytes of all parts that are read.</param>
/// <param name="CompressionRatio">How much a part grows, once more than <see cref="RatioGraceBytes"/> of it were read.</param>
internal sealed record TemplateLimits(int Entries, long PartBytes, long TotalBytes, double CompressionRatio)
{
    /// <summary>The size from which the ratio counts, as in the library (spec 05, FR-DIA-165).</summary>
    public const long RatioGraceBytes = 1024 * 1024;

    /// <summary>The ratio is the default of the library; the others are smaller, because only the XML of the layouts is read.</summary>
    public static readonly TemplateLimits Default = new(20_000, 16L * 1024 * 1024, 128L * 1024 * 1024, 1_000);
}
