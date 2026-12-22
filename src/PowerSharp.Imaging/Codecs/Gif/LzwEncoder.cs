// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Threading;

namespace PowerSharp.Imaging.Codecs.Gif;

/// <summary>
/// The LZW encoding of GIF image data (GIF89a appendix F; spec 14 FR-IMG-300): writes the minimum code size, the data sub-blocks and
/// the block terminator. A clear code is written when the table reaches 4,096 entries. The output depends on the indices only.
/// </summary>
internal sealed class LzwEncoder
{
    private const int TableSize = 4096;
    private const int HashSize = 8191;

    // Open addressing: the key is (prefix << 8 | byte) + 1, so 0 is an empty slot.
    private readonly int[] _keys = new int[HashSize];
    private readonly ushort[] _codes = new ushort[HashSize];
    private readonly byte[] _block = new byte[256];
    private readonly Stream _output;
    private int _blockLength;
    private uint _bits;
    private int _bitCount;

    private LzwEncoder(Stream output)
    {
        _output = output;
    }

    /// <summary>Writes the image data of a frame.</summary>
    /// <param name="output">The stream.</param>
    /// <param name="indices">An <see cref="PixelFormat.Indexed8"/> image with indices below 2 to the power of <paramref name="minimumCodeSize"/>.</param>
    /// <param name="minimumCodeSize">From 2 to 8.</param>
    /// <param name="cancellationToken">The token of the caller.</param>
    internal static void Write(Stream output, RasterImage indices, int minimumCodeSize, CancellationToken cancellationToken)
    {
        output.WriteByte((byte)minimumCodeSize);
        var encoder = new LzwEncoder(output);
        encoder.Encode(indices, minimumCodeSize, cancellationToken);
        output.WriteByte(0);
    }

    private void Encode(RasterImage indices, int minimumCodeSize, CancellationToken cancellationToken)
    {
        int clear = 1 << minimumCodeSize;
        int width = minimumCodeSize + 1;
        int next = clear + 2;
        int prefix = -1;
        Emit(clear, width);
        for (int y = 0; y < indices.Height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            foreach (byte value in indices.GetRowSpan(y))
            {
                if (prefix < 0)
                {
                    prefix = value;
                    continue;
                }

                int key = ((prefix << 8) | value) + 1;
                int slot = key % HashSize;
                while (_keys[slot] != 0 && _keys[slot] != key)
                {
                    slot = slot == HashSize - 1 ? 0 : slot + 1;
                }

                if (_keys[slot] == key)
                {
                    prefix = _codes[slot];
                    continue;
                }

                Emit(prefix, width);
                _keys[slot] = key;
                _codes[slot] = (ushort)next++;

                // The decoder adds each entry one code later than the encoder, so the width grows one entry later here.
                if (next > 1 << width && width < 12)
                {
                    width++;
                }

                if (next == TableSize)
                {
                    Emit(clear, width);
                    Array.Clear(_keys);
                    width = minimumCodeSize + 1;
                    next = clear + 2;
                }

                prefix = value;
            }
        }

        if (prefix >= 0)
        {
            Emit(prefix, width);
            if (next == 1 << width && width < 12)
            {
                width++;
            }
        }

        Emit(clear + 1, width);
        if (_bitCount > 0)
        {
            Put((byte)_bits);
        }

        Flush();
    }

    private void Emit(int code, int width)
    {
        _bits |= (uint)code << _bitCount;
        _bitCount += width;
        while (_bitCount >= 8)
        {
            Put((byte)_bits);
            _bits >>= 8;
            _bitCount -= 8;
        }
    }

    private void Put(byte value)
    {
        _block[++_blockLength] = value;
        if (_blockLength == 255)
        {
            Flush();
        }
    }

    private void Flush()
    {
        if (_blockLength > 0)
        {
            _block[0] = (byte)_blockLength;
            _output.Write(_block, 0, _blockLength + 1);
            _blockLength = 0;
        }
    }
}
