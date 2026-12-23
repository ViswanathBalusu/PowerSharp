// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using PowerSharp.Formats.Ppt.Pictures;
using PowerSharp.Packaging.Opc;

namespace PowerSharp.Formats.Ppt.Document;

/// <summary>The thumbnail of a presentation as an image file.</summary>
/// <param name="ContentType">The content type: a metafile or a bitmap.</param>
/// <param name="Content">The bytes without the header of the clipboard format.</param>
internal sealed record PptThumbnail(string ContentType, ReadOnlyMemory<byte> Content);

/// <summary>
/// Takes the thumbnail out of the summary information (<c>PIDSI_THUMBNAIL</c>, FR-PPT-180, T22.11.05). The property has a clipboard format before
/// the image ([MS-OLEPS] 2.11 <c>ClipboardData</c>, [MS-OSHARED] 2.3.3.2.2.3).
/// </summary>
internal static class ThumbnailMapper
{
    private const uint ThumbnailId = 0x11;
    private const ushort ClipboardType = 0x0047;
    private const int WindowsFormat = -1;
    private const int MetafilePicture = 3;
    private const int DeviceIndependentBitmap = 8;
    private const int EnhancedMetafile = 14;
    private const int Jpeg = 0x333;

    // The mapping mode, the two extents and a handle, 16 bits each, stand before a metafile.
    private const int PackedMetaSize = 8;

    /// <summary>Finds the thumbnail among the preserved properties of a presentation.</summary>
    /// <param name="properties">The properties that <see cref="PropertySetMapper"/> has filled.</param>
    /// <returns>The thumbnail, or <see langword="null"/>.</returns>
    internal static PptThumbnail? Find(DocumentProperties properties)
    {
        ArgumentNullException.ThrowIfNull(properties);
        foreach (PreservedPayload payload in properties.Preserved)
        {
            if (payload.LocalName == PropertySetMapper.PreservedRecordName
                && payload.IsBinary
                && PropertySetMapper.TryDecodePreserved(payload.Data.Span, out PreservedPropertyEntry entry)
                && entry.PropertyId == ThumbnailId
                && entry.FormatId == PropertySetMapper.SummaryInformationFormatId)
            {
                return Read(entry.Raw);
            }
        }

        return null;
    }

    /// <summary>Reads the typed value of the property.</summary>
    /// <param name="value">The value with its type.</param>
    /// <returns>The thumbnail; <see langword="null"/> when the format is another one or the value is damaged.</returns>
    internal static PptThumbnail? Read(ReadOnlyMemory<byte> value)
    {
        // The type, the size, the kind of the format and the format.
        const int HeaderSize = 16;
        ReadOnlySpan<byte> bytes = value.Span;
        if (bytes.Length <= HeaderSize
            || BinaryPrimitives.ReadUInt16LittleEndian(bytes) != ClipboardType
            || BinaryPrimitives.ReadInt32LittleEndian(bytes[8..]) != WindowsFormat)
        {
            return null;
        }

        // The size counts the kind and the format too.
        long size = BinaryPrimitives.ReadUInt32LittleEndian(bytes[4..]) - 8L;
        if (size <= 0 || size > bytes.Length - HeaderSize)
        {
            return null;
        }

        ReadOnlyMemory<byte> data = value.Slice(HeaderSize, (int)size);
        switch (BinaryPrimitives.ReadInt32LittleEndian(bytes[12..]))
        {
            case MetafilePicture when data.Length > PackedMetaSize:
                return new PptThumbnail("image/x-wmf", data[PackedMetaSize..]);
            case EnhancedMetafile:
                return new PptThumbnail("image/x-emf", data);
            case Jpeg:
                return new PptThumbnail("image/jpeg", data);
            case DeviceIndependentBitmap:
                byte[] file = new byte[BitmapBlip.FileHeaderSize + data.Length];
                if (!BitmapBlip.TryCreateFileHeader(data.Span[..Math.Min(data.Length, BitmapBlip.PrefixSize)], data.Length, file))
                {
                    return null;
                }

                data.CopyTo(file.AsMemory(BitmapBlip.FileHeaderSize));
                return new PptThumbnail("image/bmp", file);
            default:
                return null;
        }
    }
}
