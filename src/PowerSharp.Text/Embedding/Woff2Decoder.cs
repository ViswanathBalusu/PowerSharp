// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO.Compression;
using System.Numerics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Text.Fonts.OpenType;

namespace PowerSharp.Text.Embedding;

/// <summary>
/// Decodes WOFF 2.0 font data to a standard sfnt font or collection (W3C WOFF File Format 2.0; chapter 12 section 6.18.1,
/// FR-LYT-352): the header, the table directory with its known-tag flags and <c>UIntBase128</c> lengths, the collection directory, the
/// single Brotli stream (RFC 7932, decoded with <see cref="BrotliDecoder"/>), the transformed <c>glyf</c> and <c>loca</c> tables
/// (<see cref="Woff2GlyfTransform"/>) and the transformed <c>hmtx</c> table.
/// </summary>
/// <remarks>
/// <para>
/// Every size is checked before anything is allocated. The tables must decompress to at most <c>Font.MaxDecompressedSize</c>
/// (<see cref="MaxDecompressedSize"/> and at most <see cref="MaxCompressionRatio"/> times the compressed stream), and the rebuilt font
/// must be no larger than <see cref="MaxDecompressedSize"/> and <see cref="MaxCompressionRatio"/> times the WOFF 2.0 data (FR-LYT-430).
/// The Brotli stream must produce exactly the bytes that the table directory declares.
/// </para>
/// <para>
/// Any fault makes the whole font unusable: PS1201 is reported once and <see cref="CorruptDocumentException"/> is thrown (data that
/// is not WOFF 2.0 at all gives <see cref="UnsupportedFormatException"/>). The extended metadata and private data blocks are checked to
/// lie inside the data and are otherwise ignored. Null-transformed tables are copied as they are; a single font is written by
/// <see cref="FontProgramBuilder.Build"/> (tables in tag order, fresh checksums and <c>checkSumAdjustment</c>), a collection as a
/// <c>ttcf</c> file whose faces share the tables they share in the WOFF 2.0 data. The output depends only on the input (C8).
/// </para>
/// </remarks>
internal static class Woff2Decoder
{
    /// <summary>The signature <c>wOF2</c>.</summary>
    public const uint Signature = 0x774F4632;

    /// <summary>The upper bound of <c>Font.MaxDecompressedSize</c>: 256 MiB (chapter 12 section 8.2).</summary>
    public const long MaxDecompressedSize = TextLimits.MaxDecompressedSize;

    /// <summary>The largest ratio of decompressed to compressed size that <c>Font.MaxDecompressedSize</c> allows: 100.</summary>
    public const int MaxCompressionRatio = TextLimits.MaxDecompressionRatio;

    /// <summary>The length of the WOFF 2.0 header in bytes.</summary>
    public const int HeaderLength = 48;

    private const uint TrueTypeCollectionFlavor = SfntTag.TrueTypeCollection;
    private const int ArbitraryTagIndex = 63;
    private const int NullGlyfTransform = 3;
    private const int HmtxTransform = 1;

    // The known tags of the table directory flags, indices 0 to 62 (WOFF 2.0, "Known Table Tags").
    private static readonly uint[] s_knownTags =
    [
        Tag("cmap"), Tag("head"), Tag("hhea"), Tag("hmtx"), Tag("maxp"), Tag("name"), Tag("OS/2"), Tag("post"),
        Tag("cvt "), Tag("fpgm"), Tag("glyf"), Tag("loca"), Tag("prep"), Tag("CFF "), Tag("VORG"), Tag("EBDT"),
        Tag("EBLC"), Tag("gasp"), Tag("hdmx"), Tag("kern"), Tag("LTSH"), Tag("PCLT"), Tag("VDMX"), Tag("vhea"),
        Tag("vmtx"), Tag("BASE"), Tag("GDEF"), Tag("GPOS"), Tag("GSUB"), Tag("EBSC"), Tag("JSTF"), Tag("MATH"),
        Tag("CBDT"), Tag("CBLC"), Tag("COLR"), Tag("CPAL"), Tag("SVG "), Tag("sbix"), Tag("acnt"), Tag("avar"),
        Tag("bdat"), Tag("bloc"), Tag("bsln"), Tag("cvar"), Tag("fdsc"), Tag("feat"), Tag("fmtx"), Tag("fvar"),
        Tag("gvar"), Tag("hsty"), Tag("just"), Tag("lcar"), Tag("mort"), Tag("morx"), Tag("opbd"), Tag("prop"),
        Tag("trak"), Tag("Zapf"), Tag("Silf"), Tag("Glat"), Tag("Gloc"), Tag("Feat"), Tag("Sill"),
    ];

    /// <summary>Gets the known tags of the table directory, in index order (63 tags).</summary>
    public static ReadOnlySpan<uint> KnownTags => s_knownTags;

    /// <summary>Tells whether data starts with the WOFF 2.0 signature.</summary>
    /// <param name="start">The first bytes of the data.</param>
    /// <returns><see langword="true"/> when the first four bytes are <c>wOF2</c>.</returns>
    public static bool IsWoff2(ReadOnlySpan<byte> start)
    {
        return start.Length >= 4 && BinaryPrimitives.ReadUInt32BigEndian(start) == Signature;
    }

    /// <summary>
    /// Decodes a font file when it is WOFF 2.0 (the container dispatch of <c>FontFace.Load</c>, FR-LYT-029); any other file is
    /// returned unchanged.
    /// </summary>
    /// <param name="source">The font file.</param>
    /// <param name="reporter">The reporter that receives PS1201 when the WOFF 2.0 data cannot be decoded.</param>
    /// <returns>The source itself, or a source over the decoded sfnt font or collection with the same name.</returns>
    /// <exception cref="CorruptDocumentException">The WOFF 2.0 data is malformed or exceeds a limit (PS1201, reported first).</exception>
    public static TableSource DecodeIfWoff2(TableSource source, DiagnosticsReporter reporter)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(reporter);
        if (!source.TryRead(0, Math.Min(source.Length, 4), out ReadOnlyMemory<byte> start) || !IsWoff2(start.Span)
            || !source.TryRead(0, source.Length, out ReadOnlyMemory<byte> data))
        {
            return source;
        }

        byte[] sfnt = Decode(data.Span, reporter, source.Name);
        return TableSource.FromMemory(sfnt, reporter, source.Name);
    }

    /// <summary>Decodes WOFF 2.0 data to an sfnt font, or to a <c>ttcf</c> collection when its flavor is <c>ttcf</c>.</summary>
    /// <param name="data">The WOFF 2.0 data.</param>
    /// <param name="reporter">The reporter that receives PS1201 when the data cannot be decoded.</param>
    /// <param name="name">The name of the file for diagnostics, or <see langword="null"/>.</param>
    /// <returns>The bytes of the sfnt font or collection.</returns>
    /// <exception cref="UnsupportedFormatException">The data does not start with the WOFF 2.0 signature (PS1201, reported first).</exception>
    /// <exception cref="CorruptDocumentException">The data is malformed or exceeds a limit (PS1201, reported first).</exception>
    public static byte[] Decode(ReadOnlySpan<byte> data, DiagnosticsReporter reporter, string? name)
    {
        ArgumentNullException.ThrowIfNull(reporter);
        var failure = new Failure(reporter, name);
        if (!IsWoff2(data))
        {
            FontFaults.ThrowUnsupported(reporter, name, 0, "The data is not a WOFF 2.0 font: it does not start with 'wOF2'.");
        }

        Header header = ReadHeader(data, failure);
        var reader = new FontDataReader(data);
        reader.Seek(HeaderLength);
        TableEntry[] tables = ReadTableDirectory(ref reader, header.TableCount, failure, out long storedTotal);
        uint collectionVersion = 0;
        FontEntry[] fonts = header.Flavor == TrueTypeCollectionFlavor
            ? ReadCollectionDirectory(ref reader, tables.Length, failure, out collectionVersion)
            : [new FontEntry(header.Flavor, Identity(tables.Length))];

        long compressedOffset = reader.Position;
        CheckBlocks(data.Length, header, compressedOffset, failure);

        long decompressedLimit = TextLimits.MaxDecompressedBytes(header.TotalCompressedSize);
        if (storedTotal > decompressedLimit)
        {
            failure.Throw(compressedOffset, string.Create(
                CultureInfo.InvariantCulture,
                $"The WOFF 2.0 tables decompress to {storedTotal} bytes, more than Font.MaxDecompressedSize ({decompressedLimit} bytes: at most 256 MiB and 100 times the compressed size)."));
        }

        byte[] decompressed = new byte[storedTotal];
        if (!TryDecompress(data.Slice((int)compressedOffset, (int)header.TotalCompressedSize), decompressed))
        {
            failure.Throw(compressedOffset, string.Create(
                CultureInfo.InvariantCulture,
                $"The WOFF 2.0 Brotli stream is damaged or does not decompress to exactly the {storedTotal} bytes the table directory declares."));
        }

        long outputLimit = TextLimits.MaxDecompressedBytes(data.Length);
        ReadOnlyMemory<byte>[] output = Reconstruct(decompressed, tables, fonts, outputLimit, failure);
        return header.Flavor == TrueTypeCollectionFlavor
            ? BuildCollection(collectionVersion, fonts, tables, output, outputLimit, failure)
            : BuildFont(header.Flavor, fonts[0], tables, output, outputLimit, failure);
    }

    /// <summary>Reads a <c>UIntBase128</c> (WOFF 2.0 section 4.1): one to five bytes, seven bits each, most significant first.</summary>
    /// <param name="reader">The reader.</param>
    /// <param name="value">The value.</param>
    /// <returns><see langword="false"/> when the data ends, the first byte is <c>0x80</c> (a leading zero), the value needs more than 32 bits or more than five bytes.</returns>
    public static bool TryReadUIntBase128(ref FontDataReader reader, out uint value)
    {
        uint accumulator = 0;
        for (int i = 0; i < 5; i++)
        {
            if (!reader.CanRead(1))
            {
                break;
            }

            byte part = reader.ReadByte();
            if ((i == 0 && part == 0x80) || (accumulator & 0xFE000000) != 0)
            {
                break;
            }

            accumulator = (accumulator << 7) | (uint)(part & 0x7F);
            if ((part & 0x80) == 0)
            {
                value = accumulator;
                return true;
            }
        }

        value = 0;
        return false;
    }

    /// <summary>
    /// Reads a <c>255UInt16</c> (WOFF 2.0 section 4.1): a byte below 253 is the value; 253 is followed by a <c>uint16</c>; 255 adds 253
    /// and 254 adds 506 to the next byte. The reader is faulted when the data ends.
    /// </summary>
    /// <param name="reader">The reader.</param>
    /// <returns>The value from 0 to 65535, or 0 when the reader is faulted.</returns>
    public static int Read255UInt16(ref FontDataReader reader)
    {
        byte code = reader.ReadByte();
        return code switch
        {
            253 => reader.ReadUInt16(),
            254 => 506 + reader.ReadByte(),
            255 => 253 + reader.ReadByte(),
            _ => code,
        };
    }

    private static uint Tag(string text)
    {
        return SfntTag.Make(text);
    }

    private static int[] Identity(int count)
    {
        int[] indices = new int[count];
        for (int i = 0; i < count; i++)
        {
            indices[i] = i;
        }

        return indices;
    }

    private static Header ReadHeader(ReadOnlySpan<byte> data, Failure failure)
    {
        var reader = new FontDataReader(data);
        if (!reader.CanRead(HeaderLength))
        {
            failure.Throw(0, "The WOFF 2.0 header is truncated.");
        }

        reader.Skip(4);
        uint flavor = reader.ReadUInt32();
        uint length = reader.ReadUInt32();
        int tableCount = reader.ReadUInt16();
        int reserved = reader.ReadUInt16();
        reader.Skip(4); // totalSfntSize: a hint only; the rebuilt size follows from the tables.
        uint totalCompressedSize = reader.ReadUInt32();
        reader.Skip(4); // majorVersion and minorVersion: the version of the font, not of the format.
        uint metaOffset = reader.ReadUInt32();
        uint metaLength = reader.ReadUInt32();
        reader.Skip(4); // metaOrigLength: the metadata is not decompressed.
        uint privateOffset = reader.ReadUInt32();
        uint privateLength = reader.ReadUInt32();

        if (length != data.Length)
        {
            failure.Throw(8, string.Create(CultureInfo.InvariantCulture, $"The WOFF 2.0 header gives the length {length}, but the data has {data.Length} bytes."));
        }

        if (tableCount == 0)
        {
            failure.Throw(12, "The WOFF 2.0 font has no tables.");
        }

        if (reserved != 0)
        {
            failure.Throw(14, "The reserved field of the WOFF 2.0 header is not zero.");
        }

        return new Header(flavor, tableCount, totalCompressedSize, metaOffset, metaLength, privateOffset, privateLength);
    }

    private static TableEntry[] ReadTableDirectory(ref FontDataReader reader, int tableCount, Failure failure, out long storedTotal)
    {
        // Every entry takes at least two bytes (the flags and a one-byte length), which bounds the array by the data.
        if (!reader.CheckCount(tableCount, 2))
        {
            failure.Throw(HeaderLength, "The WOFF 2.0 table directory is truncated.");
        }

        var tables = new TableEntry[tableCount];
        storedTotal = 0;
        for (int i = 0; i < tableCount; i++)
        {
            long position = reader.Position;
            byte flags = reader.ReadByte();
            int tagIndex = flags & 0x3F;
            int transformVersion = flags >> 6;
            uint tag = tagIndex == ArbitraryTagIndex ? reader.ReadUInt32() : s_knownTags[tagIndex];
            bool lengthRead = TryReadUIntBase128(ref reader, out uint originalLength);
            if (reader.IsFaulted || !lengthRead)
            {
                failure.Throw(position, "A WOFF 2.0 table directory entry is truncated or has a malformed UIntBase128 length.");
            }

            bool isGlyfOrLoca = tag is SfntTag.Glyf or SfntTag.Loca;
            bool transformed = isGlyfOrLoca ? transformVersion != NullGlyfTransform : transformVersion != 0;
            if (transformed && (isGlyfOrLoca ? transformVersion != 0 : !(tag == SfntTag.Hmtx && transformVersion == HmtxTransform)))
            {
                failure.Throw(position, string.Create(
                    CultureInfo.InvariantCulture,
                    $"The WOFF 2.0 table '{SfntTag.ToText(tag)}' has the transform version {transformVersion}, which is not defined."));
            }

            uint storedLength = originalLength;
            if (transformed && !TryReadUIntBase128(ref reader, out storedLength))
            {
                failure.Throw(position, "A WOFF 2.0 table directory entry has a truncated or malformed transformLength.");
            }

            if (transformed && tag == SfntTag.Loca && storedLength != 0)
            {
                failure.Throw(position, "The transformed WOFF 2.0 'loca' table has a transformLength other than 0.");
            }

            tables[i] = new TableEntry(tag, originalLength, storedLength, transformed, storedTotal);
            storedTotal += storedLength;
        }

        return tables;
    }

    private static FontEntry[] ReadCollectionDirectory(ref FontDataReader reader, int tableCount, Failure failure, out uint version)
    {
        long start = reader.Position;
        version = reader.ReadUInt32();
        if (reader.IsFaulted || version is not (0x00010000 or 0x00020000))
        {
            failure.Throw(start, "The WOFF 2.0 collection directory is truncated or has a version other than 1.0 and 2.0.");
        }

        int fontCount = Read255UInt16(ref reader);

        // Every font entry takes at least six bytes (numTables, flavor and one index), which bounds the array by the data.
        if (reader.IsFaulted || fontCount == 0 || fontCount > FontCollectionHeader.MaxFaces || !reader.CheckCount(fontCount, 6))
        {
            failure.Throw(start, string.Create(
                CultureInfo.InvariantCulture,
                $"The WOFF 2.0 collection directory is truncated or lists no fonts or more than {FontCollectionHeader.MaxFaces}."));
        }

        var fonts = new FontEntry[fontCount];
        for (int f = 0; f < fontCount; f++)
        {
            long position = reader.Position;
            int count = Read255UInt16(ref reader);
            uint flavor = reader.ReadUInt32();
            if (reader.IsFaulted || count == 0 || !reader.CheckCount(count, 1))
            {
                failure.Throw(position, "A font entry of the WOFF 2.0 collection directory is truncated or lists no tables.");
            }

            int[] indices = new int[count];
            for (int t = 0; t < count; t++)
            {
                indices[t] = Read255UInt16(ref reader);
                if (reader.IsFaulted || indices[t] >= tableCount)
                {
                    failure.Throw(position, "A font entry of the WOFF 2.0 collection directory is truncated or refers to a table that does not exist.");
                }
            }

            fonts[f] = new FontEntry(flavor, indices);
        }

        return fonts;
    }

    private static void CheckBlocks(long dataLength, Header header, long compressedOffset, Failure failure)
    {
        long compressedEnd = compressedOffset + header.TotalCompressedSize;
        if (header.TotalCompressedSize == 0 || compressedEnd > dataLength)
        {
            failure.Throw(compressedOffset, "The WOFF 2.0 compressed data is empty or extends past the end of the data.");
        }

        long blocksStart = compressedEnd;
        if (header.MetaOffset != 0 || header.MetaLength != 0)
        {
            if (header.MetaOffset < blocksStart || header.MetaLength == 0 || !FontDataReader.IsRangeValid(dataLength, header.MetaOffset, header.MetaLength))
            {
                failure.Throw(24, "The WOFF 2.0 metadata block overlaps the font data or lies outside the data.");
            }

            blocksStart = (long)header.MetaOffset + header.MetaLength;
        }

        if ((header.PrivateOffset != 0 || header.PrivateLength != 0)
            && (header.PrivateOffset < blocksStart || header.PrivateLength == 0 || !FontDataReader.IsRangeValid(dataLength, header.PrivateOffset, header.PrivateLength)))
        {
            failure.Throw(40, "The WOFF 2.0 private data block overlaps the font data or the metadata, or lies outside the data.");
        }
    }

    private static bool TryDecompress(ReadOnlySpan<byte> compressed, Span<byte> output)
    {
        BrotliDecoder decoder = default;
        try
        {
            OperationStatus status = decoder.Decompress(compressed, output, out int consumed, out int written);
            if (status == OperationStatus.Done)
            {
                return written == output.Length;
            }

            if (status != OperationStatus.DestinationTooSmall || written != output.Length)
            {
                return false;
            }

            // The output is full but the stream has not ended: only its empty last meta-block may remain; any byte more means the stream
            // is larger than the table directory says.
            Span<byte> extra = stackalloc byte[1];
            status = decoder.Decompress(compressed.Slice(consumed), extra, out _, out int more);
            return status == OperationStatus.Done && more == 0;
        }
        finally
        {
            decoder.Dispose();
        }
    }

    private static ReadOnlyMemory<byte>[] Reconstruct(byte[] decompressed, TableEntry[] tables, FontEntry[] fonts, long outputLimit, Failure failure)
    {
        var output = new ReadOnlyMemory<byte>[tables.Length];
        var glyfResults = new Woff2GlyfTransform.Result?[tables.Length];
        int[] locaOwner = new int[tables.Length];
        long[] hmtxKey = new long[tables.Length];
        locaOwner.AsSpan().Fill(-1);
        hmtxKey.AsSpan().Fill(-1);

        for (int i = 0; i < tables.Length; i++)
        {
            if (!tables[i].Transformed)
            {
                output[i] = decompressed.AsMemory((int)tables[i].Start, (int)tables[i].StoredLength);
            }
        }

        foreach (FontEntry font in fonts)
        {
            CheckDuplicateTags(font, tables, failure);
            int glyf = Find(font, tables, SfntTag.Glyf);
            int loca = Find(font, tables, SfntTag.Loca);
            int hmtx = Find(font, tables, SfntTag.Hmtx);
            bool glyfTransformed = glyf >= 0 && tables[glyf].Transformed;
            bool locaTransformed = loca >= 0 && tables[loca].Transformed;
            if (glyfTransformed != locaTransformed)
            {
                failure.Throw(null, "A WOFF 2.0 font transforms only one of 'glyf' and 'loca'; both or neither must be transformed.");
            }

            if (glyfTransformed)
            {
                if (locaOwner[loca] >= 0 && locaOwner[loca] != glyf)
                {
                    failure.Throw(null, "A transformed WOFF 2.0 'loca' table is paired with two different 'glyf' tables.");
                }

                locaOwner[loca] = glyf;
                if (glyfResults[glyf] is null)
                {
                    TableEntry entry = tables[glyf];
                    if (!Woff2GlyfTransform.TryReconstruct(decompressed.AsSpan((int)entry.Start, (int)entry.StoredLength), outputLimit, out Woff2GlyfTransform.Result? result, out string? error))
                    {
                        failure.Throw(null, "The transformed WOFF 2.0 'glyf' table is malformed: " + error);
                    }

                    glyfResults[glyf] = result;
                    output[glyf] = result.Glyf;
                }

                output[loca] = glyfResults[glyf]!.Loca;
                CheckIndexFormat(font, tables, output, glyfResults[glyf]!, failure);
            }

            if (hmtx >= 0 && tables[hmtx].Transformed)
            {
                int hhea = Find(font, tables, SfntTag.Hhea);
                if (!glyfTransformed || hhea < 0)
                {
                    failure.Throw(null, "A WOFF 2.0 font transforms 'hmtx' without a transformed 'glyf' table or without 'hhea'.");
                }

                long key = ((long)glyf << 32) | (uint)hhea;
                if (hmtxKey[hmtx] >= 0)
                {
                    if (hmtxKey[hmtx] != key)
                    {
                        failure.Throw(null, "A transformed WOFF 2.0 'hmtx' table is shared by fonts with different 'glyf' or 'hhea' tables.");
                    }

                    continue;
                }

                ReadOnlySpan<byte> hheaData = output[hhea].Span;
                if (hheaData.Length < 36)
                {
                    failure.Throw(null, "The 'hhea' table of a WOFF 2.0 font with a transformed 'hmtx' is shorter than 36 bytes.");
                }

                int metricCount = BinaryPrimitives.ReadUInt16BigEndian(hheaData.Slice(34));
                TableEntry entry = tables[hmtx];
                if (!TryReconstructHmtx(decompressed.AsSpan((int)entry.Start, (int)entry.StoredLength), metricCount, glyfResults[glyf]!.XMins, out byte[]? rebuilt, out string? error))
                {
                    failure.Throw(null, "The transformed WOFF 2.0 'hmtx' table is malformed: " + error);
                }

                hmtxKey[hmtx] = key;
                output[hmtx] = rebuilt;
            }
        }

        return output;
    }

    private static void CheckDuplicateTags(FontEntry font, TableEntry[] tables, Failure failure)
    {
        int[] indices = font.TableIndices;
        for (int i = 1; i < indices.Length; i++)
        {
            for (int j = 0; j < i; j++)
            {
                if (tables[indices[i]].Tag == tables[indices[j]].Tag)
                {
                    failure.Throw(null, "A WOFF 2.0 font lists the table '" + SfntTag.ToText(tables[indices[i]].Tag) + "' twice.");
                }
            }
        }
    }

    private static int Find(FontEntry font, TableEntry[] tables, uint tag)
    {
        foreach (int index in font.TableIndices)
        {
            if (tables[index].Tag == tag)
            {
                return index;
            }
        }

        return -1;
    }

    private static void CheckIndexFormat(FontEntry font, TableEntry[] tables, ReadOnlyMemory<byte>[] output, Woff2GlyfTransform.Result glyf, Failure failure)
    {
        // The loca format of the transformed glyf table must be the one head declares, or the rebuilt loca would be misread.
        int head = Find(font, tables, SfntTag.Head);
        if (head >= 0 && output[head].Length >= 54 && BinaryPrimitives.ReadInt16BigEndian(output[head].Span.Slice(50)) != glyf.IndexFormat)
        {
            failure.Throw(null, "The indexFormat of the transformed WOFF 2.0 'glyf' table differs from indexToLocFormat of 'head'.");
        }
    }

    private static bool TryReconstructHmtx(ReadOnlySpan<byte> data, int metricCount, short[] xMins, [NotNullWhen(true)] out byte[]? hmtx, [NotNullWhen(false)] out string? error)
    {
        hmtx = null;
        int glyphCount = xMins.Length;
        var reader = new FontDataReader(data);
        byte flags = reader.ReadByte();
        bool hasProportionalSideBearings = (flags & 1) == 0;
        bool hasMonospacedSideBearings = (flags & 2) == 0;
        if (reader.IsFaulted || (flags & 0xFC) != 0 || (hasProportionalSideBearings && hasMonospacedSideBearings))
        {
            error = "the flags are missing, set reserved bits or keep both side bearing arrays.";
            return false;
        }

        if (metricCount < 1 || metricCount > glyphCount)
        {
            error = "numberOfHMetrics of 'hhea' is 0 or larger than the glyph count.";
            return false;
        }

        int monospacedCount = glyphCount - metricCount;
        long needed = (2L * metricCount) + (hasProportionalSideBearings ? 2L * metricCount : 0) + (hasMonospacedSideBearings ? 2L * monospacedCount : 0);
        if (!reader.CanRead(needed))
        {
            error = "the table is truncated.";
            return false;
        }

        byte[] output = new byte[(4 * metricCount) + (2 * monospacedCount)];
        Span<byte> span = output;
        for (int i = 0; i < metricCount; i++)
        {
            BinaryPrimitives.WriteUInt16BigEndian(span.Slice(4 * i), reader.ReadUInt16());
        }

        for (int i = 0; i < metricCount; i++)
        {
            BinaryPrimitives.WriteInt16BigEndian(span.Slice((4 * i) + 2), hasProportionalSideBearings ? reader.ReadInt16() : xMins[i]);
        }

        for (int i = 0; i < monospacedCount; i++)
        {
            BinaryPrimitives.WriteInt16BigEndian(span.Slice((4 * metricCount) + (2 * i)), hasMonospacedSideBearings ? reader.ReadInt16() : xMins[metricCount + i]);
        }

        hmtx = output;
        error = null;
        return true;
    }

    private static byte[] BuildFont(uint flavor, FontEntry font, TableEntry[] tables, ReadOnlyMemory<byte>[] output, long outputLimit, Failure failure)
    {
        int count = font.TableIndices.Length;
        if (count > SfntDirectory.MaxTables)
        {
            failure.Throw(12, "The WOFF 2.0 font has more tables than Font.MaxTables (512).");
        }

        long length = SfntDirectory.OffsetTableLength + ((long)count * SfntDirectory.TableRecordLength);
        var list = new KeyValuePair<uint, ReadOnlyMemory<byte>>[count];
        for (int i = 0; i < count; i++)
        {
            int index = font.TableIndices[i];
            list[i] = new(tables[index].Tag, output[index]);
            length += (output[index].Length + 3L) & ~3L;
        }

        RequireOutputSize(length, outputLimit, failure);
        return FontProgramBuilder.Build(flavor, list);
    }

    private static byte[] BuildCollection(uint version, FontEntry[] fonts, TableEntry[] tables, ReadOnlyMemory<byte>[] output, long outputLimit, Failure failure)
    {
        bool hasDsigFields = version == 0x00020000;
        long headerLength = 12 + (4L * fonts.Length) + (hasDsigFields ? 12 : 0);
        long length = headerLength;
        foreach (FontEntry font in fonts)
        {
            if (font.TableIndices.Length > SfntDirectory.MaxTables)
            {
                failure.Throw(null, "A font of the WOFF 2.0 collection has more tables than Font.MaxTables (512).");
            }

            length += SfntDirectory.OffsetTableLength + ((long)font.TableIndices.Length * SfntDirectory.TableRecordLength);
        }

        // Each table that some font lists is written once, in the order of the table directory.
        bool[] used = new bool[tables.Length];
        foreach (FontEntry font in fonts)
        {
            foreach (int index in font.TableIndices)
            {
                used[index] = true;
            }
        }

        long[] offsets = new long[tables.Length];
        for (int i = 0; i < tables.Length; i++)
        {
            if (used[i])
            {
                offsets[i] = length;
                length += (output[i].Length + 3L) & ~3L;
            }
        }

        RequireOutputSize(length, outputLimit, failure);
        byte[] result = new byte[length];
        Span<byte> span = result;
        BinaryPrimitives.WriteUInt32BigEndian(span, SfntTag.TrueTypeCollection);
        BinaryPrimitives.WriteUInt32BigEndian(span.Slice(4), version);
        BinaryPrimitives.WriteUInt32BigEndian(span.Slice(8), (uint)fonts.Length);
        uint[] checksums = new uint[tables.Length];
        for (int i = 0; i < tables.Length; i++)
        {
            if (used[i])
            {
                output[i].Span.CopyTo(span.Slice((int)offsets[i]));
                checksums[i] = SfntDirectory.ComputeChecksum(output[i].Span);
            }
        }

        int position = (int)headerLength;
        for (int f = 0; f < fonts.Length; f++)
        {
            BinaryPrimitives.WriteUInt32BigEndian(span.Slice(12 + (4 * f)), (uint)position);
            int[] indices = (int[])fonts[f].TableIndices.Clone();
            Array.Sort(indices, (left, right) => tables[left].Tag.CompareTo(tables[right].Tag));
            int count = indices.Length;
            int entrySelector = BitOperations.Log2((uint)count);
            int searchRange = (1 << entrySelector) * SfntDirectory.TableRecordLength;
            BinaryPrimitives.WriteUInt32BigEndian(span.Slice(position), fonts[f].Flavor);
            BinaryPrimitives.WriteUInt16BigEndian(span.Slice(position + 4), (ushort)count);
            BinaryPrimitives.WriteUInt16BigEndian(span.Slice(position + 6), (ushort)searchRange);
            BinaryPrimitives.WriteUInt16BigEndian(span.Slice(position + 8), (ushort)entrySelector);
            BinaryPrimitives.WriteUInt16BigEndian(span.Slice(position + 10), (ushort)((count * SfntDirectory.TableRecordLength) - searchRange));
            position += SfntDirectory.OffsetTableLength;
            foreach (int index in indices)
            {
                Span<byte> record = span.Slice(position, SfntDirectory.TableRecordLength);
                BinaryPrimitives.WriteUInt32BigEndian(record, tables[index].Tag);
                BinaryPrimitives.WriteUInt32BigEndian(record.Slice(4), tables[index].Tag == SfntTag.Head && output[index].Length >= 12
                    ? unchecked(checksums[index] - BinaryPrimitives.ReadUInt32BigEndian(output[index].Span.Slice(8)))
                    : checksums[index]);
                BinaryPrimitives.WriteUInt32BigEndian(record.Slice(8), (uint)offsets[index]);
                BinaryPrimitives.WriteUInt32BigEndian(record.Slice(12), (uint)output[index].Length);
                position += SfntDirectory.TableRecordLength;
            }
        }

        return result;
    }

    private static void RequireOutputSize(long length, long outputLimit, Failure failure)
    {
        if (length > outputLimit)
        {
            failure.Throw(null, string.Create(
                CultureInfo.InvariantCulture,
                $"The font rebuilt from the WOFF 2.0 data would have {length} bytes, more than Font.MaxDecompressedSize ({outputLimit} bytes: at most 256 MiB and 100 times the WOFF 2.0 data)."));
        }
    }

    /// <summary>The fields of the WOFF 2.0 header that decoding uses.</summary>
    private readonly record struct Header(uint Flavor, int TableCount, uint TotalCompressedSize, uint MetaOffset, uint MetaLength, uint PrivateOffset, uint PrivateLength);

    /// <summary>One entry of the table directory, with the offset of its bytes in the decompressed stream.</summary>
    private readonly record struct TableEntry(uint Tag, uint OriginalLength, uint StoredLength, bool Transformed, long Start);

    /// <summary>One font: of the collection directory, or the single font that lists every table.</summary>
    private readonly record struct FontEntry(uint Flavor, int[] TableIndices);

    /// <summary>Reports PS1201 for the file being decoded and throws.</summary>
    private sealed class Failure(DiagnosticsReporter reporter, string? name)
    {
        [DoesNotReturn]
        public void Throw(long? offset, string reason)
        {
            FontFaults.ThrowUnusable(reporter, name, offset, reason);
        }
    }
}
