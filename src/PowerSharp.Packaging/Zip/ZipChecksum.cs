// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Runtime.Intrinsics.Arm;

namespace PowerSharp.Packaging.Zip;

/// <summary>
/// The CRC-32 of ZIP entries (PKWARE APPNOTE 4.4.7): the reflected polynomial 0xEDB88320, the register preset to all ones and the result
/// inverted, over the uncompressed data. The implementation is table driven with eight tables ("slicing by 8"), which reads eight bytes per
/// step and gives the same value on every platform; an Arm processor with instructions for this polynomial computes it with them.
/// </summary>
/// <remarks>
/// <see cref="Update"/> is incremental: the CRC of data that arrives in pieces is <c>Finish(Update(Update(Start, first), second))</c>.
/// </remarks>
internal static class ZipChecksum
{
    /// <summary>The value that <see cref="Update"/> starts from: the register preset to all ones.</summary>
    internal const uint Start = 0xFFFFFFFFu;

    private const uint Polynomial = 0xEDB88320u;

    private const int TableSize = 256;

    private static readonly uint[] s_tables = BuildTables();

    /// <summary>Feeds bytes into the register.</summary>
    /// <param name="register">The register: <see cref="Start"/>, or what an earlier call returned.</param>
    /// <param name="data">The bytes.</param>
    /// <returns>The register after the bytes.</returns>
    internal static uint Update(uint register, ReadOnlySpan<byte> data)
    {
        uint crc = register;
        int index = 0;
        if (Crc32.Arm64.IsSupported)
        {
            // The instructions of the processor compute this polynomial.
            for (; data.Length - index >= 8; index += 8)
            {
                crc = Crc32.Arm64.ComputeCrc32(crc, BinaryPrimitives.ReadUInt64LittleEndian(data[index..]));
            }
        }

        uint[] tables = s_tables;
        while (data.Length - index >= 8)
        {
            uint low = BinaryPrimitives.ReadUInt32LittleEndian(data[index..]) ^ crc;
            uint high = BinaryPrimitives.ReadUInt32LittleEndian(data[(index + 4)..]);
            crc = tables[(7 * TableSize) + (low & 0xFF)]
                ^ tables[(6 * TableSize) + ((low >> 8) & 0xFF)]
                ^ tables[(5 * TableSize) + ((low >> 16) & 0xFF)]
                ^ tables[(4 * TableSize) + (low >> 24)]
                ^ tables[(3 * TableSize) + (high & 0xFF)]
                ^ tables[(2 * TableSize) + ((high >> 8) & 0xFF)]
                ^ tables[TableSize + ((high >> 16) & 0xFF)]
                ^ tables[high >> 24];
            index += 8;
        }

        for (; index < data.Length; index++)
        {
            crc = tables[(crc ^ data[index]) & 0xFF] ^ (crc >> 8);
        }

        return crc;
    }

    /// <summary>Turns the register into the CRC.</summary>
    /// <param name="register">The register.</param>
    /// <returns>The CRC-32.</returns>
    internal static uint Finish(uint register)
    {
        return ~register;
    }

    /// <summary>Computes the CRC-32 of some bytes.</summary>
    /// <param name="data">The bytes.</param>
    /// <returns>The CRC-32; 0 for no bytes.</returns>
    internal static uint Compute(ReadOnlySpan<byte> data)
    {
        return Finish(Update(Start, data));
    }

    private static uint[] BuildTables()
    {
        uint[] tables = new uint[8 * TableSize];
        for (uint n = 0; n < TableSize; n++)
        {
            uint value = n;
            for (int bit = 0; bit < 8; bit++)
            {
                value = (value & 1) != 0 ? Polynomial ^ (value >> 1) : value >> 1;
            }

            tables[n] = value;
        }

        for (int n = 0; n < TableSize; n++)
        {
            uint value = tables[n];
            for (int table = 1; table < 8; table++)
            {
                value = tables[value & 0xFF] ^ (value >> 8);
                tables[(table * TableSize) + n] = value;
            }
        }

        return tables;
    }
}
