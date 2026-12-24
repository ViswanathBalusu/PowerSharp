// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using System.Threading;

namespace PowerSharp.Imaging.Codecs.WebP;

/// <summary>Decodes a WebP lossless image stream (RFC 9649, section 3) to pixels of the form 0xAARRGGBB.</summary>
/// <remarks>Damaged data never throws: the decode stops and <see cref="Error"/> names the cause. The caller checks the size against its limits first.</remarks>
internal sealed class Vp8LDecoder
{
    internal const byte Signature = 0x2F;

    private const int LiteralSymbols = 256;
    private const int LengthSymbols = 24;
    private const int DistanceSymbols = 40;
    private const int ColorCacheMultiplier = 0x1e35a7bd;
    private const int RootBits = 8;

    // Figure 20 of RFC 9649: the neighbors of the distance codes 1 to 120, as (x, y) pairs.
    private static ReadOnlySpan<sbyte> DistanceMap =>
    [
        0, 1, 1, 0, 1, 1, -1, 1, 0, 2, 2, 0, 1, 2, -1, 2, 2, 1, -2, 1, 2, 2, -2, 2, 0, 3, 3, 0, 1, 3, -1, 3, 3, 1, -3, 1, 2, 3, -2, 3, 3, 2,
        -3, 2, 0, 4, 4, 0, 1, 4, -1, 4, 4, 1, -4, 1, 3, 3, -3, 3, 2, 4, -2, 4, 4, 2, -4, 2, 0, 5, 3, 4, -3, 4, 4, 3, -4, 3, 5, 0, 1, 5, -1, 5,
        5, 1, -5, 1, 2, 5, -2, 5, 5, 2, -5, 2, 4, 4, -4, 4, 3, 5, -3, 5, 5, 3, -5, 3, 0, 6, 6, 0, 1, 6, -1, 6, 6, 1, -6, 1, 2, 6, -2, 6, 6, 2,
        -6, 2, 4, 5, -4, 5, 5, 4, -5, 4, 3, 6, -3, 6, 6, 3, -6, 3, 0, 7, 7, 0, 1, 7, -1, 7, 5, 5, -5, 5, 7, 1, -7, 1, 4, 6, -4, 6, 6, 4, -6, 4,
        2, 7, -2, 7, 7, 2, -7, 2, 3, 7, -3, 7, 7, 3, -7, 3, 5, 6, -5, 6, 6, 5, -6, 5, 8, 0, 4, 7, -4, 7, 7, 4, -7, 4, 8, 1, 8, 2, 6, 6, -6, 6,
        8, 3, 5, 7, -5, 7, 7, 5, -7, 5, 8, 4, 6, 7, -6, 7, 7, 6, -7, 6, 8, 5, 7, 7, -7, 7, 8, 6, 8, 7,
    ];

    private static ReadOnlySpan<byte> CodeLengthOrder => [17, 18, 0, 1, 2, 3, 4, 5, 16, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15];

    private readonly byte[] _data;
    private readonly int _end;
    private readonly CancellationToken _cancellationToken;
    private int _position;
    private ulong _bits;
    private int _count;
    private bool _overrun;

    internal Vp8LDecoder(byte[] data, int offset, int length, CancellationToken cancellationToken)
    {
        _data = data;
        _position = offset;
        _end = offset + length;
        _cancellationToken = cancellationToken;
    }

    internal string? Error { get; private set; }

    /// <summary>Reads the signature and the image size.</summary>
    internal bool TryReadHeader(out int width, out int height, out bool alphaUsed)
    {
        width = 0;
        height = 0;
        alphaUsed = false;
        if (Read(8) != Signature)
        {
            return Fail("The lossless signature is missing.");
        }

        width = Read(14) + 1;
        height = Read(14) + 1;
        alphaUsed = Read(1) != 0;
        if (Read(3) != 0 || _overrun)
        {
            return Fail("The lossless header is damaged.");
        }

        return true;
    }

    /// <summary>Decodes the image stream that follows the header into <paramref name="pixels"/>, which holds width times height values.</summary>
    internal bool TryDecode(int width, int height, uint[] pixels)
    {
        Span<Transform> transforms = new Transform[4];
        int transformCount = 0;
        int seen = 0;
        int codedWidth = width;
        while (Read(1) != 0)
        {
            int type = Read(2);
            if ((seen & (1 << type)) != 0)
            {
                return Fail("A transform is used twice.");
            }

            seen |= 1 << type;
            var transform = new Transform { Type = type, Width = codedWidth };
            if (type is 0 or 1)
            {
                transform.Bits = Read(3) + 2;
                int blocksWide = DivideUp(codedWidth, transform.Bits);
                int blocksHigh = DivideUp(height, transform.Bits);
                transform.Data = new uint[(long)blocksWide * blocksHigh];
                if (!DecodeImage(blocksWide, blocksHigh, transform.Data, false))
                {
                    return false;
                }
            }
            else if (type == 3)
            {
                int size = Read(8) + 1;
                uint[] table = new uint[LiteralSymbols];
                if (!DecodeImage(size, 1, table.AsSpan(0, size), false))
                {
                    return false;
                }

                for (int i = 1; i < size; i++)
                {
                    table[i] = Add(table[i], table[i - 1]);
                }

                transform.Data = table;
                transform.Bits = size <= 2 ? 3 : size <= 4 ? 2 : size <= 16 ? 1 : 0;
                codedWidth = DivideUp(codedWidth, transform.Bits);
            }

            transforms[transformCount++] = transform;
            if (_overrun)
            {
                return Fail("The data ends inside a transform.");
            }
        }

        if (!DecodeImage(codedWidth, height, pixels.AsSpan(0, checked(codedWidth * height)), true))
        {
            return false;
        }

        for (int i = transformCount - 1; i >= 0; i--)
        {
            Apply(transforms[i], height, pixels);
        }

        return true;
    }

    private static int DivideUp(int value, int bits)
    {
        return (value + (1 << bits) - 1) >> bits;
    }

    private static uint Add(uint left, uint right)
    {
        uint alphaGreen = (left & 0xFF00FF00) + (right & 0xFF00FF00);
        uint redBlue = (left & 0x00FF00FF) + (right & 0x00FF00FF);
        return (alphaGreen & 0xFF00FF00) | (redBlue & 0x00FF00FF);
    }

    private static uint Average(uint left, uint right)
    {
        return (((left ^ right) & 0xFEFEFEFE) >> 1) + (left & right);
    }

    internal static uint Select(uint left, uint top, uint topLeft)
    {
        int towardLeft = 0;
        int towardTop = 0;
        for (int shift = 0; shift < 32; shift += 8)
        {
            int l = (int)((left >> shift) & 255);
            int t = (int)((top >> shift) & 255);
            int tl = (int)((topLeft >> shift) & 255);
            int estimate = l + t - tl;
            towardLeft += Math.Abs(estimate - l);
            towardTop += Math.Abs(estimate - t);
        }

        return towardLeft < towardTop ? left : top;
    }

    private static uint ClampFull(uint a, uint b, uint c)
    {
        uint result = 0;
        for (int shift = 0; shift < 32; shift += 8)
        {
            int value = (int)((a >> shift) & 255) + (int)((b >> shift) & 255) - (int)((c >> shift) & 255);
            result |= (uint)Math.Clamp(value, 0, 255) << shift;
        }

        return result;
    }

    private static uint ClampHalf(uint a, uint b)
    {
        uint result = 0;
        for (int shift = 0; shift < 32; shift += 8)
        {
            int x = (int)((a >> shift) & 255);
            int y = (int)((b >> shift) & 255);
            result |= (uint)Math.Clamp(x + ((x - y) / 2), 0, 255) << shift;
        }

        return result;
    }

    // Every row looks at the token: a transform of a large picture takes longer than a cancellation may (FR-IMG-704).
    private void Apply(in Transform transform, int height, uint[] pixels)
    {
        switch (transform.Type)
        {
            case 0:
                ApplyPredictor(transform, height, pixels);
                break;
            case 1:
                ApplyColor(transform, height, pixels);
                break;
            case 2:
                for (int y = 0; y < height; y++)
                {
                    _cancellationToken.ThrowIfCancellationRequested();
                    foreach (ref uint pixel in pixels.AsSpan(y * transform.Width, transform.Width))
                    {
                        uint green = (pixel >> 8) & 255;
                        uint redBlue = ((pixel & 0x00FF00FF) + ((green << 16) | green)) & 0x00FF00FF;
                        pixel = (pixel & 0xFF00FF00) | redBlue;
                    }
                }

                break;
            default:
                ApplyColorIndexing(transform, height, pixels);
                break;
        }
    }

    private void ApplyPredictor(in Transform transform, int height, uint[] pixels)
    {
        int width = transform.Width;
        int blocksWide = DivideUp(width, transform.Bits);
        pixels[0] = Add(pixels[0], 0xFF000000);
        for (int x = 1; x < width; x++)
        {
            pixels[x] = Add(pixels[x], pixels[x - 1]);
        }

        for (int y = 1; y < height; y++)
        {
            _cancellationToken.ThrowIfCancellationRequested();
            int row = y * width;
            pixels[row] = Add(pixels[row], pixels[row - width]);
            for (int x = 1; x < width; x++)
            {
                int i = row + x;
                uint mode = (transform.Data[((y >> transform.Bits) * blocksWide) + (x >> transform.Bits)] >> 8) & 15;
                uint left = pixels[i - 1];
                uint top = pixels[i - width];
                uint topLeft = pixels[i - width - 1];

                // For the rightmost column this is the leftmost pixel of the current row, as the format asks.
                uint topRight = pixels[i - width + 1];
                uint predicted = mode switch
                {
                    1 => left,
                    2 => top,
                    3 => topRight,
                    4 => topLeft,
                    5 => Average(Average(left, topRight), top),
                    6 => Average(left, topLeft),
                    7 => Average(left, top),
                    8 => Average(topLeft, top),
                    9 => Average(top, topRight),
                    10 => Average(Average(left, topLeft), Average(top, topRight)),
                    11 => Select(left, top, topLeft),
                    12 => ClampFull(left, top, topLeft),
                    13 => ClampHalf(Average(left, top), topLeft),
                    _ => 0xFF000000,
                };
                pixels[i] = Add(pixels[i], predicted);
            }
        }
    }

    private void ApplyColor(in Transform transform, int height, uint[] pixels)
    {
        int width = transform.Width;
        int blocksWide = DivideUp(width, transform.Bits);
        for (int y = 0; y < height; y++)
        {
            _cancellationToken.ThrowIfCancellationRequested();
            for (int x = 0; x < width; x++)
            {
                uint element = transform.Data[((y >> transform.Bits) * blocksWide) + (x >> transform.Bits)];
                uint pixel = pixels[(y * width) + x];
                int green = (sbyte)(pixel >> 8);
                int red = (int)((pixel >> 16) & 255);
                int blue = (int)(pixel & 255);
                red = (red + (((sbyte)element * green) >> 5)) & 255;
                blue += ((sbyte)(element >> 8) * green) >> 5;
                blue = (blue + (((sbyte)(element >> 16) * (sbyte)red) >> 5)) & 255;
                pixels[(y * width) + x] = (pixel & 0xFF00FF00) | ((uint)red << 16) | (uint)blue;
            }
        }
    }

    private void ApplyColorIndexing(in Transform transform, int height, uint[] pixels)
    {
        int width = transform.Width;
        int bits = transform.Bits;
        int packedWidth = DivideUp(width, bits);
        int valueBits = 8 >> bits;
        int mask = (1 << valueBits) - 1;

        // The rows widen in place, so they are written from the last pixel to the first.
        for (int y = height - 1; y >= 0; y--)
        {
            _cancellationToken.ThrowIfCancellationRequested();
            for (int x = width - 1; x >= 0; x--)
            {
                uint packed = (pixels[(y * packedWidth) + (x >> bits)] >> 8) & 255;
                int index = (int)(packed >> ((x & ((1 << bits) - 1)) * valueBits)) & mask;
                pixels[(y * width) + x] = transform.Data[index];
            }
        }
    }

    private bool Fail(string error)
    {
        Error ??= error;
        return false;
    }

    private void Fill()
    {
        while (_count <= 56)
        {
            if (_position >= _end)
            {
                return;
            }

            _bits |= (ulong)_data[_position++] << _count;
            _count += 8;
        }
    }

    private int Read(int count)
    {
        if (_count < count)
        {
            Fill();
            if (_count < count)
            {
                _overrun = true;
                _count = count;
            }
        }

        int value = (int)(_bits & ((1UL << count) - 1));
        _bits >>= count;
        _count -= count;
        return value;
    }

    private int ReadSymbol(PrefixCode code)
    {
        if (code.Single >= 0)
        {
            return code.Single;
        }

        if (_count < PrefixCode.MaximumLength)
        {
            Fill();
        }

        int entry = code.Root[(int)_bits & (code.Root.Length - 1)];
        int length = entry >> 16;
        if (length != 0 && length <= _count)
        {
            _bits >>= length;
            _count -= length;
            return entry & 0xFFFF;
        }

        // A code longer than the root table, or the end of the data: one bit at a time.
        int value = 0;
        int first = 0;
        int index = 0;
        for (int i = 1; i <= PrefixCode.MaximumLength; i++)
        {
            value |= Read(1);
            int number = code.Counts[i];
            if (value - first < number)
            {
                return code.Symbols[index + value - first];
            }

            index += number;
            first = (first + number) << 1;
            value <<= 1;
        }

        _overrun = true;
        return 0;
    }

    private int ReadPrefixedValue(int prefix)
    {
        if (prefix < 4)
        {
            return prefix + 1;
        }

        int extra = (prefix - 2) >> 1;
        int offset = (2 + (prefix & 1)) << extra;
        return offset + Read(extra) + 1;
    }

    private PrefixCode? ReadPrefixCode(int alphabet, byte[] lengths)
    {
        Array.Clear(lengths, 0, alphabet);
        if (Read(1) != 0)
        {
            int count = Read(1) + 1;
            int first = Read(Read(1) != 0 ? 8 : 1);
            int second = count == 2 ? Read(8) : first;
            if (first >= alphabet || second >= alphabet)
            {
                Fail("A prefix code names a symbol outside its alphabet.");
                return null;
            }

            lengths[first] = 1;
            lengths[second] = 1;
        }
        else
        {
            Span<byte> codeLengthLengths = stackalloc byte[19];
            codeLengthLengths.Clear();
            int number = 4 + Read(4);
            for (int i = 0; i < number; i++)
            {
                codeLengthLengths[CodeLengthOrder[i]] = (byte)Read(3);
            }

            if (PrefixCode.Create(codeLengthLengths) is not { } codeLengthCode)
            {
                Fail("The code of the code lengths is not complete.");
                return null;
            }

            int remaining = alphabet;
            if (Read(1) != 0)
            {
                int width = 2 + (2 * Read(3));
                remaining = 2 + Read(width);
                if (remaining > alphabet)
                {
                    Fail("A prefix code has more lengths than its alphabet.");
                    return null;
                }
            }

            int previous = 8;
            int symbol = 0;
            while (symbol < alphabet && remaining-- > 0)
            {
                int code = ReadSymbol(codeLengthCode);
                if (_overrun)
                {
                    break;
                }

                if (code < 16)
                {
                    lengths[symbol++] = (byte)code;
                    previous = code != 0 ? code : previous;
                    continue;
                }

                int repeat = code == 16 ? 3 + Read(2) : code == 17 ? 3 + Read(3) : 11 + Read(7);
                if (symbol + repeat > alphabet)
                {
                    Fail("A run of code lengths ends outside the alphabet.");
                    return null;
                }

                lengths.AsSpan(symbol, repeat).Fill((byte)(code == 16 ? previous : 0));
                symbol += repeat;
            }
        }

        PrefixCode? result = _overrun ? null : PrefixCode.Create(lengths.AsSpan(0, alphabet));
        if (result is null)
        {
            Fail("A prefix code is not complete.");
        }

        return result;
    }

    private bool DecodeImage(int width, int height, Span<uint> pixels, bool isMain)
    {
        int cacheBits = 0;
        if (Read(1) != 0)
        {
            cacheBits = Read(4);
            if (cacheBits is < 1 or > 11)
            {
                return Fail("The size of the color cache is invalid.");
            }
        }

        int groupBits = 0;
        uint[]? groupImage = null;
        int groupsWide = 0;
        int groupCount = 1;
        if (isMain && Read(1) != 0)
        {
            groupBits = Read(3) + 2;
            groupsWide = DivideUp(width, groupBits);
            int groupsHigh = DivideUp(height, groupBits);
            groupImage = new uint[(long)groupsWide * groupsHigh];
            if (!DecodeImage(groupsWide, groupsHigh, groupImage, false))
            {
                return false;
            }

            int highest = 0;
            for (int i = 0; i < groupImage.Length; i++)
            {
                int index = (int)((groupImage[i] >> 8) & 0xFFFF);
                groupImage[i] = (uint)index;
                highest = Math.Max(highest, index);
            }

            groupCount = highest + 1;
        }

        // A group takes at least 20 bits, so the data bounds the number of groups.
        if (groupCount > 1 && groupCount > ((long)(_end - _position) * 8 + _count) / 20)
        {
            return Fail("The data ends before all prefix codes.");
        }

        int cacheSize = cacheBits == 0 ? 0 : 1 << cacheBits;
        int greenSymbols = LiteralSymbols + LengthSymbols + cacheSize;
        byte[] lengths = new byte[greenSymbols];
        var groups = new PrefixCode[(long)groupCount * 5];
        for (int i = 0; i < groups.Length; i++)
        {
            if ((i & 63) == 0)
            {
                _cancellationToken.ThrowIfCancellationRequested();
            }

            int alphabet = (i % 5) switch { 0 => greenSymbols, 4 => DistanceSymbols, _ => LiteralSymbols };
            if (ReadPrefixCode(alphabet, lengths) is not { } code)
            {
                return false;
            }

            groups[i] = code;
        }

        uint[] cache = new uint[cacheSize];
        int shift = 32 - cacheBits;
        int total = pixels.Length;
        int position = 0;
        int cached = 0;
        int column = 0;
        int row = 0;
        while (position < total)
        {
            int group = groupImage is null ? 0 : (int)groupImage[((row >> groupBits) * groupsWide) + (column >> groupBits)] * 5;
            int symbol = ReadSymbol(groups[group]);
            int step;
            if (symbol < LiteralSymbols)
            {
                int red = ReadSymbol(groups[group + 1]);
                int blue = ReadSymbol(groups[group + 2]);
                int alpha = ReadSymbol(groups[group + 3]);
                pixels[position++] = ((uint)alpha << 24) | ((uint)red << 16) | ((uint)symbol << 8) | (uint)blue;
                step = 1;
            }
            else if (symbol < LiteralSymbols + LengthSymbols)
            {
                int length = ReadPrefixedValue(symbol - LiteralSymbols);
                int code = ReadPrefixedValue(ReadSymbol(groups[group + 4]));
                int distance = code - 120;
                if (code <= 120)
                {
                    distance = Math.Max(1, DistanceMap[(code - 1) * 2] + (DistanceMap[((code - 1) * 2) + 1] * width));
                }

                if (distance > position || length > total - position)
                {
                    return Fail("A backward reference points outside the image.");
                }

                for (int i = 0; i < length; i++, position++)
                {
                    pixels[position] = pixels[position - distance];
                }

                step = length;
            }
            else
            {
                // The cache takes every pixel in order before the next one is read from it.
                while (cached < position)
                {
                    cache[unchecked((uint)(ColorCacheMultiplier * (int)pixels[cached])) >> shift] = pixels[cached];
                    cached++;
                }

                pixels[position++] = cache[symbol - LiteralSymbols - LengthSymbols];
                step = 1;
            }

            if (_overrun)
            {
                return Fail("The data ends inside the pixels.");
            }

            column += step;
            if (column >= width)
            {
                row += column / width;
                column %= width;
                _cancellationToken.ThrowIfCancellationRequested();
            }
        }

        return true;
    }

    private struct Transform
    {
        internal int Type;
        internal int Width;
        internal int Bits;
        internal uint[] Data;
    }

    /// <summary>A canonical prefix code with a lookup table for its short codes.</summary>
    private sealed class PrefixCode
    {
        internal const int MaximumLength = 15;

        private PrefixCode()
        {
        }

        internal int Single { get; private init; } = -1;

        internal int[] Root { get; private init; } = [];

        internal ushort[] Counts { get; private init; } = [];

        internal ushort[] Symbols { get; private init; } = [];

        internal static PrefixCode? Create(ReadOnlySpan<byte> lengths)
        {
            ushort[] counts = new ushort[MaximumLength + 1];
            int used = 0;
            int last = 0;
            int longest = 0;
            for (int i = 0; i < lengths.Length; i++)
            {
                int length = lengths[i];
                if (length == 0)
                {
                    continue;
                }

                counts[length]++;
                used++;
                last = i;
                longest = Math.Max(longest, length);
            }

            if (used == 1)
            {
                return new PrefixCode { Single = last };
            }

            long space = 0;
            for (int length = 1; length <= MaximumLength; length++)
            {
                space += (long)counts[length] << (MaximumLength - length);
            }

            if (space != 1L << MaximumLength)
            {
                return null;
            }

            int[] offsets = new int[MaximumLength + 2];
            int[] next = new int[MaximumLength + 2];
            int value = 0;
            for (int length = 1; length <= MaximumLength; length++)
            {
                offsets[length + 1] = offsets[length] + counts[length];
                value = (value + counts[length - 1]) << 1;
                next[length] = value;
            }

            ushort[] symbols = new ushort[used];
            int[] root = new int[1 << Math.Min(longest, RootBits)];
            for (int symbol = 0; symbol < lengths.Length; symbol++)
            {
                int length = lengths[symbol];
                if (length == 0)
                {
                    continue;
                }

                symbols[offsets[length]++] = (ushort)symbol;
                int code = next[length]++;
                if (length > RootBits)
                {
                    continue;
                }

                // The stream holds the first bit of a code lowest.
                int reversed = 0;
                for (int i = 0; i < length; i++)
                {
                    reversed |= ((code >> i) & 1) << (length - 1 - i);
                }

                for (int i = reversed; i < root.Length; i += 1 << length)
                {
                    root[i] = (length << 16) | symbol;
                }
            }

            return new PrefixCode { Root = root, Counts = counts, Symbols = symbols };
        }
    }
}
