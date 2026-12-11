// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Primitives.Imaging.Sniffers;

/// <summary>
/// Reads the header record of an enhanced metafile (spec 14 sections 6.1.7 and 6.6): the bounds in device pixels, the
/// frame in 0.01 mm, and the device size in pixels, millimetres and (header version 2 onwards) micrometres.
/// </summary>
internal static class EmfSniffer
{
    // Header fields up to and including szlMillimeters.
    private const int BaseHeaderLength = 88;

    // The extension that adds szlMicrometers: pixel format and OpenGL fields, then the micrometre size.
    private const int MicrometersHeaderLength = 108;
    private const int MicrometersOffset = 100;

    private const double PointsPerInch = 72.0;
    private const double MillimetersPerInch = 25.4;
    private const double DefaultDpi = 96.0;

    internal static bool TryRead(ref SniffReader reader, ref SniffedImage image)
    {
        if (!reader.TryRead(0, BaseHeaderLength, out ReadOnlySpan<byte> header)
            || BinaryPrimitives.ReadUInt32LittleEndian(header) != 1)
        {
            return false;
        }

        uint recordSize = BinaryPrimitives.ReadUInt32LittleEndian(header.Slice(4));
        if (recordSize < BaseHeaderLength)
        {
            return false;
        }

        long boundsWidth = (long)Field(header, 16) - Field(header, 8) + 1;
        long boundsHeight = (long)Field(header, 20) - Field(header, 12) + 1;
        long frameWidth = (long)Field(header, 32) - Field(header, 24);
        long frameHeight = (long)Field(header, 36) - Field(header, 28);
        int deviceX = Field(header, 72);
        int deviceY = Field(header, 76);
        int millimetersX = Field(header, 80);
        int millimetersY = Field(header, 84);

        double dpiX = 0;
        double dpiY = 0;
        if (recordSize >= MicrometersHeaderLength && reader.TryRead(MicrometersOffset, 8, out ReadOnlySpan<byte> micrometers))
        {
            dpiX = Resolution(deviceX, BinaryPrimitives.ReadInt32LittleEndian(micrometers), 1000.0);
            dpiY = Resolution(deviceY, BinaryPrimitives.ReadInt32LittleEndian(micrometers.Slice(4)), 1000.0);
        }

        if (dpiX == 0)
        {
            dpiX = Resolution(deviceX, millimetersX, 1.0);
        }

        if (dpiY == 0)
        {
            dpiY = Resolution(deviceY, millimetersY, 1.0);
        }

        image.PixelWidth = (int)Math.Clamp(boundsWidth, 0, int.MaxValue);
        image.PixelHeight = (int)Math.Clamp(boundsHeight, 0, int.MaxValue);
        image.SetDensity(dpiX, dpiY, primary: true);

        // The frame is in 0.01 mm. An empty frame falls back to the bounds at the device resolution.
        if (frameWidth > 0 && frameHeight > 0)
        {
            double scale = PointsPerInch / (MillimetersPerInch * 100.0);
            image.VectorSize = new SizeF((float)(frameWidth * scale), (float)(frameHeight * scale));
        }
        else if (boundsWidth > 0 && boundsHeight > 0)
        {
            double horizontal = dpiX >= 1 ? dpiX : DefaultDpi;
            double vertical = dpiY >= 1 ? dpiY : DefaultDpi;
            image.VectorSize = new SizeF((float)(boundsWidth * PointsPerInch / horizontal), (float)(boundsHeight * PointsPerInch / vertical));
        }

        return true;
    }

    private static int Field(ReadOnlySpan<byte> header, int offset)
    {
        return BinaryPrimitives.ReadInt32LittleEndian(header.Slice(offset));
    }

    // Pixels per inch from a size in pixels and the same size in units of 1/unitsPerMillimetre mm; 0 when either is not positive.
    private static double Resolution(int pixels, int size, double unitsPerMillimeter)
    {
        if (pixels <= 0 || size <= 0)
        {
            return 0;
        }

        return pixels / (size / unitsPerMillimeter / MillimetersPerInch);
    }
}
