// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Imaging.Codecs.Png;

/// <summary>What <see cref="PngExif.Read"/> found in the first image file directory of an eXIf chunk.</summary>
/// <param name="Orientation">The orientation (tag 0x0112); <see cref="ExifOrientation.Unspecified"/> when absent or outside 1 to 8.</param>
/// <param name="DpiX">The horizontal resolution in dots per inch (tags 0x011A and 0x0128); <see langword="null"/> when the file states none.</param>
/// <param name="DpiY">The vertical resolution in dots per inch (tags 0x011B and 0x0128); <see langword="null"/> when the file states none.</param>
internal readonly record struct PngExifInfo(ExifOrientation Orientation, double? DpiX, double? DpiY);

/// <summary>
/// Reads the orientation and the resolution from the payload of a PNG eXIf chunk (W3C PNG Third Edition, section 11.3.5.6; CIPA DC-008,
/// FR-IMG-222): a TIFF header, then image file directory 0. Every offset and count is checked against the data (FR-IMG-702); other
/// directories are not followed, so there is no recursion.
/// </summary>
internal static class PngExif
{
    private const int EntryBytes = 12;
    private const ushort TagOrientation = 0x0112;
    private const ushort TagXResolution = 0x011A;
    private const ushort TagYResolution = 0x011B;
    private const ushort TagResolutionUnit = 0x0128;
    private const ushort TypeShort = 3;
    private const ushort TypeRational = 5;
    private const double CentimetresPerInch = 2.54;

    private static ReadOnlySpan<byte> ExifPrefix => [(byte)'E', (byte)'x', (byte)'i', (byte)'f', 0, 0];

    /// <summary>Reads what the chunk states.</summary>
    /// <param name="data">The data of the eXIf chunk: a TIFF stream. A leading <c>Exif\0\0</c> that some writers add is skipped.</param>
    /// <param name="maxEntries">The most directory entries that are read (<c>MaxIfdEntries</c>).</param>
    /// <param name="info">The values that were found; unspecified for a chunk that is not valid TIFF.</param>
    /// <returns><see langword="true"/> when the data is a valid TIFF header with a readable directory.</returns>
    internal static bool Read(ReadOnlySpan<byte> data, int maxEntries, out PngExifInfo info)
    {
        info = new PngExifInfo(ExifOrientation.Unspecified, null, null);
        if (data.StartsWith(ExifPrefix))
        {
            data = data[ExifPrefix.Length..];
        }

        if (data.Length < 8)
        {
            return false;
        }

        bool bigEndian;
        if (data[0] == (byte)'M' && data[1] == (byte)'M')
        {
            bigEndian = true;
        }
        else if (data[0] == (byte)'I' && data[1] == (byte)'I')
        {
            bigEndian = false;
        }
        else
        {
            return false;
        }

        if (ReadUInt16(data, 2, bigEndian) != 42)
        {
            return false;
        }

        uint directory = ReadUInt32(data, 4, bigEndian);
        if (directory > data.Length - 2L)
        {
            return false;
        }

        int count = ReadUInt16(data, (int)directory, bigEndian);
        long entriesStart = directory + 2L;
        long available = (data.Length - entriesStart) / EntryBytes;
        count = (int)Math.Min(Math.Min(count, available), maxEntries);

        ExifOrientation orientation = ExifOrientation.Unspecified;
        double? xResolution = null;
        double? yResolution = null;
        int unit = 2;
        for (int index = 0; index < count; index++)
        {
            int entry = (int)(entriesStart + ((long)index * EntryBytes));
            ushort tag = ReadUInt16(data, entry, bigEndian);
            ushort type = ReadUInt16(data, entry + 2, bigEndian);
            uint valueCount = ReadUInt32(data, entry + 4, bigEndian);
            switch (tag)
            {
                case TagOrientation when type == TypeShort && valueCount == 1:
                    int value = ReadUInt16(data, entry + 8, bigEndian);
                    orientation = value is >= 1 and <= 8 ? (ExifOrientation)value : ExifOrientation.Unspecified;
                    break;
                case TagResolutionUnit when type == TypeShort && valueCount == 1:
                    unit = ReadUInt16(data, entry + 8, bigEndian);
                    break;
                case TagXResolution when type == TypeRational && valueCount == 1:
                    xResolution = ReadRational(data, ReadUInt32(data, entry + 8, bigEndian), bigEndian);
                    break;
                case TagYResolution when type == TypeRational && valueCount == 1:
                    yResolution = ReadRational(data, ReadUInt32(data, entry + 8, bigEndian), bigEndian);
                    break;
                default:
                    break;
            }
        }

        double scale = unit switch
        {
            2 => 1.0,
            3 => CentimetresPerInch,
            _ => 0.0,
        };

        info = new PngExifInfo(
            orientation,
            scale > 0 && xResolution is { } x ? x * scale : null,
            scale > 0 && yResolution is { } y ? y * scale : null);
        return true;
    }

    private static double? ReadRational(ReadOnlySpan<byte> data, uint offset, bool bigEndian)
    {
        if (offset > data.Length - 8L)
        {
            return null;
        }

        uint numerator = ReadUInt32(data, (int)offset, bigEndian);
        uint denominator = ReadUInt32(data, (int)offset + 4, bigEndian);
        return denominator == 0 ? null : (double)numerator / denominator;
    }

    private static ushort ReadUInt16(ReadOnlySpan<byte> data, int offset, bool bigEndian)
    {
        return bigEndian ? BinaryPrimitives.ReadUInt16BigEndian(data[offset..]) : BinaryPrimitives.ReadUInt16LittleEndian(data[offset..]);
    }

    private static uint ReadUInt32(ReadOnlySpan<byte> data, int offset, bool bigEndian)
    {
        return bigEndian ? BinaryPrimitives.ReadUInt32BigEndian(data[offset..]) : BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
    }
}
