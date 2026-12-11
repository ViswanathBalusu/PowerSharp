// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Security.Cryptography;

namespace PowerSharp.Graphics.Text;

/// <summary>The container format of the bytes of a <see cref="FontProgram"/> (spec 03 section 4.6, FR-DLS-061).</summary>
/// <remarks>The numeric values are stable; they are stored in the binary encoding.</remarks>
public enum FontProgramFormat
{
    /// <summary>An sfnt container with <c>glyf</c> TrueType outlines (a single font, or the whole collection that <see cref="FontFaceIdentity.FaceIndex"/> selects from).</summary>
    TrueType = 0,

    /// <summary>An sfnt container with a <c>CFF </c> table (Compact Font Format version 1 outlines).</summary>
    Cff = 1,

    /// <summary>An sfnt container with a <c>CFF2</c> table (Compact Font Format version 2 outlines).</summary>
    Cff2 = 2,

    /// <summary>A WOFF 2.0 compressed web font.</summary>
    Woff2 = 3,
}

/// <summary>
/// The bytes of a font file and their format: what a fixed-layout backend embeds or subsets (spec 03 section 4.6,
/// FR-DLS-061).
/// </summary>
/// <remarks>
/// <para>
/// The program wraps the memory it is given and does not copy it, so the caller must not change the bytes afterwards; font
/// files are large and are shared by every face and glyph run that uses them. The SHA-256 hash of the bytes is computed once,
/// when the program is created, and is the content hash of <see cref="FontFaceIdentity"/>.
/// </para>
/// <para>
/// The type does not parse the font. It says only what the bytes are; reading them is the job of the font engine and of the
/// backends that embed them. Equality is by reference, because comparing megabytes of bytes is what the hash is for.
/// </para>
/// </remarks>
public sealed class FontProgram
{
    private readonly byte[] _contentHash;

    private FontProgram(FontProgramFormat format, ReadOnlyMemory<byte> bytes, byte[] contentHash)
    {
        Format = format;
        Bytes = bytes;
        _contentHash = contentHash;
    }

    /// <summary>Gets the container format of <see cref="Bytes"/>.</summary>
    public FontProgramFormat Format { get; }

    /// <summary>Gets the bytes of the font file. They must not be changed while any face or display list refers to them.</summary>
    public ReadOnlyMemory<byte> Bytes { get; }

    /// <summary>Gets the SHA-256 hash of <see cref="Bytes"/>; it is <see cref="FontFaceIdentity.ContentHashLength"/> bytes long.</summary>
    public ReadOnlySpan<byte> ContentHash => _contentHash;

    /// <summary>Creates a font program and computes the hash of its bytes.</summary>
    /// <param name="format">The container format of <paramref name="bytes"/>.</param>
    /// <param name="bytes">The bytes of the font file; not copied, and not to be changed afterwards.</param>
    /// <returns>The font program.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="format"/> is not a defined value.</exception>
    /// <exception cref="ArgumentException"><paramref name="bytes"/> is empty.</exception>
    public static FontProgram Create(FontProgramFormat format, ReadOnlyMemory<byte> bytes)
    {
        if (!Enum.IsDefined(format))
        {
            throw new ArgumentOutOfRangeException(nameof(format), format, "The format must be a defined FontProgramFormat value.");
        }

        if (bytes.IsEmpty)
        {
            throw new ArgumentException("A font program must have at least one byte.", nameof(bytes));
        }

        return new FontProgram(format, bytes, SHA256.HashData(bytes.Span));
    }

    /// <summary>Formats the program as its format, length and the first bytes of its hash, for diagnostics.</summary>
    /// <returns>Text such as <c>TrueType 2048 bytes sha256:9f86d081</c>.</returns>
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"{Format} {Bytes.Length} bytes sha256:{Convert.ToHexStringLower(_contentHash.AsSpan(0, 4))}");
    }
}
