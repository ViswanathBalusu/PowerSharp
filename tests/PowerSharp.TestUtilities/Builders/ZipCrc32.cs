// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Testing.Builders;

/// <summary>
/// CRC-32 as used by ZIP (ISO 3309 / ITU-T V.42, reflected polynomial 0xEDB88320). The test utilities may not
/// reference System.IO.Hashing (FR-TST-025), so the checksum is implemented here from the standard.
/// </summary>
public static class ZipCrc32
{
    private static readonly uint[] s_table = CreateTable();

    /// <summary>Computes the CRC-32 of <paramref name="data"/>.</summary>
    /// <param name="data">The bytes to checksum.</param>
    /// <returns>The checksum; for the ASCII bytes of "123456789" it is 0xCBF43926.</returns>
    public static uint Compute(ReadOnlySpan<byte> data)
    {
        return Update(0, data);
    }

    /// <summary>Continues a CRC-32 over more bytes.</summary>
    /// <param name="crc">The checksum of the bytes so far (0 for none).</param>
    /// <param name="data">The next bytes.</param>
    /// <returns>The checksum of all bytes.</returns>
    public static uint Update(uint crc, ReadOnlySpan<byte> data)
    {
        uint c = ~crc;
        foreach (byte b in data)
        {
            c = s_table[(c ^ b) & 0xFF] ^ (c >> 8);
        }

        return ~c;
    }

    private static uint[] CreateTable()
    {
        uint[] table = new uint[256];
        for (uint n = 0; n < table.Length; n++)
        {
            uint c = n;
            for (int k = 0; k < 8; k++)
            {
                c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            }

            table[n] = c;
        }

        return table;
    }
}
