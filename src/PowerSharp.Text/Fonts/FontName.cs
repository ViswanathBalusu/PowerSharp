// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;

namespace PowerSharp.Text.Fonts;

/// <summary>
/// One decoded record of the <c>name</c> table of a face (OpenType 1.9.1, "name"; chapter 12 FR-LYT-008): a name ID, the platform,
/// encoding and language it is for, and its text. <see cref="FontFace.Names"/> lists them.
/// </summary>
/// <remarks>
/// Only records the reader can decode are listed: platforms 3 and 0 (UTF-16BE) and platform 1 encoding 0 (Mac OS Roman). The text
/// comes from the font file and is not sanitized. The object is immutable.
/// </remarks>
public sealed class FontName
{
    internal FontName(int nameId, int platformId, int encodingId, int languageId, string? languageTag, string value)
    {
        NameId = nameId;
        PlatformId = platformId;
        EncodingId = encodingId;
        LanguageId = languageId;
        LanguageTag = languageTag;
        Value = value;
    }

    /// <summary>Gets the name ID: 1 family, 2 subfamily, 4 full name, 6 PostScript name, 16 and 17 typographic family and subfamily, and so on.</summary>
    public int NameId { get; }

    /// <summary>Gets the platform ID: 0 Unicode, 1 Macintosh, 3 Windows.</summary>
    public int PlatformId { get; }

    /// <summary>Gets the platform-specific encoding ID.</summary>
    public int EncodingId { get; }

    /// <summary>Gets the platform-specific language ID: a Windows LCID such as 0x0409, a Macintosh language code, or 0x8000 and above for a language tag of a version 1 table.</summary>
    public int LanguageId { get; }

    /// <summary>Gets the BCP 47 language tag of a version 1 table that <see cref="LanguageId"/> refers to; otherwise <see langword="null"/>.</summary>
    public string? LanguageTag { get; }

    /// <summary>Gets the decoded text.</summary>
    public string Value { get; }

    /// <summary>Formats the record for diagnostics.</summary>
    /// <returns>Text such as <c>1 (3,1,0x0409): Noto Sans</c>.</returns>
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"{NameId} ({PlatformId},{EncodingId},0x{LanguageId:X4}): {Value}");
    }
}
