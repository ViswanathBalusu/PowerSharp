// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Text.Fonts.OpenType;
using PowerSharp.Text.Fonts.OpenType.Tables;

namespace PowerSharp.Text.Embedding;

/// <summary>
/// Reads and writes Embedded OpenType (EOT), the format of PowerPoint <c>.fntdata</c> parts and of fonts for HTML (chapter 12 section 3.6
/// and 6.18.2, FR-LYT-354, FR-LYT-356, SR-LYT-014). The format is the W3C member submission "Embedded OpenType (EOT) File Format".
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Decode(ReadOnlySpan{byte})"/> reads versions 0x00010000, 0x00020001 and 0x00020002 with every header field, checks
/// <c>EOTSize</c> and <c>FontDataSize</c> against the data before it copies anything, undoes the XOR obfuscation
/// (<c>TTEMBED_XORENCRYPTDATA</c>, key 0x50) and hands data with <c>TTEMBED_TTCOMPRESSED</c> to the MicroType Express decoder. That
/// decoder (FR-LYT-355, T12.06.05) does not exist yet, so compressed data is rejected as unsupported (PS1201) by the one method that
/// calls it, <c>ExpandMicroTypeExpress</c>.
/// </para>
/// <para>
/// <see cref="Encode(ReadOnlySpan{byte}, EotEncodeOptions?)"/> writes version 0x00020001 without compression or obfuscation, with the
/// header fields of SR-LYT-014. Both directions are deterministic and culture-invariant. Malformed data throws
/// <see cref="CorruptDocumentException"/> after PS1201 was reported to the sink that is passed.
/// </para>
/// </remarks>
public static class EotCodec
{
    /// <summary>The version that <see cref="Encode(ReadOnlySpan{byte}, EotEncodeOptions?)"/> writes.</summary>
    internal const uint EncodedVersion = 0x00020001;

    private const int FixedPrefixLength = 82;
    private const int MagicOffset = 34;
    private const ushort Magic = 0x504C;
    private const uint Version1 = 0x00010000;
    private const uint Version2Root = 0x00020001;
    private const uint Version2Eudc = 0x00020002;
    private const byte XorKey = 0x50;
    private const uint RootStringKey = 0x50475342;
    private const int MaxNameBytes = 0xFFFE;
    private const uint DefaultCharset = 1;

    /// <summary>
    /// Reads an EOT file (FR-LYT-354): the header, then the font data with the XOR obfuscation undone and, for compressed data, with
    /// MicroType Express decoded.
    /// </summary>
    /// <param name="eot">The EOT file.</param>
    /// <returns>The header fields and the font as a standard sfnt.</returns>
    /// <exception cref="CorruptDocumentException">The data is not a complete EOT file, a size field does not fit the data, or the font data is not an sfnt.</exception>
    /// <exception cref="UnsupportedFormatException">The version is not one of the three that exist, or the font data is compressed and MicroType Express is not decoded yet.</exception>
    public static EotFont Decode(ReadOnlySpan<byte> eot)
    {
        return Decode(eot, null);
    }

    /// <summary>Reads an EOT file as <see cref="Decode(ReadOnlySpan{byte})"/> does and delivers its diagnostics to a sink.</summary>
    /// <param name="eot">The EOT file.</param>
    /// <param name="diagnostics">The sink that receives PS1201 (before the exception) and PS1202, or <see langword="null"/> to discard them.</param>
    /// <returns>The header fields and the font as a standard sfnt.</returns>
    /// <exception cref="CorruptDocumentException">The data is not a complete EOT file, a size field does not fit the data, or the font data is not an sfnt.</exception>
    /// <exception cref="UnsupportedFormatException">The version is not one of the three that exist, or the font data is compressed and MicroType Express is not decoded yet.</exception>
    public static EotFont Decode(ReadOnlySpan<byte> eot, IDiagnosticsSink? diagnostics)
    {
        var reporter = new DiagnosticsReporter(diagnostics ?? DiagnosticsSinks.Null);
        return DecodeCore(eot, null, reporter);
    }

    /// <summary>
    /// Writes a font as an EOT file (FR-LYT-356): version 0x00020001, no compression, no obfuscation, with the header fields of
    /// SR-LYT-014. The font data is the sfnt as given; for a collection it is the standalone font of its first face.
    /// </summary>
    /// <param name="sfnt">The font: a TrueType or OpenType font, or a collection.</param>
    /// <param name="options">The options, or <see langword="null"/> for <see cref="EotEncodeOptions.Default"/>.</param>
    /// <returns>The EOT file.</returns>
    /// <exception cref="CorruptDocumentException">The data is not a usable sfnt font (PS1201, reported first).</exception>
    /// <exception cref="UnsupportedFormatException">The data is in another font format, such as WOFF.</exception>
    public static byte[] Encode(ReadOnlySpan<byte> sfnt, EotEncodeOptions? options = null)
    {
        options ??= EotEncodeOptions.Default;
        var reporter = new DiagnosticsReporter(options.Diagnostics ?? DiagnosticsSinks.Null);
        byte[] input = sfnt.ToArray();
        var source = TableSource.FromMemory(input, reporter);
        var directory = SfntDirectory.Open(source, 0, reporter);
        byte[] fontData = input;
        if (FontCollectionHeader.IsCollection(input))
        {
            fontData = FontProgramBuilder.Extract(directory, reporter);
            directory = SfntDirectory.Open(TableSource.FromMemory(fontData, reporter), 0, reporter);
        }

        HeadTable head = HeadTable.Load(directory, reporter) ?? ThrowNoHead(reporter);
        var os2 = Os2Table.Load(directory, reporter, head, HheaTable.Load(directory, reporter));
        var names = NameTable.Load(directory, reporter);

        byte[] family = EncodeName(names, NameIds.FamilyName);
        byte[] style = EncodeName(names, NameIds.SubfamilyName);
        byte[] version = EncodeName(names, NameIds.Version);
        byte[] full = EncodeName(names, NameIds.FullName);
        long total = FixedPrefixLength + (2L + family.Length) + (4L + style.Length) + (4L + version.Length) + (4L + full.Length) + 4 + fontData.Length;
        if (total > TableSource.MaxFileSize)
        {
            FontFaults.ThrowUnusable(reporter, null, null, "The EOT file would be larger than Font.MaxFileSize (512 MiB).");
        }

        byte[] eot = new byte[total];
        Span<byte> output = eot;
        BinaryPrimitives.WriteUInt32LittleEndian(output, (uint)total);
        BinaryPrimitives.WriteUInt32LittleEndian(output[4..], (uint)fontData.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(output[8..], EncodedVersion);
        BinaryPrimitives.WriteUInt32LittleEndian(output[12..], options.IsSubset ? (uint)EotAttributes.Subset : 0u);
        os2.Panose.CopyTo(output[16..26]);
        output[26] = (byte)DefaultCharset;
        output[27] = os2.IsItalic || head.IsItalic ? (byte)1 : (byte)0;
        BinaryPrimitives.WriteUInt32LittleEndian(output[28..], (uint)os2.WeightClass);
        BinaryPrimitives.WriteUInt16LittleEndian(output[32..], os2.FsType);
        BinaryPrimitives.WriteUInt16LittleEndian(output[MagicOffset..], Magic);
        BinaryPrimitives.WriteUInt32LittleEndian(output[36..], os2.UnicodeRange1);
        BinaryPrimitives.WriteUInt32LittleEndian(output[40..], os2.UnicodeRange2);
        BinaryPrimitives.WriteUInt32LittleEndian(output[44..], os2.UnicodeRange3);
        BinaryPrimitives.WriteUInt32LittleEndian(output[48..], os2.UnicodeRange4);
        BinaryPrimitives.WriteUInt32LittleEndian(output[52..], os2.CodePageRange1);
        BinaryPrimitives.WriteUInt32LittleEndian(output[56..], os2.CodePageRange2);
        BinaryPrimitives.WriteUInt32LittleEndian(output[60..], head.CheckSumAdjustment);

        // Reserved1 to Reserved4, Padding1 and every other padding field stay zero; the root string is empty (SR-LYT-014).
        int position = FixedPrefixLength;
        position = WriteName(output, position, family, padding: false);
        position = WriteName(output, position, style, padding: true);
        position = WriteName(output, position, version, padding: true);
        position = WriteName(output, position, full, padding: true);
        position += 4;
        fontData.CopyTo(output[position..]);
        return eot;
    }

    /// <summary>Decides whether the start of font data is the header of an EOT file: the magic number 0x504C at offset 34 where an sfnt signature is not.</summary>
    /// <param name="start">The first bytes of the data, at least 36 for a positive answer.</param>
    /// <returns><see langword="true"/> for the start of an EOT file.</returns>
    internal static bool LooksLikeEot(ReadOnlySpan<byte> start)
    {
        if (start.Length < MagicOffset + 2 || start[MagicOffset] != 0x4C || start[MagicOffset + 1] != 0x50)
        {
            return false;
        }

        // An sfnt font or collection has bytes 34 and 35 in its table directory; they say nothing about EOT.
        if (start.Length >= 4)
        {
            uint signature = BinaryPrimitives.ReadUInt32BigEndian(start);
            if (signature is 0x00010000 or 0x4F54544F or 0x74727565 or SfntTag.TrueTypeCollection)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// The plug-in of <c>FontFace.Load</c> for EOT data (FR-LYT-029): when the font data is an EOT file it is decoded and the sfnt it
    /// holds becomes the source of the load.
    /// </summary>
    /// <param name="source">The font data.</param>
    /// <param name="reporter">The reporter.</param>
    /// <returns>A source over the decoded sfnt with the same name; <see langword="null"/> when the data is not an EOT file.</returns>
    /// <exception cref="CorruptDocumentException">The data is an EOT file that cannot be decoded (PS1201, reported first).</exception>
    /// <exception cref="UnsupportedFormatException">The version is unknown or the data is compressed (PS1201, reported first).</exception>
    internal static TableSource? TryOpenSource(TableSource source, DiagnosticsReporter reporter)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(reporter);
        int probe = (int)Math.Min(source.Length, MagicOffset + 2);
        if (!source.TryRead(0, probe, out ReadOnlyMemory<byte> start) || !LooksLikeEot(start.Span))
        {
            return null;
        }

        if (!source.TryRead(0, source.Length, out ReadOnlyMemory<byte> data))
        {
            return null;
        }

        EotFont font = DecodeCore(data.Span, source.Name, reporter);
        return TableSource.FromMemory(font.FontData, reporter, source.Name);
    }

    private static EotFont DecodeCore(ReadOnlySpan<byte> eot, string? name, DiagnosticsReporter reporter)
    {
        FontFaults.RequireFileSize(reporter, name, eot.Length);
        if (eot.Length < FixedPrefixLength)
        {
            FontFaults.ThrowUnusable(reporter, name, 0, "The EOT data is shorter than the fixed part of its header.");
        }

        if (BinaryPrimitives.ReadUInt16LittleEndian(eot[MagicOffset..]) != Magic)
        {
            FontFaults.ThrowUnusable(reporter, name, MagicOffset, "The EOT header does not have the magic number 0x504C.");
        }

        uint eotSize = BinaryPrimitives.ReadUInt32LittleEndian(eot);
        uint fontDataSize = BinaryPrimitives.ReadUInt32LittleEndian(eot[4..]);
        uint version = BinaryPrimitives.ReadUInt32LittleEndian(eot[8..]);
        var flags = (EotAttributes)BinaryPrimitives.ReadUInt32LittleEndian(eot[12..]);
        if (version is not (Version1 or Version2Root or Version2Eudc))
        {
            FontFaults.ThrowUnsupported(reporter, name, 8, "The EOT version 0x" + version.ToString("X8", CultureInfo.InvariantCulture) + " is not supported.");
        }

        if (eotSize > eot.Length)
        {
            FontFaults.ThrowUnusable(reporter, name, 0, "The EOT data is shorter than its EOTSize.");
        }

        if (fontDataSize > eotSize || eotSize - fontDataSize < FixedPrefixLength)
        {
            FontFaults.ThrowUnusable(reporter, name, 4, "The FontDataSize of the EOT header does not fit in the file.");
        }

        if (eotSize < eot.Length)
        {
            FontFaults.ReportFault(reporter, name, eotSize, "EOT", "The data goes on after EOTSize; the extra bytes are ignored.");
        }

        int fontStart = (int)(eotSize - fontDataSize);
        var reader = new HeaderReader(eot[..fontStart], name, reporter) { Position = FixedPrefixLength };

        string familyName = reader.ReadName(padding: false);
        string styleName = reader.ReadName(padding: true);
        string versionName = reader.ReadName(padding: true);
        string fullName = reader.ReadName(padding: true);
        string rootString = string.Empty;
        uint? rootStringCheckSum = null;
        uint eudcCodePage = 0;
        uint eudcFlags = 0;
        ReadOnlySpan<byte> eudcData = default;
        if (version >= Version2Root)
        {
            reader.Skip(2);
            ReadOnlySpan<byte> root = reader.ReadSized();
            rootString = DecodeUtf16(root);
            if (version == Version2Eudc)
            {
                rootStringCheckSum = reader.ReadUInt32();
                eudcCodePage = reader.ReadUInt32();
                reader.Skip(2);
                _ = reader.ReadSized();
                eudcFlags = reader.ReadUInt32();
                eudcData = reader.ReadBytes(reader.ReadUInt32());
                if (root.Length > 0 && rootStringCheckSum != ComputeRootStringCheckSum(root))
                {
                    FontFaults.ReportFault(reporter, name, null, "EOT", "The checksum of the root string does not match; the root string is kept.");
                }
            }
        }

        if (reader.Position != fontStart)
        {
            FontFaults.ReportFault(reporter, name, reader.Position, "EOT", "The header ends before the font data; the bytes between are ignored.");
        }

        byte[] fontData = eot.Slice(fontStart, (int)fontDataSize).ToArray();
        byte[] eudcFont = eudcData.ToArray();
        if ((flags & EotAttributes.XorEncryptData) != 0)
        {
            UndoXor(fontData);
            UndoXor(eudcFont);
        }

        if ((flags & EotAttributes.Compressed) != 0)
        {
            fontData = ExpandMicroTypeExpress(fontData, name, reporter);
        }

        RequireSfnt(fontData, name, fontStart, reporter);
        return new EotFont
        {
            Version = version,
            Flags = flags,
            Panose = eot.Slice(16, 10).ToArray(),
            Charset = eot[26],
            IsItalic = eot[27] != 0,
            Weight = BinaryPrimitives.ReadUInt32LittleEndian(eot[28..]),
            FsType = BinaryPrimitives.ReadUInt16LittleEndian(eot[32..]),
            UnicodeRange1 = BinaryPrimitives.ReadUInt32LittleEndian(eot[36..]),
            UnicodeRange2 = BinaryPrimitives.ReadUInt32LittleEndian(eot[40..]),
            UnicodeRange3 = BinaryPrimitives.ReadUInt32LittleEndian(eot[44..]),
            UnicodeRange4 = BinaryPrimitives.ReadUInt32LittleEndian(eot[48..]),
            CodePageRange1 = BinaryPrimitives.ReadUInt32LittleEndian(eot[52..]),
            CodePageRange2 = BinaryPrimitives.ReadUInt32LittleEndian(eot[56..]),
            CheckSumAdjustment = BinaryPrimitives.ReadUInt32LittleEndian(eot[60..]),
            FamilyName = familyName,
            StyleName = styleName,
            VersionName = versionName,
            FullName = fullName,
            RootString = rootString,
            RootStringCheckSum = rootStringCheckSum,
            EudcCodePage = eudcCodePage,
            EudcFlags = eudcFlags,
            EudcFontData = eudcFont,
            FontData = fontData,
        };
    }

    // The hand-off to the MicroType Express decoder (FR-LYT-355, T12.06.05): the font data after the XOR was undone, the sfnt it
    // decodes to. Until the decoder exists the data is rejected here, and this is the only place to change.
    private static byte[] ExpandMicroTypeExpress(byte[] compressed, string? name, DiagnosticsReporter reporter)
    {
        FontFaults.ThrowUnsupported(
            reporter,
            name,
            null,
            "The font data (" + compressed.Length.ToString(CultureInfo.InvariantCulture) + " bytes) is compressed with MicroType Express, which is not decoded yet; it is skipped.");
        return compressed;
    }

    private static void RequireSfnt(byte[] fontData, string? name, long offset, DiagnosticsReporter reporter)
    {
        if (fontData.Length >= 12)
        {
            uint signature = BinaryPrimitives.ReadUInt32BigEndian(fontData);
            if (signature is 0x00010000 or 0x4F54544F or 0x74727565 or SfntTag.TrueTypeCollection)
            {
                return;
            }
        }

        FontFaults.ThrowUnusable(reporter, name, offset, "The font data of the EOT file is not an sfnt font.");
    }

    private static void UndoXor(byte[] data)
    {
        for (int i = 0; i < data.Length; i++)
        {
            data[i] ^= XorKey;
        }
    }

    private static uint ComputeRootStringCheckSum(ReadOnlySpan<byte> root)
    {
        uint sum = 0;
        foreach (byte value in root)
        {
            sum += value;
        }

        return sum ^ RootStringKey;
    }

    private static string DecodeUtf16(ReadOnlySpan<byte> bytes)
    {
        return Encoding.Unicode.GetString(bytes[..(bytes.Length & ~1)]).TrimEnd('\0');
    }

    private static HeadTable ThrowNoHead(DiagnosticsReporter reporter)
    {
        FontFaults.ThrowUnusable(reporter, null, null, "The font has no usable head table.");
        return null!;
    }

    // The bytes of a name, UTF-16LE, cut to what the 16-bit size field takes: only a Macintosh Roman name (one byte per character) can be longer.
    private static byte[] EncodeName(NameTable? names, int nameId)
    {
        if (names is null || !names.TryGetName(nameId, out string? value))
        {
            return [];
        }

        int length = Math.Min(value.Length, MaxNameBytes / 2);
        return Encoding.Unicode.GetBytes(value[..length]);
    }

    private static int WriteName(Span<byte> output, int position, byte[] name, bool padding)
    {
        if (padding)
        {
            position += 2;
        }

        BinaryPrimitives.WriteUInt16LittleEndian(output[position..], (ushort)name.Length);
        position += 2;
        name.CopyTo(output[position..]);
        return position + name.Length;
    }

    /// <summary>Reads the little-endian fields of the header and reports PS1201 when one runs past the end of the header.</summary>
    private ref struct HeaderReader
    {
        private readonly ReadOnlySpan<byte> _data;
        private readonly string? _name;
        private readonly DiagnosticsReporter _reporter;

        public HeaderReader(ReadOnlySpan<byte> data, string? name, DiagnosticsReporter reporter)
        {
            _data = data;
            _name = name;
            _reporter = reporter;
            Position = 0;
        }

        public int Position { get; set; }

        public void Skip(int count)
        {
            Require(count);
            Position += count;
        }

        public uint ReadUInt32()
        {
            Require(4);
            uint value = BinaryPrimitives.ReadUInt32LittleEndian(_data[Position..]);
            Position += 4;
            return value;
        }

        public ReadOnlySpan<byte> ReadBytes(uint count)
        {
            if (count > (uint)(_data.Length - Position))
            {
                Truncated();
            }

            ReadOnlySpan<byte> bytes = _data.Slice(Position, (int)count);
            Position += (int)count;
            return bytes;
        }

        // A 16-bit size in bytes and that many bytes.
        public ReadOnlySpan<byte> ReadSized()
        {
            Require(2);
            int size = BinaryPrimitives.ReadUInt16LittleEndian(_data[Position..]);
            Position += 2;
            return ReadBytes((uint)size);
        }

        public string ReadName(bool padding)
        {
            if (padding)
            {
                Skip(2);
            }

            return DecodeUtf16(ReadSized());
        }

        private void Require(int count)
        {
            if (count > _data.Length - Position)
            {
                Truncated();
            }
        }

        private void Truncated()
        {
            FontFaults.ThrowUnusable(_reporter, _name, Position, "A field of the EOT header runs past the end of the header.");
        }
    }
}
