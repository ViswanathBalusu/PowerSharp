// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Globalization;
using System.Runtime.CompilerServices;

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

                // The source always lies before the destination, and a copy may overlap the bytes it writes: then it goes byte by byte.
                int from = (int)start;
                int count = (int)copyLength;
                if (count >= 16 && from + count <= position)
                {
                    window.AsSpan(from, count).CopyTo(window.AsSpan(position));
                    position += count;
                }
                else
                {
                    for (int stop = position + count; position < stop; position++)
                    {
                        window[position] = window[from++];
                    }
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

        // The next bits from the highest one down; those below the bit count are 0.
        private ulong _buffer;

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
            return NextBit() != 0;
        }

        /// <summary>Reads one bit as a number.</summary>
        /// <returns>1 for a set bit; 0 for a clear bit or past the end.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int NextBit()
        {
            if (_bitCount == 0)
            {
                Fill();
            }

            int bit = (int)(_buffer >> 63);
            _buffer <<= 1;
            _bitCount--;
            return bit;
        }

        /// <summary>Reads a value of up to 32 bits, most significant bit first.</summary>
        /// <param name="count">The number of bits.</param>
        /// <returns>The value.</returns>
        public uint ReadBits(int count)
        {
            uint value = 0;
            for (int i = 0; i < count; i++)
            {
                value = (value << 1) | (uint)NextBit();
            }

            return value;
        }

        // Past the end there is one zero bit for each read.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void Fill()
        {
            if (_data.Length - _index >= sizeof(ulong))
            {
                _buffer = BinaryPrimitives.ReadUInt64BigEndian(_data[_index..]);
                _index += sizeof(ulong);
                _bitCount = 64;
            }
            else if (_index < _data.Length)
            {
                _buffer = (ulong)_data[_index++] << 56;
                _bitCount = 8;
            }
            else
            {
                IsFaulted = true;
                _buffer = 0;
                _bitCount = 1;
            }
        }
    }

    /// <summary>
    /// The adaptive Huffman tree of the sample code (<c>AHUFF</c>): nodes in an array with the root at 1, every node at most as heavy
    /// as the one before it, and after each symbol the weights on its path are raised, swapping a node with the first node of equal
    /// weight to keep that order.
    /// </summary>
    /// <remarks>
    /// The nodes 2k and 2k + 1 always have the same parent: they start so, and a swap exchanges what two nodes hold, not their places. So
    /// a node holds only the first of its children, and a pair of nodes has one parent.
    /// </remarks>
    internal sealed class AdaptiveHuffmanTree
    {
        private const int Root = 1;

        // How many nodes of equal weight are looked at one by one before the rest is searched in larger steps.
        private const int NearNodes = 8;

        // The first child of an inner node, which is even; the complement of its symbol for a leaf.
        private readonly int[] _content;
        private readonly int[] _weight;
        private readonly int[] _parent;

        /// <summary>Initializes the tree for the symbols 0 to <paramref name="range"/> - 1 as <c>MTX_AHUFF_Create</c> does.</summary>
        /// <param name="range">The number of symbols, at least 2 and below 32,768.</param>
        public AdaptiveHuffmanTree(int range)
        {
            _content = new int[2 * range];
            _weight = new int[2 * range];
            _parent = new int[range];
            for (int i = 1; i < range; i++)
            {
                _content[i] = 2 * i;
                _parent[i] = i;
            }

            for (int i = 0; i < range; i++)
            {
                _content[range + i] = ~i;
                _weight[range + i] = 1;
            }

            // init_weight: every internal node weighs what its children weigh; children have higher indices than their parent.
            for (int i = range - 1; i >= Root; i--)
            {
                _weight[i] = _weight[2 * i] + _weight[(2 * i) + 1];
            }

            if (range > 256 && range < 512)
            {
                // The symbol tree of LZCOMP: favour the first two copy symbols, DUP2 (range - 3) and DUP4 (range - 2).
                Add(256, 1);
                Add(257, 1);
                Add(range - 3, 12);
                Add(range - 2, 6);
            }
            else
            {
                for (int pass = 0; pass < 2; pass++)
                {
                    for (int i = 0; i < range; i++)
                    {
                        Add(i, 1);
                    }
                }
            }
        }

        /// <summary>Reads one symbol (<c>MTX_AHUFF_ReadSymbol</c>): a set bit goes right, a clear bit left, down to a leaf.</summary>
        /// <param name="bits">The bit input; when it runs out the result is meaningless and the caller checks <see cref="BitInput.IsFaulted"/>.</param>
        /// <returns>The symbol.</returns>
        public int Read(ref BitInput bits)
        {
            int[] content = _content;
            int a = Root;
            int next = content[Root];
            do
            {
                a = next + bits.NextBit();
                next = content[a];
            }
            while (next >= 0);

            Update(a);
            return ~next;
        }

        private void Add(int symbol, int times)
        {
            for (int i = 0; i < times; i++)
            {
                Update(Array.IndexOf(_content, ~symbol));
            }
        }

        // UpdateWeight: raises the weights from a node to the root, keeping the nodes in order of non-increasing weight.
        private void Update(int a)
        {
            int[] weights = _weight;
            int[] parents = _parent;
            while (a != Root)
            {
                int weight = weights[a];
                if (weights[a - 1] == weight)
                {
                    int first = FindFirst(weights, a - 1, weight);
                    if (first > Root)
                    {
                        // SwapNodes: the two nodes, which weigh the same, exchange what they hold but keep their parents.
                        int[] content = _content;
                        (int here, int there) = (content[a], content[first]);
                        content[a] = there;
                        content[first] = here;
                        if (there >= 0)
                        {
                            parents[there >> 1] = a;
                        }

                        if (here >= 0)
                        {
                            parents[here >> 1] = first;
                        }

                        a = first;
                    }
                }

                weights[a] = weight + 1;
                a = parents[a >> 1];
            }

            weights[Root]++;
        }

        // Finds the first node of a weight, given a later one. The node 0 weighs nothing, so that the search ends.
        private static int FindFirst(int[] weights, int node, int weight)
        {
            for (int near = node - NearNodes; node > near && weights[node - 1] == weight; node--)
            {
                if (node - 1 == near)
                {
                    return weights.AsSpan(0, node).LastIndexOfAnyExcept(weight) + 1;
                }
            }

            return node;
        }
    }
}
