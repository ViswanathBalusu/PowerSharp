// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Text;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Security.Risk;

/// <summary>
/// What the first bytes of a large container say when its directory is behind them (FR-SEC-212): the packaged file of a compound file, whose stream often comes
/// first, a VBA project whose name is seen, and the content types of an office document, which programs write as the first entry. Whatever is found is a fact; what
/// is not found may still be in the rest, so the caller adds <see cref="OleRiskFlags.NotFullyChecked"/>.
/// </summary>
internal static class RiskHeadScanner
{
    private const int CompoundHeaderBytes = 512;
    private const int SectorShiftOffset = 30;
    private const int LocalHeaderBytes = 30;

    // The size, the type of a package (2) and the first byte of its label.
    private const int NativeHeaderBytes = 7;

    private static ReadOnlySpan<byte> VbaProjectName => "_\0V\0B\0A\0_\0P\0R\0O\0J\0E\0C\0T\0"u8;

    /// <summary>Looks at the first bytes of a compound file.</summary>
    /// <param name="head">The bytes.</param>
    /// <param name="length">The length of the whole file.</param>
    /// <returns>What was found.</returns>
    internal static OleRiskFlags ClassifyCompoundFile(ReadOnlyMemory<byte> head, long length)
    {
        ReadOnlySpan<byte> bytes = head.Span;
        OleRiskFlags flags = bytes.IndexOf(VbaProjectName) >= 0 ? OleRiskFlags.MacroEnabledDocument : OleRiskFlags.None;
        if (bytes.Length < CompoundHeaderBytes)
        {
            return flags;
        }

        // Sectors of 512 bytes or of 4096; the header takes one.
        int sector = BinaryPrimitives.ReadUInt16LittleEndian(bytes[SectorShiftOffset..]) == 12 ? 4096 : CompoundHeaderBytes;
        for (int start = sector; start <= bytes.Length - NativeHeaderBytes; start += sector)
        {
            uint size = BinaryPrimitives.ReadUInt32LittleEndian(bytes[start..]);
            if (size > length - start - sizeof(uint) || BinaryPrimitives.ReadUInt16LittleEndian(bytes[(start + sizeof(uint))..]) != 2)
            {
                continue;
            }

            using var rest = new MemoryStream(head[start..].ToArray(), writable: false);
            using var stream = new RiskHeadStream(rest, length - start, bytes.Length - start);
            if (ReadPackage(stream) is { } package)
            {
                flags |= OleRiskClassifier.ClassifyPackage(package);
            }
        }

        return flags;
    }

    /// <summary>Looks at the first bytes of a ZIP archive.</summary>
    /// <param name="head">The bytes.</param>
    /// <param name="scope">The operation.</param>
    /// <returns>What was found.</returns>
    internal static OleRiskFlags ClassifyArchive(ReadOnlyMemory<byte> head, OperationScope scope)
    {
        ReadOnlySpan<byte> bytes = head.Span;
        OleRiskFlags flags = OleRiskFlags.None;
        bool isDocument = false;
        for (int start = 0; start <= bytes.Length - LocalHeaderBytes;)
        {
            ReadOnlySpan<byte> header = bytes[start..];
            int nameLength = BinaryPrimitives.ReadUInt16LittleEndian(header[26..]);
            int data = LocalHeaderBytes + nameLength + BinaryPrimitives.ReadUInt16LittleEndian(header[28..]);
            if (header.StartsWith("PK\u0003\u0004"u8) && data <= header.Length)
            {
                string name = Encoding.Latin1.GetString(header.Slice(LocalHeaderBytes, nameLength)).Replace('\\', '/').TrimStart('/');
                isDocument |= string.Equals(name, "mimetype", StringComparison.OrdinalIgnoreCase);
                if (name.EndsWith("vbaProject.bin", StringComparison.OrdinalIgnoreCase))
                {
                    flags |= OleRiskFlags.MacroEnabledDocument;
                }
                else if (string.Equals(name, "[Content_Types].xml", StringComparison.OrdinalIgnoreCase))
                {
                    isDocument = true;
                    flags |= ReadContentTypes(head[(start + data)..], header, scope);
                }
            }

            // The size of an entry may stand behind its data, so the next header is looked for.
            int next = bytes[(start + sizeof(uint))..].IndexOf("PK\u0003\u0004"u8);
            if (next < 0)
            {
                break;
            }

            start += sizeof(uint) + next;
        }

        return isDocument ? flags : flags | OleRiskFlags.Archive;
    }

    private static OleRiskFlags ReadContentTypes(ReadOnlyMemory<byte> data, ReadOnlySpan<byte> header, OperationScope scope)
    {
        ushort general = BinaryPrimitives.ReadUInt16LittleEndian(header[6..]);
        ushort method = BinaryPrimitives.ReadUInt16LittleEndian(header[8..]);
        uint size = BinaryPrimitives.ReadUInt32LittleEndian(header[18..]);
        bool isSizeKnown = (general & 8) == 0;
        if ((general & 1) != 0 || method is not (0 or 8) || (method == 0 && !isSizeKnown))
        {
            return OleRiskFlags.None;
        }

        // A compressed entry ends by itself, wherever its size stands.
        using var source = new MemoryStream(data[..(isSizeKnown ? (int)Math.Min(size, (uint)data.Length) : data.Length)].ToArray(), writable: false);
        using Stream content = method == 0 ? source : new DeflateStream(source, CompressionMode.Decompress);
        return ZipRiskScanner.ReadContentTypes(content, scope) & OleRiskFlags.MacroEnabledDocument;
    }

    private static Ole10NativePackage? ReadPackage(RiskHeadStream stream)
    {
        try
        {
            return Ole10NativeReader.Read(stream);
        }
        catch (Exception exception) when (exception is IOException)
        {
            return null;
        }
    }
}
