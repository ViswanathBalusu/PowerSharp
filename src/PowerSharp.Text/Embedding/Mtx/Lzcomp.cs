// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;

namespace PowerSharp.Text.Embedding;

/// <summary>
/// Decompresses one LZCOMP block of a MicroType Express font (W3C Member Submission "MicroType Express (MTX) Font Format", section 3.3
/// and the sample code of appendix C; chapter 12 section 6.18.2, FR-LYT-355).
/// </summary>
/// <remarks>
/// <para>
/// A block is a bit stream, most significant bit first: a run-length flag (absent for MTX version 1), the 24-bit length of the
/// LZCOMP output, then symbols coded with three adaptive Huffman trees. The symbol tree codes literals (0 to 255), copy commands
/// (whose value also gives the first length bits and the number of 3-bit distance symbols) and the single-byte copies DUP2, DUP4 and
/// DUP6; the length tree codes further 2-bit length chunks behind a continue bit (0x4); the distance tree codes the 3-bit distance
/// chunks. Distances count to the tail of the copied string; a distance of 512 or more adds one to the length. The history starts with
/// the 7,168 preload bytes of the sample code, so copies can reach back before the first output byte. When the run-length flag is
/// set, the LZCOMP output is run-length coded: its first byte is the escape byte, an escape followed by 0 is the escape byte itself
/// and an escape followed by a count and a byte is that many copies of the byte.
/// </para>
/// <para>
/// The sample code's prose says that a set high bit of a length chunk stops the length; its code, which this decoder follows, stops on
/// a clear one. Every size is checked before it is allocated: the stated length and the run-length output count against
/// <c>Font.MaxDecompressedSize</c> through <see cref="MtxContext"/>. A symbol that reads past the block, a copy that starts before the
/// preload or ends after the stated length, and a length that cannot fit make the font unusable (PS1201).
/// </para>
/// </remarks>
internal static class Lzcomp
{
    /// <summary>The number of preload bytes in front of the history: 2 x 32 x 96 + 4 x 256.</summary>
    public const int PreloadLength = (2 * 32 * 96) + (4 * 256);

    /// <summary>The distance from which a copy is one byte longer than its coded length (<c>max_2Byte_Dist</c>).</summary>
    public const int LongDistance = 512;

    private const int ChunkBits = 3;
    private const int MinLength = 2;
    private const int ContinueBit = 0x4;
    private const int LiteralCount = 256;

    /// <summary>Decompresses one block.</summary>
    /// <param name="block">The compressed block.</param>
    /// <param name="hasRunLengthFlag"><see langword="false"/> for MTX version 1, whose blocks start without the run-length flag.</param>
    /// <param name="context">The budget and the diagnostics of the font being decoded.</param>
    /// <param name="blockOffset">The offset of the block in the MicroType Express data, for diagnostics.</param>
    /// <returns>The decompressed bytes. An empty block decompresses to nothing.</returns>
    public static ReadOnlyMemory<byte> Decompress(ReadOnlySpan<byte> block, bool hasRunLengthFlag, MtxContext context, long blockOffset)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (block.IsEmpty)
        {
            return ReadOnlyMemory<byte>.Empty;
        }

        var bits = new BitInput(block);
        bool runLength = hasRunLengthFlag && bits.ReadBit();
        var distances = new AdaptiveHuffmanTree(1 << ChunkBits);
        var lengths = new AdaptiveHuffmanTree(1 << ChunkBits);
        int length = (int)bits.ReadBits(24);
        if (bits.IsFaulted)
        {
            context.Fail(blockOffset, "An LZCOMP block of the MicroType Express data ends inside its header.");
        }

        // SetDistRange: the fewest 3-bit distance chunks whose range (8, 64, 512, ...) reaches the length; at most 8 for 24 bits.
        int ranges = 1;
        while ((1L << (ChunkBits * ranges)) < length)
        {
            ranges++;
        }

        int dup2 = LiteralCount + ((1 << ChunkBits) * ranges);
        int dup4 = dup2 + 1;
        int dup6 = dup2 + 2;
        context.Produce(length);
        byte[] window = new byte[PreloadLength + length];
        Preload(window);
        var symbols = new AdaptiveHuffmanTree(dup6 + 1);
        int position = PreloadLength;
        int end = PreloadLength + length;
        while (position < end)
        {
            int symbol = symbols.Read(ref bits);
            if (bits.IsFaulted)
            {
                Truncated(context, blockOffset);
            }

            if (symbol < LiteralCount)
            {
                window[position++] = (byte)symbol;
            }
            else if (symbol == dup2 || symbol == dup4 || symbol == dup6)
            {
                // The preload makes two to six bytes back valid even at the first output byte.
                window[position] = window[position - (2 * (symbol - dup2 + 1))];
                position++;
            }
            else
            {
                long copyLength = DecodeLength(symbol, ref bits, lengths, end - position, out int distanceRanges);
                long distance = DecodeDistance(ref bits, distances, distanceRanges);
                if (bits.IsFaulted)
                {
                    Truncated(context, blockOffset);
                }

                if (distance >= LongDistance)
                {
                    copyLength++;
                }

                long start = position - distance - copyLength + 1;
                if (copyLength > end - position || start < 0)
                {
                    context.Fail(blockOffset, string.Create(
                        CultureInfo.InvariantCulture,
                        $"An LZCOMP copy of {copyLength} bytes at distance {distance} reaches outside the history or past the stated length of {length} bytes."));
                }

                // Byte by byte: the source always lies before the destination, and a copy may overlap the bytes it writes.
                for (int j = 0; j < copyLength; j++)
                {
                    window[position] = window[start + j];
                    position++;
                }
            }
        }

        var output = new ReadOnlyMemory<byte>(window, PreloadLength, length);
        return runLength ? ExpandRuns(output.Span, context, blockOffset) : output;
    }

    /// <summary>Writes the preload of <c>InitializeModel</c>: the pairs (k, j) for k below 32 and j below 96, then each byte value four times.</summary>
    /// <param name="window">The history; at least <see cref="PreloadLength"/> bytes.</param>
    internal static void Preload(Span<byte> window)
    {
        int i = 0;
        for (int k = 0; k < 32; k++)
        {
            for (int j = 0; j < 96; j++)
            {
                window[i++] = (byte)k;
                window[i++] = (byte)j;
            }
        }

        for (int j = 0; j < 256; j++)
        {
            window[i++] = (byte)j;
            window[i++] = (byte)j;
            window[i++] = (byte)j;
            window[i++] = (byte)j;
        }
    }

    // DecodeLength: the copy symbol gives the number of distance chunks and the first 3-bit length chunk; further chunks come from the
    // length tree while the continue bit is set. Two bits of each chunk are length bits; the minimum length 2 is added at the end.
    private static long DecodeLength(int symbol, ref BitInput bits, AdaptiveHuffmanTree lengths, int remaining, out int distanceRanges)
    {
        int first = symbol - LiteralCount;
        distanceRanges = (first >> ChunkBits) + 1;
        int chunk = first & ((1 << ChunkBits) - 1);
        long value = 0;
        while (true)
        {
            value = (value << 2) | (uint)(chunk & ~ContinueBit);
            if ((chunk & ContinueBit) == 0 || bits.IsFaulted)
            {
                break;
            }

            if (value > remaining)
            {
                // Longer than anything that can follow; the caller rejects the copy.
                break;
            }

            chunk = lengths.Read(ref bits);
        }

        return value + MinLength;
    }

    private static long DecodeDistance(ref BitInput bits, AdaptiveHuffmanTree distances, int ranges)
    {
        long value = 0;
        for (int i = 0; i < ranges; i++)
        {
            value = (value << ChunkBits) | (uint)distances.Read(ref bits);
        }

        return value + 1;
    }

    // RUNLENGTHCOMP_SaveBytes over the whole LZCOMP output: the size is computed and checked first, then the bytes are written.
    private static byte[] ExpandRuns(ReadOnlySpan<byte> packed, MtxContext context, long blockOffset)
    {
        long size = 0;
        bool complete = Expand(packed, default, ref size);
        context.Produce(size);
        byte[] output = new byte[size];
        size = 0;
        Expand(packed, output, ref size);
        if (!complete)
        {
            context.Repair(blockOffset, "MTX", "The run-length data of an LZCOMP block ends inside an escape sequence; the incomplete sequence is ignored.");
        }

        return output;
    }

    // Runs the run-length state machine; with an empty output it only counts. Returns false when the data ends inside a sequence.
    private static bool Expand(ReadOnlySpan<byte> packed, Span<byte> output, ref long size)
    {
        if (packed.IsEmpty)
        {
            return true;
        }

        bool write = !output.IsEmpty;
        byte escape = packed[0];
        int i = 1;
        while (i < packed.Length)
        {
            byte value = packed[i++];
            if (value != escape)
            {
                if (write)
                {
                    output[(int)size] = value;
                }

                size++;
                continue;
            }

            if (i >= packed.Length)
            {
                return false;
            }

            int count = packed[i++];
            if (count == 0)
            {
                if (write)
                {
                    output[(int)size] = escape;
                }

                size++;
                continue;
            }

            if (i >= packed.Length)
            {
                return false;
            }

            byte repeated = packed[i++];
            if (write)
            {
                output.Slice((int)size, count).Fill(repeated);
            }

            size += count;
        }

        return true;
    }

    private static void Truncated(MtxContext context, long blockOffset)
    {
        context.Fail(blockOffset, "An LZCOMP block of the MicroType Express data ends before its stated length was produced.");
    }

    /// <summary>Reads bits most significant first (<c>BITIO</c> of the sample code); reading past the end sets <see cref="IsFaulted"/> and returns zero bits.</summary>
    internal ref struct BitInput
    {
        private readonly ReadOnlySpan<byte> _data;
        private int _index;
        private int _bitCount;
        private int _buffer;

        public BitInput(ReadOnlySpan<byte> data)
        {
            _data = data;
            _index = 0;
            _bitCount = 0;
            _buffer = 0;
            IsFaulted = false;
        }

        /// <summary>Gets a value indicating whether a read went past the end of the data.</summary>
        public bool IsFaulted { get; private set; }

        /// <summary>Reads one bit.</summary>
        /// <returns><see langword="true"/> for a set bit; <see langword="false"/> for a clear bit or past the end.</returns>
        public bool ReadBit()
        {
            if (_bitCount == 0)
            {
                if (_index >= _data.Length)
                {
                    IsFaulted = true;
                    return false;
                }

                _buffer = _data[_index++];
                _bitCount = 8;
            }

            _bitCount--;
            return ((_buffer >> _bitCount) & 1) != 0;
        }

        /// <summary>Reads a value of up to 32 bits, most significant bit first.</summary>
        /// <param name="count">The number of bits.</param>
        /// <returns>The value.</returns>
        public uint ReadBits(int count)
        {
            uint value = 0;
            for (int i = 0; i < count; i++)
            {
                value = (value << 1) | (ReadBit() ? 1u : 0u);
            }

            return value;
        }
    }

    /// <summary>
    /// The adaptive Huffman tree of the sample code (<c>AHUFF</c>): nodes in an array with the root at 1, every node at most as heavy
    /// as the one before it, and after each symbol the weights on its path are raised, swapping a node with the first node of equal
    /// weight to keep that order.
    /// </summary>
    internal sealed class AdaptiveHuffmanTree
    {
        private const int Root = 1;

        private readonly int[] _up;
        private readonly int[] _left;
        private readonly int[] _right;
        private readonly int[] _code;
        private readonly int[] _weight;
        private readonly int[] _symbolIndex;

        /// <summary>Initializes the tree for the symbols 0 to <paramref name="range"/> - 1 as <c>MTX_AHUFF_Create</c> does.</summary>
        /// <param name="range">The number of symbols, at least 2 and below 32,768.</param>
        public AdaptiveHuffmanTree(int range)
        {
            int nodes = 2 * range;
            _up = new int[nodes];
            _left = new int[nodes];
            _right = new int[nodes];
            _code = new int[nodes];
            _weight = new int[nodes];
            _symbolIndex = new int[range];
            for (int i = 2; i < nodes; i++)
            {
                _up[i] = i / 2;
                _weight[i] = 1;
            }

            for (int i = 1; i < range; i++)
            {
                _left[i] = 2 * i;
                _right[i] = (2 * i) + 1;
            }

            for (int i = 0; i < range; i++)
            {
                _code[i] = -1;
                _code[range + i] = i;
                _left[range + i] = -1;
                _right[range + i] = -1;
                _symbolIndex[i] = range + i;
            }

            // init_weight: every internal node weighs what its children weigh; children have higher indices than their parent.
            for (int i = range - 1; i >= Root; i--)
            {
                _weight[i] = _weight[_left[i]] + _weight[_right[i]];
            }

            if (range > 256 && range < 512)
            {
                // The symbol tree of LZCOMP: favour the first two copy symbols, DUP2 (range - 3) and DUP4 (range - 2).
                Update(_symbolIndex[256]);
                Update(_symbolIndex[257]);
                for (int i = 0; i < 12; i++)
                {
                    Update(_symbolIndex[range - 3]);
                }

                for (int i = 0; i < 6; i++)
                {
                    Update(_symbolIndex[range - 2]);
                }
            }
            else
            {
                for (int pass = 0; pass < 2; pass++)
                {
                    for (int i = 0; i < range; i++)
                    {
                        Update(_symbolIndex[i]);
                    }
                }
            }
        }

        /// <summary>Reads one symbol (<c>MTX_AHUFF_ReadSymbol</c>): a set bit goes right, a clear bit left, down to a leaf.</summary>
        /// <param name="bits">The bit input; when it runs out the result is meaningless and the caller checks <see cref="BitInput.IsFaulted"/>.</param>
        /// <returns>The symbol.</returns>
        public int Read(ref BitInput bits)
        {
            int a = Root;
            int symbol;
            do
            {
                a = bits.ReadBit() ? _right[a] : _left[a];
                symbol = _code[a];
            }
            while (symbol < 0);

            Update(a);
            return symbol;
        }

        // UpdateWeight: raises the weights from a node to the root, keeping the nodes in order of non-increasing weight.
        private void Update(int a)
        {
            while (a != Root)
            {
                int weight = _weight[a];
                int b = a - 1;
                if (_weight[b] == weight)
                {
                    do
                    {
                        b--;
                    }
                    while (_weight[b] == weight);

                    b++;
                    if (b > Root)
                    {
                        Swap(a, b);
                        a = b;
                    }
                }

                _weight[a] = weight + 1;
                a = _up[a];
            }

            _weight[Root]++;
        }

        // SwapNodes: the two nodes exchange their contents but keep their parents.
        private void Swap(int a, int b)
        {
            int upA = _up[a];
            int upB = _up[b];
            (_left[a], _left[b]) = (_left[b], _left[a]);
            (_right[a], _right[b]) = (_right[b], _right[a]);
            (_code[a], _code[b]) = (_code[b], _code[a]);
            (_weight[a], _weight[b]) = (_weight[b], _weight[a]);
            _up[a] = upA;
            _up[b] = upB;
            Attach(a);
            Attach(b);
        }

        private void Attach(int node)
        {
            int code = _code[node];
            if (code < 0)
            {
                _up[_left[node]] = node;
                _up[_right[node]] = node;
            }
            else
            {
                _symbolIndex[code] = node;
            }
        }
    }
}
