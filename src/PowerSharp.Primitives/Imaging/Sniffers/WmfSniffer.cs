// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Primitives.Imaging.Sniffers;

/// <summary>
/// Reads Windows metafile headers (spec 14 sections 6.1.8 and 6.6): the bounding box and units of a placeable header, or
/// the first window extent of a standard metafile at the unit of its mapping mode.
/// </summary>
internal static class WmfSniffer
{
    private const int PlaceableHeaderLength = 22;
    private const int StandardHeaderLength = 18;

    // Records examined while looking for the window extent: it is among the first few.
    private const int MaxRecords = 4096;

    private const ushort SetMapMode = 0x0103;
    private const ushort SetWindowExt = 0x020C;
    private const ushort Eof = 0x0000;

    private const double PointsPerInch = 72.0;

    internal static bool TryRead(ref SniffReader reader, ref SniffedImage image)
    {
        if (!reader.TryRead(0, 4, out ReadOnlySpan<byte> key))
        {
            return false;
        }

        if (key[0] == 0xD7 && key[1] == 0xCD && key[2] == 0xC6 && key[3] == 0x9A)
        {
            return ReadPlaceable(ref reader, ref image);
        }

        return ReadStandard(ref reader, ref image);
    }

    // Placeable header: key, handle, bounding box (left, top, right, bottom as 16-bit integers), units per inch.
    private static bool ReadPlaceable(ref SniffReader reader, ref SniffedImage image)
    {
        if (!reader.TryRead(0, PlaceableHeaderLength, out ReadOnlySpan<byte> header))
        {
            return false;
        }

        int left = BinaryPrimitives.ReadInt16LittleEndian(header.Slice(6));
        int top = BinaryPrimitives.ReadInt16LittleEndian(header.Slice(8));
        int right = BinaryPrimitives.ReadInt16LittleEndian(header.Slice(10));
        int bottom = BinaryPrimitives.ReadInt16LittleEndian(header.Slice(12));
        int inch = BinaryPrimitives.ReadUInt16LittleEndian(header.Slice(14));
        if (inch == 0)
        {
            return true;
        }

        image.SetDensity(inch, inch, primary: true);
        SetSize(Math.Abs(right - left), Math.Abs(bottom - top), inch, ref image);
        return true;
    }

    // Standard header, then records: the first SETWINDOWEXT gives the extent, in the unit of the mapping mode set before it.
    private static bool ReadStandard(ref SniffReader reader, ref SniffedImage image)
    {
        if (!reader.TryRead(0, StandardHeaderLength, out ReadOnlySpan<byte> header))
        {
            return false;
        }

        long position = BinaryPrimitives.ReadUInt16LittleEndian(header.Slice(2)) * 2L;
        int mapMode = 1;
        reader.ReadAhead = 1024;
        for (int record = 0; record < MaxRecords; record++)
        {
            if (!reader.TryRead(position, 6, out ReadOnlySpan<byte> head))
            {
                break;
            }

            uint words = BinaryPrimitives.ReadUInt32LittleEndian(head);
            ushort function = BinaryPrimitives.ReadUInt16LittleEndian(head.Slice(4));
            if (words < 3 || function == Eof)
            {
                break;
            }

            if (function == SetMapMode && reader.TryReadUInt16(position + 6, bigEndian: false, out ushort mode))
            {
                mapMode = mode;
            }
            else if (function == SetWindowExt && words >= 5 && reader.TryRead(position + 6, 4, out ReadOnlySpan<byte> extent))
            {
                // The parameters are stored in reverse: y first, then x.
                int height = Math.Abs((int)BinaryPrimitives.ReadInt16LittleEndian(extent));
                int width = Math.Abs((int)BinaryPrimitives.ReadInt16LittleEndian(extent.Slice(2)));
                int unitsPerInch = UnitsPerInch(mapMode);
                image.SetDensity(unitsPerInch, unitsPerInch, primary: true);
                SetSize(width, height, unitsPerInch, ref image);
                return true;
            }

            position += words * 2L;
        }

        // A valid header without an extent: the format is identified but has no size.
        return true;
    }

    private static void SetSize(int width, int height, int unitsPerInch, ref SniffedImage image)
    {
        if (width > 0 && height > 0)
        {
            image.VectorSize = new SizeF((float)(width * PointsPerInch / unitsPerInch), (float)(height * PointsPerInch / unitsPerInch));
        }
    }

    // Logical units per inch of a mapping mode. MM_TEXT is 96 by team decision (spec 14 section 6.1.8); the isotropic and
    // anisotropic modes have no physical unit and use twips.
    private static int UnitsPerInch(int mapMode)
    {
        switch (mapMode)
        {
            case 2:
                return 254;
            case 3:
                return 2540;
            case 4:
                return 100;
            case 5:
                return 1000;
            case 6:
            case 7:
            case 8:
                return 1440;
            default:
                return 96;
        }
    }
}
