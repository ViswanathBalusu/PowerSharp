// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Import.Pdf.Codecs.Jpx;

/// <summary>
/// The adaptive binary arithmetic decoder (the MQ decoder) that JPEG 2000 and JBIG2 share: ITU-T T.800 annex C.3 and ITU-T T.88 annex E.3 define the same
/// procedures and the same probability table.
/// </summary>
/// <remarks>
/// A context is one byte that the caller keeps: the index into the table in the upper bits and the more probable symbol in the lowest one, so an array of
/// zeros is a set of fresh JBIG2 contexts. The decoder never reads outside its data. Past the end it sees a marker, which feeds it one bits (T.800 section
/// D.4.1), so it always returns a decision and the caller bounds the number of decisions.
/// </remarks>
internal sealed class MqDecoder
{
    // T.800 table C.2 and T.88 table E.1.
    private static readonly ushort[] s_probability =
    [
        0x5601, 0x3401, 0x1801, 0x0AC1, 0x0521, 0x0221, 0x5601, 0x5401, 0x4801, 0x3801, 0x3001, 0x2401, 0x1C01, 0x1601, 0x5601, 0x5401,
        0x5101, 0x4801, 0x3801, 0x3401, 0x3001, 0x2801, 0x2401, 0x2201, 0x1C01, 0x1801, 0x1601, 0x1401, 0x1201, 0x1101, 0x0AC1, 0x09C1,
        0x08A1, 0x0521, 0x0441, 0x02A1, 0x0221, 0x0141, 0x0111, 0x0085, 0x0049, 0x0025, 0x0015, 0x0009, 0x0005, 0x0001, 0x5601,
    ];

    private static readonly byte[] s_nextMoreProbable =
    [
        1, 2, 3, 4, 5, 38, 7, 8, 9, 10, 11, 12, 13, 29, 15, 16, 17, 18, 19, 20, 21, 22, 23, 24, 25, 26, 27, 28, 29, 30, 31, 32, 33, 34, 35, 36, 37, 38, 39, 40, 41,
        42, 43, 44, 45, 45, 46,
    ];

    private static readonly byte[] s_nextLessProbable =
    [
        1, 6, 9, 12, 29, 33, 6, 14, 14, 14, 17, 18, 20, 21, 14, 14, 15, 16, 17, 18, 19, 19, 20, 21, 22, 23, 24, 25, 26, 27, 28, 29, 30, 31, 32, 33, 34, 35, 36, 37,
        38, 39, 40, 41, 42, 43, 46,
    ];

    // The states where a less probable symbol switches the sense of the more probable one: 0, 6 and 14.
    private const ulong SwitchStates = (1UL << 0) | (1UL << 6) | (1UL << 14);

    private readonly ReadOnlyMemory<byte> _data;
    private int _position;
    private uint _code;
    private uint _interval;
    private int _shifts;

    /// <summary>Initializes the decoder at the first byte of a codeword segment (INITDEC).</summary>
    /// <param name="data">The segment; it must stay unchanged while the decoder is used.</param>
    public MqDecoder(ReadOnlyMemory<byte> data)
    {
        _data = data;
        _code = (uint)At(0) << 16;
        ReadByte();
        _code <<= 7;
        _shifts -= 7;
        _interval = 0x8000;
    }

    /// <summary>Gets a value that tells whether all bytes were used, so the decisions rest on the bits behind the end.</summary>
    public bool IsPastEnd => _position >= _data.Length;

    /// <summary>Makes a context in a given state.</summary>
    /// <param name="index">The index into the probability table.</param>
    /// <returns>The context, with 0 as the more probable symbol.</returns>
    public static byte Context(int index)
    {
        return (byte)(index << 1);
    }

    /// <summary>Decodes one decision (DECODE).</summary>
    /// <param name="context">The context, which is updated.</param>
    /// <returns>0 or 1.</returns>
    public int Decode(ref byte context)
    {
        int state = context >> 1;
        int symbol = context & 1;
        uint probability = s_probability[state];
        _interval -= probability;
        bool lessProbable;
        if ((_code >> 16) < probability)
        {
            // LPS_EXCHANGE: the larger part of the interval always belongs to the more probable symbol.
            lessProbable = _interval >= probability;
            _interval = probability;
        }
        else
        {
            _code -= probability << 16;
            if ((_interval & 0x8000) != 0)
            {
                return symbol;
            }

            // MPS_EXCHANGE.
            lessProbable = _interval < probability;
        }

        if (lessProbable)
        {
            int kept = (SwitchStates >> state & 1) != 0 ? 1 - symbol : symbol;
            context = (byte)((s_nextLessProbable[state] << 1) | kept);
            symbol = 1 - symbol;
        }
        else
        {
            context = (byte)((s_nextMoreProbable[state] << 1) | symbol);
        }

        do
        {
            if (_shifts == 0)
            {
                ReadByte();
            }

            _interval <<= 1;
            _code <<= 1;
            _shifts--;
        }
        while ((_interval & 0x8000) == 0);

        return symbol;
    }

    // BYTEIN: undoes the bit stuffing after 0xFF; a marker (0xFF and a byte above 0x8F) is not consumed.
    private void ReadByte()
    {
        if (At(_position) == 0xFF)
        {
            byte next = At(_position + 1);
            if (next > 0x8F)
            {
                _code += 0xFF00;
                _shifts = 8;
            }
            else
            {
                _position++;
                _code += (uint)next << 9;
                _shifts = 7;
            }
        }
        else
        {
            _position++;
            _code += (uint)At(_position) << 8;
            _shifts = 8;
        }
    }

    private byte At(int index)
    {
        ReadOnlySpan<byte> data = _data.Span;
        return (uint)index < (uint)data.Length ? data[index] : (byte)0xFF;
    }
}
