// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.IO;
using PowerSharp.Export.Xps.Writer;

namespace PowerSharp.Export.Xps.Fonts;

/// <summary>
/// The font obfuscation of XPS (spec 28 FR-XPS-069, section 6.4): the first 32 bytes of the font program are combined with a 16-byte key by
/// exclusive or, and the key is made from the GUID in the name of the part (<c>/Documents/1/Resources/Fonts/&lt;GUID&gt;.odttf</c>). Every other
/// byte stays as it is. The operation is its own inverse, so one method obfuscates and de-obfuscates.
/// </summary>
/// <remarks>
/// <para>
/// <b>Key.</b> Let <c>s[0..15]</c> be the 16 bytes that the 32 hexadecimal digits of the GUID in its text form <c>8-4-4-4-12</c> give, in the order
/// of the text, with the dashes dropped (<c>Guid.TryWriteBytes(span, bigEndian: true, ...)</c> gives exactly these). The key is the same
/// bytes in reverse order, <c>k[i] = s[15 - i]</c>, and <c>font[j] ^= k[j mod 16]</c> for <c>j = 0 … 31</c>. A font that is shorter than 32 bytes
/// is changed as far as it goes.
/// </para>
/// <para>
/// <b>Why not the order of spec section 6.4.</b> The text of section 6.4 gives the order <c>(15, 14, 13, 12, 11, 10, 9, 8, 6, 7, 4, 5, 0, 1, 2, 3)</c>,
/// which swaps the bytes 6 and 7 and 4 and 5. That order does not read the fonts of real packages: the packages that the WPF XPS writer makes
/// (tested with two) give a font only with the plain reversal, whose table directory and <c>head</c> magic are then valid, and garbage with
/// the order of the text. The reversal is what ECMA-376 and the XPS specification say too, so this class follows the packages and the chapter
/// needs its correction (reported with T28.07.02).
/// </para>
/// <para>
/// <b>Not a protection.</b> Obfuscation is not encryption or rights management (section 6.4, step 4): the key is in the name of the part.
/// </para>
/// </remarks>
internal static class FontObfuscator
{
    /// <summary>The length of the key in bytes: a GUID.</summary>
    public const int KeyLength = 16;

    /// <summary>The number of bytes at the start of the font that the obfuscation changes.</summary>
    public const int ObfuscatedLength = 32;

    private const string ObfuscatedExtension = ".odttf";

    private const int GuidTextLength = 36;

    /// <summary>Makes the key of a GUID: its 16 bytes in text order, reversed.</summary>
    /// <param name="guid">The GUID of the font part.</param>
    /// <param name="key">The span that receives the key, at least <see cref="KeyLength"/> bytes; only the first 16 are written.</param>
    /// <exception cref="ArgumentException"><paramref name="key"/> is shorter than <see cref="KeyLength"/>.</exception>
    public static void GetKey(Guid guid, Span<byte> key)
    {
        if (key.Length < KeyLength)
        {
            throw new ArgumentException("The key is " + KeyLength.ToString(CultureInfo.InvariantCulture) + " bytes long.", nameof(key));
        }

        Span<byte> text = stackalloc byte[KeyLength];
        _ = guid.TryWriteBytes(text, bigEndian: true, out _);
        for (int i = 0; i < KeyLength; i++)
        {
            key[i] = text[KeyLength - 1 - i];
        }
    }

    /// <summary>Applies the exclusive or to the first 32 bytes of a font in place. Doing it twice with the same GUID restores the font.</summary>
    /// <param name="font">The font program, plain or obfuscated.</param>
    /// <param name="guid">The GUID of the font part.</param>
    public static void Apply(Span<byte> font, Guid guid)
    {
        Span<byte> key = stackalloc byte[KeyLength];
        GetKey(guid, key);
        int count = Math.Min(font.Length, ObfuscatedLength);
        for (int j = 0; j < count; j++)
        {
            font[j] ^= key[j % KeyLength];
        }
    }

    /// <summary>Gets the obfuscated or de-obfuscated copy of a font; the source is not changed.</summary>
    /// <param name="font">The font program, plain or obfuscated.</param>
    /// <param name="guid">The GUID of the font part.</param>
    /// <returns>A new array of the same length.</returns>
    public static byte[] Transform(ReadOnlySpan<byte> font, Guid guid)
    {
        byte[] copy = font.ToArray();
        Apply(copy, guid);
        return copy;
    }

    /// <summary>
    /// Writes a font program to a stream with the first 32 bytes obfuscated, without making a copy of the whole program: only the head is
    /// changed, and the rest goes out as it is.
    /// </summary>
    /// <param name="output">The stream that takes the part, for example from <c>XpsPackageWriter.BeginFont</c>; it is not closed.</param>
    /// <param name="font">The plain font program.</param>
    /// <param name="guid">The GUID of the font part.</param>
    /// <exception cref="ArgumentNullException"><paramref name="output"/> is <see langword="null"/>.</exception>
    public static void WriteObfuscated(Stream output, ReadOnlySpan<byte> font, Guid guid)
    {
        ArgumentNullException.ThrowIfNull(output);
        int head = Math.Min(font.Length, ObfuscatedLength);
        Span<byte> first = stackalloc byte[ObfuscatedLength];
        font[..head].CopyTo(first);
        Apply(first[..head], guid);
        output.Write(first[..head]);
        output.Write(font[head..]);
    }

    /// <summary>Reads the GUID from the name of a font part: the text before <c>.odttf</c> in the last segment, in the <c>8-4-4-4-12</c> form in either case.</summary>
    /// <param name="partName">The part name, for example <c>/Documents/1/Resources/Fonts/0A1B2C3D-4E5F-5A6B-8C7D-8E9FA0B1C2D3.odttf</c>.</param>
    /// <param name="guid">Receives the GUID.</param>
    /// <returns><see langword="true"/> for an <c>.odttf</c> name with a GUID; <see langword="false"/> otherwise (a plain <c>.ttf</c> part has no key).</returns>
    public static bool TryGetGuid(string? partName, out Guid guid)
    {
        guid = default;
        if (partName is null || !partName.EndsWith(ObfuscatedExtension, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        ReadOnlySpan<char> name = partName.AsSpan(0, partName.Length - ObfuscatedExtension.Length);
        int slash = name.LastIndexOf('/');
        ReadOnlySpan<char> text = slash < 0 ? name : name[(slash + 1)..];
        return text.Length == GuidTextLength && Guid.TryParseExact(text, "D", out guid);
    }

    /// <summary>
    /// Writes the part of an embedded font to the package: the plain program, or the obfuscated one when the font says so (FR-XPS-069). The part
    /// is named <c>&lt;GUID&gt;.odttf</c> with the obfuscated-font media type, or <c>.ttf</c> with the font media type; the key is the GUID of the font.
    /// </summary>
    /// <param name="package">The package writer; fonts come after the pages and before the dictionaries.</param>
    /// <param name="font">A font of a sealed registry.</param>
    /// <param name="program">The plain program that <c>XpsFontRegistry.Build</c> made for the font.</param>
    /// <exception cref="ArgumentNullException"><paramref name="package"/> or <paramref name="font"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The registry is not sealed, the package writer is not at a font part, or the GUID of an obfuscated font differs from the one in its part name.</exception>
    public static void WritePart(XpsPackageWriter package, XpsFont font, in XpsFontProgram program)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(font);
        string partName = font.PartName;
        Guid guid = font.Guid;
        if (font.IsObfuscated && (!TryGetGuid(partName, out Guid named) || named != guid))
        {
            throw new InvalidOperationException("The part name '" + partName + "' does not carry the GUID that obfuscates the font.");
        }

        using Stream part = package.BeginFont(partName, font.IsObfuscated);
        if (font.IsObfuscated)
        {
            WriteObfuscated(part, program.Bytes.Span, guid);
        }
        else
        {
            part.Write(program.Bytes.Span);
        }
    }
}
