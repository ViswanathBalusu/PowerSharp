// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;

namespace PowerSharp.Fuzz.Mutators;

/// <summary>
/// A structure-aware mutator for raster images (FR-TST-212): PNG chunks (lengths, types, IHDR fields, order, duplicates, zlib headers)
/// with their CRCs, JPEG markers and segment lengths (frame, scan and table fields, entropy-coded data), GIF blocks and TIFF image file
/// directories (entries, offsets, counts, directory links, byte order), and BMP headers. The format comes from the signature; an input
/// without a known signature gets one, and an empty input becomes a minimal image of a random format.
/// </summary>
/// <remarks>
/// PNG CRCs are recomputed after a mutation with probability <c>1 - staleChecksumPercent / 100</c>, so that a mutated chunk gets past the
/// checksum check of a decoder and reaches the code behind it; the rest of the mutations leave the checksums stale, which tests the
/// check itself.
/// </remarks>
public sealed class ImageMutator : IMutator
{
    /// <summary>The default share, in percent, of mutations that leave stale PNG CRCs.</summary>
    public const int DefaultStaleChecksumPercent = 20;

    private static readonly byte[][] s_signatures =
    [
        [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A],
        [0xFF, 0xD8, 0xFF],
        "GIF89a"u8.ToArray(),
        [0x49, 0x49, 0x2A, 0x00],
        "BM"u8.ToArray(),
    ];

    private readonly int _staleChecksumPercent;

    /// <summary>Initializes a new instance with <see cref="DefaultStaleChecksumPercent"/>.</summary>
    public ImageMutator()
        : this(DefaultStaleChecksumPercent)
    {
    }

    /// <summary>Initializes a new instance.</summary>
    /// <param name="staleChecksumPercent">The share, from 0 to 100, of mutations after which the PNG CRCs are not recomputed.</param>
    public ImageMutator(int staleChecksumPercent)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(staleChecksumPercent, 0);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(staleChecksumPercent, 100);
        _staleChecksumPercent = staleChecksumPercent;
    }

    /// <inheritdoc/>
    public string Name => "image";

    /// <inheritdoc/>
    public MutatorKind Kind => MutatorKind.Structure;

    /// <inheritdoc/>
    public bool AppliesTo(FuzzInputFormat format)
    {
        return format == FuzzInputFormat.Image;
    }

    /// <inheritdoc/>
    public byte[] Mutate(ReadOnlySpan<byte> input, MutationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        FuzzRandom random = context.Random;
        bool repair = random.Next(100) >= _staleChecksumPercent;
        byte[] output = StructureBytes.Cap(MutateImage(input, context, repair), context.MaxLength);
        if (repair && PngModel.TryCreate(output) is { } png)
        {
            png.FixChecksums();
            output = png.Data;
        }

        return output;
    }

    private static byte[] MutateImage(ReadOnlySpan<byte> input, MutationContext context, bool repair)
    {
        FuzzRandom random = context.Random;
        byte[] data = input.ToArray();
        if (data.Length < 4)
        {
            return ImageSkeletons.Pick(random);
        }

        bool applied;
        byte[] output;
        if (PngModel.TryCreate(data) is { } png)
        {
            png.RepairChecksums = repair;
            applied = StructureBytes.Apply(png, PngOperations.All, context);
            output = png.Data;
        }
        else if (JpegModel.TryCreate(data) is { } jpeg)
        {
            applied = StructureBytes.Apply(jpeg, JpegOperations.All, context);
            output = jpeg.Data;
        }
        else if (GifModel.TryCreate(data) is { } gif)
        {
            applied = StructureBytes.Apply(gif, GifOperations.All, context);
            output = gif.Data;
        }
        else if (TiffModel.TryCreate(data) is { } tiff)
        {
            applied = StructureBytes.Apply(tiff, TiffOperations.All, context);
            output = tiff.Data;
        }
        else if (BmpModel.TryCreate(data) is { } bmp)
        {
            applied = StructureBytes.Apply(bmp, BmpOperations.All, context);
            output = bmp.Data;
        }
        else if (data.Length >= 12 && data.AsSpan(0, 4).SequenceEqual("RIFF"u8))
        {
            return MutateRiff(data, context, repair);
        }
        else if (data.Length >= 22 && data.AsSpan(0, 4).SequenceEqual<byte>([0, 0, 1, 0]))
        {
            return MutateIco(data, context);
        }
        else
        {
            return StructureBytes.Fallback(input, context, StructureBytes.Pick(random, s_signatures));
        }

        return applied ? output : StructureBytes.Fallback(input, context, []);
    }

    // The chunks of a RIFF file (WebP): names, stated sizes, order, repeats and the values of the chunk bodies.
    private static byte[] MutateRiff(byte[] data, MutationContext context, bool repair)
    {
        FuzzRandom random = context.Random;
        List<(int Offset, int Length)> chunks = [];
        for (int at = 12; data.Length - at >= 8 && chunks.Count < 256;)
        {
            long size = StructureBytes.U32(data, at + 4, bigEndian: false);
            int length = (int)Math.Min(8 + size + (size & 1), data.Length - at);
            chunks.Add((at, length));
            at += length;
        }

        if (chunks.Count == 0)
        {
            return StructureBytes.Fallback(data, context, "RIFF"u8);
        }

        (int offset, int count) = chunks[random.Next(chunks.Count)];
        byte[] output = data;
        switch (random.Next(6))
        {
            case 0:
                output = StructureBytes.Splice(data, offset, count, []);
                break;
            case 1:
                output = StructureBytes.Splice(data, chunks[random.Next(chunks.Count)].Offset, 0, data.AsSpan(offset, count));
                break;
            case 2:
                string[] names = ["VP8 ", "VP8L", "VP8X", "ALPH", "ANIM", "ANMF", "ICCP", "EXIF", "XMP ", "JUNK"];
                System.Text.Encoding.ASCII.GetBytes(StructureBytes.Pick(random, names)).CopyTo(data, offset);
                break;
            case 3:
                StructureBytes.Put(data, offset + 4, 4, StructureBytes.Boundary(random, 32, [(uint)count, (uint)count - 7, (uint)data.Length]), bigEndian: false);
                return data;
            case 4 when count > 12:
                // A field of the body: the canvas, the frame or the first bits of the image.
                int width = random.OneIn(2) ? 2 : 4;
                StructureBytes.Put(data, offset + 8 + random.Next(Math.Min(16, count - 8 - width) + 1), width, StructureBytes.Boundary(random, width * 8), bigEndian: false);
                break;
            default:
                if (count > 8)
                {
                    int at = offset + 8 + random.Next(count - 8);
                    data[at] ^= (byte)(1 << random.Next(8));
                }

                break;
        }

        if (repair)
        {
            StructureBytes.Put(output, 4, 4, (uint)(output.Length - 8), bigEndian: false);
        }

        return output;
    }

    // The directory of an icon (ICO): the count and the size, depth, length and offset of an entry, and the image it points to.
    private static byte[] MutateIco(byte[] data, MutationContext context)
    {
        FuzzRandom random = context.Random;
        int entries = Math.Clamp((int)StructureBytes.U16(data, 4, bigEndian: false), 1, (data.Length - 6) / 16);
        int entry = 6 + (random.Next(entries) * 16);
        switch (random.Next(6))
        {
            case 0:
                StructureBytes.Put(data, 4, 2, StructureBytes.Boundary(random, 16, [(uint)entries, (uint)entries + 1]), bigEndian: false);
                break;
            case 1:
                data[entry + random.Next(4)] = (byte)StructureBytes.Boundary(random, 8);
                break;
            case 2:
                StructureBytes.Put(data, entry + 4 + (random.Next(2) * 2), 2, StructureBytes.Boundary(random, 16, [1, 4, 8, 24, 32]), bigEndian: false);
                break;
            case 3:
                StructureBytes.Put(data, entry + 8 + (random.Next(2) * 4), 4, StructureBytes.Boundary(random, 32, [(uint)data.Length, 6, 22]), bigEndian: false);
                break;
            default:
                // A header field of the bitmap or the PNG the entry points to.
                long image = StructureBytes.U32(data, entry + 12, bigEndian: false);
                if (StructureBytes.Fits(data.Length, image, 44))
                {
                    StructureBytes.Put(data, (int)image + (random.Next(10) * 4), 4, StructureBytes.Boundary(random, 32), bigEndian: false);
                }

                break;
        }

        return data;
    }
}
/// <summary>Minimal valid images for an empty input.</summary>
internal static class ImageSkeletons
{
    public static byte[] Pick(FuzzRandom random)
    {
        switch (random.Next(5))
        {
            case 0:
                return Png();
            case 1:
                return [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46, 0x00, 0x01, 0x01, 0x00, 0x00, 0x01, 0x00, 0x01, 0x00, 0x00, 0xFF, 0xD9];
            case 2:
                return [.. "GIF89a"u8, 0x01, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0x3B];
            case 3:
                return [0x49, 0x49, 0x2A, 0x00, 0x08, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x01, 0x03, 0x00, 0x01, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00];
            default:
                return Bmp();
        }
    }

    public static byte[] Png()
    {
        List<byte> bytes = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        bytes.AddRange(PngModel.BuildChunk(PngModel.TypeOf("IHDR"), [0, 0, 0, 1, 0, 0, 0, 1, 8, 0, 0, 0, 0]));
        bytes.AddRange(PngModel.BuildChunk(PngModel.TypeOf("IDAT"), [0x78, 0x9C, 0x63, 0x60, 0x00, 0x00, 0x00, 0x02, 0x00, 0x01]));
        bytes.AddRange(PngModel.BuildChunk(PngModel.TypeOf("IEND"), []));
        return [.. bytes];
    }

    private static byte[] Bmp()
    {
        byte[] data = new byte[58];
        data[0] = (byte)'B';
        data[1] = (byte)'M';
        StructureBytes.Put(data, 2, 4, 58, bigEndian: false);
        StructureBytes.Put(data, 10, 4, 54, bigEndian: false);
        StructureBytes.Put(data, 14, 4, 40, bigEndian: false);
        StructureBytes.Put(data, 18, 4, 1, bigEndian: false);
        StructureBytes.Put(data, 22, 4, 1, bigEndian: false);
        StructureBytes.Put(data, 26, 2, 1, bigEndian: false);
        StructureBytes.Put(data, 28, 2, 24, bigEndian: false);
        return data;
    }
}

// ---------------------------------------------------------------------------------------------------------------------------------
// PNG
// ---------------------------------------------------------------------------------------------------------------------------------

/// <summary>The chunks of a PNG file as far as the lengths allow.</summary>
internal sealed class PngModel : IStructureModel
{
    private const int MaxChunks = 2048;

    private static readonly byte[] s_signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    private PngModel(byte[] data)
    {
        Data = data;
        Reparse();
    }

    /// <summary>A chunk: the offset of its length field, the offset after its CRC (clamped to the file), its length field, its type and whether all of it lies inside the file.</summary>
    internal readonly record struct Chunk(int Offset, int End, uint Length, uint Type, bool Complete);

    public byte[] Data { get; set; }

    public List<Chunk> Chunks { get; } = [];

    /// <summary>Gets or sets whether the CRCs are recomputed after the mutation; when not, an operation may damage one on purpose.</summary>
    public bool RepairChecksums { get; set; } = true;

    public static PngModel? TryCreate(byte[] data)
    {
        return data.Length >= 8 && data.AsSpan(0, 8).SequenceEqual(s_signature) ? new PngModel(data) : null;
    }

    public static uint TypeOf(string name)
    {
        return (uint)((name[0] << 24) | (name[1] << 16) | (name[2] << 8) | name[3]);
    }

    /// <summary>Builds a chunk with a valid CRC.</summary>
    public static byte[] BuildChunk(uint type, ReadOnlySpan<byte> body)
    {
        byte[] chunk = new byte[12 + body.Length];
        StructureBytes.Put(chunk, 0, 4, (uint)body.Length, bigEndian: true);
        StructureBytes.Put(chunk, 4, 4, type, bigEndian: true);
        body.CopyTo(chunk.AsSpan(8));
        StructureBytes.Put(chunk, 8 + body.Length, 4, StructureBytes.Crc32(chunk.AsSpan(4, 4 + body.Length)), bigEndian: true);
        return chunk;
    }

    public void Reparse()
    {
        Chunks.Clear();
        int position = 8;
        while (position + 8 <= Data.Length && Chunks.Count < MaxChunks)
        {
            uint length = StructureBytes.U32(Data, position, bigEndian: true);
            uint type = StructureBytes.U32(Data, position + 4, bigEndian: true);
            long end = position + 12L + length;
            bool complete = end <= Data.Length;
            int chunkEnd = complete ? (int)end : Data.Length;
            Chunks.Add(new Chunk(position, chunkEnd, length, type, complete));
            if (!complete)
            {
                break;
            }

            position = chunkEnd;
        }
    }

    /// <summary>Recomputes the CRC of every chunk that lies inside the file, by the framing the bytes have now.</summary>
    public void FixChecksums()
    {
        Reparse();
        foreach (Chunk chunk in Chunks)
        {
            if (chunk.Complete)
            {
                int crcOffset = chunk.End - 4;
                StructureBytes.Put(Data, crcOffset, 4, StructureBytes.Crc32(Data.AsSpan(chunk.Offset + 4, crcOffset - chunk.Offset - 4)), bigEndian: true);
            }
        }
    }
}

internal static class PngOperations
{
    public static readonly StructureOperation<PngModel>[] All =
    [
        NeedsChunks(SetLength),
        NeedsChunks(SetType),
        HeaderField,
        NeedsChunks(DeleteChunk),
        NeedsChunks(DuplicateChunk),
        NeedsChunks(SwapChunks),
        InsertChunk,
        NeedsChunks(BodyValue),
        CorruptCrc,
        NeedsChunks(Truncate),
        SplitData,
        ZlibHeader,
        Signature,
    ];

    private static readonly uint[] s_knownTypes =
    [
        .. new[]
        {
            "IHDR", "PLTE", "IDAT", "IEND", "cHRM", "gAMA", "iCCP", "sBIT", "sRGB", "cICP", "mDCV", "cLLI", "eXIf", "tEXt", "zTXt", "iTXt",
            "bKGD", "hIST", "tRNS", "pHYs", "sPLT", "tIME", "acTL", "fcTL", "fdAT", "oFFs", "pCAL", "sCAL", "gIFg", "gIFx", "sTER", "dSIG",
        }.Select(PngModel.TypeOf),
    ];

    private static readonly int[] s_backgroundLengths = [1, 2, 6];

    /// <summary>Wraps an operation that picks a chunk: a file with the signature and no complete chunk header has nothing to pick.</summary>
    private static StructureOperation<PngModel> NeedsChunks(StructureOperation<PngModel> operation)
    {
        return (m, c) => m.Chunks.Count > 0 && operation(m, c);
    }

    private static bool SetLength(PngModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        PngModel.Chunk chunk = m.Chunks[r.Next(m.Chunks.Count)];
        uint remaining = (uint)(m.Data.Length - chunk.Offset - 8);
        uint value = StructureBytes.Boundary(r, 32, [chunk.Length, chunk.Length + 1, unchecked(chunk.Length - 1), remaining, remaining + 1, 0, 0x7FFFFFFF, 0xFFFFFFFF]);
        StructureBytes.Put(m.Data, chunk.Offset, 4, value, bigEndian: true);
        return true;
    }

    private static bool SetType(PngModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        PngModel.Chunk chunk = m.Chunks[r.Next(m.Chunks.Count)];
        uint type;
        switch (r.Next(6))
        {
            case 0:
                // Flip the critical, public, reserved or safe-to-copy bit of one letter.
                type = chunk.Type ^ (1u << ((8 * r.Next(4)) + 5));
                break;
            case 1:
                type = (uint)r.NextUInt64();
                break;
            default:
                type = StructureBytes.Pick(r, s_knownTypes);
                break;
        }

        StructureBytes.Put(m.Data, chunk.Offset + 4, 4, type, bigEndian: true);
        return true;
    }

    /// <summary>A field of the IHDR chunk: size, bit depth, color type, compression, filter and interlace method.</summary>
    private static bool HeaderField(PngModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        int index = m.Chunks.FindIndex(static chunk => chunk.Type == PngModel.TypeOf("IHDR") && chunk.Complete && chunk.Length >= 13);
        if (index < 0)
        {
            return false;
        }

        int body = m.Chunks[index].Offset + 8;
        switch (r.Next(7))
        {
            case 0:
                StructureBytes.Put(m.Data, body, 4, StructureBytes.Boundary(r, 32, [1, 8, 0xFFFF, 0x10000, 0x7FFFFFFF, 0x80000000]), bigEndian: true);
                break;
            case 1:
                StructureBytes.Put(m.Data, body + 4, 4, StructureBytes.Boundary(r, 32, [1, 8, 0xFFFF, 0x10000, 0x7FFFFFFF, 0x80000000]), bigEndian: true);
                break;
            case 2:
                m.Data[body + 8] = (byte)StructureBytes.Boundary(r, 8, [0, 1, 2, 4, 8, 16, 3, 32]);
                break;
            case 3:
                m.Data[body + 9] = (byte)StructureBytes.Boundary(r, 8, [0, 2, 3, 4, 6, 1, 5, 7]);
                break;
            case 4:
                m.Data[body + 10] = (byte)StructureBytes.Boundary(r, 8, [0, 1]);
                break;
            case 5:
                m.Data[body + 11] = (byte)StructureBytes.Boundary(r, 8, [0, 1]);
                break;
            default:
                m.Data[body + 12] = (byte)StructureBytes.Boundary(r, 8, [0, 1, 2]);
                break;
        }

        return true;
    }

    private static bool DeleteChunk(PngModel m, MutationContext c)
    {
        PngModel.Chunk chunk = m.Chunks[c.Random.Next(m.Chunks.Count)];
        m.Data = StructureBytes.Splice(m.Data, chunk.Offset, chunk.End - chunk.Offset, []);
        return true;
    }

    private static bool DuplicateChunk(PngModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        PngModel.Chunk chunk = m.Chunks[r.Next(m.Chunks.Count)];
        int times = 1 + r.Next(r.OneIn(8) ? 64 : 2);
        byte[] copy = m.Data.AsSpan(chunk.Offset, chunk.End - chunk.Offset).ToArray();
        byte[] repeated = new byte[Math.Min(copy.Length * times, c.MaxLength)];
        for (int i = 0; i < repeated.Length; i++)
        {
            repeated[i] = copy[i % copy.Length];
        }

        m.Data = StructureBytes.Splice(m.Data, chunk.End, 0, repeated);
        return true;
    }

    /// <summary>Swaps a chunk with the chunk after it: IDAT before IHDR, IEND in the middle.</summary>
    private static bool SwapChunks(PngModel m, MutationContext c)
    {
        int index = c.Random.Next(m.Chunks.Count);
        if (index + 1 >= m.Chunks.Count)
        {
            return false;
        }

        PngModel.Chunk first = m.Chunks[index];
        PngModel.Chunk second = m.Chunks[index + 1];
        byte[] swapped = new byte[second.End - first.Offset];
        m.Data.AsSpan(second.Offset, second.End - second.Offset).CopyTo(swapped);
        m.Data.AsSpan(first.Offset, first.End - first.Offset).CopyTo(swapped.AsSpan(second.End - second.Offset));
        swapped.CopyTo(m.Data.AsSpan(first.Offset));
        return true;
    }

    /// <summary>Inserts a chunk of a known type with a body of a plausible shape and a valid CRC.</summary>
    private static bool InsertChunk(PngModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        uint type = StructureBytes.Pick(r, s_knownTypes);
        byte[] chunk = PngModel.BuildChunk(type, BodyFor(type, r));
        int position = m.Chunks.Count == 0 || r.OneIn(4) ? m.Data.Length : m.Chunks[r.Next(m.Chunks.Count)].Offset;
        m.Data = StructureBytes.Splice(m.Data, position, 0, chunk);
        return true;
    }

    private static byte[] BodyFor(uint type, FuzzRandom r)
    {
        int length = type switch
        {
            0x67414D41 => 4, // gAMA
            0x73524742 => 1, // sRGB
            0x70485973 => 9, // pHYs
            0x74494D45 => 7, // tIME
            0x6163544C => 8, // acTL
            0x6663544C => 26, // fcTL
            0x6348524D => 32, // cHRM
            0x6F464673 => 9, // oFFs
            0x49484452 => 13, // IHDR
            0x504C5445 => 3 * (1 + r.Next(16)), // PLTE
            0x624B4744 => StructureBytes.Pick(r, s_backgroundLengths), // bKGD
            0x73424954 => 1 + r.Next(4), // sBIT
            _ => r.Next(33),
        };
        byte[] body = StructureBytes.RandomBytes(r, length);
        bool text = type == PngModel.TypeOf("tEXt") || type == PngModel.TypeOf("zTXt") || type == PngModel.TypeOf("iTXt") || type == PngModel.TypeOf("iCCP");
        if (text && body.Length >= 3)
        {
            body[1 + r.Next(Math.Min(body.Length - 1, 8))] = 0;
        }

        return body;
    }

    /// <summary>One field of a chunk body: a bit flipped or a boundary value.</summary>
    private static bool BodyValue(PngModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        PngModel.Chunk chunk = m.Chunks[r.Next(m.Chunks.Count)];
        int bodyLength = chunk.Complete ? (int)Math.Min(chunk.Length, int.MaxValue) : chunk.End - chunk.Offset - 8;
        if (bodyLength < 1 || chunk.Offset + 8 + bodyLength > m.Data.Length)
        {
            return false;
        }

        int body = chunk.Offset + 8;
        if (r.OneIn(2))
        {
            m.Data[body + r.Next(bodyLength)] ^= (byte)(1 << r.Next(8));
            return true;
        }

        int size = bodyLength >= 4 && r.OneIn(2) ? 4 : bodyLength >= 2 && r.OneIn(2) ? 2 : 1;
        int offset = body + r.Next(bodyLength - size + 1);
        StructureBytes.Put(m.Data, offset, size, StructureBytes.Boundary(r, size * 8), bigEndian: true);
        return true;
    }

    /// <summary>Damages a CRC, in a mutation that does not repair the checksums.</summary>
    private static bool CorruptCrc(PngModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        List<PngModel.Chunk> complete = [.. m.Chunks.Where(static chunk => chunk.Complete)];
        if (m.RepairChecksums || complete.Count == 0)
        {
            return false;
        }

        PngModel.Chunk chunk = complete[r.Next(complete.Count)];
        m.Data[chunk.End - 1 - r.Next(4)] ^= (byte)(1 << r.Next(8));
        return true;
    }

    private static bool Truncate(PngModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        PngModel.Chunk chunk = m.Chunks[r.Next(m.Chunks.Count)];
        int cut = r.Next(3) switch
        {
            0 => chunk.Offset + r.Next(12),
            1 => chunk.End - 1,
            _ => chunk.Offset,
        };
        if (cut >= m.Data.Length || cut < 8)
        {
            return false;
        }

        m.Data = m.Data[..cut];
        return true;
    }

    /// <summary>Splits the data of an IDAT chunk into two chunks: the stream is the same, the chunking is not.</summary>
    private static bool SplitData(PngModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        uint idat = PngModel.TypeOf("IDAT");
        List<PngModel.Chunk> candidates = [.. m.Chunks.Where(chunk => chunk.Type == idat && chunk.Complete && chunk.Length >= 2)];
        if (candidates.Count == 0)
        {
            return false;
        }

        PngModel.Chunk chunk = candidates[r.Next(candidates.Count)];
        int body = chunk.Offset + 8;
        int split = 1 + r.Next((int)chunk.Length - 1);
        byte[] first = PngModel.BuildChunk(idat, m.Data.AsSpan(body, split));
        byte[] second = PngModel.BuildChunk(idat, m.Data.AsSpan(body + split, (int)chunk.Length - split));
        m.Data = StructureBytes.Splice(m.Data, chunk.Offset, chunk.End - chunk.Offset, [.. first, .. second]);
        return true;
    }

    /// <summary>The zlib header of the first IDAT chunk: method, window size, preset dictionary flag and header check.</summary>
    private static bool ZlibHeader(PngModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        uint idat = PngModel.TypeOf("IDAT");
        int index = m.Chunks.FindIndex(chunk => chunk.Type == idat && chunk.Complete && chunk.Length >= 2);
        if (index < 0)
        {
            return false;
        }

        int body = m.Chunks[index].Offset + 8;
        byte[] cmf = [0x78, 0x08, 0x18, 0x28, 0x58, 0x68, 0x00, 0xFF, 0x79];
        byte[] flg = [0x01, 0x5E, 0x9C, 0xDA, 0x20, 0x00, 0xFF];
        if (r.OneIn(2))
        {
            m.Data[body] = StructureBytes.Pick(r, cmf);
        }
        else
        {
            m.Data[body + 1] = StructureBytes.Pick(r, flg);
        }

        return true;
    }

    private static bool Signature(PngModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        m.Data[r.Next(8)] ^= (byte)(1 << r.Next(8));
        return true;
    }
}

// ---------------------------------------------------------------------------------------------------------------------------------
// JPEG
// ---------------------------------------------------------------------------------------------------------------------------------

/// <summary>The marker segments of a JPEG file; the entropy-coded data of a scan belongs to its SOS segment.</summary>
internal sealed class JpegModel : IStructureModel
{
    private const int MaxSegments = 2048;

    private JpegModel(byte[] data)
    {
        Data = data;
        Reparse();
    }

    /// <summary>
    /// A segment: the offset of its 0xFF, the offset of its marker code, the end of the part that its length covers, the end including
    /// scan data, its marker code and whether it has a length field.
    /// </summary>
    internal readonly record struct Segment(int Offset, int MarkerPosition, int HeaderEnd, int End, byte Marker, bool HasLength);

    public byte[] Data { get; set; }

    public List<Segment> Segments { get; } = [];

    public static JpegModel? TryCreate(byte[] data)
    {
        return data.Length >= 4 && data[0] == 0xFF && data[1] == 0xD8 ? new JpegModel(data) : null;
    }

    public static bool IsStandalone(byte marker)
    {
        return marker is 0x00 or 0x01 or (>= 0xD0 and <= 0xD9);
    }

    public static bool IsFrame(byte marker)
    {
        return marker is >= 0xC0 and <= 0xCF and not 0xC4 and not 0xC8 and not 0xCC;
    }

    public void Reparse()
    {
        Segments.Clear();
        Segments.Add(new Segment(0, 1, 2, 2, 0xD8, HasLength: false));
        int position = 2;
        while (position < Data.Length && Segments.Count < MaxSegments)
        {
            if (Data[position] != 0xFF)
            {
                break;
            }

            int m = position + 1;
            while (m < Data.Length && Data[m] == 0xFF)
            {
                m++;
            }

            if (m >= Data.Length)
            {
                break;
            }

            byte marker = Data[m];
            if (IsStandalone(marker))
            {
                Segments.Add(new Segment(position, m, m + 1, m + 1, marker, HasLength: false));
                position = m + 1;
                continue;
            }

            if (m + 3 > Data.Length)
            {
                Segments.Add(new Segment(position, m, Data.Length, Data.Length, marker, HasLength: true));
                break;
            }

            int length = StructureBytes.U16(Data, m + 1, bigEndian: true);
            int headerEnd = (int)Math.Min((long)m + 1 + Math.Max(length, 2), Data.Length);
            int end = headerEnd;
            if (marker == 0xDA)
            {
                end = ScanEnd(headerEnd);
            }

            Segments.Add(new Segment(position, m, headerEnd, end, marker, HasLength: true));
            position = end;
        }
    }

    private int ScanEnd(int start)
    {
        for (int p = start; p + 1 < Data.Length; p++)
        {
            if (Data[p] == 0xFF && Data[p + 1] != 0x00 && Data[p + 1] != 0xFF && Data[p + 1] is not (>= 0xD0 and <= 0xD7))
            {
                return p;
            }
        }

        return Data.Length;
    }
}

internal static class JpegOperations
{
    public static readonly StructureOperation<JpegModel>[] All =
    [
        SetLength,
        SetMarker,
        DeleteSegment,
        DuplicateSegment,
        SwapSegments,
        InsertSegment,
        Field,
        BodyValue,
        Entropy,
        Truncate,
        FillBytes,
    ];

    /// <summary>The marker codes of ITU-T T.81 and the application markers that readers parse.</summary>
    private static readonly byte[] s_markers =
    [
        0x01, 0xC0, 0xC1, 0xC2, 0xC3, 0xC4, 0xC5, 0xC6, 0xC7, 0xC9, 0xCA, 0xCB, 0xCD, 0xCE, 0xCF, 0xD0, 0xD7, 0xD8, 0xD9, 0xDA, 0xDB, 0xDC,
        0xDD, 0xDE, 0xDF, 0xE0, 0xE1, 0xE2, 0xE3, 0xEB, 0xEC, 0xED, 0xEE, 0xEF, 0xF0, 0xF7, 0xF8, 0xFE,
    ];

    private static bool SetLength(JpegModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        List<JpegModel.Segment> candidates = [.. m.Segments.Where(static s => s.HasLength && s.MarkerPosition + 3 <= s.HeaderEnd)];
        if (candidates.Count == 0)
        {
            return false;
        }

        JpegModel.Segment segment = candidates[r.Next(candidates.Count)];
        uint actual = (uint)(segment.HeaderEnd - segment.MarkerPosition - 1);
        uint remaining = (uint)(m.Data.Length - segment.MarkerPosition - 1);
        uint value = StructureBytes.Boundary(r, 16, [actual, actual + 1, unchecked(actual - 1), 0, 1, 2, 3, remaining, remaining + 1, 0xFFFF]);
        StructureBytes.Put(m.Data, segment.MarkerPosition + 1, 2, value, bigEndian: true);
        return true;
    }

    private static bool SetMarker(JpegModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        JpegModel.Segment segment = m.Segments[m.Segments.Count > 1 ? 1 + r.Next(m.Segments.Count - 1) : 0];
        m.Data[segment.MarkerPosition] = r.OneIn(4) ? (byte)StructureBytes.Boundary(r, 8) : StructureBytes.Pick(r, s_markers);
        return true;
    }

    private static bool DeleteSegment(JpegModel m, MutationContext c)
    {
        JpegModel.Segment segment = m.Segments[c.Random.Next(m.Segments.Count)];
        m.Data = StructureBytes.Splice(m.Data, segment.Offset, segment.End - segment.Offset, []);
        return true;
    }

    private static bool DuplicateSegment(JpegModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        JpegModel.Segment segment = m.Segments[r.Next(m.Segments.Count)];
        byte[] copy = m.Data.AsSpan(segment.Offset, segment.End - segment.Offset).ToArray();
        int times = 1 + r.Next(r.OneIn(8) ? 32 : 2);
        List<byte> repeated = [];
        for (int i = 0; i < times && repeated.Count < c.MaxLength; i++)
        {
            repeated.AddRange(copy);
        }

        m.Data = StructureBytes.Splice(m.Data, segment.End, 0, [.. repeated]);
        return true;
    }

    private static bool SwapSegments(JpegModel m, MutationContext c)
    {
        int index = c.Random.Next(m.Segments.Count);
        if (index + 1 >= m.Segments.Count)
        {
            return false;
        }

        JpegModel.Segment first = m.Segments[index];
        JpegModel.Segment second = m.Segments[index + 1];
        byte[] swapped = new byte[second.End - first.Offset];
        m.Data.AsSpan(second.Offset, second.End - second.Offset).CopyTo(swapped);
        m.Data.AsSpan(first.Offset, first.End - first.Offset).CopyTo(swapped.AsSpan(second.End - second.Offset));
        swapped.CopyTo(m.Data.AsSpan(first.Offset));
        return true;
    }

    /// <summary>Inserts a segment of a known marker with a consistent length and random content, before a segment.</summary>
    private static bool InsertSegment(JpegModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        byte marker = StructureBytes.Pick(r, s_markers);
        byte[] segment;
        if (JpegModel.IsStandalone(marker))
        {
            segment = [0xFF, marker];
        }
        else
        {
            int bodyLength = r.Next(41);
            segment = new byte[4 + bodyLength];
            segment[0] = 0xFF;
            segment[1] = marker;
            StructureBytes.Put(segment, 2, 2, (uint)(2 + bodyLength), bigEndian: true);
            r.NextBytes(segment.AsSpan(4));
        }

        int position = m.Segments[r.Next(m.Segments.Count)].Offset;
        m.Data = StructureBytes.Splice(m.Data, position, 0, segment);
        return true;
    }

    /// <summary>A field of a frame, scan, restart interval, quantization table or Huffman table segment.</summary>
    private static bool Field(JpegModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        List<JpegModel.Segment> candidates = [.. m.Segments.Where(static s => s.HasLength && (JpegModel.IsFrame(s.Marker) || s.Marker is 0xDA or 0xDD or 0xDB or 0xC4))];
        if (candidates.Count == 0)
        {
            return false;
        }

        JpegModel.Segment segment = candidates[r.Next(candidates.Count)];
        int p = segment.MarkerPosition;
        List<(int Offset, int Size)> fields = [];
        if (JpegModel.IsFrame(segment.Marker))
        {
            fields.AddRange([(p + 3, 1), (p + 4, 2), (p + 6, 2), (p + 8, 1)]);
            for (int component = 0; component < 4; component++)
            {
                fields.AddRange([(p + 9 + (3 * component), 1), (p + 10 + (3 * component), 1), (p + 11 + (3 * component), 1)]);
            }
        }
        else if (segment.Marker == 0xDA)
        {
            fields.Add((p + 3, 1));
            for (int component = 0; component < 4; component++)
            {
                fields.AddRange([(p + 4 + (2 * component), 1), (p + 5 + (2 * component), 1)]);
            }

            int tail = segment.HeaderEnd - 3;
            fields.AddRange([(tail, 1), (tail + 1, 1), (tail + 2, 1)]);
        }
        else if (segment.Marker == 0xDD)
        {
            fields.Add((p + 3, 2));
        }
        else
        {
            fields.Add((p + 3, 1));
            for (int i = 0; i < 16; i++)
            {
                fields.Add((p + 4 + i, 1));
            }
        }

        fields.RemoveAll(field => field.Offset < p + 3 || field.Offset + field.Size > segment.HeaderEnd);
        if (fields.Count == 0)
        {
            return false;
        }

        (int offset, int size) = fields[r.Next(fields.Count)];
        uint value = StructureBytes.Boundary(r, size * 8, [0x11, 0x21, 0x12, 0x22, 0x41, 0x14, 0x44, 8, 12, 16, 3, 4, 5, 0xFFFF]);
        StructureBytes.Put(m.Data, offset, size, value, bigEndian: true);
        return true;
    }

    /// <summary>A byte of the body of any segment with a length.</summary>
    private static bool BodyValue(JpegModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        List<JpegModel.Segment> candidates = [.. m.Segments.Where(static s => s.HasLength && s.HeaderEnd > s.MarkerPosition + 3)];
        if (candidates.Count == 0)
        {
            return false;
        }

        JpegModel.Segment segment = candidates[r.Next(candidates.Count)];
        int offset = segment.MarkerPosition + 3 + r.Next(segment.HeaderEnd - segment.MarkerPosition - 3);
        m.Data[offset] = r.OneIn(2) ? (byte)(m.Data[offset] ^ (1 << r.Next(8))) : (byte)StructureBytes.Boundary(r, 8);
        return true;
    }

    /// <summary>The entropy-coded data of a scan: a changed byte, a marker inside the data, a restart marker, a missing stuffing byte or an early end.</summary>
    private static bool Entropy(JpegModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        List<JpegModel.Segment> scans = [.. m.Segments.Where(static s => s.Marker == 0xDA && s.End > s.HeaderEnd)];
        if (scans.Count == 0)
        {
            return false;
        }

        JpegModel.Segment scan = scans[r.Next(scans.Count)];
        int position = scan.HeaderEnd + r.Next(scan.End - scan.HeaderEnd);
        switch (r.Next(5))
        {
            case 0:
                m.Data[position] ^= (byte)(1 << r.Next(8));
                break;
            case 1:
                m.Data = StructureBytes.Splice(m.Data, position, 0, [0xFF, StructureBytes.Pick(r, s_markers)]);
                break;
            case 2:
                m.Data = StructureBytes.Splice(m.Data, position, 0, [0xFF, (byte)(0xD0 + r.Next(8))]);
                break;
            case 3:
                int stuffing = m.Data.AsSpan(scan.HeaderEnd, scan.End - scan.HeaderEnd).IndexOf([(byte)0xFF, (byte)0x00]);
                if (stuffing < 0)
                {
                    return false;
                }

                m.Data = StructureBytes.Splice(m.Data, scan.HeaderEnd + stuffing + 1, 1, []);
                break;
            default:
                m.Data = m.Data[..position];
                break;
        }

        return true;
    }

    private static bool Truncate(JpegModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        JpegModel.Segment segment = m.Segments[r.Next(m.Segments.Count)];
        int cut = r.Next(3) switch
        {
            0 => segment.Offset + r.Next(Math.Max(1, segment.End - segment.Offset)),
            1 => segment.Offset,
            _ => segment.End - 1,
        };
        if (cut >= m.Data.Length || cut < 2)
        {
            return false;
        }

        m.Data = m.Data[..cut];
        return true;
    }

    /// <summary>Inserts fill bytes (0xFF) before a marker: legal, and rarely tested.</summary>
    private static bool FillBytes(JpegModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        int position = m.Segments[r.Next(m.Segments.Count)].Offset;
        byte[] fill = new byte[1 + r.Next(r.OneIn(4) ? 512 : 16)];
        Array.Fill(fill, (byte)0xFF);
        m.Data = StructureBytes.Splice(m.Data, position, 0, fill);
        return true;
    }
}

// ---------------------------------------------------------------------------------------------------------------------------------
// GIF
// ---------------------------------------------------------------------------------------------------------------------------------

/// <summary>The blocks of a GIF file: extensions, image descriptors with their data, and the trailer.</summary>
internal sealed class GifModel : IStructureModel
{
    private const int MaxBlocks = 2048;

    private GifModel(byte[] data)
    {
        Data = data;
        Reparse();
    }

    /// <summary>A block: its offset, the offset after it, its introducer (0x21 extension, 0x2C image, 0x3B trailer, anything else unknown) and the offset of its first sub-block length (or -1).</summary>
    internal readonly record struct Block(int Offset, int End, byte Introducer, int SubBlocks);

    public byte[] Data { get; set; }

    public int BlocksStart { get; private set; }

    public List<Block> Blocks { get; } = [];

    public static GifModel? TryCreate(byte[] data)
    {
        return data.Length >= 13 && data.AsSpan(0, 4).SequenceEqual("GIF8"u8) ? new GifModel(data) : null;
    }

    public static int TableSize(byte packed)
    {
        return (packed & 0x80) != 0 ? 3 << ((packed & 7) + 1) : 0;
    }

    public void Reparse()
    {
        Blocks.Clear();
        BlocksStart = 13 + TableSize(Data[10]);
        int position = BlocksStart;
        while (position < Data.Length && Blocks.Count < MaxBlocks)
        {
            byte introducer = Data[position];
            if (introducer == 0x3B)
            {
                Blocks.Add(new Block(position, position + 1, introducer, -1));
                break;
            }

            if (introducer == 0x21 && position + 2 <= Data.Length)
            {
                int end = SkipSubBlocks(position + 2);
                Blocks.Add(new Block(position, end, introducer, position + 2));
                position = end;
            }
            else if (introducer == 0x2C && position + 10 <= Data.Length)
            {
                int start = position + 10 + TableSize(Data[position + 9]) + 1;
                int end = start >= Data.Length ? Data.Length : SkipSubBlocks(start);
                Blocks.Add(new Block(position, end, introducer, start));
                position = end;
            }
            else
            {
                Blocks.Add(new Block(position, Math.Min(position + 1, Data.Length), introducer, -1));
                break;
            }
        }
    }

    private int SkipSubBlocks(int position)
    {
        while (position < Data.Length)
        {
            int length = Data[position];
            position += 1 + length;
            if (length == 0)
            {
                break;
            }
        }

        return Math.Min(position, Data.Length);
    }
}

internal static class GifOperations
{
    public static readonly StructureOperation<GifModel>[] All =
    [
        Version,
        ScreenField,
        ImageField,
        SubBlockLength,
        ExtensionField,
        DeleteBlock,
        DuplicateBlock,
        SwapBlocks,
        InsertBlock,
        Truncate,
    ];

    private static bool Version(GifModel m, MutationContext c)
    {
        string[] versions = ["87a", "89a", "89b", "99a", "00a", "8Xa"];
        Encoding.ASCII.GetBytes(StructureBytes.Pick(c.Random, versions)).CopyTo(m.Data, 3);
        return true;
    }

    /// <summary>A field of the logical screen descriptor: size, packed flags (global color table flag and size), background color and aspect ratio.</summary>
    private static bool ScreenField(GifModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        (int Offset, int Size)[] fields = [(6, 2), (8, 2), (10, 1), (10, 1), (11, 1), (12, 1)];
        (int offset, int size) = StructureBytes.Pick(r, fields);
        StructureBytes.Put(m.Data, offset, size, StructureBytes.Boundary(r, size * 8, [0xFFFF, 0x80, 0x87, 0xF7, 0x70]), bigEndian: false);
        return true;
    }

    /// <summary>A field of an image descriptor: position, size, packed flags (local color table, interlace) or the LZW minimum code size.</summary>
    private static bool ImageField(GifModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        List<GifModel.Block> images = [.. m.Blocks.Where(static b => b.Introducer == 0x2C && b.Offset + 10 <= b.End)];
        if (images.Count == 0)
        {
            return false;
        }

        GifModel.Block image = images[r.Next(images.Count)];
        (int Offset, int Size)[] fields = [(1, 2), (3, 2), (5, 2), (7, 2), (9, 1), (9, 1), (-1, 1)];
        (int offset, int size) = StructureBytes.Pick(r, fields);
        int position = offset < 0 ? image.SubBlocks - 1 : image.Offset + offset;
        if (!StructureBytes.Fits(m.Data.Length, position, size))
        {
            return false;
        }

        uint value = offset < 0
            ? StructureBytes.Boundary(r, 8, [0, 1, 2, 7, 8, 11, 12, 13, 255])
            : StructureBytes.Boundary(r, size * 8, [0xFFFF, 0x80, 0x87, 0x40, 0xC7]);
        StructureBytes.Put(m.Data, position, size, value, bigEndian: false);
        return true;
    }

    /// <summary>The length byte of a sub-block: zero ends the data early, a large value runs past the block.</summary>
    private static bool SubBlockLength(GifModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        List<GifModel.Block> blocks = [.. m.Blocks.Where(static b => b.SubBlocks >= 0 && b.SubBlocks < b.End)];
        if (blocks.Count == 0)
        {
            return false;
        }

        GifModel.Block block = blocks[r.Next(blocks.Count)];
        List<int> positions = [];
        for (int p = block.SubBlocks; p < block.End && positions.Count < 256; p += 1 + m.Data[p])
        {
            positions.Add(p);
            if (m.Data[p] == 0)
            {
                break;
            }
        }

        int position = positions[r.Next(positions.Count)];
        uint remaining = (uint)Math.Min(m.Data.Length - position - 1, 255);
        m.Data[position] = (byte)StructureBytes.Boundary(r, 8, [0, 1, 0xFF, remaining, remaining + 1, (uint)m.Data[position] + 1, unchecked((uint)m.Data[position] - 1)]);
        return true;
    }

    /// <summary>A field of an extension: label, block size, graphic control flags, delay, transparent color or loop count.</summary>
    private static bool ExtensionField(GifModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        List<GifModel.Block> extensions = [.. m.Blocks.Where(static b => b.Introducer == 0x21 && b.End - b.Offset >= 3)];
        if (extensions.Count == 0)
        {
            return false;
        }

        GifModel.Block extension = extensions[r.Next(extensions.Count)];
        (int Offset, int Size)[] fields = [(1, 1), (2, 1), (3, 1), (4, 2), (6, 1), (3 + r.Next(12), 1), (16, 2)];
        (int offset, int size) = StructureBytes.Pick(r, fields);
        int position = extension.Offset + offset;
        if (!StructureBytes.Fits(extension.End, position, size))
        {
            return false;
        }

        uint value = offset == 1
            ? StructureBytes.Boundary(r, 8, [0xF9, 0xFF, 0xFE, 0x01, 0xF8, 0x21, 0x2C, 0x3B, 0x00])
            : StructureBytes.Boundary(r, size * 8, [0xFFFF, 4, 11, 0x1C, 0x1F]);
        StructureBytes.Put(m.Data, position, size, value, bigEndian: false);
        return true;
    }

    private static bool DeleteBlock(GifModel m, MutationContext c)
    {
        if (m.Blocks.Count == 0)
        {
            return false;
        }

        GifModel.Block block = m.Blocks[c.Random.Next(m.Blocks.Count)];
        m.Data = StructureBytes.Splice(m.Data, block.Offset, block.End - block.Offset, []);
        return true;
    }

    /// <summary>Repeats a block, up to dozens of times: many frames, many extensions.</summary>
    private static bool DuplicateBlock(GifModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        if (m.Blocks.Count == 0)
        {
            return false;
        }

        GifModel.Block block = m.Blocks[r.Next(m.Blocks.Count)];
        byte[] copy = m.Data.AsSpan(block.Offset, block.End - block.Offset).ToArray();
        int times = 1 + r.Next(r.OneIn(8) ? 64 : 2);
        List<byte> repeated = [];
        for (int i = 0; i < times && repeated.Count < c.MaxLength; i++)
        {
            repeated.AddRange(copy);
        }

        m.Data = StructureBytes.Splice(m.Data, block.End, 0, [.. repeated]);
        return true;
    }

    private static bool SwapBlocks(GifModel m, MutationContext c)
    {
        int index = c.Random.Next(Math.Max(1, m.Blocks.Count));
        if (index + 1 >= m.Blocks.Count)
        {
            return false;
        }

        GifModel.Block first = m.Blocks[index];
        GifModel.Block second = m.Blocks[index + 1];
        byte[] swapped = new byte[second.End - first.Offset];
        m.Data.AsSpan(second.Offset, second.End - second.Offset).CopyTo(swapped);
        m.Data.AsSpan(first.Offset, first.End - first.Offset).CopyTo(swapped.AsSpan(second.End - second.Offset));
        swapped.CopyTo(m.Data.AsSpan(first.Offset));
        return true;
    }

    /// <summary>Inserts an extension (graphic control, comment, application, plain text, unknown) or a stray introducer byte.</summary>
    private static bool InsertBlock(GifModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        byte[] block;
        switch (r.Next(6))
        {
            case 0:
                block = [0x21, 0xF9, 0x04, (byte)r.Next(256), (byte)r.Next(256), (byte)r.Next(256), (byte)r.Next(256), 0x00];
                break;
            case 1:
                block = [0x21, 0xFE, 0x03, (byte)'a', (byte)'b', (byte)'c', 0x00];
                break;
            case 2:
                block = [0x21, 0xFF, 0x0B, .. "NETSCAPE2.0"u8, 0x03, 0x01, (byte)r.Next(256), (byte)r.Next(256), 0x00];
                break;
            case 3:
                block = [0x21, 0x01, 0x0C, .. StructureBytes.RandomBytes(r, 12), 0x02, (byte)'h', (byte)'i', 0x00];
                break;
            case 4:
                block = [0x21, (byte)StructureBytes.Boundary(r, 8), .. StructureBytes.RandomBytes(r, r.Next(8)), 0x00];
                break;
            default:
                block = [(byte)StructureBytes.Boundary(r, 8)];
                break;
        }

        int position = m.Blocks.Count == 0 || r.OneIn(8) ? m.Data.Length : m.Blocks[r.Next(m.Blocks.Count)].Offset;
        m.Data = StructureBytes.Splice(m.Data, position, 0, block);
        return true;
    }

    /// <summary>Cuts the file inside a block, or drops the trailer.</summary>
    private static bool Truncate(GifModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        int cut;
        if (m.Blocks.Count == 0 || r.OneIn(4))
        {
            cut = m.Data[^1] == 0x3B ? m.Data.Length - 1 : 13 + r.Next(Math.Max(1, m.Data.Length - 13));
        }
        else
        {
            GifModel.Block block = m.Blocks[r.Next(m.Blocks.Count)];
            cut = block.Offset + r.Next(Math.Max(1, block.End - block.Offset));
        }

        if (cut >= m.Data.Length || cut < 6)
        {
            return false;
        }

        m.Data = m.Data[..cut];
        return true;
    }
}

// ---------------------------------------------------------------------------------------------------------------------------------
// TIFF
// ---------------------------------------------------------------------------------------------------------------------------------

/// <summary>The image file directories of a TIFF file, found from the header, the next-directory links and the sub-directory pointers.</summary>
internal sealed class TiffModel : IStructureModel
{
    private const int MaxDirectories = 16;

    private static readonly ushort[] s_pointerTags = [330, 34665, 34853, 40965];

    private TiffModel(byte[] data, bool bigEndian)
    {
        Data = data;
        BigEndian = bigEndian;
        Reparse();
    }

    /// <summary>A directory: its offset, the number of entries that the count field gives and the number that lie inside the file.</summary>
    internal readonly record struct Ifd(int Offset, int Count, int Fitting);

    public byte[] Data { get; set; }

    public bool BigEndian { get; }

    public List<Ifd> Directories { get; } = [];

    public static TiffModel? TryCreate(byte[] data)
    {
        if (data.Length < 8)
        {
            return null;
        }

        if (data[0] == 'I' && data[1] == 'I')
        {
            return new TiffModel(data, bigEndian: false);
        }

        return data[0] == 'M' && data[1] == 'M' ? new TiffModel(data, bigEndian: true) : null;
    }

    /// <summary>The size in bytes of a value of a TIFF field type, or 0 for an unknown type.</summary>
    public static int TypeSize(uint type)
    {
        return type switch
        {
            1 or 2 or 6 or 7 => 1,
            3 or 8 => 2,
            4 or 9 or 11 or 13 => 4,
            5 or 10 or 12 or 16 or 17 or 18 => 8,
            _ => 0,
        };
    }

    public uint U32(int offset)
    {
        return StructureBytes.U32(Data, offset, BigEndian);
    }

    public ushort U16(int offset)
    {
        return StructureBytes.U16(Data, offset, BigEndian);
    }

    public void Put(int offset, int size, uint value)
    {
        StructureBytes.Put(Data, offset, size, value, BigEndian);
    }

    public void Reparse()
    {
        Directories.Clear();
        Queue<long> pending = new();
        HashSet<long> seen = [];
        pending.Enqueue(U32(4));
        while (pending.Count > 0 && Directories.Count < MaxDirectories)
        {
            long offset = pending.Dequeue();
            if (!seen.Add(offset) || !StructureBytes.Fits(Data.Length, offset, 2))
            {
                continue;
            }

            int start = (int)offset;
            int count = U16(start);
            int fitting = (int)Math.Min(count, Math.Max(0, (Data.Length - start - 2) / 12));
            Directories.Add(new Ifd(start, count, fitting));
            if (StructureBytes.Fits(Data.Length, start + 2L + (12L * count), 4))
            {
                pending.Enqueue(U32(start + 2 + (12 * count)));
            }

            for (int i = 0; i < fitting; i++)
            {
                int entry = start + 2 + (12 * i);
                if (Array.IndexOf(s_pointerTags, U16(entry)) >= 0 && U16(entry + 2) is 4 or 13 && U32(entry + 4) == 1)
                {
                    pending.Enqueue(U32(entry + 8));
                }
            }
        }
    }

    public static int EntryOffset(Ifd directory, int index)
    {
        return directory.Offset + 2 + (12 * index);
    }
}

internal static class TiffOperations
{
    public static readonly StructureOperation<TiffModel>[] All =
    [
        ByteOrder,
        Magic,
        FirstDirectoryOffset,
        EntryCount,
        EntryField,
        NextDirectory,
        DeleteEntry,
        DuplicateEntry,
        SwapEntries,
        AddPointerEntry,
        ValueBytes,
        Truncate,
    ];

    /// <summary>The tags of the baseline, extension and sub-directory pointers that readers act on.</summary>
    private static readonly ushort[] s_tags =
    [
        254, 255, 256, 257, 258, 259, 262, 266, 269, 270, 271, 272, 273, 274, 277, 278, 279, 280, 281, 282, 283, 284, 285, 286, 287, 288, 289,
        296, 305, 306, 315, 316, 317, 320, 322, 323, 324, 325, 330, 338, 339, 513, 514, 519, 520, 700, 33432, 34665, 34675, 34853, 40965,
    ];

    private static readonly ushort[] s_pointerTags = [330, 34665, 34853, 40965, 273, 324, 513, 519];

    private static bool ByteOrder(TiffModel m, MutationContext c)
    {
        m.Data[0] = m.Data[1] = (byte)(m.BigEndian ? 'I' : 'M');
        return true;
    }

    private static bool Magic(TiffModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        m.Put(2, 2, StructureBytes.Boundary(r, 16, [42, 43, 0, 0x2A00, 0x4949, 0xFFFF]));
        return true;
    }

    private static bool FirstDirectoryOffset(TiffModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        uint length = (uint)m.Data.Length;
        m.Put(4, 4, StructureBytes.Boundary(r, 32, [0, 1, 4, 6, 7, 8, length, length - 1, length - 2, length + 1, 0xFFFFFFFF]));
        return true;
    }

    private static bool EntryCount(TiffModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        if (m.Directories.Count == 0)
        {
            return false;
        }

        TiffModel.Ifd directory = m.Directories[r.Next(m.Directories.Count)];
        uint count = (uint)directory.Count;
        m.Put(directory.Offset, 2, StructureBytes.Boundary(r, 16, [0, 1, count + 1, unchecked(count - 1), 0xFFFF, 0x7FFF, 0x100]));
        return true;
    }

    /// <summary>The tag, type, count or value (offset) field of an entry.</summary>
    private static bool EntryField(TiffModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        if (!TryPickEntry(m, r, out TiffModel.Ifd directory, out int index))
        {
            return false;
        }

        int entry = TiffModel.EntryOffset(directory, index);
        uint length = (uint)m.Data.Length;
        switch (r.Next(4))
        {
            case 0:
                m.Put(entry, 2, r.OneIn(4) ? StructureBytes.Boundary(r, 16) : StructureBytes.Pick(r, s_tags));
                break;
            case 1:
                m.Put(entry + 2, 2, StructureBytes.Boundary(r, 16, [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18]));
                break;
            case 2:
                m.Put(entry + 4, 4, StructureBytes.Boundary(r, 32, [0, 1, 2, 3, 4, 0x40000000, 0x7FFFFFFF, 0xFFFFFFFF, length]));
                break;
            default:
                uint other = (uint)m.Directories[r.Next(m.Directories.Count)].Offset;
                m.Put(entry + 8, 4, StructureBytes.Boundary(r, 32, [0, 4, 8, (uint)directory.Offset, other, length, length - 1, length - 4, length + 1, 0xFFFFFFFF]));
                break;
        }

        return true;
    }

    /// <summary>The link to the next directory: none, the directory itself, the first directory (a cycle) or somewhere else.</summary>
    private static bool NextDirectory(TiffModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        if (m.Directories.Count == 0)
        {
            return false;
        }

        TiffModel.Ifd directory = m.Directories[r.Next(m.Directories.Count)];
        int offset = directory.Offset + 2 + (12 * directory.Count);
        if (!StructureBytes.Fits(m.Data.Length, offset, 4))
        {
            return false;
        }

        uint length = (uint)m.Data.Length;
        m.Put(offset, 4, StructureBytes.Boundary(r, 32, [0, (uint)directory.Offset, (uint)m.Directories[0].Offset, (uint)directory.Offset + 2, length, 0xFFFFFFFF, 8]));
        return true;
    }

    private static bool DeleteEntry(TiffModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        if (!TryPickEntry(m, r, out TiffModel.Ifd directory, out int index))
        {
            return false;
        }

        m.Data = StructureBytes.Splice(m.Data, TiffModel.EntryOffset(directory, index), 12, []);
        if (!r.OneIn(4) && directory.Count > 0)
        {
            m.Put(directory.Offset, 2, (uint)directory.Count - 1);
        }

        return true;
    }

    private static bool DuplicateEntry(TiffModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        if (!TryPickEntry(m, r, out TiffModel.Ifd directory, out int index))
        {
            return false;
        }

        int entry = TiffModel.EntryOffset(directory, index);
        byte[] copy = m.Data.AsSpan(entry, 12).ToArray();
        m.Data = StructureBytes.Splice(m.Data, entry + 12, 0, copy);
        if (!r.OneIn(4))
        {
            m.Put(directory.Offset, 2, (uint)directory.Count + 1);
        }

        return true;
    }

    /// <summary>Swaps two entries of a directory: tags out of ascending order.</summary>
    private static bool SwapEntries(TiffModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        if (!TryPickEntry(m, r, out TiffModel.Ifd directory, out int first) || directory.Fitting < 2)
        {
            return false;
        }

        int second = r.Next(directory.Fitting);
        int a = TiffModel.EntryOffset(directory, first);
        int b = TiffModel.EntryOffset(directory, second);
        byte[] copy = m.Data.AsSpan(a, 12).ToArray();
        m.Data.AsSpan(b, 12).CopyTo(m.Data.AsSpan(a, 12));
        copy.CopyTo(m.Data.AsSpan(b, 12));
        return true;
    }

    /// <summary>Appends an entry that points to a directory (often to one that is already read: a cycle) or to strip data.</summary>
    private static bool AddPointerEntry(TiffModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        if (m.Directories.Count == 0)
        {
            return false;
        }

        TiffModel.Ifd directory = m.Directories[r.Next(m.Directories.Count)];
        byte[] entry = new byte[12];
        StructureBytes.Put(entry, 0, 2, StructureBytes.Pick(r, s_pointerTags), m.BigEndian);
        StructureBytes.Put(entry, 2, 2, r.OneIn(4) ? 3u : 4u, m.BigEndian);
        StructureBytes.Put(entry, 4, 4, 1, m.BigEndian);
        StructureBytes.Put(entry, 8, 4, (uint)m.Directories[r.Next(m.Directories.Count)].Offset, m.BigEndian);
        m.Data = StructureBytes.Splice(m.Data, directory.Offset + 2 + (12 * directory.Fitting), 0, entry);
        if (!r.OneIn(4))
        {
            m.Put(directory.Offset, 2, (uint)directory.Count + 1);
        }

        return true;
    }

    /// <summary>Changes bytes of the data that an entry points to (a value larger than four bytes), by the byte order of the file.</summary>
    private static bool ValueBytes(TiffModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        if (!TryPickEntry(m, r, out TiffModel.Ifd directory, out int index))
        {
            return false;
        }

        int entry = TiffModel.EntryOffset(directory, index);
        long size = (long)TiffModel.TypeSize(m.U16(entry + 2)) * m.U32(entry + 4);
        long offset = m.U32(entry + 8);
        if (size <= 4 || !StructureBytes.Fits(m.Data.Length, offset, 1))
        {
            return false;
        }

        long available = Math.Min(Math.Min(size, 256), m.Data.Length - offset);
        int fieldSize = available >= 4 && r.OneIn(2) ? 4 : available >= 2 && r.OneIn(2) ? 2 : 1;
        int position = (int)offset + r.Next((int)available - fieldSize + 1);
        m.Put(position, fieldSize, StructureBytes.Boundary(r, fieldSize * 8));
        return true;
    }

    private static bool Truncate(TiffModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        int cut;
        if (m.Directories.Count == 0 || r.OneIn(3))
        {
            cut = 8 + r.Next(Math.Max(1, m.Data.Length - 8));
        }
        else
        {
            TiffModel.Ifd directory = m.Directories[r.Next(m.Directories.Count)];
            cut = directory.Offset + r.Next(Math.Max(1, 2 + (12 * directory.Fitting)));
        }

        if (cut >= m.Data.Length || cut < 4)
        {
            return false;
        }

        m.Data = m.Data[..cut];
        return true;
    }

    private static bool TryPickEntry(TiffModel m, FuzzRandom r, out TiffModel.Ifd directory, out int index)
    {
        directory = default;
        index = 0;
        List<TiffModel.Ifd> candidates = [.. m.Directories.Where(static d => d.Fitting > 0)];
        if (candidates.Count == 0)
        {
            return false;
        }

        directory = candidates[r.Next(candidates.Count)];
        index = r.Next(directory.Fitting);
        return true;
    }
}

// ---------------------------------------------------------------------------------------------------------------------------------
// BMP
// ---------------------------------------------------------------------------------------------------------------------------------

/// <summary>A bitmap file: file header, info header and pixel data.</summary>
internal sealed class BmpModel : IStructureModel
{
    private BmpModel(byte[] data)
    {
        Data = data;
    }

    public byte[] Data { get; set; }

    public static BmpModel? TryCreate(byte[] data)
    {
        return data.Length >= 26 && data[0] == 'B' && data[1] == 'M' ? new BmpModel(data) : null;
    }
}

internal static class BmpOperations
{
    public static readonly StructureOperation<BmpModel>[] All = [HeaderField, Truncate, Grow];

    /// <summary>The fields of the file header, of BITMAPINFOHEADER and of the V4 and V5 headers (offset, size).</summary>
    private static readonly (int Offset, int Size)[] s_fields =
    [
        (2, 4), (6, 2), (8, 2), (10, 4), (14, 4), (18, 4), (22, 4), (26, 2), (28, 2), (30, 4), (34, 4), (38, 4), (42, 4), (46, 4), (50, 4),
        (54, 4), (58, 4), (62, 4), (66, 4), (70, 4), (122, 4), (126, 4),
    ];

    private static bool HeaderField(BmpModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        (int offset, int size) = StructureBytes.Pick(r, s_fields);
        if (!StructureBytes.Fits(m.Data.Length, offset, size))
        {
            return false;
        }

        uint length = (uint)m.Data.Length;
        uint value = StructureBytes.Boundary(
            r,
            size * 8,
            [length, length + 1, unchecked(length - 1), 12, 14, 40, 52, 56, 64, 108, 124, 54, 0x7FFFFFFF, 0x80000000, 0xFFFFFFFF, 1, 4, 8, 16, 24, 32, 3, 6, 11, 13]);
        StructureBytes.Put(m.Data, offset, size, value, bigEndian: false);
        return true;
    }

    private static bool Truncate(BmpModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        int pixels = (int)Math.Min(StructureBytes.U32(m.Data, 10, bigEndian: false), m.Data.Length);
        int cut = r.Next(4) switch
        {
            0 => pixels,
            1 => 2 + r.Next(Math.Max(1, pixels - 2)),
            2 => m.Data.Length - 1,
            _ => pixels + r.Next(Math.Max(1, m.Data.Length - pixels)),
        };
        if (cut >= m.Data.Length || cut < 2)
        {
            return false;
        }

        m.Data = m.Data[..cut];
        return true;
    }

    private static bool Grow(BmpModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        m.Data = StructureBytes.Splice(m.Data, m.Data.Length, 0, StructureBytes.RandomBytes(r, 1 + r.Next(256)));
        return true;
    }
}
