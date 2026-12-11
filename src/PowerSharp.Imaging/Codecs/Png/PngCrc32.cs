// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;

namespace PowerSharp.Imaging.Codecs.Png;

/// <summary>
/// The CRC-32 of PNG (W3C PNG Third Edition, section 5.5 and annex D): the reflected polynomial 0xEDB88320, the register preset to
/// all ones and the result inverted, computed over the chunk type and the chunk data. The implementation is table driven with eight
/// tables ("slicing by 8"), which reads eight bytes per step and gives the same value on every platform.
/// </summary>
/// <remarks>
/// <see cref="Update"/> is incremental: the CRC of a chunk is <c>Finish(Update(Update(Start, type), data))</c>.
/// </remarks>
internal static class PngCrc32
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
        uint[] tables = s_tables;
        uint crc = register;
        int index = 0;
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

    /// <summary>Computes the CRC-32 of a chunk: its type and its data.</summary>
    /// <param name="type">The four bytes of the chunk type.</param>
    /// <param name="data">The chunk data.</param>
    /// <returns>The CRC-32 that the chunk must carry after its data.</returns>
    internal static uint Compute(ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
    {
        return Finish(Update(Update(Start, type), data));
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
