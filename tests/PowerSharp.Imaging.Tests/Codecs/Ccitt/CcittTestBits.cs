// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Imaging.Tests.Codecs.Ccitt;

/// <summary>Builds the byte streams that the CCITT tests feed to the readers, from strings of bits.</summary>
internal static class CcittTestBits
{
    /// <summary>Packs a string of 0 and 1 (spaces are ignored) into bytes; the last byte is padded with zero bits.</summary>
    /// <param name="bits">The bits, in stream order.</param>
    /// <param name="leastSignificantBitFirst">True to put the first bit of each eight into the least significant position (FillOrder 2).</param>
    /// <returns>The bytes.</returns>
    internal static byte[] Pack(string bits, bool leastSignificantBitFirst = false)
    {
        string clean = bits.Replace(" ", string.Empty, StringComparison.Ordinal);
        byte[] bytes = new byte[(clean.Length + 7) / 8];
        for (int i = 0; i < clean.Length; i++)
        {
            if (clean[i] == '1')
            {
                int shift = leastSignificantBitFirst ? i & 7 : 7 - (i & 7);
                bytes[i >> 3] |= (byte)(1 << shift);
            }
        }

        return bytes;
    }

    /// <summary>Turns bytes back into the bit string in stream order.</summary>
    /// <param name="bytes">The bytes.</param>
    /// <param name="leastSignificantBitFirst">True when each byte is read from its least significant bit.</param>
    /// <returns>The bits.</returns>
    internal static string Unpack(byte[] bytes, bool leastSignificantBitFirst = false)
    {
        char[] bits = new char[bytes.Length * 8];
        for (int i = 0; i < bits.Length; i++)
        {
            int shift = leastSignificantBitFirst ? i & 7 : 7 - (i & 7);
            bits[i] = ((bytes[i >> 3] >> shift) & 1) == 1 ? '1' : '0';
        }

        return new string(bits);
    }
}
