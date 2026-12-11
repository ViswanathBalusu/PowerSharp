// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;

namespace PowerSharp.Graphics.Text;

/// <summary>The width of a font face relative to normal, with the values of the OpenType <c>OS/2</c> <c>usWidthClass</c> (spec 03 section 4.6).</summary>
/// <remarks>The numeric values are stable; they are stored in the binary encoding.</remarks>
public enum FontFaceStretch
{
    /// <summary>50 percent of normal width.</summary>
    UltraCondensed = 1,

    /// <summary>62.5 percent of normal width.</summary>
    ExtraCondensed = 2,

    /// <summary>75 percent of normal width.</summary>
    Condensed = 3,

    /// <summary>87.5 percent of normal width.</summary>
    SemiCondensed = 4,

    /// <summary>Normal width. The usual value.</summary>
    Normal = 5,

    /// <summary>112.5 percent of normal width.</summary>
    SemiExpanded = 6,

    /// <summary>125 percent of normal width.</summary>
    Expanded = 7,

    /// <summary>150 percent of normal width.</summary>
    ExtraExpanded = 8,

    /// <summary>200 percent of normal width.</summary>
    UltraExpanded = 9,
}

/// <summary>The slant of a font face (spec 03 section 4.6).</summary>
/// <remarks>The numeric values are stable; they are stored in the binary encoding.</remarks>
public enum FontFaceStyle
{
    /// <summary>An upright face.</summary>
    Normal = 0,

    /// <summary>A face designed as italic, with letter shapes that differ from the upright face.</summary>
    Italic = 1,

    /// <summary>An upright design that is slanted, with the same letter shapes as the upright face.</summary>
    Oblique = 2,
}

/// <summary>
/// The stable identity of a font face: family, weight, stretch, style, the index of the face inside its font file and the
/// SHA-256 hash of the font program (spec 03 section 4.6, FR-DLS-061).
/// </summary>
/// <remarks>
/// <para>
/// Two faces with equal identities are the same face: glyph runs that name them are interchangeable, resource interning
/// treats runs of equal identity as equal (FR-DLS-011), and a fixed-layout backend embeds the font program once per
/// identity. The content hash makes the identity independent of where the font came from, so the same file found under two
/// names is one face and two different files with the same family name are two.
/// </para>
/// <para>
/// Equality is exact: the family name is compared ordinally and case-sensitively, and the hash byte by byte. The identity
/// owns a private copy of the hash. The hash code differs between processes like any <see cref="HashCode"/> value.
/// </para>
/// </remarks>
public sealed class FontFaceIdentity : IEquatable<FontFaceIdentity>
{
    /// <summary>The length in bytes of the content hash: that of SHA-256, 32.</summary>
    public const int ContentHashLength = 32;

    /// <summary>The smallest weight, 1 (thin side of the OpenType <c>usWeightClass</c> range).</summary>
    public const int MinWeight = 1;

    /// <summary>The largest weight, 1000 (the OpenType <c>usWeightClass</c> range).</summary>
    public const int MaxWeight = 1000;

    /// <summary>The weight of a regular face, 400.</summary>
    public const int RegularWeight = 400;

    /// <summary>The weight of a bold face, 700.</summary>
    public const int BoldWeight = 700;

    private readonly byte[] _contentHash;

    // The caller hands over a validated array that nothing else refers to.
    private FontFaceIdentity(string family, int weight, FontFaceStretch stretch, FontFaceStyle style, int faceIndex, byte[] contentHash)
    {
        Family = family;
        Weight = weight;
        Stretch = stretch;
        Style = style;
        FaceIndex = faceIndex;
        _contentHash = contentHash;
    }

    /// <summary>Gets the family name of the face, for example <c>Calibri</c>; never empty.</summary>
    public string Family { get; }

    /// <summary>Gets the weight on the scale of 1 to 1000 (400 is regular, 700 is bold).</summary>
    public int Weight { get; }

    /// <summary>Gets the width of the face relative to normal.</summary>
    public FontFaceStretch Stretch { get; }

    /// <summary>Gets the slant of the face.</summary>
    public FontFaceStyle Style { get; }

    /// <summary>Gets the zero-based index of the face inside its font file; 0 for a file with one face, and the member of the collection otherwise.</summary>
    public int FaceIndex { get; }

    /// <summary>Gets the SHA-256 hash of the font program; it is <see cref="ContentHashLength"/> bytes long.</summary>
    public ReadOnlySpan<byte> ContentHash => _contentHash;

    /// <summary>Tells whether two identities are equal; see <see cref="Equals(FontFaceIdentity)"/>.</summary>
    /// <param name="left">The first identity, or <see langword="null"/>.</param>
    /// <param name="right">The second identity, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when both are <see langword="null"/> or both are equal.</returns>
    public static bool operator ==(FontFaceIdentity? left, FontFaceIdentity? right)
    {
        return left is null ? right is null : left.Equals(right);
    }

    /// <summary>Tells whether two identities differ; see <see cref="Equals(FontFaceIdentity)"/>.</summary>
    /// <param name="left">The first identity, or <see langword="null"/>.</param>
    /// <param name="right">The second identity, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when exactly one is <see langword="null"/> or they are not equal.</returns>
    public static bool operator !=(FontFaceIdentity? left, FontFaceIdentity? right)
    {
        return !(left == right);
    }

    /// <summary>Creates an identity from a content hash that the caller has computed.</summary>
    /// <param name="family">The family name; not empty.</param>
    /// <param name="weight">The weight, 1 to 1000.</param>
    /// <param name="stretch">The width relative to normal.</param>
    /// <param name="style">The slant.</param>
    /// <param name="faceIndex">The zero-based index of the face inside its font file.</param>
    /// <param name="contentHash">The SHA-256 hash of the font program, exactly <see cref="ContentHashLength"/> bytes; the identity keeps a copy.</param>
    /// <returns>The identity.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="family"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="family"/> is empty, or <paramref name="contentHash"/> does not have <see cref="ContentHashLength"/> bytes.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="weight"/> is outside 1 to 1000, <paramref name="stretch"/> or <paramref name="style"/> is not a defined value,
    /// or <paramref name="faceIndex"/> is negative.
    /// </exception>
    public static FontFaceIdentity Create(
        string family,
        int weight,
        FontFaceStretch stretch,
        FontFaceStyle style,
        int faceIndex,
        ReadOnlySpan<byte> contentHash)
    {
        ArgumentNullException.ThrowIfNull(family);
        if (family.Length == 0)
        {
            throw new ArgumentException("The family name must not be empty.", nameof(family));
        }

        if (weight < MinWeight || weight > MaxWeight)
        {
            throw new ArgumentOutOfRangeException(nameof(weight), weight, "The weight must be in 1 to 1000.");
        }

        if (!Enum.IsDefined(stretch))
        {
            throw new ArgumentOutOfRangeException(nameof(stretch), stretch, "The stretch must be a defined FontFaceStretch value.");
        }

        if (!Enum.IsDefined(style))
        {
            throw new ArgumentOutOfRangeException(nameof(style), style, "The style must be a defined FontFaceStyle value.");
        }

        ArgumentOutOfRangeException.ThrowIfNegative(faceIndex);
        if (contentHash.Length != ContentHashLength)
        {
            throw new ArgumentException("The content hash must be a SHA-256 hash of " + ContentHashLength.ToString(CultureInfo.InvariantCulture) + " bytes.", nameof(contentHash));
        }

        return new FontFaceIdentity(family, weight, stretch, style, faceIndex, contentHash.ToArray());
    }

    /// <summary>Creates an identity whose content hash is that of a font program.</summary>
    /// <param name="family">The family name; not empty.</param>
    /// <param name="weight">The weight, 1 to 1000.</param>
    /// <param name="stretch">The width relative to normal.</param>
    /// <param name="style">The slant.</param>
    /// <param name="faceIndex">The zero-based index of the face inside the font file of <paramref name="program"/>.</param>
    /// <param name="program">The font program whose hash identifies the file.</param>
    /// <returns>The identity.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="family"/> or <paramref name="program"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="family"/> is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException">See <see cref="Create(string, int, FontFaceStretch, FontFaceStyle, int, ReadOnlySpan{byte})"/>.</exception>
    public static FontFaceIdentity ForProgram(
        string family,
        int weight,
        FontFaceStretch stretch,
        FontFaceStyle style,
        int faceIndex,
        FontProgram program)
    {
        ArgumentNullException.ThrowIfNull(program);
        return Create(family, weight, stretch, style, faceIndex, program.ContentHash);
    }

    /// <summary>Tells whether another identity has the same family, weight, stretch, style, face index and content hash.</summary>
    /// <param name="other">The identity to compare with.</param>
    /// <returns><see langword="true"/> when the identities are equal.</returns>
    public bool Equals(FontFaceIdentity? other)
    {
        if (ReferenceEquals(this, other))
        {
            return true;
        }

        return other is not null
            && Weight == other.Weight
            && Stretch == other.Stretch
            && Style == other.Style
            && FaceIndex == other.FaceIndex
            && string.Equals(Family, other.Family, StringComparison.Ordinal)
            && _contentHash.AsSpan().SequenceEqual(other._contentHash);
    }

    /// <inheritdoc />
    public override bool Equals(object? obj)
    {
        return Equals(obj as FontFaceIdentity);
    }

    /// <summary>Returns a hash code over every field, consistent with <see cref="Equals(FontFaceIdentity)"/>.</summary>
    /// <returns>The hash code. Like every <see cref="HashCode"/> value it differs between processes.</returns>
    public override int GetHashCode()
    {
        var hash = default(HashCode);
        hash.Add(Family, StringComparer.Ordinal);
        hash.Add(Weight);
        hash.Add((int)Stretch);
        hash.Add((int)Style);
        hash.Add(FaceIndex);
        hash.AddBytes(_contentHash);
        return hash.ToHashCode();
    }

    /// <summary>Formats the identity with the invariant culture, for diagnostics.</summary>
    /// <returns>Text such as <c>Calibri 400 Normal Normal #0 sha256:9f86d081</c>.</returns>
    public override string ToString()
    {
        return string.Create(
            CultureInfo.InvariantCulture,
            $"{Family} {Weight} {Stretch} {Style} #{FaceIndex} sha256:{Convert.ToHexStringLower(_contentHash.AsSpan(0, 4))}");
    }
}
