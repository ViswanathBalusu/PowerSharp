// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Security.Cryptography;
using PowerSharp.Graphics.Text;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Export.Pdf.Fonts;

/// <summary>
/// The six-letter tag of a subset font (spec 27 FR-PDF-184, FR-PDF-185, section 6.9): the <c>ABCDEF</c> of the base font name
/// <c>ABCDEF+PostScriptName</c>. Both font embedders name their fonts through this type, so a font has one tag whichever outlines it has.
/// </summary>
/// <remarks>
/// <para>
/// <b>The tag input.</b> The tag is the first six bytes of SHA-256 over: the content hash of the font program (32 bytes), the face index
/// (4 bytes), the number of variation coordinates (2 bytes), each normalized coordinate (4 bytes each), and the glyph IDs that the document
/// shows with the font in ascending order, each once (2 bytes each); every number is big-endian. Each byte is taken modulo 26 and added to
/// <c>A</c>. Nothing else enters the tag: not the family name, the weight or the order in which the pages used the glyphs, so the tag is the
/// same for the same program, face, instance and glyph set in every document and on every machine.
/// </para>
/// <para>
/// <b>Identity.</b> The font identity is what tells two embedded programs apart: the content hash (two files with the same family name
/// differ), the face index (the members of a collection share the hash), and the variation coordinates (every instance of a variable face is a
/// separate static program, FR-PDF-211). The count of coordinates makes the input prefix-free, so a coordinate cannot be read as two glyph IDs.
/// A full font has no tag at all (<see cref="BaseFontName"/>).
/// </para>
/// </remarks>
internal static class SubsetTag
{
    /// <summary>The number of letters of a tag.</summary>
    public const int Length = 6;

    // The face index (4 bytes), the number of coordinates (2 bytes), then 4 bytes per coordinate and 2 per glyph.
    private const int FaceIndexSize = 4;
    private const int CountSize = 2;
    private const int CoordinateSize = 4;
    private const int GlyphSize = 2;
    private const int Letters = 26;

    /// <summary>Computes the tag of a subset.</summary>
    /// <param name="identity">The identity of the face: its content hash and face index enter the tag.</param>
    /// <param name="variation">The location of the instance; <see cref="VariationCoordinates.Default"/> for a static face.</param>
    /// <param name="glyphs">The glyph IDs that the document shows with the font, normally ascending; an unsorted list or one with repeated IDs gives the tag of its sorted set.</param>
    /// <returns>The tag: six letters from <c>A</c> to <c>Z</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="identity"/> is <see langword="null"/>.</exception>
    public static string Compute(FontFaceIdentity identity, in VariationCoordinates variation, ReadOnlySpan<ushort> glyphs)
    {
        ArgumentNullException.ThrowIfNull(identity);
        ReadOnlySpan<byte> hash = identity.ContentHash;
        ReadOnlySpan<int> coordinates = variation.Normalized;
        ReadOnlySpan<ushort> set = Canonical(glyphs);

        byte[] input = new byte[hash.Length + FaceIndexSize + CountSize + (CoordinateSize * coordinates.Length) + (GlyphSize * set.Length)];
        hash.CopyTo(input);
        int position = hash.Length;
        BinaryPrimitives.WriteInt32BigEndian(input.AsSpan(position), identity.FaceIndex);
        position += FaceIndexSize;
        BinaryPrimitives.WriteUInt16BigEndian(input.AsSpan(position), (ushort)coordinates.Length);
        position += CountSize;
        foreach (int coordinate in coordinates)
        {
            BinaryPrimitives.WriteInt32BigEndian(input.AsSpan(position), coordinate);
            position += CoordinateSize;
        }

        foreach (ushort glyph in set)
        {
            BinaryPrimitives.WriteUInt16BigEndian(input.AsSpan(position), glyph);
            position += GlyphSize;
        }

        Span<byte> digest = stackalloc byte[SHA256.HashSizeInBytes];
        _ = SHA256.HashData(input, digest);
        Span<char> tag = stackalloc char[Length];
        for (int i = 0; i < tag.Length; i++)
        {
            tag[i] = (char)('A' + (digest[i] % Letters));
        }

        return new string(tag);
    }

    /// <summary>
    /// Makes the base font name of a font (FR-PDF-184, FR-PDF-185): <c>ABCDEF+PostScriptName</c> for a subset, the bare name for a full font
    /// (<c>Embedding = Full</c>, an <c>fsType</c> that forbids subsetting, or a subset that failed and was replaced by the whole program).
    /// </summary>
    /// <param name="postScriptName">The name without the tag, already limited to the characters that a name may hold.</param>
    /// <param name="isSubset"><see langword="true"/> when the program holds a subset of the face.</param>
    /// <param name="identity">The identity of the face.</param>
    /// <param name="variation">The location of the instance.</param>
    /// <param name="glyphs">The glyph IDs that the document shows with the font.</param>
    /// <returns>The base font name.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="postScriptName"/> or <paramref name="identity"/> is <see langword="null"/>.</exception>
    public static string BaseFontName(string postScriptName, bool isSubset, FontFaceIdentity identity, in VariationCoordinates variation, ReadOnlySpan<ushort> glyphs)
    {
        ArgumentNullException.ThrowIfNull(postScriptName);
        return isSubset ? Compute(identity, variation, glyphs) + "+" + postScriptName : postScriptName;
    }

    // The glyph IDs themselves when they are ascending without repeats, which GetUsedGlyphs guarantees; a sorted copy otherwise.
    private static ReadOnlySpan<ushort> Canonical(ReadOnlySpan<ushort> glyphs)
    {
        bool ordered = true;
        for (int i = 1; i < glyphs.Length && ordered; i++)
        {
            ordered = glyphs[i] > glyphs[i - 1];
        }

        if (ordered)
        {
            return glyphs;
        }

        ushort[] sorted = glyphs.ToArray();
        Array.Sort(sorted);
        int count = 0;
        for (int i = 0; i < sorted.Length; i++)
        {
            if (i == 0 || sorted[i] != sorted[i - 1])
            {
                sorted[count++] = sorted[i];
            }
        }

        return sorted.AsSpan(0, count);
    }
}
