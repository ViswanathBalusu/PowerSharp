// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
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

    // Copies of up to this many bytes copy this many; the history has as much room at its end.
    private const int CopyBlock = 16;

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
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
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
        byte[] window = new byte[PreloadLength + length + CopyBlock];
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

                // The distance is that of the last byte and at least 1, so that a copy never reads what it writes.
                int from = (int)start;
                int count = (int)copyLength;
                if (count <= CopyBlock)
                {
                    window.AsSpan(from, CopyBlock).CopyTo(window.AsSpan(position, CopyBlock));
                }
                else
                {
                    window.AsSpan(from, count).CopyTo(window.AsSpan(position));
                }

                position += count;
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
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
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

            chunk = lengths.ReadChunk(ref bits);
        }

        return value + MinLength;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static long DecodeDistance(ref BitInput bits, AdaptiveHuffmanTree distances, int ranges)
    {
        long value = 0;
        for (int i = 0; i < ranges; i++)
        {
            value = (value << ChunkBits) | (uint)distances.ReadChunk(ref bits);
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
    /// <remarks>Everything that changes it is inlined, so that the decoder keeps it in registers.</remarks>
    internal ref struct BitInput
    {
        private readonly ReadOnlySpan<byte> _data;
        private int _index;

        // The bits that are there; negative after a read past the end, and then for good.
        private int _count;

        // The next bits from the highest one down. Those below the count are bits of the data that are not counted yet, or 0 at its end.
        private ulong _buffer;

        public BitInput(ReadOnlySpan<byte> data)
        {
            _data = data;
            _index = 0;
            _count = 0;
            _buffer = 0;
        }

        /// <summary>Gets a value indicating whether a read went past the end of the data.</summary>
        public readonly bool IsFaulted => _count < 0;

        /// <summary>Reads one bit.</summary>
        /// <returns><see langword="true"/> for a set bit; <see langword="false"/> for a clear bit or past the end.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool ReadBit()
        {
            return ReadBits(1) != 0;
        }

        /// <summary>Reads a value of up to 32 bits, most significant bit first.</summary>
        /// <param name="count">The number of bits, at least 1.</param>
        /// <returns>The value.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public uint ReadBits(int count)
        {
            uint value = (uint)(Peek(count) >> (64 - count));
            Skip(count);
            return value;
        }

        /// <summary>Gets the next bits, the first one highest, with zero bits past the end of the data.</summary>
        /// <param name="count">The number of bits that are needed, up to 56.</param>
        /// <returns>The bits; there can be more of them.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public ulong Peek(int count)
        {
            if (_count < count)
            {
                int rest = _data.Length - _index;
                if (rest >= sizeof(ulong))
                {
                    // The bytes that do not fit completely are read again the next time, over the same bits.
                    _buffer |= BinaryPrimitives.ReadUInt64BigEndian(_data[_index..]) >> _count;
                    _index += (63 - _count) >> 3;
                    _count |= 56;
                }
                else if (_count >= 0)
                {
                    int bytes = Math.Min(rest, (63 - _count) >> 3);
                    _buffer |= ReadTail(_data[_index..]) >> _count;
                    _index += bytes;
                    _count += 8 * bytes;
                }
            }

            return _buffer;
        }

        /// <summary>Goes past bits that <see cref="Peek"/> returned.</summary>
        /// <param name="count">The number of bits, below 64.</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Skip(int count)
        {
            _buffer <<= count;
            _count -= count;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static ulong ReadTail(ReadOnlySpan<byte> rest)
        {
            ulong value = 0;
            for (int i = 0; i < rest.Length; i++)
            {
                value |= (ulong)rest[i] << (56 - (8 * i));
            }

            return value;
        }
    }

    /// <summary>
    /// The adaptive Huffman tree of the sample code (<c>AHUFF</c>): nodes in an array with the root at 1, every node at most as heavy
    /// as the one before it, and after each symbol the weights on its path are raised, swapping a node with the first node of equal
    /// weight to keep that order.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The nodes 2k and 2k + 1 always have the same parent: they start so, and a swap exchanges what two nodes hold, not their places. So
    /// a node holds only the first of its children, and a pair of nodes has one parent. The children of the root are always 2 and 3.
    /// </para>
    /// <para>
    /// The sample code reads bit by bit and then raises the weights from the leaf up. That makes each step wait for the one before, up and down. But the nodes near
    /// the root are heavy and seldom change places, so the first bits of a code (<see cref="TableBits"/>) are looked up: a table has the node or symbol that they lead to
    /// and the nodes on the way there, whose weights are raised independently of each other. A tree of 8 symbols, whose codes have 7 bits at most, is all in its table.
    /// </para>
    /// <para>
    /// Without a swap the order in which the weights are raised does not matter: a node is lighter than each node above it, so the check of a node never sees a weight
    /// that the same symbol raised. When a node weighs as much as the one before it, the path from the lowest such node up is raised step by step as in the sample code.
    /// </para>
    /// <para>
    /// What runs for each symbol is optimized at the first call: a process that decodes one font would be done with it before the runtime replaces the first, slow code.
    /// </para>
    /// </remarks>
    internal sealed class AdaptiveHuffmanTree
    {
        /// <summary>The most symbols of a tree whose codes are all in its table.</summary>
        internal const int MaxChunkRange = 8;

        // A path of n nodes needs a weight of the n-th Fibonacci number, and the 47th is above 2^31: no code has more bits.
        private const int MaxCodeBits = 47;

        private const int TableBits = 7;
        private const int LengthBits = 3;
        private const int LengthMask = (1 << LengthBits) - 1;

        private const int Root = 1;
        private const int FirstChild = 2;

        private const int WeightShift = 32;
        private const ulong One = 1UL << WeightShift;

        // The weight in the upper half; in the lower one the first child of an inner node, which is even, or the complement of the symbol of a leaf.
        private readonly ulong[] _nodes;
        private readonly int[] _parent;

        // The table. A way is the first of the entries that it leads to and, in the lowest three bits, its length; its nodes are in the list from the way without these bits on.
        // An entry has the lower half of the node at the end of its way in the upper 16 bits and the way in the lower ones.
        private readonly int[] _entries = new int[1 << TableBits];
        private readonly ushort[] _wayNodes = new ushort[1 << (TableBits + LengthBits)];

        // For each node in the table the way to it, for the others 0.
        private readonly ushort[] _wayOf;
        private readonly ushort[] _path = new ushort[MaxCodeBits + 1];

        /// <summary>Initializes the tree for the symbols 0 to <paramref name="range"/> - 1 as <c>MTX_AHUFF_Create</c> does.</summary>
        /// <param name="range">The number of symbols, at least 2 and below 512.</param>
        public AdaptiveHuffmanTree(int range)
        {
            _nodes = new ulong[2 * range];
            _parent = new int[range];
            _wayOf = new ushort[2 * range];
            for (int i = 0; i < range; i++)
            {
                _nodes[range + i] = One | (uint)~i;
            }

            // init_weight: every internal node weighs what its children weigh; children have higher indices than their parent.
            for (int i = range - 1; i >= Root; i--)
            {
                _nodes[i] = (((_nodes[2 * i] >> WeightShift) + (_nodes[(2 * i) + 1] >> WeightShift)) << WeightShift) | (uint)(2 * i);
                _parent[i] = i;
            }

            // The weight of the root is the sum of all, which nothing needs: it only has to be above every other, which ends the searches.
            _nodes[Root] = ((ulong)uint.MaxValue << WeightShift) | FirstChild;
            FillTable(FirstChild, 1, 0);
            FillTable(FirstChild + 1, 1, 1);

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
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int Read(ref BitInput bits)
        {
            long result = Read(bits.Peek(MaxCodeBits));
            bits.Skip((int)result);
            return (int)(result >> 32);
        }

        /// <summary>Reads one symbol of a tree of at most <see cref="MaxChunkRange"/> symbols.</summary>
        /// <param name="bits">The bit input.</param>
        /// <returns>The symbol.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int ReadChunk(ref BitInput bits)
        {
            int entry = _entries[(int)(bits.Peek(TableBits) >> (64 - TableBits))];
            bits.Skip(entry & LengthMask);
            RaiseWay(_nodes, entry & ushort.MaxValue);
            return ~(entry >> 16);
        }

        // Returns the symbol in the upper half and the length of its code in the lower one.
        [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.AggressiveOptimization)]
        private long Read(ulong buffer)
        {
            ulong[] nodes = _nodes;
            int entry = _entries[(int)(buffer >> (64 - TableBits))];
            int way = entry & ushort.MaxValue;
            int length = way & LengthMask;
            int next = entry >> 16;
            if (next >= 0)
            {
                ushort[] path = _path;
                int first = length;
                buffer <<= length;

                // A bit for each node below the table, the last one lowest: set when the node weighs as much as the one before it.
                ulong swaps = 0;
                do
                {
                    int a = next + (int)(buffer >> 63);
                    buffer <<= 1;
                    path[length++] = (ushort)a;
                    ulong node = nodes[a];
                    swaps = (swaps << 1) | IsSameWeight(node, nodes[a - 1]);
                    next = (int)node;
                }
                while (next >= 0);

                if (swaps != 0)
                {
                    first = length - BitOperations.TrailingZeroCount(swaps);
                    way = Raise(path[first - 1]);
                }

                for (int i = first; i < length; i++)
                {
                    nodes[path[i]] += One;
                }
            }

            RaiseWay(nodes, way);
            return ((long)~next << 32) | (uint)length;
        }

        // Raises the weights on a way of the table.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void RaiseWay(ulong[] nodes, int way)
        {
            ushort[] wayNodes = _wayNodes;
            ulong swaps = 0;
            int end = way & LengthMask;
            int first = way - end;
            for (int i = 0; i < end; i++)
            {
                int a = wayNodes[first + i];
                ulong node = nodes[a];
                swaps |= IsSameWeight(node, nodes[a - 1]);
                nodes[a] = node + One;
            }

            if (swaps != 0)
            {
                RedoWay(way);
            }
        }

        // Takes the weights of a way back, and raises them again with the swaps.
        [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.AggressiveOptimization)]
        private void RedoWay(int way)
        {
            ReadOnlySpan<ushort> nodes = _wayNodes.AsSpan(way & ~LengthMask, way & LengthMask);
            foreach (ushort a in nodes)
            {
                _nodes[a] -= One;
            }

            RaiseTable(nodes[^1]);
        }

        // UpdateWeight from a node that has to be swapped up to the table. Returns the way that is left to raise.
        [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.AggressiveOptimization)]
        private int Raise(int a)
        {
            ulong[] nodes = _nodes;
            int[] parents = _parent;
            ushort[] wayOf = _wayOf;
            ulong node = nodes[a];
            while (true)
            {
                int first = FindFirst(nodes, a, node);
                if (wayOf[first] != 0)
                {
                    RaiseTable(a);
                    return 0;
                }

                Swap(a, first);
                nodes[first] = node + One;
                a = parents[first >> 1];
                while (true)
                {
                    int way = wayOf[a];
                    if (way != 0)
                    {
                        return way;
                    }

                    node = nodes[a];
                    if (IsSameWeight(node, nodes[a - 1]) != 0)
                    {
                        break;
                    }

                    nodes[a] = node + One;
                    a = parents[a >> 1];
                }
            }
        }

        // UpdateWeight: raises the weights from a node up to the children of the root, keeping the nodes in order of non-increasing weight, and the table with them.
        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
        private void RaiseTable(int a)
        {
            while (a != Root)
            {
                ulong node = _nodes[a];
                int first = FindFirst(_nodes, a, node);
                if (first != a)
                {
                    int way = _wayOf[a];
                    int firstWay = _wayOf[first];
                    ClearTable(a, way);
                    ClearTable(first, firstWay);
                    Swap(a, first);
                    FillTable(a, way);
                    FillTable(first, firstWay);
                }

                _nodes[first] = node + One;
                a = _parent[first >> 1];
            }
        }

        private void Add(int symbol, int times)
        {
            for (int i = 0; i < times; i++)
            {
                int a = _nodes.Length - 1;
                while ((int)_nodes[a] != ~symbol)
                {
                    a--;
                }

                RaiseTable(a);
            }
        }

        // Gets 1 for nodes of the same weight and else 0, without a branch that could not be predicted.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static ulong IsSameWeight(ulong node, ulong other)
        {
            return (((node ^ other) >> WeightShift) - 1) >> 63;
        }

        // Finds the first node of the weight of a node. The nodes of one weight follow each other, so those among the four before are counted without a branch.
        // The root is heavier than all others, which ends the search.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int FindFirst(ulong[] nodes, int a, ulong node)
        {
            while (a > 4)
            {
                int same = (int)(IsSameWeight(node, nodes[a - 1]) + IsSameWeight(node, nodes[a - 2]) + IsSameWeight(node, nodes[a - 3]) + IsSameWeight(node, nodes[a - 4]));
                a -= same;
                if (same < 4)
                {
                    return a;
                }
            }

            while (IsSameWeight(node, nodes[a - 1]) != 0)
            {
                a--;
            }

            return a;
        }

        // SwapNodes: two nodes exchange what they hold but keep their parents.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void Swap(int a, int b)
        {
            ulong node = _nodes[a];
            ulong other = _nodes[b];
            _nodes[a] = other;
            _nodes[b] = node;

            // A leaf has no children: what is written for it goes to the place of the root, which has no parent.
            _parent[Math.Max((int)other, 0) >> 1] = a;
            _parent[Math.Max((int)node, 0) >> 1] = b;
        }

        // Takes the nodes below a node out of the table. The way of a node that is not in the table is 0.
        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
        private void ClearTable(int a, int way)
        {
            int length = way & LengthMask;
            int next = (int)_nodes[a];
            if (next >= 0 && length is > 0 and < TableBits)
            {
                ClearTable(next, way + 1);
                ClearTable(next + 1, way + 1);
                _wayOf[next] = 0;
                _wayOf[next + 1] = 0;
            }
        }

        // Fills the part of the table that belongs to a node in it.
        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
        private void FillTable(int a, int way)
        {
            int length = way & LengthMask;
            if (length > 0)
            {
                FillTable(a, length, way >> (LengthBits + TableBits - length));
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
        private void FillTable(int a, int length, int code)
        {
            int free = TableBits - length;
            int entry = code << free;
            int first = entry << LengthBits;
            int way = first | length;
            _wayNodes[first + length - 1] = (ushort)a;
            _wayOf[a] = (ushort)way;
            int next = (int)_nodes[a];
            if (next < 0 || free == 0)
            {
                _entries.AsSpan(entry, 1 << free).Fill((next << 16) | way);
                return;
            }

            // The way to the second child has its own place in the list.
            _wayNodes.AsSpan(first, length).CopyTo(_wayNodes.AsSpan(first + (1 << (free - 1 + LengthBits))));
            FillTable(next, length + 1, 2 * code);
            FillTable(next + 1, length + 1, (2 * code) + 1);
        }
    }
}
