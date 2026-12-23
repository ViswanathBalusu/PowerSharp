// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using PowerSharp.Primitives.Blobs;
using PowerSharp.RichText;

namespace PowerSharp;

/// <summary>The container format of the data of an embedded font, told from the data itself (spec 12 SR-LYT-005).</summary>
public enum EmbeddedFontFormat
{
    /// <summary>The data is none of the formats below, or the entry has no data.</summary>
    Unknown = 0,

    /// <summary>Embedded OpenType (EOT).</summary>
    Eot = 1,

    /// <summary>A plain TrueType or OpenType font, or a font collection.</summary>
    Sfnt = 2,

    /// <summary>Web Open Font Format 1.0.</summary>
    Woff = 3,

    /// <summary>Web Open Font Format 2.0.</summary>
    Woff2 = 4,

    /// <summary>An obfuscated font (ECMA-388), which only its content type and part name tell.</summary>
    Obfuscated = 5,
}

/// <summary>
/// One entry of the embedded font list (<c>p:embeddedFont</c>, spec 12 FR-LYT-391): the font it stands for and the data of each style it embeds. The entry is immutable.
/// </summary>
public sealed class EmbeddedFont
{
    // The fixed EOT header: the flags are at byte 12 and the magic number 0x504C at byte 34.
    private const int HeaderLength = 36;
    private const uint SubsetFlag = 0x0000_0001;

    private readonly bool _obfuscated;
    private Header? _header;

    internal EmbeddedFont(TextFont font, IBlobSource? regular, IBlobSource? bold = null, IBlobSource? italic = null, IBlobSource? boldItalic = null, bool obfuscated = false)
    {
        ArgumentNullException.ThrowIfNull(font);
        Font = font;
        Regular = regular;
        Bold = bold;
        Italic = italic;
        BoldItalic = boldItalic;
        _obfuscated = obfuscated;
    }

    /// <summary>Gets the font of the entry (<c>p:font</c>): typeface, PANOSE, pitch family and character set.</summary>
    public TextFont Font { get; }

    /// <summary>Gets the typeface name.</summary>
    public string Typeface => Font.Typeface;

    /// <summary>Gets the PANOSE classification as 20 hexadecimal digits, or <see langword="null"/>.</summary>
    public string? Panose => Font.Panose;

    /// <summary>Gets the pitch and family byte, or <see langword="null"/> when not declared.</summary>
    public byte? PitchFamily => Font.PitchFamily;

    /// <summary>Gets the character set byte, or <see langword="null"/> when not declared.</summary>
    public byte? Charset => Font.Charset;

    /// <summary>Gets the data of the regular style, or <see langword="null"/> when the entry does not embed it.</summary>
    public IBlobSource? Regular { get; }

    /// <summary>Gets the data of the bold style, or <see langword="null"/> when the entry does not embed it.</summary>
    public IBlobSource? Bold { get; }

    /// <summary>Gets the data of the italic style, or <see langword="null"/> when the entry does not embed it.</summary>
    public IBlobSource? Italic { get; }

    /// <summary>Gets the data of the bold italic style, or <see langword="null"/> when the entry does not embed it.</summary>
    public IBlobSource? BoldItalic { get; }

    /// <summary>Gets the container format of the first style the entry embeds, in the order regular, bold, italic, bold italic.</summary>
    public EmbeddedFontFormat Format => Read().Format;

    /// <summary>Gets whether a style is stored as a subset. Only an EOT header says so; other formats give <see langword="false"/>.</summary>
    public bool IsSubset => Read().IsSubset;

    /// <summary>Gets the identifiers of the relationships to the data of the styles in the order regular, bold, italic, bold italic, for an entry that was read; empty for a new one.</summary>
    internal string?[] RelationshipIds { get; init; } = [];

    /// <summary>Gets the names of the parts of the styles in the same order, for an entry that was read; the key of an obfuscated font is in the name.</summary>
    internal string?[] PartNames { get; init; } = [];

    /// <summary>Gets the whole fonts that the data of the styles was made from, in the order regular, bold, italic, bold italic; empty when only the data is known, as for an entry that was read.</summary>
    internal IBlobSource?[] Originals { get; init; } = [];

    /// <summary>Gets the characters that the data was made for, or <see langword="null"/> for the whole fonts. It has a meaning only with <see cref="Originals"/>.</summary>
    internal IReadOnlySet<int>? Characters { get; init; }

    /// <summary>Gets whether the entry was made here from whole fonts, so that a save refreshes its data.</summary>
    internal bool HasOriginals => Array.Exists(Originals, static original => original is not null);

    /// <summary>Returns the data of a style.</summary>
    /// <param name="style">The style: 0 for regular, 1 for bold, 2 for italic, 3 for bold italic.</param>
    /// <returns>The data, or <see langword="null"/> when the entry does not embed the style.</returns>
    internal IBlobSource? GetData(int style)
    {
        return style switch { 0 => Regular, 1 => Bold, 2 => Italic, _ => BoldItalic };
    }

    /// <summary>Returns the identifier of the relationship to the data of a style.</summary>
    /// <param name="style">The style, as in <see cref="GetData"/>.</param>
    /// <returns>The identifier, or <see langword="null"/> when the entry was not read or does not embed the style.</returns>
    internal string? GetRelationshipId(int style)
    {
        return style < RelationshipIds.Length ? RelationshipIds[style] : null;
    }

    private Header Read()
    {
        if (_header is { } known)
        {
            return known;
        }

        EmbeddedFontFormat format = EmbeddedFontFormat.Unknown;
        bool subset = false;
        bool first = true;
        Span<byte> start = stackalloc byte[HeaderLength];
        foreach (IBlobSource? data in (ReadOnlySpan<IBlobSource?>)[Regular, Bold, Italic, BoldItalic])
        {
            if (data is null)
            {
                continue;
            }

            int length;
            using (Stream stream = data.OpenRead())
            {
                length = stream.ReadAtLeast(start, HeaderLength, throwOnEndOfStream: false);
            }

            EmbeddedFontFormat found = _obfuscated ? EmbeddedFontFormat.Obfuscated : Detect(start[..length]);
            subset |= found == EmbeddedFontFormat.Eot && (BinaryPrimitives.ReadUInt32LittleEndian(start[12..]) & SubsetFlag) != 0;
            if (first)
            {
                format = found;
                first = false;
            }
        }

        var header = new Header(format, subset);
        _header = header;
        return header;
    }

    private static EmbeddedFontFormat Detect(ReadOnlySpan<byte> data)
    {
        if (data.Length >= HeaderLength && data[34] == 0x4C && data[35] == 0x50)
        {
            return EmbeddedFontFormat.Eot;
        }

        if (data.Length < 4)
        {
            return EmbeddedFontFormat.Unknown;
        }

        return BinaryPrimitives.ReadUInt32BigEndian(data) switch
        {
            0x00010000 or 0x4F54544F or 0x74746366 or 0x74727565 => EmbeddedFontFormat.Sfnt, // 1.0, OTTO, ttcf, true
            0x774F4646 => EmbeddedFontFormat.Woff,
            0x774F4632 => EmbeddedFontFormat.Woff2,
            _ => EmbeddedFontFormat.Unknown,
        };
    }

    private sealed record Header(EmbeddedFontFormat Format, bool IsSubset);
}
