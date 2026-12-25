// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Xml;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Operations;
using PowerSharp.Vba;

namespace PowerSharp.Security.Risk;

/// <summary>
/// Tells an office document from another ZIP archive and finds its macros, by the central directory and the content types alone (FR-SEC-210).
/// </summary>
/// <remarks>
/// The readers of the packaging layer read ahead in larger blocks than a classification may (FR-SEC-212), so the few fields are read here. What does not
/// fit the simple form (ZIP64, several disks, a long comment, a directory beyond the budget) is not guessed: the result is then
/// <see cref="OleRiskFlags.NotFullyChecked"/>, with <see cref="OleRiskFlags.Archive"/> because no office document was recognized.
/// </remarks>
internal static class ZipRiskScanner
{
    private const int EndRecordBytes = 22;
    private const int EntryBytes = 46;
    private const int LocalHeaderBytes = 30;
    private const int MaxTailBytes = 4096;
    private const int MaxContentTypesBytes = 1024 * 1024;
    private const OleRiskFlags Unknown = OleRiskFlags.Archive | OleRiskFlags.NotFullyChecked;

    /// <summary>Classifies a ZIP archive.</summary>
    /// <param name="payload">The archive.</param>
    /// <param name="start">Where the archive starts in the stream.</param>
    /// <param name="length">The length of the archive.</param>
    /// <param name="scope">The operation: limits and cancellation.</param>
    /// <returns>The flags.</returns>
    /// <exception cref="RiskReadBudgetException">The budget of the payload is used up.</exception>
    internal static OleRiskFlags Classify(RiskReadBudget payload, long start, long length, OperationScope scope)
    {
        if (!TryReadDirectory(payload, start, length, out byte[] directory, out int count, out long shift))
        {
            return Unknown;
        }

        bool hasTypes = false;
        bool hasRelationships = false;
        bool hasMimeType = false;
        bool hasManifest = false;
        bool hasContent = false;
        bool hasScripts = false;
        bool hasVba = false;
        bool hasRiskyName = false;
        ReadOnlySpan<byte> types = default;
        ReadOnlySpan<byte> rest = directory;
        for (int i = 0; i < count; i++)
        {
            scope.Cancellation.ThrowIfCancellationRequested();
            if (rest.Length < EntryBytes || !rest.StartsWith("PK\u0001\u0002"u8))
            {
                return Unknown;
            }

            int nameLength = BinaryPrimitives.ReadUInt16LittleEndian(rest[28..]);
            int entryLength = EntryBytes + nameLength + BinaryPrimitives.ReadUInt16LittleEndian(rest[30..]) + BinaryPrimitives.ReadUInt16LittleEndian(rest[32..]);
            if (entryLength > rest.Length)
            {
                return Unknown;
            }

            string name = Encoding.Latin1.GetString(rest.Slice(EntryBytes, nameLength)).Replace('\\', '/').TrimStart('/');
            if (Is(name, "[Content_Types].xml"))
            {
                hasTypes = true;
                types = rest[..entryLength];
            }

            hasRelationships |= Is(name, "_rels/.rels");
            hasMimeType |= Is(name, "mimetype");
            hasManifest |= Is(name, "META-INF/manifest.xml");
            hasContent |= Is(name, "content.xml");
            hasScripts |= name.StartsWith("Basic/", StringComparison.OrdinalIgnoreCase) || name.StartsWith("Scripts/", StringComparison.OrdinalIgnoreCase);
            hasVba |= name.EndsWith("vbaProject.bin", StringComparison.OrdinalIgnoreCase);
            hasRiskyName |= RiskFileNames.Classify(name) != OleRiskFlags.None;
            rest = rest[entryLength..];
        }

        if (!rest.IsEmpty)
        {
            // Entries beyond the stated number: another reader may see them.
            return Unknown;
        }

        if (hasTypes && hasRelationships)
        {
            OleRiskFlags flags = hasVba ? OleRiskFlags.MacroEnabledDocument : ReadContentTypes(payload, start, length, shift, types, scope);

            // A program between the parts of a document is no part of the document.
            return hasRiskyName ? flags | OleRiskFlags.Archive : flags;
        }

        if (hasMimeType && hasManifest && hasContent)
        {
            return (hasScripts ? OleRiskFlags.MacroEnabledDocument : OleRiskFlags.None) | (hasRiskyName ? OleRiskFlags.Archive : OleRiskFlags.None);
        }

        return OleRiskFlags.Archive;
    }

    private static bool Is(string name, string expected)
    {
        return string.Equals(name, expected, StringComparison.OrdinalIgnoreCase);
    }

    private static bool TryReadDirectory(RiskReadBudget payload, long start, long length, out byte[] directory, out int count, out long shift)
    {
        directory = [];
        count = 0;
        shift = 0;
        if (length < EndRecordBytes)
        {
            return false;
        }

        // Nearly every archive ends with the end record; only one with a comment needs more of the tail.
        Span<byte> tail = new byte[(int)Math.Min(length, MaxTailBytes)];
        Span<byte> end = tail[^EndRecordBytes..];
        ReadAt(payload, start + length - EndRecordBytes, end);
        int position = tail.Length - EndRecordBytes;
        if (!IsEndRecord(end, 0))
        {
            ReadAt(payload, start + length - tail.Length, tail[..position]);
            do
            {
                position--;
            }
            while (position >= 0 && !IsEndRecord(tail[position..], tail.Length - position - EndRecordBytes));
        }

        if (position < 0)
        {
            return false;
        }

        ReadOnlySpan<byte> record = tail[position..];
        ushort disk = BinaryPrimitives.ReadUInt16LittleEndian(record[4..]);
        ushort directoryDisk = BinaryPrimitives.ReadUInt16LittleEndian(record[6..]);
        ushort here = BinaryPrimitives.ReadUInt16LittleEndian(record[8..]);
        ushort total = BinaryPrimitives.ReadUInt16LittleEndian(record[10..]);
        uint size = BinaryPrimitives.ReadUInt32LittleEndian(record[12..]);
        uint offset = BinaryPrimitives.ReadUInt32LittleEndian(record[16..]);
        long recordStart = length - tail.Length + position;
        if (disk != 0 || directoryDisk != 0 || here != total || total == ushort.MaxValue || size == uint.MaxValue || offset == uint.MaxValue
            || size > recordStart || size > payload.Remaining || offset > recordStart - size)
        {
            return false;
        }

        // Data in front of the archive moves everything by the same distance.
        long directoryStart = recordStart - size;
        shift = directoryStart - offset;
        count = total;
        directory = new byte[size];
        ReadAt(payload, start + directoryStart, directory);
        return true;
    }

    private static bool IsEndRecord(ReadOnlySpan<byte> record, int commentLength)
    {
        return record.StartsWith("PK\u0005\u0006"u8) && BinaryPrimitives.ReadUInt16LittleEndian(record[20..]) == commentLength;
    }

    // The VBA part can have any name; its content type cannot be another one (SR-VBA-007).
    private static OleRiskFlags ReadContentTypes(RiskReadBudget payload, long start, long length, long shift, ReadOnlySpan<byte> entry, OperationScope scope)
    {
        ushort flags = BinaryPrimitives.ReadUInt16LittleEndian(entry[8..]);
        ushort method = BinaryPrimitives.ReadUInt16LittleEndian(entry[10..]);
        uint size = BinaryPrimitives.ReadUInt32LittleEndian(entry[20..]);
        long header = BinaryPrimitives.ReadUInt32LittleEndian(entry[42..]) + shift;
        if ((flags & 1) != 0 || method is not (0 or 8) || header > length - LocalHeaderBytes)
        {
            return OleRiskFlags.NotFullyChecked;
        }

        Span<byte> local = stackalloc byte[LocalHeaderBytes];
        ReadAt(payload, start + header, local);
        long data = header + LocalHeaderBytes + BinaryPrimitives.ReadUInt16LittleEndian(local[26..]) + BinaryPrimitives.ReadUInt16LittleEndian(local[28..]);
        if (!local.StartsWith("PK\u0003\u0004"u8) || size > payload.Remaining || data > length - size)
        {
            return OleRiskFlags.NotFullyChecked;
        }

        byte[] compressed = new byte[size];
        ReadAt(payload, start + data, compressed);
        using var source = new MemoryStream(compressed);
        using Stream content = method == 0 ? source : new DeflateStream(source, CompressionMode.Decompress);
        return ReadContentTypes(content, scope);
    }

    /// <summary>Looks for the VBA project in the content types of an office document.</summary>
    /// <param name="content">The XML.</param>
    /// <param name="scope">The operation.</param>
    /// <returns>The flag of macros, or <see cref="OleRiskFlags.NotFullyChecked"/> for content types that cannot be read.</returns>
    internal static OleRiskFlags ReadContentTypes(Stream content, OperationScope scope)
    {
        try
        {
            using var xml = new MemoryStream();
            byte[] buffer = new byte[8192];
            for (int read; (read = content.Read(buffer)) > 0;)
            {
                if (xml.Length + read > MaxContentTypesBytes)
                {
                    return OleRiskFlags.NotFullyChecked;
                }

                xml.Write(buffer, 0, read);
            }

            xml.Position = 0;
            using XmlReader reader = SafeXml.CreateReader(xml, new SafeXmlReaderOptions(RecoverInvalidCharacters: false), scope);
            while (reader.Read())
            {
                if (reader.NodeType == XmlNodeType.Element && VbaProjectLocator.IsProjectContentType(reader.GetAttribute("ContentType")))
                {
                    return OleRiskFlags.MacroEnabledDocument;
                }
            }

            return OleRiskFlags.None;
        }
        catch (Exception exception) when (exception is InvalidDataException or XmlException)
        {
            return OleRiskFlags.NotFullyChecked;
        }
    }

    private static void ReadAt(RiskReadBudget payload, long position, Span<byte> buffer)
    {
        payload.Position = position;
        payload.ReadExactly(buffer);
    }
}
