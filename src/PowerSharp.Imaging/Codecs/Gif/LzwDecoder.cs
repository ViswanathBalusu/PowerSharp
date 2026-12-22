// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Imaging.Codecs.Gif;

/// <summary>
/// The LZW decoding of GIF image data (GIF89a appendix F; spec 14 FR-IMG-291, section 6.4.10): codes are read least significant bit
/// first from the data sub-blocks, grow to 12 bits, and no entry is added once 4,096 exist. The decoder is pulled row by row, so it
/// holds no frame in memory, and every output byte costs constant time.
/// </summary>
internal ref struct LzwDecoder
{
    private const int TableSize = 4096;

    private readonly ReadOnlySpan<byte> _data;
    private readonly Span<ushort> _prefix;
    private readonly Span<byte> _suffix;
    private readonly Span<byte> _stack;
    private readonly int _clear;
    private int _position;
    private int _blockRemaining;
    private uint _bits;
    private int _bitCount;
    private int _width;
    private int _next;
    private int _previous;
    private byte _firstOfPrevious;
    private int _stackCount;
    private bool _done;

    /// <summary>Initializes a decoder.</summary>
    /// <param name="subBlocks">The data from the first sub-block on; a zero length ends it.</param>
    /// <param name="minimumCodeSize">The code size byte of the image; 1 is taken as 2.</param>
    /// <param name="workspace">At least <see cref="WorkspaceBytes"/> bytes.</param>
    internal LzwDecoder(ReadOnlySpan<byte> subBlocks, int minimumCodeSize, Span<byte> workspace)
    {
        _data = subBlocks;
        _prefix = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, ushort>(workspace[..(TableSize * 2)]);
        _suffix = workspace.Slice(TableSize * 2, TableSize);
        _stack = workspace.Slice(TableSize * 3, TableSize);
        _done = minimumCodeSize is < 1 or > 8;
        int size = Math.Clamp(minimumCodeSize, 2, 8);
        _clear = 1 << size;
        _width = size + 1;
        _next = _clear + 2;
        _previous = -1;
    }

    internal const int WorkspaceBytes = TableSize * 4;

    /// <summary>Fills <paramref name="destination"/> with colour indices; returns the number written, fewer when the data ends or is corrupt.</summary>
    internal int Read(Span<byte> destination)
    {
        int written = 0;
        while (written < destination.Length)
        {
            if (_stackCount > 0)
            {
                destination[written++] = _stack[--_stackCount];
                continue;
            }

            if (_done || !TryReadCode(out int code))
            {
                _done = true;
                break;
            }

            if (code == _clear)
            {
                _width = System.Numerics.BitOperations.Log2((uint)_clear) + 1;
                _next = _clear + 2;
                _previous = -1;
                continue;
            }

            if (code == _clear + 1 || code > _next || (code == _next && _previous < 0))
            {
                // The end code, or a code that names no entry.
                _done = true;
                break;
            }

            Expand(code);
        }

        return written;
    }

    // Puts the string of a code on the stack, first byte on top, and adds the entry that the previous code makes with it.
    private void Expand(int code)
    {
        int at = code;
        if (code == _next)
        {
            _stack[_stackCount++] = _firstOfPrevious;
            at = _previous;
        }

        while (at >= _clear && _stackCount < TableSize - 1)
        {
            _stack[_stackCount++] = _suffix[at];
            at = _prefix[at];
        }

        byte first = (byte)at;
        _stack[_stackCount++] = first;
        if (_previous >= 0 && _next < TableSize)
        {
            _prefix[_next] = (ushort)_previous;
            _suffix[_next] = first;
            _next++;
            if (_next == 1 << _width && _width < 12)
            {
                _width++;
            }
        }

        _previous = code;
        _firstOfPrevious = first;
    }

    private bool TryReadCode(out int code)
    {
        while (_bitCount < _width)
        {
            if (_blockRemaining == 0)
            {
                if (_position >= _data.Length || _data[_position] == 0)
                {
                    code = 0;
                    return false;
                }

                _blockRemaining = _data[_position++];
            }

            if (_position >= _data.Length)
            {
                code = 0;
                return false;
            }

            _bits |= (uint)_data[_position++] << _bitCount;
            _bitCount += 8;
            _blockRemaining--;
        }

        code = (int)(_bits & ((1u << _width) - 1));
        _bits >>= _width;
        _bitCount -= _width;
        return true;
    }
}
