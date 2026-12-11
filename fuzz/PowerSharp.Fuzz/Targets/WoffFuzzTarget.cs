// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using PowerSharp.Text.Embedding;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// The seeds and tokens of the WOFF 1.0 and WOFF 2.0 targets (T12.21.04, FR-LYT-435, TR-LYT-002): valid files from the codecs' own
/// encoders and from independent test encoders (a transformed <c>glyf</c> and <c>hmtx</c>, a collection), and decompression bombs.
/// </summary>
/// <remarks>
/// The decoders bound every allocation by <c>Font.MaxDecompressedSize</c>, which is at most 100 times the compressed size, so a bomb
/// of this size (below the 4,096 bytes of the engine's input length) is rejected before anything large is allocated; the seeds make
/// sure that the fuzzer starts at each of the limits: a declared size beyond the limit, a stream that inflates to more than the
/// declared size, a ratio beyond 100 and a table directory with hundreds of entries.
/// </remarks>
internal static class WoffGrammar
{
    public static IReadOnlyList<string> Dictionary { get; } =
    [
        "wOFF", "wOF2", "ttcf", "OTTO", "true", "glyf", "loca", "head", "hhea", "hmtx", "maxp", "cmap", "name", "OS/2", "post", "CFF ",
        "GSUB", "GPOS", "GDEF", "DSIG", "\0\u0001\0\0", "\u0001\0\0\0", "\0\0\0\0", "ÿÿÿÿ", "\u0080", "ÿ\u007F",
    ];

    /// <summary>The seed font with one table of 3,000 zeros, which compresses well and so is stored deflated.</summary>
    public static byte[] CompressibleFont()
    {
        List<(string Tag, byte[] Data)> tables = FontContainers.SeedTables();
        tables.Add(("Zapf", new byte[3000]));
        tables.Sort(static (a, b) => string.CompareOrdinal(a.Tag, b.Tag));
        return FontContainers.Sfnt(tables);
    }
}

/// <summary>WOFF 1.0: <see cref="WoffCodec.Decode"/>, which inflates the tables with zlib and rebuilds the sfnt.</summary>
internal sealed class WoffTarget : IFuzzTarget
{
    private const uint TrueType = 0x00010000;

    private static readonly Lazy<IReadOnlyList<ReadOnlyMemory<byte>>> s_seeds = new(CreateSeeds);

    public string Name => "woff";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Bytes;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds => s_seeds.Value;

    public IReadOnlyList<string> Dictionary => WoffGrammar.Dictionary;

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, PowerSharp.Primitives.Operations.OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        return FontContainers.Judge(WoffCodec.Decode(input));
    }

    private static IReadOnlyList<ReadOnlyMemory<byte>> CreateSeeds()
    {
        List<(string Tag, byte[] Stored, uint OriginalLength)> empty = [];
        for (int i = 0; i < 150; i++)
        {
            empty.Add(("t" + i.ToString("D3", System.Globalization.CultureInfo.InvariantCulture), [], 0));
        }

        return
        [
            WoffCodec.Encode(FontSeedData.Sfnt.Span),
            WoffCodec.Encode(WoffGrammar.CompressibleFont()),

            // A size beyond the limit, declared in the directory: 256 MiB from 64 compressed bytes.
            FontContainers.WoffFile(TrueType, [("glyf", FontContainers.ZlibZeros(64), 0x10000000)]),

            // A zlib stream of 3 million bytes in a table that declares 4,000: the inflater must stop at the declared size.
            FontContainers.WoffFile(TrueType, [("name", FontContainers.ZlibZeros(3_000_000), 4000)]),

            // A ratio of about 1,000 to 1, ten times what Font.MaxDecompressedSize allows.
            FontContainers.WoffFile(TrueType, [("glyf", FontContainers.ZlibZeros(3_400_000), 3_400_000)]),

            // 150 tables without data.
            FontContainers.WoffFile(TrueType, empty),
        ];
    }
}

/// <summary>WOFF 2.0 as a file: <see cref="Woff2Codec.Decode"/>, which decompresses the Brotli stream and rebuilds <c>glyf</c>, <c>loca</c> and <c>hmtx</c>.</summary>
internal sealed class Woff2Target : IFuzzTarget
{
    private const uint TrueType = 0x00010000;
    private const int NameTag = 5;
    private const int GlyfTag = 10;
    private const int LocaTag = 11;

    private static readonly Lazy<IReadOnlyList<ReadOnlyMemory<byte>>> s_seeds = new(CreateSeeds);

    public string Name => "woff2";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Bytes;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds => s_seeds.Value;

    public IReadOnlyList<string> Dictionary => WoffGrammar.Dictionary;

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, PowerSharp.Primitives.Operations.OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        return FontContainers.Judge(Woff2Codec.Decode(input));
    }

    private static IReadOnlyList<ReadOnlyMemory<byte>> CreateSeeds()
    {
        var options = new Woff2EncodeOptions { Quality = 5 };
        return
        [
            FontSeedData.Woff2Transformed,
            FontSeedData.Woff2ExplicitBoxes,
            FontSeedData.Woff2Collection,
            Woff2Codec.Encode(FontSeedData.Sfnt.Span, options),
            Woff2Codec.Encode(WoffGrammar.CompressibleFont(), options),
            ..Bombs(),
        ];
    }

    private static IEnumerable<ReadOnlyMemory<byte>> Bombs()
    {
        // A size beyond the limit, declared in the directory: 268 million bytes of 'name' from a 64-byte Brotli stream.
        var declared = new List<byte>();
        FontContainers.KnownEntry(declared, NameTag, 0, 0x0FFFFFFF);
        yield return FontContainers.Woff2File(TrueType, 1, [.. declared], FontContainers.BrotliZeros(64));

        // A Brotli stream of 8 MiB in a table that declares 1,024 bytes: the decoder must stop at the declared size.
        var overrun = new List<byte>();
        FontContainers.KnownEntry(overrun, NameTag, 0, 1024);
        yield return FontContainers.Woff2File(TrueType, 1, [.. overrun], FontContainers.BrotliZeros(8 * 1024 * 1024));

        // A transformed glyf table for 65,535 glyphs (about 139 KB) behind a stream of a few bytes: a ratio far beyond 100.
        byte[] glyf = FontContainers.ZeroGlyfTable(65535, 2 * 65535);
        var expansion = new List<byte>();
        FontContainers.KnownEntry(expansion, GlyfTag, 0, 0x00080000, (uint)glyf.Length);
        FontContainers.KnownEntry(expansion, LocaTag, 0, 4 * 65536, 0);
        yield return FontContainers.Woff2File(TrueType, 2, [.. expansion], FontContainers.BrotliZeros(glyf.Length));

        // 200 tables of one byte each, with arbitrary tags: a valid font with a long directory.
        var many = new List<byte>();
        for (int i = 0; i < 200; i++)
        {
            FontContainers.ArbitraryEntry(many, "a" + i.ToString("D3", System.Globalization.CultureInfo.InvariantCulture), 1);
        }

        yield return FontContainers.Woff2File(TrueType, 200, [.. many], FontContainers.BrotliZeros(200));
    }
}

/// <summary>
/// WOFF 2.0 with the Brotli layer taken off, so that the fuzzer mutates the streams that the decoder reads after decompression (the
/// transformed <c>glyf</c> streams, the <c>hmtx</c> flags, the collection directory) instead of the compressed bytes: see
/// <see cref="Woff2TablesLayout"/>.
/// </summary>
internal sealed class Woff2TablesTarget : IFuzzTarget
{
    private const uint TrueType = 0x00010000;
    private const int NameTag = 5;

    private static readonly Lazy<IReadOnlyList<ReadOnlyMemory<byte>>> s_seeds = new(CreateSeeds);

    public string Name => "woff2-tables";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Bytes;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds => s_seeds.Value;

    public IReadOnlyList<string> Dictionary => WoffGrammar.Dictionary;

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, PowerSharp.Primitives.Operations.OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        return FontContainers.Judge(Woff2Codec.Decode(Woff2TablesLayout.Compress(input)));
    }

    private static IReadOnlyList<ReadOnlyMemory<byte>> CreateSeeds()
    {
        // A directory that declares 268 million bytes in front of 64 bytes of data.
        var declared = new List<byte>();
        FontContainers.KnownEntry(declared, NameTag, 0, 0x0FFFFFFF);
        byte[] header = FontContainers.Woff2File(TrueType, 1, [.. declared], []);
        return
        [
            FontSeedData.Woff2TablesTransformed,
            FontSeedData.Woff2TablesExplicitBoxes,
            FontSeedData.Woff2TablesCollection,
            Woff2TablesLayout.Pack(header, new byte[64]),
        ];
    }
}

/// <summary>
/// The input of the <c>woff2-tables</c> target: a 16-bit big-endian length <c>n</c>, then the <c>n</c> bytes of a WOFF 2.0 file before
/// its Brotli stream (the header, the table directory and the collection directory), then the bytes that the Brotli stream holds when
/// it is decompressed (the tables as stored: transformed or not, one after the other). The target compresses the last part, writes
/// the length of the file and the length of the stream into the header, and decodes the result.
/// </summary>
internal static class Woff2TablesLayout
{
    /// <summary>The Brotli quality of the target: fast, and small enough for streams of a few kilobytes.</summary>
    private const int Quality = 4;

    private const int LengthOffset = 8;
    private const int CompressedSizeOffset = 20;

    /// <summary>Makes a WOFF 2.0 file from an input in this layout.</summary>
    /// <param name="input">The input.</param>
    /// <returns>The file.</returns>
    public static byte[] Compress(ReadOnlySpan<byte> input)
    {
        int head = 0;
        if (input.Length >= 2)
        {
            head = Math.Min(BinaryPrimitives.ReadUInt16BigEndian(input), input.Length - 2);
        }

        ReadOnlySpan<byte> header = input.Length >= 2 ? input.Slice(2, head) : [];
        ReadOnlySpan<byte> payload = input.Length >= 2 ? input[(2 + head)..] : input;
        byte[] brotli = FontContainers.Brotli(payload, Quality);
        byte[] file = new byte[header.Length + brotli.Length];
        header.CopyTo(file);
        brotli.CopyTo(file.AsSpan(header.Length));
        if (header.Length >= CompressedSizeOffset + 4)
        {
            BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(LengthOffset), (uint)file.Length);
            BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(CompressedSizeOffset), (uint)brotli.Length);
        }

        return file;
    }

    /// <summary>Makes an input in this layout from a header and directory and the data of the Brotli stream.</summary>
    /// <param name="headerAndDirectory">The bytes of a WOFF 2.0 file before the Brotli stream.</param>
    /// <param name="payload">The decompressed data.</param>
    /// <returns>The input.</returns>
    public static byte[] Pack(ReadOnlySpan<byte> headerAndDirectory, ReadOnlySpan<byte> payload)
    {
        byte[] input = new byte[2 + headerAndDirectory.Length + payload.Length];
        BinaryPrimitives.WriteUInt16BigEndian(input, (ushort)headerAndDirectory.Length);
        headerAndDirectory.CopyTo(input.AsSpan(2));
        payload.CopyTo(input.AsSpan(2 + headerAndDirectory.Length));
        return input;
    }
}
