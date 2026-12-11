// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Text.Embedding;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// The seeds and tokens of the Embedded OpenType and MicroType Express targets (T12.21.04, FR-LYT-435, TR-LYT-002): EOT files with
/// plain, XOR-obfuscated and MicroType Express font data, MicroType Express files from an independent test encoder (copies, run
/// lengths, stored device metrics, version 1), and decompression bombs.
/// </summary>
internal static class EotGrammar
{
    public static IReadOnlyList<string> Dictionary { get; } =
    [
        "LP", "\0\0\u0001\0", "\u0001\0\u0002\0", "\u0002\0\u0002\0", "\u0004\0\0\0", "\0\0\0\u0010", "ÿÿÿÿ", "\0\0\0\0", "\0\u0001\0\0",
        "OTTO", "true", "ttcf", "head", "glyf", "loca", "cvt ", "hdmx", "VDMX",
    ];
}

/// <summary>
/// Embedded OpenType: <see cref="EotCodec.Decode(ReadOnlySpan{byte}, IDiagnosticsSink?)"/>, which reads the header with its names and
/// the EUDC block, undoes the XOR obfuscation and hands compressed data to the MicroType Express decoder.
/// </summary>
internal sealed class EotTarget : IFuzzTarget
{
    private static readonly Lazy<IReadOnlyList<ReadOnlyMemory<byte>>> s_seeds = new(CreateSeeds);

    public string Name => "eot";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Bytes;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds => s_seeds.Value;

    public IReadOnlyList<string> Dictionary => EotGrammar.Dictionary;

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        var sink = new CollectingDiagnosticsSink(16);
        EotFont eot = EotCodec.Decode(input, sink);
        FuzzRunResult font = FontContainers.Judge(eot.FontData.Span, rebuilt: eot.IsCompressed);
        string kind = eot.IsCompressed ? "mtx" : eot.IsObfuscated ? "xor" : "plain";
        string outcome = sink.Count > 0 || sink.DroppedCount > 0 ? kind + "-repaired" : kind;
        return font with { Outcome = outcome, Digest = Digest(eot, font.Digest) };
    }

    private static string Digest(EotFont eot, string? fontDigest)
    {
        string eudc = Convert.ToHexString(SHA256.HashData(eot.EudcFontData.Span));
        return string.Create(
            CultureInfo.InvariantCulture,
            $"{fontDigest}|{eot.Version}|{(uint)eot.Flags}|{eot.FsType}|{eot.Weight}|{eot.FamilyName}|{eot.StyleName}|{eot.VersionName}|{eot.FullName}|{eot.RootString}|{eot.EudcCodePage}|{eot.EudcFlags}|{eudc}");
    }

    private static IReadOnlyList<ReadOnlyMemory<byte>> CreateSeeds()
    {
        ReadOnlySpan<byte> sfnt = FontSeedData.Sfnt.Span;
        byte[] truncated = EotCodec.Encode(sfnt);
        BinaryPrimitives.WriteUInt32LittleEndian(truncated, uint.MaxValue);
        BinaryPrimitives.WriteUInt32LittleEndian(truncated.AsSpan(4), uint.MaxValue);
        return
        [
            EotCodec.Encode(sfnt),
            EotCodec.Encode(sfnt, new EotEncodeOptions { IsSubset = true }),
            FontContainers.EotFile(sfnt, EotAttributes.XorEncryptData, xor: true),
            FontContainers.EotFile(FontSeedData.MtxDefault.Span, EotAttributes.Compressed, xor: false),
            FontContainers.EotFile(FontSeedData.MtxRunLength.Span, EotAttributes.Compressed | EotAttributes.XorEncryptData, xor: true),
            FontContainers.EotFile(FontSeedData.MtxStoredMetrics.Span, EotAttributes.Compressed, xor: false),

            // Sizes beyond the data: EOTSize and FontDataSize of 4 GiB less one.
            truncated,

            // MicroType Express data that declares 16 MiB in each block.
            FontContainers.EotFile(MtxTarget.DeclaredBomb(), EotAttributes.Compressed, xor: false),

            // MicroType Express data that expands 4,000 zeros per block through the run-length pre-pass.
            FontContainers.EotFile(FontSeedData.MtxRunBomb.Span, EotAttributes.Compressed, xor: false),
        ];
    }
}

/// <summary>MicroType Express: <see cref="MtxDecoder.Decode(ReadOnlySpan{byte}, IDiagnosticsSink?)"/>, which decompresses three LZCOMP blocks and rebuilds the compact tables.</summary>
internal sealed class MtxTarget : IFuzzTarget
{
    private static readonly Lazy<IReadOnlyList<ReadOnlyMemory<byte>>> s_seeds = new(CreateSeeds);

    public string Name => "mtx";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Bytes;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds => s_seeds.Value;

    public IReadOnlyList<string> Dictionary => EotGrammar.Dictionary;

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        var sink = new CollectingDiagnosticsSink(16);
        byte[] font = MtxDecoder.Decode(input, sink);
        return Repaired(FontContainers.Judge(font), sink);
    }

    /// <summary>
    /// Gets a file whose three blocks each declare an LZCOMP length of 16,777,215 bytes in 4 bytes: a bomb that only a check of the
    /// declared size against the size of the data stops.
    /// </summary>
    /// <returns>The file.</returns>
    public static byte[] DeclaredBomb()
    {
        byte[] block = [0x7F, 0xFF, 0xFF, 0x80];
        return FontContainers.MtxFile(3, block, block, block);
    }

    /// <summary>Marks a result as repaired when the decoder reported a repair.</summary>
    /// <param name="result">The result.</param>
    /// <param name="sink">The sink that the decoder reported to.</param>
    /// <returns>The result with the outcome <c>ok</c> or <c>ok-repaired</c>.</returns>
    public static FuzzRunResult Repaired(FuzzRunResult result, CollectingDiagnosticsSink sink)
    {
        return result with { Outcome = sink.Count > 0 || sink.DroppedCount > 0 ? TextInput.Ok + "-repaired" : TextInput.Ok };
    }

    private static IReadOnlyList<ReadOnlyMemory<byte>> CreateSeeds()
    {
        byte[] block = [0xFF, 0xFF, 0xFF];
        return
        [
            FontSeedData.MtxDefault,
            FontSeedData.MtxRunLength,
            FontSeedData.MtxVersion1,
            FontSeedData.MtxStoredMetrics,

            // Three blocks that declare 16 MiB each, in version 3 (with the run-length flag) and in version 1 (without).
            DeclaredBomb(),
            FontContainers.MtxFile(1, block, block, block),

            // 4,000 zeros per block through the run-length pre-pass.
            FontSeedData.MtxRunBomb,

            // The first 100 bytes of a font: the second and third block start outside the data.
            FontSeedData.MtxDefault[..100],
        ];
    }
}

/// <summary>
/// MicroType Express with the LZCOMP layer taken off, so that the fuzzer mutates the compact tables, the push data and the glyph
/// programs that the decoder rebuilds the font from, instead of the compressed bit streams: see <see cref="MtxBlocksLayout"/>.
/// </summary>
internal sealed class MtxBlocksTarget : IFuzzTarget
{
    private static readonly Lazy<IReadOnlyList<ReadOnlyMemory<byte>>> s_seeds = new(CreateSeeds);

    public string Name => "mtx-blocks";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Bytes;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds => s_seeds.Value;

    public IReadOnlyList<string> Dictionary => EotGrammar.Dictionary;

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        var sink = new CollectingDiagnosticsSink(16);
        byte[] font = MtxDecoder.Decode(MtxBlocksLayout.Compress(input), sink);
        return MtxTarget.Repaired(FontContainers.Judge(font), sink);
    }

    private static IReadOnlyList<ReadOnlyMemory<byte>> CreateSeeds()
    {
        return
        [
            FontSeedData.MtxBlocksDefault,
            FontSeedData.MtxBlocksStoredMetrics,
            FontSeedData.MtxBlocksVersion1,
            FontSeedData.MtxBlocksRunLength,

            // Version 3 with three empty blocks.
            new byte[] { 3, 0, 0, 0, 0 },
        ];
    }
}

/// <summary>
/// The input of the <c>mtx-blocks</c> target: a byte with the version in the low seven bits and the run-length flag of the three
/// LZCOMP blocks in the high bit, the 16-bit big-endian lengths of the first and second block, then the three blocks as they are
/// before LZCOMP (the third block is the rest). The target compresses each block with a literals-only LZCOMP writer and decodes the
/// MicroType Express file it writes behind the usual 10-byte header.
/// </summary>
internal static class MtxBlocksLayout
{
    /// <summary>Makes a MicroType Express file from an input in this layout.</summary>
    /// <param name="input">The input.</param>
    /// <returns>The file.</returns>
    public static byte[] Compress(ReadOnlySpan<byte> input)
    {
        if (input.Length < 5)
        {
            return FontContainers.MtxFile(input.IsEmpty ? (byte)0 : input[0], [], [], []);
        }

        byte version = (byte)(input[0] & 0x7F);
        bool runLength = (input[0] & 0x80) != 0;
        ReadOnlySpan<byte> rest = input[5..];
        int first = Math.Min(BinaryPrimitives.ReadUInt16BigEndian(input[1..]), rest.Length);
        int second = Math.Min(BinaryPrimitives.ReadUInt16BigEndian(input[3..]), rest.Length - first);

        // The decoder reads the flag from version 2 on (and rejects a version of 0 or above 3 before it reads a block).
        bool hasFlag = version != 1;
        return FontContainers.MtxFile(
            version,
            LzcompLiterals.Encode(rest[..first], hasFlag, runLength),
            LzcompLiterals.Encode(rest.Slice(first, second), hasFlag, runLength),
            LzcompLiterals.Encode(rest[(first + second)..], hasFlag, runLength));
    }
}

/// <summary>
/// An LZCOMP writer that writes every byte as a literal (W3C Member Submission "MicroType Express (MTX) Font Format", section 3.3 and
/// appendix C): the run-length flag, the 24-bit length, then one symbol per byte of the adaptive Huffman tree of the symbols, which
/// starts and adapts as the tree of the decoder does.
/// </summary>
internal static class LzcompLiterals
{
    private const int ChunkBits = 3;
    private const int LiteralCount = 256;

    /// <summary>Compresses a block.</summary>
    /// <param name="data">The block.</param>
    /// <param name="hasRunLengthFlag">Whether to write the run-length flag (MicroType Express versions 2 and 3).</param>
    /// <param name="runLength">The value of the flag: the decoder takes the block as run-length coded.</param>
    /// <returns>The compressed block; nothing for an empty block.</returns>
    public static byte[] Encode(ReadOnlySpan<byte> data, bool hasRunLengthFlag, bool runLength)
    {
        if (data.IsEmpty)
        {
            return [];
        }

        var bits = new BitWriter();
        if (hasRunLengthFlag)
        {
            bits.Write(runLength ? 1 : 0, 1);
        }

        bits.Write(data.Length, 24);
        int ranges = 1;
        while ((1L << (ChunkBits * ranges)) < data.Length)
        {
            ranges++;
        }

        // The symbols are the literals, the copy commands of every distance range and the three one-byte copies DUP2, DUP4 and DUP6.
        var symbols = new HuffmanWriter(LiteralCount + ((1 << ChunkBits) * ranges) + 3);
        foreach (byte value in data)
        {
            symbols.Write(bits, value);
        }

        return bits.ToArray();
    }

    /// <summary>Writes bits, most significant first.</summary>
    private sealed class BitWriter
    {
        private readonly List<byte> _bytes = [];
        private int _buffer;
        private int _count;

        public void Write(long value, int count)
        {
            for (int i = count - 1; i >= 0; i--)
            {
                _buffer = (_buffer << 1) | (int)((value >> i) & 1);
                if (++_count == 8)
                {
                    _bytes.Add((byte)_buffer);
                    _buffer = 0;
                    _count = 0;
                }
            }
        }

        public byte[] ToArray()
        {
            byte[] bytes = [.. _bytes];
            if (_count == 0)
            {
                return bytes;
            }

            return [.. bytes, (byte)(_buffer << (8 - _count))];
        }
    }

    /// <summary>
    /// The adaptive Huffman tree of the sample code (AHUFF), for writing: node 1 is the root, the leaves start at the number of symbols,
    /// and after each symbol the weights from its leaf to the root grow by one, a node first swapping with the lowest-numbered node of
    /// its weight.
    /// </summary>
    private sealed class HuffmanWriter
    {
        private readonly int[] _parent;
        private readonly int[] _left;
        private readonly int[] _right;
        private readonly int[] _symbol;
        private readonly int[] _weight;
        private readonly int[] _leaf;

        public HuffmanWriter(int range)
        {
            int size = 2 * range;
            _parent = new int[size];
            _left = new int[size];
            _right = new int[size];
            _symbol = new int[size];
            _weight = new int[size];
            _leaf = new int[range];
            Array.Fill(_symbol, -1);
            for (int node = 2; node < size; node++)
            {
                _parent[node] = node / 2;
                _weight[node] = 1;
            }

            for (int node = 1; node < range; node++)
            {
                _left[node] = 2 * node;
                _right[node] = (2 * node) + 1;
            }

            for (int s = 0; s < range; s++)
            {
                _symbol[range + s] = s;
                _leaf[s] = range + s;
            }

            for (int node = range - 1; node >= 1; node--)
            {
                _weight[node] = _weight[2 * node] + _weight[(2 * node) + 1];
            }

            if (range > LiteralCount && range < 2 * LiteralCount)
            {
                // The symbol tree favours the first two copy symbols, DUP2 and DUP4.
                Increment(LiteralCount);
                Increment(LiteralCount + 1);
                for (int i = 0; i < 12; i++)
                {
                    Increment(range - 3);
                }

                for (int i = 0; i < 6; i++)
                {
                    Increment(range - 2);
                }
            }
            else
            {
                for (int pass = 0; pass < 2; pass++)
                {
                    for (int s = 0; s < range; s++)
                    {
                        Increment(s);
                    }
                }
            }
        }

        public void Write(BitWriter bits, int symbol)
        {
            var path = new Stack<int>();
            for (int node = _leaf[symbol]; node != 1; node = _parent[node])
            {
                path.Push(_right[_parent[node]] == node ? 1 : 0);
            }

            while (path.Count > 0)
            {
                bits.Write(path.Pop(), 1);
            }

            Increment(symbol);
        }

        private void Increment(int symbol)
        {
            int node = _leaf[symbol];
            while (node != 1)
            {
                int weight = _weight[node];
                int first = node;
                while (_weight[first - 1] == weight)
                {
                    first--;
                }

                if (first != node && first > 1)
                {
                    Exchange(node, first);
                    node = first;
                }

                _weight[node] = weight + 1;
                node = _parent[node];
            }

            _weight[1]++;
        }

        private void Exchange(int a, int b)
        {
            (_left[a], _left[b]) = (_left[b], _left[a]);
            (_right[a], _right[b]) = (_right[b], _right[a]);
            (_symbol[a], _symbol[b]) = (_symbol[b], _symbol[a]);
            (_weight[a], _weight[b]) = (_weight[b], _weight[a]);
            foreach (int node in (ReadOnlySpan<int>)[a, b])
            {
                if (_symbol[node] < 0)
                {
                    _parent[_left[node]] = node;
                    _parent[_right[node]] = node;
                }
                else
                {
                    _leaf[_symbol[node]] = node;
                }
            }
        }
    }
}
