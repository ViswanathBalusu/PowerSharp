// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.Imaging.Codecs.WebP;

/// <summary>The boolean entropy encoder of RFC 6386, section 7.</summary>
internal sealed class Vp8BoolEncoder
{
    private readonly List<byte> _bytes = [];
    private ulong _low;
    private uint _range = 255;
    private int _pending;

    /// <summary>Gets the number of bytes written so far, which misses the last two of <see cref="Finish"/>.</summary>
    internal int Length => _bytes.Count;

    /// <summary>Writes one bit whose chance to be zero is <paramref name="probability"/> of 256.</summary>
    internal void Write(int bit, int probability)
    {
        uint split = 1 + (((_range - 1) * (uint)probability) >> 8);
        if (bit != 0)
        {
            _low += split;
            _range -= split;
        }
        else
        {
            _range = split;
        }

        while (_range < 128)
        {
            _range <<= 1;
            _low <<= 1;
            if (++_pending == 8)
            {
                Emit();
            }
        }
    }

    internal void Literal(int value, int count)
    {
        while (count-- > 0)
        {
            Write((value >> count) & 1, 128);
        }
    }

    /// <summary>Writes the bits that are held back and returns everything. The encoder cannot be used afterwards.</summary>
    internal byte[] Finish()
    {
        _low <<= 8 - _pending;
        _pending = 8;
        Emit();
        _low <<= 8;
        _pending = 8;
        Emit();
        return [.. _bytes];
    }

    // The top eight of the sixteen bits held, and a carry into the bytes before when there is one.
    private void Emit()
    {
        ulong top = _low >> 8;
        if ((top & 0x100) != 0)
        {
            int i = _bytes.Count - 1;
            while (_bytes[i] == 255)
            {
                _bytes[i--] = 0;
            }

            _bytes[i]++;
        }

        _bytes.Add((byte)top);
        _low &= 0xFF;
        _pending = 0;
    }
}
