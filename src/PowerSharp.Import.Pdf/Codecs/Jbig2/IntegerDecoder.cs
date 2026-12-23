// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Import.Pdf.Codecs.Jpx;

namespace PowerSharp.Import.Pdf.Codecs.Jbig2;

/// <summary>The arithmetic integer decoding procedure (ITU-T T.88 section A.2) with the contexts of one kind of value.</summary>
internal sealed class IntegerDecoder
{
    // The bits and the offset of the ranges of table A.1, in the order of their prefixes 0, 10, 110, 1110, 11110 and 11111.
    private static readonly (int Bits, int Offset)[] s_ranges = [(2, 0), (4, 4), (6, 20), (8, 84), (12, 340), (32, 4436)];

    private readonly byte[] _contexts = new byte[512];

    /// <summary>Decodes a value.</summary>
    /// <param name="decoder">The arithmetic decoder.</param>
    /// <returns>The value, or <see langword="null"/> for the out-of-band value.</returns>
    public long? Decode(MqDecoder decoder)
    {
        int previous = 1;
        bool negative = Bit(decoder, ref previous) != 0;
        int range = 0;
        while (range < s_ranges.Length - 1 && Bit(decoder, ref previous) != 0)
        {
            range++;
        }

        long value = 0;
        for (int i = 0; i < s_ranges[range].Bits; i++)
        {
            value = (value << 1) | (uint)Bit(decoder, ref previous);
        }

        value += s_ranges[range].Offset;
        return !negative ? value : value == 0 ? null : -value;
    }

    private int Bit(MqDecoder decoder, ref int previous)
    {
        int bit = decoder.Decode(ref _contexts[previous]);
        previous = previous < 256 ? (previous << 1) | bit : (((previous << 1) | bit) & 511) | 256;
        return bit;
    }
}

/// <summary>The arithmetic decoding procedure for symbol identifiers (ITU-T T.88 section A.3).</summary>
/// <param name="length">The number of bits of an identifier; the caller has paid for that many symbols.</param>
internal sealed class SymbolIdDecoder(int length)
{
    private readonly byte[] _contexts = new byte[1 << length];

    /// <summary>Decodes an identifier.</summary>
    /// <param name="decoder">The arithmetic decoder.</param>
    /// <returns>The identifier.</returns>
    public int Decode(MqDecoder decoder)
    {
        int previous = 1;
        for (int i = 0; i < length; i++)
        {
            previous = (previous << 1) | decoder.Decode(ref _contexts[previous]);
        }

        return previous - (1 << length);
    }
}
