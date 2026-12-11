// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;

namespace PowerSharp.Formats.Ppt.Records;

/// <summary>
/// The 8-byte header that starts every [MS-PPT] and [MS-ODRAW] record (<c>RecordHeader</c>, FR-PPT-010): a little-endian
/// <c>uint16</c> whose low 4 bits are <c>recVer</c> and whose high 12 bits are <c>recInstance</c>, then <c>recType</c> as a
/// <c>uint16</c> and <c>recLen</c> as a <c>uint32</c>.
/// </summary>
/// <remarks>
/// The header is a value read from the bytes; it is not validated against the bytes that follow it. <see cref="RecordReader"/> does
/// that, because only it knows where the parent ends.
/// </remarks>
/// <param name="Version"><c>recVer</c>, 0 to 15; <see cref="ContainerVersion"/> marks a container.</param>
/// <param name="Instance"><c>recInstance</c>, 0 to 4095; its meaning depends on <see cref="Type"/>.</param>
/// <param name="Type"><c>recType</c>: the record type.</param>
/// <param name="Length"><c>recLen</c>: the number of bytes after the header, as the file states it.</param>
internal readonly record struct RecordHeader(byte Version, ushort Instance, ushort Type, uint Length)
{
    /// <summary>The size of the header in bytes.</summary>
    internal const int Size = 8;

    /// <summary>The <c>recVer</c> value of a container, whose body is a sequence of child records.</summary>
    internal const byte ContainerVersion = 0xF;

    /// <summary>The largest <c>recInstance</c> value (12 bits).</summary>
    internal const ushort MaxInstance = 0x0FFF;

    /// <summary>Gets a value indicating whether the record is a container: <c>recVer</c> is 0xF and the body holds child records.</summary>
    internal bool IsContainer => Version == ContainerVersion;

    /// <summary>Decodes a header from the start of <paramref name="source"/>.</summary>
    /// <param name="source">The bytes at the header; only the first 8 are read.</param>
    /// <param name="header">The decoded header, or <see langword="default"/> when <paramref name="source"/> has fewer than 8 bytes.</param>
    /// <returns><see langword="true"/> when <paramref name="source"/> holds all 8 bytes of a header.</returns>
    internal static bool TryRead(ReadOnlySpan<byte> source, out RecordHeader header)
    {
        if (source.Length < Size)
        {
            header = default;
            return false;
        }

        ushort verAndInstance = BinaryPrimitives.ReadUInt16LittleEndian(source);
        header = new RecordHeader(
            (byte)(verAndInstance & 0x000F),
            (ushort)(verAndInstance >> 4),
            BinaryPrimitives.ReadUInt16LittleEndian(source[2..]),
            BinaryPrimitives.ReadUInt32LittleEndian(source[4..]));
        return true;
    }
}
