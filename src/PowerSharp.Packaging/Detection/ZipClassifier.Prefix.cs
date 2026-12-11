// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Xml;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Xml;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Packaging.Detection;

// The classification from the local file headers in the sniffed prefix, for inputs without a usable central directory (FR-PKG-410).
internal sealed partial class ZipClassifier
{
    // The most local headers that the walk follows; the items that matter are the first ones.
    private const int MaxLocalHeaders = 64;

    private const ushort EncryptedFlags = 0x0001 | 0x0040;
    private const ushort DataDescriptorFlag = 0x0008;
    private const int DataDescriptorWithSignatureLength = 16;

    // The offsets of the fields of a local file header (APPNOTE 4.3.7).
    private const int FlagsOffset = 6;
    private const int MethodOffset = 8;
    private const int CompressedSizeOffset = 18;
    private const int NameLengthOffset = 26;
    private const int ExtraLengthOffset = 28;

    private static DetectionResult? ClassifyPrefix(DetectionContext context)
    {
        context.Scope?.Cancellation.ThrowIfCancellationRequested();
        ReadOnlySpan<byte> prefix = context.Prefix;
        OperationScope? scope = null;
        string? keynoteName = null;
        try
        {
            int offset = 0;
            for (int index = 0; index < MaxLocalHeaders; index++)
            {
                if (!TryReadLocalHeader(prefix, offset, out LocalHeader header))
                {
                    if (index == 0)
                    {
                        context.AddEvidence("the prefix does not hold a complete ZIP local file header");
                    }

                    break;
                }

                ReadOnlySpan<byte> name = prefix.Slice(header.NameStart, header.NameLength);
                if (index == 0 && name.SequenceEqual("mimetype"u8))
                {
                    if (ClassifyLocalMimeType(context, prefix, header) is { } odf)
                    {
                        return odf;
                    }
                }
                else if (Ascii.EqualsIgnoreCase(name, "[Content_Types].xml"u8))
                {
                    if (ClassifyLocalContentTypes(context, prefix, header, ref scope) is { } opc)
                    {
                        return opc;
                    }
                }
                else if (keynoteName is null && (name.SequenceEqual("Index.zip"u8) || name.SequenceEqual("Index/Document.iwa"u8)))
                {
                    keynoteName = Encoding.ASCII.GetString(name);
                }

                if (!TryGetNextOffset(prefix, header, out offset))
                {
                    break;
                }
            }
        }
        finally
        {
            scope?.Dispose();
        }

        if (keynoteName is not null)
        {
            context.AddEvidence("a local header names the item '" + keynoteName + "', the index of a Keynote package");
            return context.Result(DetectedFormat.Keynote, ContainerKind.Zip, DetectionConfidence.High);
        }

        return null;
    }

    private static DetectionResult? ClassifyLocalMimeType(DetectionContext context, ReadOnlySpan<byte> prefix, LocalHeader header)
    {
        if (!TryGetData(prefix, header, MaxMimeTypeBytes + 1, requireWhole: true, out byte[] data) || data.Length > MaxMimeTypeBytes)
        {
            context.AddEvidence("the first local header names 'mimetype', but its content is not in the prefix or is not a media type");
            return null;
        }

        string mediaType = DecodeMimeType(data);
        context.AddEvidence("the first local header names 'mimetype' with the media type " + mediaType);
        if (FormatOfOdfMediaType(mediaType) is { } format)
        {
            return context.Result(format, ContainerKind.Zip, DetectionConfidence.Certain);
        }

        context.AddEvidence("that media type is not an OpenDocument media type");
        return null;
    }

    // FR-PKG-410: the Override entries of [Content_Types].xml up to the end of the prefix, for the first main part content type that the table knows.
    private static DetectionResult? ClassifyLocalContentTypes(DetectionContext context, ReadOnlySpan<byte> prefix, LocalHeader header, ref OperationScope? scope)
    {
        if (!TryGetData(prefix, header, MaxItemBytes, requireWhole: false, out byte[] xml) || xml.Length == 0)
        {
            context.AddEvidence("a local header names '[Content_Types].xml', but its data cannot be read from the prefix (method " + header.Method.ToString(System.Globalization.CultureInfo.InvariantCulture) + ")");
            return null;
        }

        scope ??= CreateScope(context);
        string? contentType;
        try
        {
            using var stream = new MemoryStream(xml, writable: false);
            using XmlReader reader = SafeXml.CreateReader(stream, SafeXmlReaderOptions.Default, scope, ZipPartMapper.ContentTypesItemName);
            contentType = FindMainOverride(reader, context);
        }
        catch (Exception exception) when (IsStructureFailure(exception))
        {
            context.AddEvidence("'[Content_Types].xml' is cut off or damaged before a main part is named (" + Describe(exception) + ")");
            return null;
        }

        if (contentType is null)
        {
            return null;
        }

        context.AddEvidence("an override of '[Content_Types].xml' declares the content type " + contentType + " (no package relationships were looked at)");
        return context.Result(FormatOfMainContentType(contentType), ContainerKind.Zip, DetectionConfidence.High, mainPartContentType: contentType);
    }

    // The content type of the first Override that is a main part content type of PresentationML, WordprocessingML or SpreadsheetML.
    private static string? FindMainOverride(XmlReader reader, DetectionContext context)
    {
        if (reader.MoveToContent() != XmlNodeType.Element || reader.LocalName != "Types" || reader.NamespaceURI != ContentTypesReader.Namespace)
        {
            context.AddEvidence("'[Content_Types].xml' is not a content-types document");
            return null;
        }

        if (reader.IsEmptyElement)
        {
            context.AddEvidence("'[Content_Types].xml' declares no content types");
            return null;
        }

        int rootDepth = reader.Depth;
        reader.Read();
        while (!reader.EOF)
        {
            if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == rootDepth)
            {
                break;
            }

            if (reader.NodeType != XmlNodeType.Element)
            {
                reader.Read();
                continue;
            }

            if (reader.Depth == rootDepth + 1
                && reader.LocalName == "Override"
                && reader.NamespaceURI == ContentTypesReader.Namespace
                && reader.GetAttribute("ContentType") is { } declared
                && TryGetMainFormat(declared, out _))
            {
                return declared;
            }

            reader.Skip();
        }

        context.AddEvidence("'[Content_Types].xml' has no override with a PresentationML, WordprocessingML or SpreadsheetML main part content type");
        return null;
    }

    // The fixed part of a local file header and its name and extra field, when they are inside the prefix.
    private static bool TryReadLocalHeader(ReadOnlySpan<byte> prefix, int offset, out LocalHeader header)
    {
        header = default;
        if (offset < 0 || prefix.Length - offset < ZipSignatures.LocalFileHeaderLength)
        {
            return false;
        }

        ReadOnlySpan<byte> bytes = prefix[offset..];
        if (BinaryPrimitives.ReadUInt32LittleEndian(bytes) != ZipSignatures.LocalFileHeader)
        {
            return false;
        }

        ushort flags = BinaryPrimitives.ReadUInt16LittleEndian(bytes[FlagsOffset..]);
        ushort method = BinaryPrimitives.ReadUInt16LittleEndian(bytes[MethodOffset..]);
        uint compressed = BinaryPrimitives.ReadUInt32LittleEndian(bytes[CompressedSizeOffset..]);
        int nameLength = BinaryPrimitives.ReadUInt16LittleEndian(bytes[NameLengthOffset..]);
        int extraLength = BinaryPrimitives.ReadUInt16LittleEndian(bytes[ExtraLengthOffset..]);
        long dataStart = (long)offset + ZipSignatures.LocalFileHeaderLength + nameLength + extraLength;
        if (dataStart > prefix.Length)
        {
            return false;
        }

        // A size that the header does not hold (a data descriptor follows, or the Zip64 marker) is unknown here.
        bool unknown = compressed == ZipSignatures.Marker32 || ((flags & DataDescriptorFlag) != 0 && compressed == 0);
        header = new LocalHeader(flags, method, unknown ? -1 : compressed, offset + ZipSignatures.LocalFileHeaderLength, nameLength, (int)dataStart);
        return true;
    }

    // The start of the next local header, when the size of this item is known and the next header can start inside the prefix.
    private static bool TryGetNextOffset(ReadOnlySpan<byte> prefix, LocalHeader header, out int next)
    {
        next = 0;
        if (header.CompressedSize < 0)
        {
            return false;
        }

        long end = (long)header.DataStart + header.CompressedSize;
        if (end >= prefix.Length)
        {
            return false;
        }

        // A data descriptor with its signature may sit between the data and the next header.
        if ((header.Flags & DataDescriptorFlag) != 0
            && prefix.Length - end >= sizeof(uint)
            && BinaryPrimitives.ReadUInt32LittleEndian(prefix[(int)end..]) == ZipSignatures.DataDescriptor)
        {
            end += DataDescriptorWithSignatureLength;
        }

        if (end >= prefix.Length)
        {
            return false;
        }

        next = (int)end;
        return true;
    }

    // The uncompressed data of an item that lies in the prefix, at most maxBytes of it. Deflate items are decoded as far as they go. A
    // stored item that the prefix cuts off is returned as far as it goes unless requireWhole is set.
    private static bool TryGetData(ReadOnlySpan<byte> prefix, LocalHeader header, int maxBytes, bool requireWhole, out byte[] data)
    {
        data = [];
        if ((header.Flags & EncryptedFlags) != 0)
        {
            return false;
        }

        ReadOnlySpan<byte> available = prefix[header.DataStart..];
        if (header.CompressedSize >= 0 && header.CompressedSize < available.Length)
        {
            available = available[..(int)header.CompressedSize];
        }

        switch (header.Method)
        {
            case 0:
                // Stored data needs its size to be told from what follows it.
                if (header.CompressedSize < 0 || (requireWhole && header.CompressedSize > available.Length))
                {
                    return false;
                }

                data = available[..Math.Min(available.Length, maxBytes)].ToArray();
                return true;
            case 8:
                data = Inflate(available, maxBytes);
                return true;
            default:
                return false;
        }
    }

    // Decompresses a raw Deflate stream, at most maxBytes of output. Input that ends or turns invalid keeps what was decoded before.
    private static byte[] Inflate(ReadOnlySpan<byte> compressed, int maxBytes)
    {
        using var input = new MemoryStream(compressed.ToArray(), writable: false);
        using var deflate = new DeflateStream(input, CompressionMode.Decompress);
        using var output = new MemoryStream();
        byte[] buffer = ArrayPool<byte>.Shared.Rent(8192);
        try
        {
            while (output.Length < maxBytes)
            {
                int read;
                try
                {
                    read = deflate.Read(buffer, 0, (int)Math.Min(buffer.Length, maxBytes - output.Length));
                }
                catch (InvalidDataException)
                {
                    break;
                }

                if (read == 0)
                {
                    break;
                }

                output.Write(buffer, 0, read);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }

        return output.ToArray();
    }

    // A local file header inside the prefix: the flags, the method, the compressed size (-1 when the header does not hold it), where the name
    // starts and how long it is, and where the data starts.
    private readonly record struct LocalHeader(ushort Flags, ushort Method, long CompressedSize, int NameStart, int NameLength, int DataStart);
}
