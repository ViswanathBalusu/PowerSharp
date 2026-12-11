// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Fuzz.Tests.Fixtures;

/// <summary>
/// A target of T36.06.06 with a planted bug (TR-TST-004): a small reader of one format that rejects malformed input through its result
/// and throws an exception that the oracle does not accept when the input has one specific, structurally valid, odd property. The bug
/// lies behind the checks of the format (signature, framing, checksum), so a campaign finds it only with a mutator that keeps the
/// structure.
/// </summary>
internal abstract class StructureTarget(string name, FuzzInputFormat format, byte[] seed) : IFuzzTarget
{
    public string Name => name;

    public FuzzInputFormat InputFormat => format;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } = [seed];

    public IReadOnlyList<string> Dictionary { get; } = [];

    public bool CheckDeterminism => false;

    public abstract FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope);

    protected static FuzzRunResult Rejected(string outcome, int elements = 0)
    {
        return new FuzzRunResult(elements, outcome);
    }

    protected static void PlantedBug(string message)
    {
        throw new InvalidOperationException(message);
    }
}

/// <summary>Bug: a directory entry that is its own sibling or child (found through the header, the FAT and the directory chain).</summary>
internal sealed class PlantedCfbTarget() : StructureTarget("planted-cfb", FuzzInputFormat.Cfb, StructureSeeds.Cfb())
{
    public override FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        if (input.Length < 512 || !input[..8].SequenceEqual(new byte[] { 0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1 }))
        {
            return Rejected("not-cfb");
        }

        int shift = BinaryPrimitives.ReadUInt16LittleEndian(input[0x1E..]);
        if (shift is not (9 or 12))
        {
            return Rejected("bad-shift");
        }

        int size = 1 << shift;
        uint fat = BinaryPrimitives.ReadUInt32LittleEndian(input[0x4C..]);
        long fatOffset = ((long)fat + 1) << shift;
        if (fat > 0xFFFFFFFA || fatOffset + size > input.Length)
        {
            return Rejected("bad-fat");
        }

        uint sector = BinaryPrimitives.ReadUInt32LittleEndian(input[0x30..]);
        int entries = 0;
        for (int guard = 0; sector <= 0xFFFFFFFA; guard++)
        {
            long offset = ((long)sector + 1) << shift;
            if (offset + size > input.Length || guard > 64)
            {
                return Rejected(guard > 64 ? "directory-cycle" : "bad-directory", entries);
            }

            for (int i = 0; i < size / 128; i++)
            {
                ReadOnlySpan<byte> entry = input.Slice((int)offset + (i * 128), 128);
                int id = entries++;
                if (entry[0x42] == 0)
                {
                    continue;
                }

                for (int link = 0x44; link <= 0x4C; link += 4)
                {
                    if (BinaryPrimitives.ReadUInt32LittleEndian(entry[link..]) == (uint)id)
                    {
                        PlantedBug("planted: a directory entry links to itself");
                    }
                }
            }

            long entryOffset = fatOffset + (4L * sector);
            if (sector >= size / 4 || entryOffset + 4 > input.Length)
            {
                break;
            }

            sector = BinaryPrimitives.ReadUInt32LittleEndian(input[(int)entryOffset..]);
        }

        return new FuzzRunResult(entries, "ok");
    }
}

/// <summary>Bug: a record length above Int32.MaxValue converted with a checked cast (an OverflowException).</summary>
internal sealed class PlantedRecordTarget() : StructureTarget("planted-records", FuzzInputFormat.BinaryRecords, StructureSeeds.PptRecords())
{
    public override FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        int count = 0;
        string outcome = Walk(input, 0, input.Length, 0, ref count);
        return new FuzzRunResult(count, outcome);
    }

    private static string Walk(ReadOnlySpan<byte> input, int start, int end, int depth, ref int count)
    {
        int position = start;
        while (position + 8 <= end)
        {
            ushort verInstance = BinaryPrimitives.ReadUInt16LittleEndian(input[position..]);
            uint recordLength = BinaryPrimitives.ReadUInt32LittleEndian(input[(position + 4)..]);
            int length = checked((int)recordLength);
            if (length > end - position - 8)
            {
                return "bad-length";
            }

            count++;
            if ((verInstance & 0xF) == 0xF)
            {
                if (depth > 30)
                {
                    return "too-deep";
                }

                string inner = Walk(input, position + 8, position + 8 + length, depth + 1, ref count);
                if (inner != "ok")
                {
                    return inner;
                }
            }

            position += 8 + length;
        }

        return position == end ? "ok" : "trailing-bytes";
    }
}

/// <summary>Bug: an image of which the pixel buffer size overflows 32 bits (found behind the CRC check of the IHDR chunk).</summary>
internal sealed class PlantedPngTarget() : StructureTarget("planted-png", FuzzInputFormat.Image, StructureSeeds.Png())
{
    public override FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        if (input.Length < 8 || !input[..8].SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }))
        {
            return Rejected("not-png");
        }

        int position = 8;
        int chunks = 0;
        while (position + 12 <= input.Length)
        {
            uint length = BinaryPrimitives.ReadUInt32BigEndian(input[position..]);
            if (length > input.Length - position - 12)
            {
                return Rejected("bad-chunk", chunks);
            }

            ReadOnlySpan<byte> typeAndBody = input.Slice(position + 4, 4 + (int)length);
            if (StructureSeeds.Crc32(typeAndBody) != BinaryPrimitives.ReadUInt32BigEndian(input[(position + 8 + (int)length)..]))
            {
                return Rejected("bad-crc", chunks);
            }

            if (chunks++ == 0)
            {
                if (!typeAndBody[..4].SequenceEqual("IHDR"u8) || length < 13)
                {
                    return Rejected("no-header");
                }

                int width = unchecked((int)BinaryPrimitives.ReadUInt32BigEndian(typeAndBody[4..]));
                int height = unchecked((int)BinaryPrimitives.ReadUInt32BigEndian(typeAndBody[8..]));
                int bytes = checked(width * height * 4);
                _ = bytes;
            }

            position += 12 + (int)length;
        }

        return new FuzzRunResult(chunks, "ok");
    }
}

/// <summary>Bug: a frame with more than four components fills a table of four.</summary>
internal sealed class PlantedJpegTarget() : StructureTarget("planted-jpeg", FuzzInputFormat.Image, StructureSeeds.Jpeg())
{
    public override FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        if (input.Length < 4 || input[0] != 0xFF || input[1] != 0xD8)
        {
            return Rejected("not-jpeg");
        }

        int position = 2;
        int segments = 0;
        while (position + 4 <= input.Length && input[position] == 0xFF)
        {
            byte marker = input[position + 1];
            if (marker is 0xD9)
            {
                break;
            }

            int length = BinaryPrimitives.ReadUInt16BigEndian(input[(position + 2)..]);
            if (length < 2 || position + 2 + length > input.Length)
            {
                return Rejected("bad-segment", segments);
            }

            segments++;
            if (marker is >= 0xC0 and <= 0xC2 && length >= 8)
            {
                int components = input[position + 9];
                int[] sampling = new int[4];
                for (int i = 0; i < components; i++)
                {
                    sampling[i] = i;
                }
            }

            position += 2 + length;
            if (marker == 0xDA)
            {
                while (position + 1 < input.Length && !(input[position] == 0xFF && input[position + 1] != 0x00 && input[position + 1] is not (>= 0xD0 and <= 0xD7)))
                {
                    position++;
                }
            }
        }

        return new FuzzRunResult(segments, "ok");
    }
}

/// <summary>Bug: an LZW minimum code size above 11 (the code table of 4096 entries has no room for it).</summary>
internal sealed class PlantedGifTarget() : StructureTarget("planted-gif", FuzzInputFormat.Image, StructureSeeds.Gif())
{
    public override FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        if (input.Length < 13 || !input[..4].SequenceEqual("GIF8"u8))
        {
            return Rejected("not-gif");
        }

        int position = 13 + ((input[10] & 0x80) != 0 ? 3 << ((input[10] & 7) + 1) : 0);
        int blocks = 0;
        while (position < input.Length && blocks < 1000)
        {
            byte introducer = input[position];
            blocks++;
            if (introducer == 0x3B)
            {
                return new FuzzRunResult(blocks, "ok");
            }

            if (introducer == 0x21 && position + 2 <= input.Length)
            {
                position = SkipSubBlocks(input, position + 2);
            }
            else if (introducer == 0x2C && position + 11 <= input.Length)
            {
                int tableOffset = position + 10 + ((input[position + 9] & 0x80) != 0 ? 3 << ((input[position + 9] & 7) + 1) : 0);
                if (tableOffset >= input.Length)
                {
                    return Rejected("truncated", blocks);
                }

                if (input[tableOffset] > 11)
                {
                    PlantedBug("planted: LZW minimum code size above 11");
                }

                position = SkipSubBlocks(input, tableOffset + 1);
            }
            else
            {
                return Rejected("bad-block", blocks);
            }
        }

        return Rejected("no-trailer", blocks);
    }

    private static int SkipSubBlocks(ReadOnlySpan<byte> input, int position)
    {
        while (position < input.Length)
        {
            int length = input[position];
            position += 1 + length;
            if (length == 0)
            {
                break;
            }
        }

        return position;
    }
}

/// <summary>Bug: a chain of image file directories that returns to an earlier directory is followed until a depth guard throws.</summary>
internal sealed class PlantedTiffTarget() : StructureTarget("planted-tiff", FuzzInputFormat.Image, StructureSeeds.Tiff())
{
    public override FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        if (input.Length < 8 || !(input[0] == 'I' && input[1] == 'I' && input[2] == 42 && input[3] == 0))
        {
            return Rejected("not-tiff");
        }

        uint next = BinaryPrimitives.ReadUInt32LittleEndian(input[4..]);
        int depth = 0;
        int entries = 0;
        while (next != 0)
        {
            if (++depth > 32)
            {
                PlantedBug("planted: image file directory cycle");
            }

            if (next > input.Length - 2)
            {
                return Rejected("bad-directory", entries);
            }

            int offset = (int)next;
            int count = BinaryPrimitives.ReadUInt16LittleEndian(input[offset..]);
            if (offset + 2 + (12 * count) + 4 > input.Length)
            {
                return Rejected("bad-directory", entries);
            }

            entries += count;
            next = BinaryPrimitives.ReadUInt32LittleEndian(input[(offset + 2 + (12 * count))..]);
        }

        return new FuzzRunResult(entries, "ok");
    }
}

/// <summary>Bug: a bitmap with zero bits per pixel divides by zero.</summary>
internal sealed class PlantedBmpTarget() : StructureTarget("planted-bmp", FuzzInputFormat.Image, StructureSeeds.Bmp())
{
    public override FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        if (input.Length < 30 || input[0] != 'B' || input[1] != 'M')
        {
            return Rejected("not-bmp");
        }

        if (BinaryPrimitives.ReadUInt32LittleEndian(input[14..]) < 40)
        {
            return Rejected("old-header");
        }

        int bitsPerPixel = BinaryPrimitives.ReadUInt16LittleEndian(input[28..]);
        int pixelsPerByte = 8 / bitsPerPixel;
        return new FuzzRunResult(pixelsPerByte, "ok");
    }
}

/// <summary>Bug: a <c>head</c> table with an index-to-location format other than 0 and 1, reached only when every table checksum is right.</summary>
internal sealed class PlantedFontTarget() : StructureTarget("planted-font", FuzzInputFormat.Font, StructureSeeds.Font())
{
    public override FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        if (input.Length < 12 || BinaryPrimitives.ReadUInt32BigEndian(input) != 0x00010000)
        {
            return Rejected("not-sfnt");
        }

        int tables = Math.Min(BinaryPrimitives.ReadUInt16BigEndian(input[4..]), (input.Length - 12) / 16);
        List<(int Offset, int Length)> heads = [];
        for (int i = 0; i < tables; i++)
        {
            ReadOnlySpan<byte> record = input.Slice(12 + (16 * i), 16);
            long offset = BinaryPrimitives.ReadUInt32BigEndian(record[8..]);
            long length = BinaryPrimitives.ReadUInt32BigEndian(record[12..]);
            if (offset < 12 + (16L * tables) || offset + length > input.Length)
            {
                return Rejected("bad-table", i);
            }

            byte[] body = input.Slice((int)offset, (int)length).ToArray();
            bool isHead = record[..4].SequenceEqual("head"u8);
            if (isHead && body.Length >= 12)
            {
                body.AsSpan(8, 4).Clear();
            }

            if (StructureSeeds.WordSum(body) != BinaryPrimitives.ReadUInt32BigEndian(record[4..]))
            {
                return Rejected("bad-checksum", i);
            }

            if (isHead && length >= 54)
            {
                heads.Add(((int)offset, (int)length));
            }
        }

        foreach ((int offset, _) in heads)
        {
            if (BinaryPrimitives.ReadUInt16BigEndian(input[(offset + 50)..]) > 1)
            {
                PlantedBug("planted: index-to-location format above 1");
            }
        }

        return new FuzzRunResult(tables, "ok");
    }
}
