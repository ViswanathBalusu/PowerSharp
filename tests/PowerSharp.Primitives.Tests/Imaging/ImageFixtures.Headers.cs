// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Text;

namespace PowerSharp.Primitives.Tests;

/// <summary>Header builders for the sniffer tests: every field a reader looks at can be set, and nothing is a binary file.</summary>
internal static partial class ImageFixtures
{
    internal static byte[] Concat(params byte[][] parts)
    {
        int length = 0;
        foreach (byte[] part in parts)
        {
            length += part.Length;
        }

        byte[] result = new byte[length];
        int offset = 0;
        foreach (byte[] part in parts)
        {
            part.CopyTo(result, offset);
            offset += part.Length;
        }

        return result;
    }

    internal static byte[] Ascii(string text)
    {
        return Encoding.ASCII.GetBytes(text);
    }

    internal static byte[] U16(bool bigEndian, ushort value)
    {
        byte[] bytes = new byte[2];
        if (bigEndian)
        {
            BinaryPrimitives.WriteUInt16BigEndian(bytes, value);
        }
        else
        {
            BinaryPrimitives.WriteUInt16LittleEndian(bytes, value);
        }

        return bytes;
    }

    internal static byte[] U32(bool bigEndian, uint value)
    {
        byte[] bytes = new byte[4];
        if (bigEndian)
        {
            BinaryPrimitives.WriteUInt32BigEndian(bytes, value);
        }
        else
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
        }

        return bytes;
    }

    internal static byte[] U64(bool bigEndian, ulong value)
    {
        byte[] bytes = new byte[8];
        if (bigEndian)
        {
            BinaryPrimitives.WriteUInt64BigEndian(bytes, value);
        }
        else
        {
            BinaryPrimitives.WriteUInt64LittleEndian(bytes, value);
        }

        return bytes;
    }

    // ---- PNG ----

    internal static byte[] PngChunk(string type, params byte[] data)
    {
        return Concat(U32(true, (uint)data.Length), Ascii(type), data, new byte[4]);
    }

    /// <summary>A PNG with the given IHDR fields, the chunks, then a short IDAT and IEND.</summary>
    internal static byte[] PngImage(uint width, uint height, byte depth, byte colorType, byte interlace, params byte[][] chunks)
    {
        byte[] ihdr = Concat(U32(true, width), U32(true, height), [depth, colorType, 0, 0, interlace]);
        return Concat(
            [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A],
            PngChunk("IHDR", ihdr),
            Concat(chunks),
            PngChunk("IDAT", 1, 2, 3, 4),
            PngChunk("IEND"));
    }

    /// <summary>A PNG that stops after the chunks: no IDAT, no IEND.</summary>
    internal static byte[] PngHeaderOnly(uint width, uint height, byte depth, byte colorType, params byte[][] chunks)
    {
        byte[] ihdr = Concat(U32(true, width), U32(true, height), [depth, colorType, 0, 0, 0]);
        return Concat([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A], PngChunk("IHDR", ihdr), Concat(chunks));
    }

    internal static byte[] PngPhys(uint x, uint y, byte unit)
    {
        return PngChunk("pHYs", Concat(U32(true, x), U32(true, y), [unit]));
    }

    internal static byte[] PngActl(uint frames)
    {
        return PngChunk("acTL", Concat(U32(true, frames), U32(true, 0)));
    }

    internal static byte[] PngCicp(byte transfer)
    {
        return PngChunk("cICP", 9, transfer, 0, 1);
    }

    // ---- JPEG ----

    internal static byte[] JpegSegment(byte marker, byte[] body)
    {
        return Concat([0xFF, marker], U16(true, (ushort)(body.Length + 2)), body);
    }

    internal static byte[] JpegImage(params byte[][] segments)
    {
        return Concat([0xFF, 0xD8], Concat(segments), [0xFF, 0xD9]);
    }

    internal static byte[] JpegFrame(byte marker, byte precision, ushort width, ushort height, byte components, byte firstId = 1)
    {
        byte[] body = Concat([precision], U16(true, height), U16(true, width), [components]);
        for (int i = 0; i < components; i++)
        {
            body = Concat(body, [(byte)(firstId + i), 0x11, 0]);
        }

        return JpegSegment(marker, body);
    }

    internal static byte[] JpegFrameWithIds(byte marker, ushort width, ushort height, byte first, byte second, byte third)
    {
        byte[] body = Concat([8], U16(true, height), U16(true, width), [3, first, 0x11, 0, second, 0x11, 0, third, 0x11, 0]);
        return JpegSegment(marker, body);
    }

    internal static byte[] JpegJfif(byte units, ushort x, ushort y)
    {
        return JpegSegment(0xE0, Concat(Ascii("JFIF\0"), [1, 1, units], U16(true, x), U16(true, y), [0, 0]));
    }

    internal static byte[] JpegExif(bool bigEndian, params TiffTag[] tags)
    {
        return JpegSegment(0xE1, Concat(Ascii("Exif\0\0"), Tiff(bigEndian, bigTiff: false, 1, tags)));
    }

    internal static byte[] JpegIcc()
    {
        return JpegSegment(0xE2, Concat(Ascii("ICC_PROFILE\0"), [1, 1], new byte[32]));
    }

    internal static byte[] JpegAdobe(byte transform)
    {
        return JpegSegment(0xEE, Concat(Ascii("Adobe"), [0, 100, 0, 0, 0, 0, transform]));
    }

    internal static byte[] JpegPadding(int length)
    {
        return JpegSegment(0xFE, new byte[length]);
    }

    // ---- GIF ----

    /// <summary>A GIF with a 2-entry global colour table and the given number of frames, each one a 1 x 1 image.</summary>
    internal static byte[] GifImage(int width, int height, int frames, bool transparent = false, bool interlaced = false, bool trailer = true, bool localTable = false)
    {
        List<byte> bytes = [];
        bytes.AddRange(Ascii("GIF89a"));
        bytes.AddRange(U16(false, (ushort)width));
        bytes.AddRange(U16(false, (ushort)height));
        bytes.AddRange([0x80, 0, 0]);
        bytes.AddRange(new byte[6]);
        for (int i = 0; i < frames; i++)
        {
            if (transparent)
            {
                bytes.AddRange([0x21, 0xF9, 4, 0x01, 10, 0, 0, 0]);
            }

            bytes.Add(0x2C);
            bytes.AddRange([0, 0, 0, 0, 1, 0, 1, 0]);
            byte packed = 0;
            if (interlaced)
            {
                packed |= 0x40;
            }

            if (localTable)
            {
                packed |= 0x80;
            }

            bytes.Add(packed);
            if (localTable)
            {
                bytes.AddRange(new byte[6]);
            }

            bytes.AddRange([2, 3, 1, 2, 3, 0]);
        }

        if (trailer)
        {
            bytes.Add(0x3B);
        }

        return [.. bytes];
    }

    // ---- BMP ----

    /// <summary>A bitmap file header with the DIB header fields; the bytes after the header are zero apart from the colour masks.</summary>
    internal static byte[] BmpImage(uint headerSize, int width, int height, ushort bitCount, uint compression = 0, int pelsX = 0, int pelsY = 0, uint alphaMask = 0, ushort planes = 1)
    {
        byte[] bytes = new byte[14 + Math.Max((int)headerSize, 40) + 16];
        bytes[0] = (byte)'B';
        bytes[1] = (byte)'M';
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(14), headerSize);
        if (headerSize == 12)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(18), (ushort)width);
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(20), (ushort)height);
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(22), planes);
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(24), bitCount);
            return bytes;
        }

        if (headerSize == 16)
        {
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(18), width);
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(22), height);
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(26), planes);
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(28), bitCount);
            return bytes;
        }

        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(18), width);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(22), height);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(26), planes);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(28), bitCount);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(30), compression);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(38), pelsX);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(42), pelsY);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(54), 0x00FF0000);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(58), 0x0000FF00);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(62), 0x000000FF);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(66), alphaMask);
        return bytes;
    }

    // ---- TIFF ----

    internal readonly record struct TiffTag(ushort Tag, ushort Type, uint Count, byte[] Value);

    internal static TiffTag TagShort(bool bigEndian, ushort tag, params ushort[] values)
    {
        byte[][] parts = [.. values.Select(v => U16(bigEndian, v))];
        return new TiffTag(tag, 3, (uint)values.Length, Concat(parts));
    }

    internal static TiffTag TagLong(bool bigEndian, ushort tag, params uint[] values)
    {
        byte[][] parts = [.. values.Select(v => U32(bigEndian, v))];
        return new TiffTag(tag, 4, (uint)values.Length, Concat(parts));
    }

    internal static TiffTag TagRational(bool bigEndian, ushort tag, uint numerator, uint denominator)
    {
        return new TiffTag(tag, 5, 1, Concat(U32(bigEndian, numerator), U32(bigEndian, denominator)));
    }

    internal static TiffTag TagFloat(ushort tag, float value)
    {
        byte[] bytes = new byte[4];
        BinaryPrimitives.WriteSingleLittleEndian(bytes, value);
        return new TiffTag(tag, 11, 1, bytes);
    }

    internal static TiffTag TagBytes(ushort tag, byte[] value)
    {
        return new TiffTag(tag, 1, (uint)value.Length, value);
    }

    /// <summary>
    /// A TIFF structure: the header, <paramref name="pages"/> directories with the same tags in a chain, and the values that do not fit in the entries after them.
    /// </summary>
    internal static byte[] Tiff(bool bigEndian, bool bigTiff, int pages, params TiffTag[] tags)
    {
        int headerLength = bigTiff ? 16 : 8;
        int entrySize = bigTiff ? 20 : 12;
        int inlineSize = bigTiff ? 8 : 4;
        int countSize = bigTiff ? 8 : 2;
        int nextSize = bigTiff ? 8 : 4;
        int directorySize = countSize + (tags.Length * entrySize) + nextSize;
        long dataStart = headerLength + ((long)pages * directorySize);
        List<byte> data = [];
        List<byte> directories = [];
        for (int page = 0; page < pages; page++)
        {
            long directoryOffset = headerLength + ((long)page * directorySize);
            directories.AddRange(bigTiff ? U64(bigEndian, (ulong)tags.Length) : U16(bigEndian, (ushort)tags.Length));
            foreach (TiffTag tag in tags)
            {
                directories.AddRange(U16(bigEndian, tag.Tag));
                directories.AddRange(U16(bigEndian, tag.Type));
                directories.AddRange(bigTiff ? U64(bigEndian, tag.Count) : U32(bigEndian, tag.Count));
                byte[] field = new byte[inlineSize];
                if (tag.Value.Length <= inlineSize)
                {
                    tag.Value.CopyTo(field, 0);
                }
                else
                {
                    long offset = dataStart + data.Count;
                    byte[] stored = bigTiff ? U64(bigEndian, (ulong)offset) : U32(bigEndian, (uint)offset);
                    stored.CopyTo(field, 0);
                    data.AddRange(tag.Value);
                    if ((data.Count & 1) != 0)
                    {
                        data.Add(0);
                    }
                }

                directories.AddRange(field);
            }

            long next = page + 1 < pages ? directoryOffset + directorySize : 0;
            directories.AddRange(bigTiff ? U64(bigEndian, (ulong)next) : U32(bigEndian, (uint)next));
        }

        byte[] header = bigTiff
            ? Concat([bigEndian ? (byte)'M' : (byte)'I', bigEndian ? (byte)'M' : (byte)'I'], U16(bigEndian, 43), U16(bigEndian, 8), U16(bigEndian, 0), U64(bigEndian, (ulong)headerLength))
            : Concat([bigEndian ? (byte)'M' : (byte)'I', bigEndian ? (byte)'M' : (byte)'I'], U16(bigEndian, 42), U32(bigEndian, (uint)headerLength));
        return Concat(header, [.. directories], [.. data]);
    }

    /// <summary>An RGB TIFF (8 bits, three samples) of the given size with the extra tags.</summary>
    internal static byte[] TiffRgb(bool bigEndian, bool bigTiff, int pages, uint width, uint height, params TiffTag[] extra)
    {
        TiffTag[] tags =
        [
            TagLong(bigEndian, 256, width),
            TagLong(bigEndian, 257, height),
            TagShort(bigEndian, 258, 8, 8, 8),
            TagShort(bigEndian, 262, 2),
            TagShort(bigEndian, 277, 3),
            .. extra,
        ];
        return Tiff(bigEndian, bigTiff, pages, [.. tags.OrderBy(t => t.Tag)]);
    }

    // ---- ICO and CUR ----

    internal static byte[] IconImage(byte type, params (int Width, int Height, int Bits)[] entries)
    {
        byte[] bytes = new byte[6 + (16 * entries.Length)];
        bytes[2] = type;
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(4), (ushort)entries.Length);
        for (int i = 0; i < entries.Length; i++)
        {
            Span<byte> entry = bytes.AsSpan(6 + (16 * i), 16);
            entry[0] = (byte)(entries[i].Width >= 256 ? 0 : entries[i].Width);
            entry[1] = (byte)(entries[i].Height >= 256 ? 0 : entries[i].Height);
            BinaryPrimitives.WriteUInt16LittleEndian(entry.Slice(4), 1);
            BinaryPrimitives.WriteUInt16LittleEndian(entry.Slice(6), (ushort)entries[i].Bits);
            BinaryPrimitives.WriteUInt32LittleEndian(entry.Slice(8), 120);
            BinaryPrimitives.WriteUInt32LittleEndian(entry.Slice(12), (uint)(bytes.Length + (120 * i)));
        }

        return bytes;
    }

    // ---- WebP ----

    internal static byte[] RiffWebP(params byte[][] chunks)
    {
        byte[] body = Concat(chunks);
        return Concat(Ascii("RIFF"), U32(false, (uint)(body.Length + 4)), Ascii("WEBP"), body);
    }

    internal static byte[] RiffChunk(string type, byte[] payload)
    {
        byte[] padding = (payload.Length & 1) != 0 ? [0] : [];
        return Concat(Ascii(type), U32(false, (uint)payload.Length), payload, padding);
    }

    internal static byte[] WebPLossyImage(int width, int height)
    {
        byte[] payload = Concat([0x10, 0x02, 0x00, 0x9D, 0x01, 0x2A], U16(false, (ushort)width), U16(false, (ushort)height), new byte[4]);
        return RiffWebP(RiffChunk("VP8 ", payload));
    }

    internal static byte[] WebPLosslessImage(int width, int height, bool alpha)
    {
        uint bits = (uint)(width - 1) | ((uint)(height - 1) << 14) | (alpha ? 1u << 28 : 0u);
        return RiffWebP(RiffChunk("VP8L", Concat([0x2F], U32(false, bits), new byte[4])));
    }

    /// <summary>An extended WebP: VP8X, optional animation frames, the image chunk and an optional Exif chunk.</summary>
    internal static byte[] WebPExtendedImage(int width, int height, byte flags, int animationFrames = 0, byte[]? exif = null, bool alphaChunk = false)
    {
        byte[] vp8x = Concat([flags, 0, 0, 0], U24(width - 1), U24(height - 1));
        List<byte[]> chunks = [RiffChunk("VP8X", vp8x)];
        for (int i = 0; i < animationFrames; i++)
        {
            chunks.Add(RiffChunk("ANMF", new byte[16]));
        }

        if (alphaChunk)
        {
            chunks.Add(RiffChunk("ALPH", [0, 1, 2, 3]));
        }

        chunks.Add(RiffChunk("VP8L", Concat([0x2F], U32(false, (uint)(width - 1) | ((uint)(height - 1) << 14)), new byte[4])));
        if (exif is not null)
        {
            chunks.Add(RiffChunk("EXIF", exif));
        }

        return RiffWebP([.. chunks]);
    }

    private static byte[] U24(int value)
    {
        return [(byte)value, (byte)(value >> 8), (byte)(value >> 16)];
    }

    // ---- ISO BMFF (AVIF, HEIC) ----

    internal static byte[] IsoBox(string type, params byte[][] children)
    {
        byte[] body = Concat(children);
        return Concat(U32(true, (uint)(body.Length + 8)), Ascii(type), body);
    }

    internal static byte[] IsoFullBox(string type, byte version, uint flags, params byte[][] children)
    {
        return IsoBox(type, [version, (byte)(flags >> 16), (byte)(flags >> 8), (byte)flags], Concat(children));
    }

    internal static byte[] IsoIspe(uint width, uint height)
    {
        return IsoFullBox("ispe", 0, 0, U32(true, width), U32(true, height));
    }

    internal static byte[] IsoPixi(byte channels, byte bits)
    {
        byte[] depths = new byte[channels];
        Array.Fill(depths, bits);
        return IsoFullBox("pixi", 0, 0, [channels], depths);
    }

    internal static byte[] IsoColrNclx(ushort transfer, ushort matrix)
    {
        return IsoBox("colr", Ascii("nclx"), U16(true, 1), U16(true, transfer), U16(true, matrix), [0x80]);
    }

    internal static byte[] IsoColrIcc()
    {
        return IsoBox("colr", Ascii("prof"), new byte[16]);
    }

    internal static byte[] IsoIrot(byte angle)
    {
        return IsoBox("irot", [angle]);
    }

    internal static byte[] IsoImir(byte axis)
    {
        return IsoBox("imir", [axis]);
    }

    internal static byte[] IsoAlphaAux()
    {
        return IsoFullBox("auxC", 0, 0, Ascii("urn:mpeg:mpegB:cicp:systems:auxiliary:alpha\0"));
    }

    /// <summary>One item's property associations (1-based property indices) for an <c>ipma</c> box of version 0 with 7-bit indices.</summary>
    internal static byte[] IsoAssociation(ushort itemId, params byte[] propertyIndices)
    {
        return Concat(U16(true, itemId), [(byte)propertyIndices.Length], propertyIndices);
    }

    /// <summary>A file type box and a <c>meta</c> box with the primary item, the property container and its associations.</summary>
    internal static byte[] IsoImage(string brand, ushort primaryItem, byte[][] properties, params byte[][] associations)
    {
        byte[] ftyp = IsoBox("ftyp", Ascii(brand), U32(true, 0), Ascii(brand), Ascii("mif1"));
        byte[] pitm = IsoFullBox("pitm", 0, 0, U16(true, primaryItem));
        byte[] ipco = IsoBox("ipco", properties);
        byte[] ipma = IsoFullBox("ipma", 0, 0, U32(true, (uint)associations.Length), Concat(associations));
        byte[] iprp = IsoBox("iprp", ipco, ipma);
        byte[] meta = IsoFullBox("meta", 0, 0, pitm, iprp);
        return Concat(ftyp, meta, IsoBox("mdat", new byte[16]));
    }

    // ---- JPEG XL ----

    /// <summary>Writes bits least significant first, as the JPEG XL codestream stores them.</summary>
    internal sealed class BitWriter
    {
        private readonly List<byte> _bytes = [];
        private int _bitCount;

        internal void Write(uint value, int count)
        {
            for (int i = 0; i < count; i++)
            {
                if ((_bitCount & 7) == 0)
                {
                    _bytes.Add(0);
                }

                if (((value >> i) & 1) != 0)
                {
                    _bytes[^1] |= (byte)(1 << (_bitCount & 7));
                }

                _bitCount++;
            }
        }

        internal byte[] ToArray()
        {
            return [.. _bytes, 0, 0, 0, 0];
        }
    }

    private static void WriteLargeDimension(BitWriter writer, uint value)
    {
        uint stored = value - 1;
        if (stored < (1u << 9))
        {
            writer.Write(0, 2);
            writer.Write(stored, 9);
        }
        else if (stored < (1u << 13))
        {
            writer.Write(1, 2);
            writer.Write(stored, 13);
        }
        else if (stored < (1u << 18))
        {
            writer.Write(2, 2);
            writer.Write(stored, 18);
        }
        else
        {
            writer.Write(3, 2);
            writer.Write(stored, 30);
        }
    }

    /// <summary>A bare JPEG XL codestream: the size header, then the image metadata (all default, or with orientation and animation).</summary>
    internal static byte[] JxlCodestream(uint width, uint height, int ratio = 0, int orientation = 0, bool animated = false)
    {
        BitWriter writer = new();
        bool small = ratio == 0 && width <= 256 && height <= 256 && width % 8 == 0 && height % 8 == 0;
        writer.Write(small ? 1u : 0u, 1);
        if (small)
        {
            writer.Write((height / 8) - 1, 5);
        }
        else
        {
            WriteLargeDimension(writer, height);
        }

        writer.Write((uint)ratio, 3);
        if (ratio == 0)
        {
            if (small)
            {
                writer.Write((width / 8) - 1, 5);
            }
            else
            {
                WriteLargeDimension(writer, width);
            }
        }

        if (orientation == 0 && !animated)
        {
            writer.Write(1, 1);
        }
        else
        {
            writer.Write(0, 1);
            writer.Write(1, 1);
            writer.Write((uint)((orientation == 0 ? 1 : orientation) - 1), 3);
            writer.Write(0, 1);
            writer.Write(0, 1);
            writer.Write(animated ? 1u : 0u, 1);
        }

        return Concat([0xFF, 0x0A], writer.ToArray());
    }

    internal static byte[] JxlContainer(byte[] codestream, bool partial = false)
    {
        byte[] signature = [0x00, 0x00, 0x00, 0x0C, 0x4A, 0x58, 0x4C, 0x20, 0x0D, 0x0A, 0x87, 0x0A];
        byte[] ftyp = IsoBox("ftyp", Ascii("jxl "), U32(true, 0), Ascii("jxl "));
        byte[] box = partial ? IsoBox("jxlp", U32(true, 0x80000000), codestream) : IsoBox("jxlc", codestream);
        return Concat(signature, ftyp, box);
    }

    // ---- EMF and WMF ----

    internal static byte[] EmfHeader(int[] bounds, int[] frame, int deviceX, int deviceY, int millimetersX, int millimetersY, int? micrometersX = null, int? micrometersY = null)
    {
        bool extended = micrometersX.HasValue;
        byte[] bytes = new byte[extended ? 108 : 100];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, 1);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), extended ? 108u : 88u);
        for (int i = 0; i < 4; i++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(8 + (4 * i)), bounds[i]);
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(24 + (4 * i)), frame[i]);
        }

        " EMF"u8.CopyTo(bytes.AsSpan(40));
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(44), 0x00010000);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(72), deviceX);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(76), deviceY);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(80), millimetersX);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(84), millimetersY);
        if (extended)
        {
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(100), micrometersX!.Value);
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(104), micrometersY!.Value);
        }

        return bytes;
    }

    internal static byte[] WmfPlaceableImage(short left, short top, short right, short bottom, ushort inch)
    {
        byte[] bytes = new byte[22 + 18];
        new byte[] { 0xD7, 0xCD, 0xC6, 0x9A }.CopyTo(bytes, 0);
        BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(6), left);
        BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(8), top);
        BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(10), right);
        BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(12), bottom);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(14), inch);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(22), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(24), 9);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(26), 0x0300);
        return bytes;
    }

    /// <summary>A standard WMF: the 18-byte header, the records (function, parameter words), then an end-of-file record.</summary>
    internal static byte[] WmfRecords(params (ushort Function, ushort[] Parameters)[] records)
    {
        List<byte> bytes = [];
        bytes.AddRange(Concat(U16(false, 1), U16(false, 9), U16(false, 0x0300), new byte[12]));
        foreach ((ushort function, ushort[] parameters) in records)
        {
            bytes.AddRange(U32(false, (uint)(3 + parameters.Length)));
            bytes.AddRange(U16(false, function));
            foreach (ushort parameter in parameters)
            {
                bytes.AddRange(U16(false, parameter));
            }
        }

        bytes.AddRange(Concat(U32(false, 3), U16(false, 0)));
        return [.. bytes];
    }

    internal static byte[] Utf16(string text, bool bigEndian, bool bom)
    {
        Encoding encoding = new UnicodeEncoding(bigEndian, byteOrderMark: bom);
        return Concat(bom ? encoding.GetPreamble() : [], encoding.GetBytes(text));
    }
}
