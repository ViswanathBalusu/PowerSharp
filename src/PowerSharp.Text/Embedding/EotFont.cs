// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Text.Embedding;

/// <summary>The flags of the <c>Flags</c> field of an Embedded OpenType header (the <c>TTEMBED_*</c> values of the W3C submission).</summary>
[Flags]
public enum EotAttributes : uint
{
    /// <summary>No flag.</summary>
    None = 0,

    /// <summary><c>TTEMBED_SUBSET</c>: the font was subset, so its <c>UnicodeRange</c> and <c>CodePageRange</c> fields may be inaccurate and the face may lack glyphs.</summary>
    Subset = 0x00000001,

    /// <summary><c>TTEMBED_TTCOMPRESSED</c>: the font data is compressed with MicroType Express.</summary>
    Compressed = 0x00000004,

    /// <summary><c>TTEMBED_FAILIFVARIATIONSIMULATED</c>: loading must fail when the system would simulate the weight or the italic.</summary>
    FailIfVariationSimulated = 0x00000010,

    /// <summary><c>TTEMBED_EMBEDEUDC</c>: the file carries EUDC (end-user defined characters) data; version 0x00020001 or later.</summary>
    EmbedEudc = 0x00000020,

    /// <summary><c>TTEMBED_VALIDATIONTESTS</c>: deprecated; it asks for no processing.</summary>
    ValidationTests = 0x00000040,

    /// <summary><c>TTEMBED_WEBOBJECT</c>: the font is meant for use on the internet; no load-time processing is needed.</summary>
    WebObject = 0x00000080,

    /// <summary><c>TTEMBED_XORENCRYPTDATA</c>: the font data and the EUDC font data are XOR-obfuscated with the key 0x50.</summary>
    XorEncryptData = 0x10000000,
}

/// <summary>
/// An Embedded OpenType file read by <see cref="EotCodec.Decode(ReadOnlySpan{byte})"/> (chapter 12 section 6.18.2, FR-LYT-354): every field
/// of its header and the font data as a standard sfnt (XOR obfuscation undone).
/// </summary>
/// <remarks>
/// Fields that a version does not have are zero or empty: <see cref="RootString"/> and the EUDC fields exist from version 0x00020001 and
/// 0x00020002 on. Numbers are as stored; the text fields are the UTF-16 strings of the header without a terminating NUL.
/// </remarks>
public sealed class EotFont
{
    internal EotFont()
    {
    }

    /// <summary>Gets the version of the header: 0x00010000, 0x00020001 or 0x00020002.</summary>
    public uint Version { get; internal init; }

    /// <summary>Gets the flags of the header as stored.</summary>
    public EotAttributes Flags { get; internal init; }

    /// <summary>Gets a value indicating whether the font is a subset (<see cref="EotAttributes.Subset"/>), so that it may lack glyphs.</summary>
    public bool IsSubset => (Flags & EotAttributes.Subset) != 0;

    /// <summary>Gets a value indicating whether the font data was compressed with MicroType Express (<see cref="EotAttributes.Compressed"/>).</summary>
    public bool IsCompressed => (Flags & EotAttributes.Compressed) != 0;

    /// <summary>Gets a value indicating whether the font data was XOR-obfuscated (<see cref="EotAttributes.XorEncryptData"/>).</summary>
    public bool IsObfuscated => (Flags & EotAttributes.XorEncryptData) != 0;

    /// <summary>Gets the 10 bytes of the PANOSE classification.</summary>
    public ReadOnlyMemory<byte> Panose { get; internal init; }

    /// <summary>Gets the GDI character set of the font (<c>Charset</c>); 1 is <c>DEFAULT_CHARSET</c>.</summary>
    public byte Charset { get; internal init; }

    /// <summary>Gets a value indicating whether the <c>Italic</c> field of the header is not zero.</summary>
    public bool IsItalic { get; internal init; }

    /// <summary>Gets the weight, the <c>OS/2</c> <c>usWeightClass</c> of the font.</summary>
    public uint Weight { get; internal init; }

    /// <summary>Gets the embedding permissions, the <c>OS/2</c> <c>fsType</c> of the font.</summary>
    public ushort FsType { get; internal init; }

    /// <summary>Gets the first 32 bits of the Unicode ranges (<c>OS/2</c> <c>ulUnicodeRange1</c>).</summary>
    public uint UnicodeRange1 { get; internal init; }

    /// <summary>Gets bits 32 to 63 of the Unicode ranges (<c>OS/2</c> <c>ulUnicodeRange2</c>).</summary>
    public uint UnicodeRange2 { get; internal init; }

    /// <summary>Gets bits 64 to 95 of the Unicode ranges (<c>OS/2</c> <c>ulUnicodeRange3</c>).</summary>
    public uint UnicodeRange3 { get; internal init; }

    /// <summary>Gets bits 96 to 127 of the Unicode ranges (<c>OS/2</c> <c>ulUnicodeRange4</c>).</summary>
    public uint UnicodeRange4 { get; internal init; }

    /// <summary>Gets the first 32 bits of the code page ranges (<c>OS/2</c> <c>ulCodePageRange1</c>).</summary>
    public uint CodePageRange1 { get; internal init; }

    /// <summary>Gets bits 32 to 63 of the code page ranges (<c>OS/2</c> <c>ulCodePageRange2</c>).</summary>
    public uint CodePageRange2 { get; internal init; }

    /// <summary>Gets the <c>checkSumAdjustment</c> of the <c>head</c> table of the font.</summary>
    public uint CheckSumAdjustment { get; internal init; }

    /// <summary>Gets the family name (name ID 1); empty when the header has none.</summary>
    public string FamilyName { get; internal init; } = string.Empty;

    /// <summary>Gets the style name (name ID 2); empty when the header has none.</summary>
    public string StyleName { get; internal init; } = string.Empty;

    /// <summary>Gets the version name (name ID 5); empty when the header has none.</summary>
    public string VersionName { get; internal init; } = string.Empty;

    /// <summary>Gets the full name (name ID 4); empty when the header has none.</summary>
    public string FullName { get; internal init; } = string.Empty;

    /// <summary>Gets the root string, the list of URLs that may load the font, separated by NUL characters (version 0x00020001 and later); empty for none.</summary>
    public string RootString { get; internal init; } = string.Empty;

    /// <summary>Gets the <c>RootStringCheckSum</c> field (version 0x00020002), or <see langword="null"/> for an older version.</summary>
    public uint? RootStringCheckSum { get; internal init; }

    /// <summary>Gets the <c>EUDCCodePage</c> field (version 0x00020002); 0 for an older version.</summary>
    public uint EudcCodePage { get; internal init; }

    /// <summary>Gets the <c>EUDCFlags</c> field (version 0x00020002); 0 for an older version.</summary>
    public uint EudcFlags { get; internal init; }

    /// <summary>Gets the EUDC font data (version 0x00020002) with the XOR obfuscation undone, as stored otherwise; empty for none.</summary>
    public ReadOnlyMemory<byte> EudcFontData { get; internal init; }

    /// <summary>Gets the font as a standard sfnt font or collection: the font data of the file with the XOR obfuscation undone and MicroType Express decoded.</summary>
    public ReadOnlyMemory<byte> FontData { get; internal init; }
}
