// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;

namespace PowerSharp.Text.Fonts;

/// <summary>
/// The identity of a <see cref="FontFace"/> (chapter 12 section 3.3): where the font data came from, the index of the face in it and
/// the SHA-256 hash of the whole font data.
/// </summary>
/// <remarks>
/// <para>
/// Two identities are equal when they have the same face index and the same content hash: the same font data found under two names
/// is one face, and two files with the same family name are two (as <c>FontFaceIdentity</c> of the display list does).
/// <see cref="Source"/> only says where the data was found, for diagnostics, and does not take part in equality.
/// </para>
/// <para>The identity is immutable and keeps a private copy of the hash.</para>
/// </remarks>
public sealed class FontFaceId : IEquatable<FontFaceId>
{
    /// <summary>The length in bytes of <see cref="ContentHash"/>: that of SHA-256, 32.</summary>
    public const int ContentHashLength = 32;

    private readonly byte[] _contentHash;

    internal FontFaceId(string? source, int faceIndex, byte[] contentHash)
    {
        Source = source;
        FaceIndex = faceIndex;
        _contentHash = contentHash;
    }

    /// <summary>Gets the name the font data was loaded under, such as a file name or a part name; <see langword="null"/> when none was given.</summary>
    public string? Source { get; }

    /// <summary>Gets the zero-based index of the face in its font data: 0 for a single font, the member of a collection otherwise.</summary>
    public int FaceIndex { get; }

    /// <summary>Gets the SHA-256 hash of the whole font data (of the collection for a face of a collection); <see cref="ContentHashLength"/> bytes.</summary>
    public ReadOnlySpan<byte> ContentHash => _contentHash;

    /// <summary>Tells whether two identities are equal; see <see cref="Equals(FontFaceId)"/>.</summary>
    /// <param name="left">The first identity, or <see langword="null"/>.</param>
    /// <param name="right">The second identity, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when both are <see langword="null"/> or both are equal.</returns>
    public static bool operator ==(FontFaceId? left, FontFaceId? right)
    {
        return left is null ? right is null : left.Equals(right);
    }

    /// <summary>Tells whether two identities differ; see <see cref="Equals(FontFaceId)"/>.</summary>
    /// <param name="left">The first identity, or <see langword="null"/>.</param>
    /// <param name="right">The second identity, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when exactly one is <see langword="null"/> or they are not equal.</returns>
    public static bool operator !=(FontFaceId? left, FontFaceId? right)
    {
        return !(left == right);
    }

    /// <summary>Tells whether another identity has the same face index and content hash; <see cref="Source"/> is not compared.</summary>
    /// <param name="other">The identity to compare with.</param>
    /// <returns><see langword="true"/> when the identities are equal.</returns>
    public bool Equals(FontFaceId? other)
    {
        if (ReferenceEquals(this, other))
        {
            return true;
        }

        return other is not null && FaceIndex == other.FaceIndex && _contentHash.AsSpan().SequenceEqual(other._contentHash);
    }

    /// <inheritdoc />
    public override bool Equals(object? obj)
    {
        return Equals(obj as FontFaceId);
    }

    /// <summary>Returns a hash code over the face index and the content hash, consistent with <see cref="Equals(FontFaceId)"/>.</summary>
    /// <returns>The hash code.</returns>
    public override int GetHashCode()
    {
        var hash = default(HashCode);
        hash.Add(FaceIndex);
        hash.AddBytes(_contentHash);
        return hash.ToHashCode();
    }

    /// <summary>Formats the identity with the invariant culture, for diagnostics.</summary>
    /// <returns>Text such as <c>NotoSans-Regular.ttf #0 sha256:9f86d081</c>.</returns>
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"{Source ?? "(memory)"} #{FaceIndex} sha256:{Convert.ToHexStringLower(_contentHash.AsSpan(0, 4))}");
    }
}
