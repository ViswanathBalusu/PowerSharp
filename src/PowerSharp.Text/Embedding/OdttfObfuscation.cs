// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Text.Embedding;

/// <summary>
/// The obfuscation of font parts in XPS documents, ODTTF (chapter 12 section 3.6 and 6.18.2, FR-LYT-357, SR-LYT-015). The format is the
/// one of ECMA-388 (Open XML Paper Specification), clause "Obfuscated fonts".
/// </summary>
/// <remarks>
/// <para>
/// The key is the GUID in the name of the part, for example <c>/Resources/Fonts/0583D3C1-8A5F-4F8C-A11D-3F1B7D2A6E90.odttf</c>. Its 32
/// hexadecimal digits, with the hyphens removed, are read as 16 bytes in the order they are written and then taken in the reverse
/// order: the last pair of digits is key byte 0. Byte <em>i</em> of the first 32 bytes of the font is combined with key byte
/// <em>i</em> modulo 16 by exclusive or. The rest of the font is stored as it is.
/// </para>
/// <para>
/// Exclusive or is its own inverse, so one method obfuscates and deobfuscates (FR-LYT-357). The helper is deterministic and
/// culture-invariant.
/// </para>
/// </remarks>
public static class OdttfObfuscation
{
    /// <summary>The number of bytes at the start of a font that the obfuscation changes.</summary>
    public const int ObfuscatedLength = 32;

    private const int KeyLength = 16;

    /// <summary>
    /// Obfuscates or deobfuscates font data in place: the first 32 bytes (all of them when the data is shorter) are combined with the
    /// key of <paramref name="key"/> by exclusive or. Applying it twice with the same key restores the data.
    /// </summary>
    /// <param name="fontData">The font data; only its first 32 bytes change.</param>
    /// <param name="key">The GUID of the part name (see <see cref="TryGetKey(ReadOnlySpan{char}, out Guid)"/>).</param>
    public static void Apply(Span<byte> fontData, Guid key)
    {
        Span<byte> bytes = stackalloc byte[KeyLength];

        // The big-endian form of a Guid is the byte order of its text form, the order in which the digits are written.
        // The span has the 16 bytes the GUID needs, so the call cannot fail.
        _ = key.TryWriteBytes(bytes, bigEndian: true, out _);

        int count = Math.Min(fontData.Length, ObfuscatedLength);
        for (int i = 0; i < count; i++)
        {
            fontData[i] ^= bytes[KeyLength - 1 - (i % KeyLength)];
        }
    }

    /// <summary>
    /// Reads the key from the name of a part (SR-LYT-015): the last segment of the name without its extension must be a GUID in the
    /// form <c>XXXXXXXX-XXXX-XXXX-XXXX-XXXXXXXXXXXX</c>, with or without braces, in either case.
    /// </summary>
    /// <param name="partName">The name of the part, such as <c>/Resources/Fonts/{GUID}.odttf</c>; both <c>/</c> and <c>\</c> separate segments.</param>
    /// <param name="key">The GUID; <see cref="Guid.Empty"/> when the name is not GUID-shaped.</param>
    /// <returns><see langword="true"/> when the name holds a GUID.</returns>
    public static bool TryGetKey(ReadOnlySpan<char> partName, out Guid key)
    {
        int separator = partName.LastIndexOfAny('/', '\\');
        ReadOnlySpan<char> segment = separator >= 0 ? partName[(separator + 1)..] : partName;
        int dot = segment.LastIndexOf('.');
        if (dot >= 0)
        {
            segment = segment[..dot];
        }

        // Guid.TryParseExact reads hexadecimal digits of either case and ignores the culture.
        if (segment.Length == 36 && Guid.TryParseExact(segment, "D", out key))
        {
            return true;
        }

        if (segment.Length == 38 && Guid.TryParseExact(segment, "B", out key))
        {
            return true;
        }

        key = Guid.Empty;
        return false;
    }
}
