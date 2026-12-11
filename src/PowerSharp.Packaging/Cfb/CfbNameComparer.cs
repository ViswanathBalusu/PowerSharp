// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Packaging.Cfb;

/// <summary>
/// Compares the names of directory entries as [MS-CFB] section 2.6.4 does (spec 06 section 6.11, FR-PKG-336): by length first, the
/// shorter name being the smaller, and names of the same length by their UTF-16 code units after each was converted to uppercase with
/// the Unicode simple uppercase mapping of Unicode 17.0 (<see cref="CfbUppercaseData"/>).
/// </summary>
/// <remarks>
/// <para>
/// The length is the number of UTF-16 code units, so a supplementary character counts twice. The mapping is applied to each code
/// unit on its own, as the format does: surrogate code units and every code unit without a simple uppercase mapping stand for
/// themselves, and a character outside the Basic Multilingual Plane is therefore never changed. Two names are equal when they
/// compare as zero, so names that differ only in case are the same name, for example <c>Data</c> and <c>DATA</c>, or <c>ä</c> and
/// <c>Ä</c>; control characters take part like any other character.
/// </para>
/// <para>
/// The comparison uses the tables compiled into the assembly and never the culture, the operating system or the Unicode version of
/// the runtime, so the order is the same on every platform. The comparer holds no state and is thread-safe.
/// </para>
/// </remarks>
internal sealed class CfbNameComparer : IComparer<string?>, IEqualityComparer<string?>
{
    // The first code unit that the mapping table covers beyond ASCII; the lowercase ASCII letters are mapped without a lookup.
    private const char AsciiLimit = '\u0080';

    private CfbNameComparer()
    {
    }

    /// <summary>Gets the comparer. It has no state.</summary>
    public static CfbNameComparer Instance { get; } = new();

    /// <summary>Converts a UTF-16 code unit to uppercase with the Unicode simple uppercase mapping.</summary>
    /// <param name="unit">The code unit.</param>
    /// <returns>The mapped code unit, or <paramref name="unit"/> when it has no simple uppercase mapping (including every surrogate).</returns>
    public static char ToUpper(char unit)
    {
        if (unit < AsciiLimit)
        {
            return unit is >= 'a' and <= 'z' ? (char)(unit - ('a' - 'A')) : unit;
        }

        ReadOnlySpan<ushort> sources = CfbUppercaseData.Sources;
        int index = sources.BinarySearch((ushort)unit);
        return index >= 0 ? (char)CfbUppercaseData.Uppercase[index] : unit;
    }

    /// <summary>Compares two names.</summary>
    /// <param name="x">The first name.</param>
    /// <param name="y">The second name.</param>
    /// <returns>-1 when <paramref name="x"/> comes first, 0 when the names are the same name, 1 when <paramref name="y"/> comes first.</returns>
    public static int CompareNames(ReadOnlySpan<char> x, ReadOnlySpan<char> y)
    {
        if (x.Length != y.Length)
        {
            return x.Length < y.Length ? -1 : 1;
        }

        for (int index = 0; index < x.Length; index++)
        {
            char left = x[index];
            char right = y[index];
            if (left == right)
            {
                continue;
            }

            int difference = ToUpper(left) - ToUpper(right);
            if (difference != 0)
            {
                return difference < 0 ? -1 : 1;
            }
        }

        return 0;
    }

    /// <summary>Compares two names; a <see langword="null"/> name comes before every other name.</summary>
    /// <param name="x">The first name.</param>
    /// <param name="y">The second name.</param>
    /// <returns>-1 when <paramref name="x"/> comes first, 0 when the names are the same name, 1 when <paramref name="y"/> comes first.</returns>
    public int Compare(string? x, string? y)
    {
        if (ReferenceEquals(x, y))
        {
            return 0;
        }

        if (x is null)
        {
            return -1;
        }

        if (y is null)
        {
            return 1;
        }

        return CompareNames(x, y);
    }

    /// <inheritdoc/>
    public bool Equals(string? x, string? y)
    {
        return Compare(x, y) == 0;
    }

    /// <inheritdoc/>
    public int GetHashCode(string? obj)
    {
        if (obj is null)
        {
            return 0;
        }

        // FNV-1a over the mapped code units, so that names which compare as equal have the same code in every process.
        uint hash = 2166136261;
        foreach (char unit in obj)
        {
            hash = (hash ^ ToUpper(unit)) * 16777619;
        }

        return (int)hash;
    }
}
