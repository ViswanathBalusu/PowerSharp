// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Export.Pdf.Signing;

/// <summary>Where the values of a signature dictionary are that are known only when the file is complete.</summary>
/// <param name="RangeOffset">The offset of the <c>[</c> of <c>/ByteRange</c>.</param>
/// <param name="ContentsOffset">The offset of the <c>&lt;</c> of <c>/Contents</c>.</param>
/// <param name="ReservedBytes">The bytes that <c>/Contents</c> has room for.</param>
internal readonly record struct SignaturePlaceholder(long RangeOffset, long ContentsOffset, int ReservedBytes)
{
    /// <summary>The blanks after the four zeros of the array.</summary>
    public const int RangePadding = 36;

    /// <summary>The length of <c>/ByteRange</c>: <c>[0 0 0 0</c>, the blanks and <c>]</c>. Three numbers of twelve digits fit.</summary>
    public const int RangeLength = 8 + RangePadding + 1;

    /// <summary>Gets the offset after the <c>&gt;</c> of <c>/Contents</c>.</summary>
    public long ContentsEnd => ContentsOffset + (2L * ReservedBytes) + 2;
}
