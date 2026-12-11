// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;

namespace PowerSharp.Provenance.Binding;

/// <summary>A range of bytes in an asset that a data hash leaves out: the <c>start</c> and <c>length</c> of a C2PA exclusion.</summary>
public sealed class DataHashRange
{
    /// <summary>Initializes a range.</summary>
    /// <param name="start">The offset of the first byte of the range.</param>
    /// <param name="length">The number of bytes in the range.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="start"/> or <paramref name="length"/> is negative, or the range ends beyond <see cref="long.MaxValue"/>.</exception>
    public DataHashRange(long start, long length)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(start);
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(length, long.MaxValue - start);
        Start = start;
        Length = length;
    }

    /// <summary>Gets the offset of the first byte of the range.</summary>
    public long Start { get; }

    /// <summary>Gets the number of bytes in the range.</summary>
    public long Length { get; }

    /// <summary>Gets the offset of the first byte after the range.</summary>
    public long End => Start + Length;

    /// <inheritdoc/>
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"[{Start}, {End})");
    }
}
