// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Runtime.InteropServices;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Graphics.Text;

/// <summary>
/// The advances and offsets of the glyphs of a glyph run, in points (spec 03 section 4.7, FR-DLS-060): one advance and one
/// offset per glyph, in visual order.
/// </summary>
/// <remarks>
/// <para>
/// The advance of a glyph is the distance from its pen position to the next one along the run: along +x for a horizontal run
/// and down +y for a vertical run. The offset of a glyph moves it from its pen position without affecting the pen: it is a
/// vector in page space (+x to the right, +y downward) that is added to the pen position, as the font engine's mark
/// positioning and kerning adjustments produce. Both are already scaled by the em size, so they are in points.
/// </para>
/// <para>
/// The values must be finite; zero and negative advances are allowed (a combining mark has an advance of 0). Negative zero is
/// stored as zero, so equal positions have equal bit patterns. The instance owns private copies of the arrays it was created
/// from. Equality is exact, element by element.
/// </para>
/// </remarks>
public sealed class GlyphPositions : IEquatable<GlyphPositions>
{
    // The offsets of nearly every run: none. The array is never written, and longer runs have one of their own.
    private static readonly PointF[] s_none = new PointF[1024];

    private readonly float[] _advances;
    private readonly PointF[] _offsets;

    // The caller hands over validated, normalized arrays that nothing else refers to.
    private GlyphPositions(float[] advances, PointF[] offsets)
    {
        _advances = advances;
        _offsets = offsets;
    }

    /// <summary>Gets the positions of a run without glyphs.</summary>
    public static GlyphPositions Empty { get; } = new GlyphPositions([], []);

    /// <summary>Gets the number of glyphs.</summary>
    public int Count => _advances.Length;

    /// <summary>Gets the advances in points, one per glyph, as a read-only view of the private storage.</summary>
    public ReadOnlySpan<float> Advances => _advances;

    /// <summary>Gets the offsets in points, one per glyph, as a read-only view of the private storage.</summary>
    public ReadOnlySpan<PointF> Offsets => _offsets.AsSpan(0, _advances.Length);

    /// <summary>Tells whether two position lists are equal; see <see cref="Equals(GlyphPositions)"/>.</summary>
    /// <param name="left">The first list, or <see langword="null"/>.</param>
    /// <param name="right">The second list, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when both are <see langword="null"/> or both are equal.</returns>
    public static bool operator ==(GlyphPositions? left, GlyphPositions? right)
    {
        return left is null ? right is null : left.Equals(right);
    }

    /// <summary>Tells whether two position lists differ; see <see cref="Equals(GlyphPositions)"/>.</summary>
    /// <param name="left">The first list, or <see langword="null"/>.</param>
    /// <param name="right">The second list, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when exactly one is <see langword="null"/> or they are not equal.</returns>
    public static bool operator !=(GlyphPositions? left, GlyphPositions? right)
    {
        return !(left == right);
    }

    /// <summary>Creates the positions of a run from advances and offsets.</summary>
    /// <param name="advances">The advance of each glyph in points; the instance keeps a copy.</param>
    /// <param name="offsets">The offset of each glyph in points, as many as <paramref name="advances"/>; the instance keeps a copy.</param>
    /// <returns>The positions.</returns>
    /// <exception cref="ArgumentException"><paramref name="advances"/> and <paramref name="offsets"/> have different lengths.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An advance or an offset component is NaN or infinite.</exception>
    public static GlyphPositions Create(ReadOnlySpan<float> advances, ReadOnlySpan<PointF> offsets)
    {
        if (advances.Length != offsets.Length)
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture, $"There are {advances.Length} advances but {offsets.Length} offsets; each glyph needs one of each."),
                nameof(offsets));
        }

        if (advances.IsEmpty)
        {
            return Empty;
        }

        float[] advanceCopy = new float[advances.Length];
        PointF[] offsetCopy = offsets.Length <= s_none.Length && !offsets.ContainsAnyExcept(default(PointF)) ? s_none : new PointF[offsets.Length];
        for (int i = 0; i < advances.Length; i++)
        {
            if (!float.IsFinite(advances[i]))
            {
                throw new ArgumentOutOfRangeException(nameof(advances), string.Create(CultureInfo.InvariantCulture, $"The advance of glyph {i} is NaN or infinite."));
            }

            if (!offsets[i].IsFinite)
            {
                throw new ArgumentOutOfRangeException(nameof(offsets), string.Create(CultureInfo.InvariantCulture, $"The offset of glyph {i} has a NaN or infinite component."));
            }

            // Adding +0 turns -0 into +0 and leaves every other value unchanged.
            advanceCopy[i] = advances[i] + 0f;
            if (offsetCopy != s_none)
            {
                offsetCopy[i] = new PointF(offsets[i].X + 0f, offsets[i].Y + 0f);
            }
        }

        return new GlyphPositions(advanceCopy, offsetCopy);
    }

    /// <summary>Creates the positions of a run whose glyphs all sit at their pen positions, without offsets.</summary>
    /// <param name="advances">The advance of each glyph in points; the instance keeps a copy.</param>
    /// <returns>The positions, with an offset of (0, 0) for every glyph.</returns>
    /// <exception cref="ArgumentOutOfRangeException">An advance is NaN or infinite.</exception>
    public static GlyphPositions FromAdvances(ReadOnlySpan<float> advances)
    {
        return Create(advances, new PointF[advances.Length]);
    }

    /// <summary>Gets the advance of a glyph.</summary>
    /// <param name="index">The zero-based index of the glyph.</param>
    /// <returns>The advance in points.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or not less than <see cref="Count"/>.</exception>
    public float GetAdvance(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _advances.Length);
        return _advances[index];
    }

    /// <summary>Gets the offset of a glyph.</summary>
    /// <param name="index">The zero-based index of the glyph.</param>
    /// <returns>The offset in points.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or not less than <see cref="Count"/>.</exception>
    public PointF GetOffset(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _advances.Length);
        return _offsets[index];
    }

    /// <summary>Tells whether another list has the same advances and offsets in the same order.</summary>
    /// <param name="other">The list to compare with.</param>
    /// <returns><see langword="true"/> when <paramref name="other"/> is not <see langword="null"/> and every value is equal.</returns>
    public bool Equals(GlyphPositions? other)
    {
        return other is not null
            && (ReferenceEquals(this, other)
                || (_advances.AsSpan().SequenceEqual(other._advances) && Offsets.SequenceEqual(other.Offsets)));
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj)
    {
        return Equals(obj as GlyphPositions);
    }

    /// <summary>Returns a hash code over every value, consistent with <see cref="Equals(GlyphPositions)"/>.</summary>
    /// <returns>The hash code. Like every <see cref="HashCode"/> value it differs between processes.</returns>
    public override int GetHashCode()
    {
        var hash = default(HashCode);
        hash.Add(_advances.Length);
        hash.AddBytes(MemoryMarshal.AsBytes(_advances.AsSpan()));
        hash.AddBytes(MemoryMarshal.AsBytes(Offsets));
        return hash.ToHashCode();
    }

    /// <summary>Formats the list with the invariant culture, for diagnostics.</summary>
    /// <returns>For example <c>GlyphPositions(3 glyphs, advance 21.6)</c>.</returns>
    public override string ToString()
    {
        float total = 0f;
        foreach (float advance in _advances)
        {
            total += advance;
        }

        return string.Create(CultureInfo.InvariantCulture, $"GlyphPositions({_advances.Length} glyphs, advance {total})");
    }
}
