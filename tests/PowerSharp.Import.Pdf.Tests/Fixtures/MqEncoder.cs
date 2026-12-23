// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.Import.Pdf.Tests.Fixtures;

/// <summary>
/// The arithmetic encoder of ITU-T T.88 annex E.2 and ITU-T T.800 annex C.2, which the tests make their data with. The test sequence of T.88 section H.2
/// checks it against the standard.
/// </summary>
internal sealed class MqEncoder
{
    // Table E.1: Qe, NMPS, NLPS, SWITCH.
    private static readonly (uint Qe, int Nmps, int Nlps, int Switch)[] s_table =
    [
        (0x5601, 1, 1, 1), (0x3401, 2, 6, 0), (0x1801, 3, 9, 0), (0x0AC1, 4, 12, 0), (0x0521, 5, 29, 0), (0x0221, 38, 33, 0), (0x5601, 7, 6, 1),
        (0x5401, 8, 14, 0), (0x4801, 9, 14, 0), (0x3801, 10, 14, 0), (0x3001, 11, 17, 0), (0x2401, 12, 18, 0), (0x1C01, 13, 20, 0), (0x1601, 29, 21, 0),
        (0x5601, 15, 14, 1), (0x5401, 16, 14, 0), (0x5101, 17, 15, 0), (0x4801, 18, 16, 0), (0x3801, 19, 17, 0), (0x3401, 20, 18, 0), (0x3001, 21, 19, 0),
        (0x2801, 22, 19, 0), (0x2401, 23, 20, 0), (0x2201, 24, 21, 0), (0x1C01, 25, 22, 0), (0x1801, 26, 23, 0), (0x1601, 27, 24, 0), (0x1401, 28, 25, 0),
        (0x1201, 29, 26, 0), (0x1101, 30, 27, 0), (0x0AC1, 31, 28, 0), (0x09C1, 32, 29, 0), (0x08A1, 33, 30, 0), (0x0521, 34, 31, 0), (0x0441, 35, 32, 0),
        (0x02A1, 36, 33, 0), (0x0221, 37, 34, 0), (0x0141, 38, 35, 0), (0x0111, 39, 36, 0), (0x0085, 40, 37, 0), (0x0049, 41, 38, 0), (0x0025, 42, 39, 0),
        (0x0015, 43, 40, 0), (0x0009, 44, 41, 0), (0x0005, 45, 42, 0), (0x0001, 45, 43, 0), (0x5601, 46, 46, 0),
    ];

    // The byte in front of the data is that of BPST - 1.
    private readonly List<byte> _bytes = [0];
    private uint _c;
    private uint _a = 0x8000;
    private int _ct = 12;

    public void Encode(MqContext context, int decision)
    {
        (uint qe, int nmps, int nlps, int swap) = s_table[context.Index];
        _a -= qe;
        if (decision == context.Mps)
        {
            if ((_a & 0x8000) != 0)
            {
                _c += qe;
                return;
            }

            if (_a < qe)
            {
                _a = qe;
            }
            else
            {
                _c += qe;
            }

            context.Index = nmps;
        }
        else
        {
            if (_a < qe)
            {
                _c += qe;
            }
            else
            {
                _a = qe;
            }

            context.Mps ^= swap;
            context.Index = nlps;
        }

        do
        {
            _a <<= 1;
            _c <<= 1;
            if (--_ct == 0)
            {
                ByteOut();
            }
        }
        while ((_a & 0x8000) == 0);
    }

    /// <summary>Ends the segment (FLUSH).</summary>
    /// <param name="marker">Whether the marker FF AC of JBIG2 is appended; JPEG 2000 drops a last FF instead.</param>
    public byte[] Finish(bool marker = true)
    {
        uint limit = _c + _a;
        _c |= 0xFFFF;
        if (_c >= limit)
        {
            _c -= 0x8000;
        }

        _c <<= _ct;
        ByteOut();
        _c <<= _ct;
        ByteOut();
        List<byte> result = _bytes[1..];
        if (result[^1] == 0xFF)
        {
            result.RemoveAt(result.Count - 1);
        }

        return marker ? [.. result, 0xFF, 0xAC] : [.. result];
    }

    private void ByteOut()
    {
        if (_bytes[^1] != 0xFF && _c >= 0x8000000)
        {
            _bytes[^1]++;
            if (_bytes[^1] == 0xFF)
            {
                _c &= 0x7FFFFFF;
            }
        }

        if (_bytes[^1] == 0xFF)
        {
            _bytes.Add((byte)(_c >> 20));
            _c &= 0xFFFFF;
            _ct = 7;
        }
        else
        {
            _bytes.Add((byte)(_c >> 19));
            _c &= 0x7FFFF;
            _ct = 8;
        }
    }
}

/// <summary>The state of one context of <see cref="MqEncoder"/>.</summary>
internal sealed class MqContext
{
    public int Index { get; set; }

    public int Mps { get; set; }
}
