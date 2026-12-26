// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Formats.Ppt.RoundTrip;

/// <summary>
/// The hash by which PowerPoint knows whether another program changed the animation of a slide ([MS-PPT] 2.8.4, HashCode10Atom): the timing tree counts only
/// while the hash of the older animation records is the stored one.
/// </summary>
/// <remarks>
/// The specification runs over all shapes and lets one without animation count as zeros. Files that PowerPoint saves have the hash of the shapes with an
/// AnimationInfoAtom alone, over the 28 bytes behind the header of the record, and zero when there is none.
/// </remarks>
internal static class RoundTripHashes
{
    /// <summary>The number of bytes of an AnimationInfoAtom that count.</summary>
    internal const int AnimationAtomLength = 28;

    private const int Size = 256;

    private static readonly Lazy<uint[]> s_random = new(CreateRandom);

    /// <summary>Computes the hash of the animation of a slide.</summary>
    /// <param name="shapes">The shapes that have an AnimationInfoAtom: their identifiers and the content of the atom.</param>
    /// <returns>The hash.</returns>
    internal static uint ComputeAnimationHash(IEnumerable<(uint ShapeId, ReadOnlyMemory<byte> Atom)> shapes)
    {
        ArgumentNullException.ThrowIfNull(shapes);
        uint[] random = s_random.Value;
        uint hash = 0;
        foreach ((uint shapeId, ReadOnlyMemory<byte> atom) in shapes)
        {
            ReadOnlySpan<byte> bytes = atom.Span;
            for (int i = 0; i < AnimationAtomLength; i++)
            {
                uint row = unchecked(shapeId * (uint)(i + 1)) % Size;
                hash ^= random[(row * Size) + (i < bytes.Length ? bytes[i] : 0)];
            }
        }

        return hash;
    }

    // The table comes from a linear congruential generator that starts at 1; each cell takes four of its numbers.
    private static uint[] CreateRandom()
    {
        uint[] table = new uint[Size * Size];
        uint seed = 1;
        for (int i = 0; i < table.Length; i++)
        {
            uint cell = 0;
            for (int shift = 0; shift < 32; shift += 8)
            {
                seed = (unchecked((seed * 0x000343FD) + 0x00269EC3) >> 16) & 0x7FFF;
                cell |= (seed % Size) << shift;
            }

            table[i] = cell;
        }

        return table;
    }
}
