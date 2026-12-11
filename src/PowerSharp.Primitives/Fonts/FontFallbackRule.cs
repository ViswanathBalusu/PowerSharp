// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Primitives.Fonts;

/// <summary>
/// A caller rule that names the families to try, in order, for the characters of a code-point range that the resolved font cannot
/// render (spec 12 section 3.3, FR-LYT-067). Rules apply in the order of <see cref="FontOptions.FallbackRules"/>, before the built-in
/// script chains.
/// </summary>
/// <remarks>
/// <para>
/// The record is immutable and validated on construction: the code points, their order and the families are checked when the
/// record is created and when a <c>with</c> expression changes them, and <see cref="Families"/> holds an immutable copy of the list
/// that was assigned. The order of the two code points cannot be checked while a <c>with</c> expression sets them one after the
/// other, so a copy whose range is reversed is reported by <see cref="Validate"/>, which <see cref="FontOptions.Validate"/> calls.
/// </para>
/// <para>
/// Two records are equal when their code points are equal and their families are equal in the same order.
/// </para>
/// </remarks>
/// <param name="FirstCodePoint">The first code point of the range, from 0 to U+10FFFF.</param>
/// <param name="LastCodePoint">The last code point of the range (inclusive), from <paramref name="FirstCodePoint"/> to U+10FFFF.</param>
/// <param name="Families">The families to try in order. The list must not be empty and must not contain an empty or white-space name.</param>
public sealed record FontFallbackRule(int FirstCodePoint, int LastCodePoint, IReadOnlyList<string> Families)
{
    /// <summary>Gets the first code point of the range.</summary>
    public int FirstCodePoint
    {
        get;
        init => field = FontValidation.RequireCodePoint(value, nameof(FirstCodePoint));
    } = FontValidation.RequireCodePoint(FirstCodePoint, nameof(FirstCodePoint));

    /// <summary>Gets the last code point of the range, which is included.</summary>
    public int LastCodePoint
    {
        get;
        init => field = FontValidation.RequireCodePoint(value, nameof(LastCodePoint));
    } = RequireOrdered(FirstCodePoint, LastCodePoint, nameof(LastCodePoint));

    /// <summary>Gets the families to try, in order. The list is immutable and never empty.</summary>
    public IReadOnlyList<string> Families
    {
        get;
        init => field = RequireNotEmpty(FontValidation.CopyFamilies(value, nameof(Families)), nameof(Families));
    } = RequireNotEmpty(FontValidation.CopyFamilies(Families, nameof(Families)), nameof(Families));

    /// <summary>Checks the whole record, including the order of the two code points.</summary>
    /// <exception cref="ArgumentException">
    /// <see cref="LastCodePoint"/> is less than <see cref="FirstCodePoint"/>; <see cref="ArgumentException.ParamName"/> is
    /// <c>LastCodePoint</c>.
    /// </exception>
    public void Validate()
    {
        RequireOrdered(FirstCodePoint, LastCodePoint, nameof(LastCodePoint));
    }

    /// <inheritdoc/>
    public bool Equals(FontFallbackRule? other)
    {
        return other is not null
            && FirstCodePoint == other.FirstCodePoint
            && LastCodePoint == other.LastCodePoint
            && FontValidation.ListEquals(Families, other.Families);
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        HashCode hash = default;
        hash.Add(FirstCodePoint);
        hash.Add(LastCodePoint);
        FontValidation.AddList(ref hash, Families);
        return hash.ToHashCode();
    }

    private static int RequireOrdered(int first, int last, string propertyName)
    {
        FontValidation.RequireCodePoint(last, propertyName);
        if (last < first)
        {
            throw new ArgumentException(
                FormattableString.Invariant($"The last code point U+{last:X4} must not be less than the first code point U+{first:X4}."),
                propertyName);
        }

        return last;
    }

    private static IReadOnlyList<string> RequireNotEmpty(IReadOnlyList<string> families, string propertyName)
    {
        if (families.Count == 0)
        {
            throw new ArgumentException("The list must name at least one family.", propertyName);
        }

        return families;
    }
}
