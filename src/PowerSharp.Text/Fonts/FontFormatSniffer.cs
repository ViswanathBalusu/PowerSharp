// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using PowerSharp.Text.Embedding;
using PowerSharp.Text.Fonts.OpenType;

namespace PowerSharp.Text.Fonts;

/// <summary>The container format of font data, detected from its content by <see cref="FontFormatSniffer"/> (SR-LYT-005).</summary>
public enum FontDataFormat
{
    /// <summary>The data is in no format that this library reads: Type 1, bitmap fonts, resource forks, damaged or empty data.</summary>
    Unknown = 0,

    /// <summary>An sfnt font with TrueType outlines (signature 0x00010000 or <c>true</c>).</summary>
    TrueType = 1,

    /// <summary>An sfnt font with CFF outlines (signature <c>OTTO</c>).</summary>
    OpenTypeCff = 2,

    /// <summary>A TrueType or OpenType collection (signature <c>ttcf</c>).</summary>
    Collection = 3,

    /// <summary>WOFF 1.0 (signature <c>wOFF</c>), decoded by <see cref="WoffCodec"/>.</summary>
    Woff = 4,

    /// <summary>WOFF 2.0 (signature <c>wOF2</c>), decoded by <see cref="Woff2Codec"/>.</summary>
    Woff2 = 5,

    /// <summary>Embedded OpenType (magic number 0x504C at offset 34), decoded by <see cref="EotCodec"/>.</summary>
    Eot = 6,

    /// <summary>An ODTTF part: a part with the obfuscated font content type and a GUID-shaped name whose data is an sfnt font once <see cref="OdttfObfuscation"/> is undone.</summary>
    Obfuscated = 7,
}

/// <summary>
/// Detects the format of font data from its content, never from the content type or the file name (chapter 12 section 3.6,
/// SR-LYT-005, FR-LYT-029). One call answers which decoder a font needs, so that the packaging layers of PPTX, XPS and ODP agree.
/// </summary>
/// <remarks>
/// The sfnt signatures, <c>wOFF</c>, <c>wOF2</c> and the EOT magic number are the ones <see cref="FontFace.Load(ReadOnlyMemory{byte}, FontLoadOptions?)"/> dispatches on, so a
/// format that is detected here is a format that loads. Obfuscated data cannot be told from its content alone, because its first 32
/// bytes are scrambled; it is recognized from the content type and the part name together, and only when removing the obfuscation
/// yields an sfnt signature. Data that no rule matches is <see cref="FontDataFormat.Unknown"/>; the caller preserves it unchanged and
/// reports PS1206 (SR-LYT-005). The sniffer reads at most the first 36 bytes and never allocates.
/// </remarks>
public static class FontFormatSniffer
{
    /// <summary>The content type of an obfuscated font part, <c>application/vnd.openxmlformats-officedocument.obfuscatedFont</c> (SR-LYT-004).</summary>
    public const string ObfuscatedContentType = "application/vnd.openxmlformats-officedocument.obfuscatedFont";

    private const uint TrueTypeSignature = 0x00010000;
    private const uint TrueTypeAppleSignature = 0x74727565;
    private const uint OpenTypeCffSignature = 0x4F54544F;

    /// <summary>Detects the format of font data from its content.</summary>
    /// <param name="data">The font data; only the first 36 bytes are read.</param>
    /// <returns>
    /// The format; never <see cref="FontDataFormat.Obfuscated"/>, which needs a content type and a part name; <see cref="FontDataFormat.Unknown"/>
    /// when the data is shorter than four bytes or matches no format.
    /// </returns>
    public static FontDataFormat Detect(ReadOnlySpan<byte> data)
    {
        if (data.Length < 4)
        {
            return FontDataFormat.Unknown;
        }

        uint signature = BinaryPrimitives.ReadUInt32BigEndian(data);
        switch (signature)
        {
            case TrueTypeSignature:
            case TrueTypeAppleSignature:
                return FontDataFormat.TrueType;
            case OpenTypeCffSignature:
                return FontDataFormat.OpenTypeCff;
            case SfntTag.TrueTypeCollection:
                return FontDataFormat.Collection;
        }

        if (WoffCodec.IsWoff(data))
        {
            return FontDataFormat.Woff;
        }

        if (Woff2Decoder.IsWoff2(data))
        {
            return FontDataFormat.Woff2;
        }

        return EotCodec.LooksLikeEot(data) ? FontDataFormat.Eot : FontDataFormat.Unknown;
    }

    /// <summary>
    /// Detects the format of the data of a part (SR-LYT-005): the content decides first; data that does not match is obfuscated when
    /// the content type is the obfuscated font type, the part name holds a GUID and removing the obfuscation yields an sfnt font.
    /// </summary>
    /// <param name="data">The data of the part; only the first 36 bytes are read.</param>
    /// <param name="contentType">The content type of the part, with or without parameters, in any case; or <see langword="null"/>.</param>
    /// <param name="partName">The name of the part, such as <c>/Resources/Fonts/{GUID}.odttf</c>; or <see langword="null"/>.</param>
    /// <returns>
    /// The format of the content; <see cref="FontDataFormat.Obfuscated"/> for an ODTTF part whose data is scrambled;
    /// <see cref="FontDataFormat.Unknown"/> when neither rule applies. A part with the obfuscated content type whose data is already a
    /// plain font is reported as that font.
    /// </returns>
    public static FontDataFormat Detect(ReadOnlySpan<byte> data, string? contentType, string? partName)
    {
        FontDataFormat format = Detect(data);
        if (format != FontDataFormat.Unknown || !IsObfuscatedContentType(contentType) || partName is null
            || !OdttfObfuscation.TryGetKey(partName, out Guid key))
        {
            return format;
        }

        Span<byte> head = stackalloc byte[OdttfObfuscation.ObfuscatedLength];
        int length = Math.Min(data.Length, head.Length);
        data[..length].CopyTo(head);
        OdttfObfuscation.Apply(head[..length], key);
        return Detect(head[..length]) is FontDataFormat.TrueType or FontDataFormat.OpenTypeCff or FontDataFormat.Collection
            ? FontDataFormat.Obfuscated
            : FontDataFormat.Unknown;
    }

    /// <summary>Tells whether a content type is the obfuscated font type; parameters after a semicolon and the case are ignored.</summary>
    /// <param name="contentType">The content type, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> for <see cref="ObfuscatedContentType"/>.</returns>
    public static bool IsObfuscatedContentType(string? contentType)
    {
        if (contentType is null)
        {
            return false;
        }

        ReadOnlySpan<char> type = contentType.AsSpan();
        int parameters = type.IndexOf(';');
        if (parameters >= 0)
        {
            type = type[..parameters];
        }

        return type.Trim().Equals(ObfuscatedContentType, StringComparison.OrdinalIgnoreCase);
    }
}
