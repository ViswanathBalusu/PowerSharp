// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.IO;
using System.Text;
using PowerSharp.Security.Risk;

namespace PowerSharp.Objects;

/// <summary>The <c>\1Ole10Native</c> stream of a <c>Package</c> object (spec 15 section 6.6, FR-MED-112).</summary>
internal static class Ole10NativeStream
{
    /// <summary>The name of the stream.</summary>
    internal const string Name = "\u0001Ole10Native";

    /// <summary>Reads label, paths and the place of the data; the Unicode variants are preferred when they are there.</summary>
    /// <param name="stream">The seekable stream.</param>
    /// <param name="dataOffset">Where the file data starts.</param>
    /// <returns>The package, or <see langword="null"/> for a stream of another layout.</returns>
    internal static OlePackageInfo? Read(Stream stream, out long dataOffset)
    {
        Ole10NativePackage? package = Ole10NativeReader.Read(stream);
        dataOffset = package?.DataOffset ?? 0;
        return package is null
            ? null
            : new OlePackageInfo(
                package.UnicodeLabel ?? package.Label,
                package.UnicodeSourcePath ?? package.SourcePath,
                package.UnicodeTemporaryPath ?? package.TemporaryPath,
                package.DataLength);
    }

    /// <summary>Writes a stream with the file name as label and as both paths, in the ANSI and the Unicode form.</summary>
    /// <param name="fileName">The name of the file, without a path.</param>
    /// <param name="data">The bytes of the file.</param>
    /// <returns>The stream.</returns>
    internal static byte[] Write(string fileName, ReadOnlySpan<byte> data)
    {
        Encoding ansi = CodePagesEncodingProvider.Instance.GetEncoding(1252) ?? Encoding.Latin1;
        byte[] name = ansi.GetBytes(fileName + "\0");
        byte[] unicode = Encoding.Unicode.GetBytes(fileName);
        int length = checked(sizeof(uint) + sizeof(ushort) + (2 * name.Length) + 4 + 4 + name.Length + 4 + data.Length + (3 * (4 + unicode.Length)));
        byte[] stream = new byte[length];
        int position = 0;
        UInt32(stream, ref position, (uint)(length - sizeof(uint)));
        BinaryPrimitives.WriteUInt16LittleEndian(stream.AsSpan(position), 2);
        position += sizeof(ushort);
        Bytes(stream, ref position, name);
        Bytes(stream, ref position, name);
        UInt32(stream, ref position, 0x00030000);
        UInt32(stream, ref position, (uint)name.Length);
        Bytes(stream, ref position, name);
        UInt32(stream, ref position, (uint)data.Length);
        Bytes(stream, ref position, data);
        for (int i = 0; i < 3; i++)
        {
            UInt32(stream, ref position, (uint)fileName.Length);
            Bytes(stream, ref position, unicode);
        }

        return stream;
    }

    private static void UInt32(byte[] stream, ref int position, uint value)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(stream.AsSpan(position), value);
        position += sizeof(uint);
    }

    private static void Bytes(byte[] stream, ref int position, ReadOnlySpan<byte> value)
    {
        value.CopyTo(stream.AsSpan(position));
        position += value.Length;
    }
}
