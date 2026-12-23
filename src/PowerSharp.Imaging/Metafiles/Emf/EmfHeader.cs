// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Imaging.Metafiles.Emf;

/// <summary>The header record of an enhanced metafile and the mapping of its frame to points (spec 14 sections 6.1.7 and 6.7.1).</summary>
internal sealed class EmfHeader
{
    internal const uint RecordType = 1;
    internal const uint Signature = 0x464D4520;

    private const double PointsPerMillimetre = 72 / 25.4;

    private EmfHeader()
    {
    }

    /// <summary>Gets the number of entries of the object table, the reserved first one included.</summary>
    internal int Handles { get; private init; }

    internal DeviceResolution Resolution { get; private init; }

    /// <summary>Gets the width of the reference device in pixels.</summary>
    internal float DeviceWidth { get; private init; }

    /// <summary>Gets the frame in device pixels; its size is greater than zero.</summary>
    internal RectangleF Frame { get; private init; }

    /// <summary>Gets the natural size in points.</summary>
    internal SizeF Size { get; private init; }

    /// <summary>Gets the matrix from device pixels to points, which puts the frame at the origin.</summary>
    internal Matrix3x2 DeviceToPoints => new(
        Size.Width / Frame.Width, 0, 0, Size.Height / Frame.Height, -Frame.X * Size.Width / Frame.Width, -Frame.Y * Size.Height / Frame.Height);

    /// <summary>Tells whether data starts with the header of an enhanced metafile.</summary>
    internal static bool IsEmf(ReadOnlySpan<byte> data)
    {
        var cursor = new MetafileCursor(data);
        uint type = cursor.U32();
        cursor.Skip(36);
        return cursor.U32() == Signature && type == RecordType && !cursor.Failed;
    }

    /// <summary>Reads the header, or returns <see langword="null"/> when the data has none.</summary>
    internal static EmfHeader? Read(ReadOnlySpan<byte> data)
    {
        if (!IsEmf(data))
        {
            return null;
        }

        var cursor = new MetafileCursor(data, 4);
        uint size = cursor.U32();
        GdiBox bounds = cursor.BoxL();
        GdiBox frame = cursor.BoxL();
        cursor.Skip(16);
        int handles = cursor.U16();
        cursor.Skip(14);
        double deviceX = cursor.I32();
        double deviceY = cursor.I32();
        double millimetresX = cursor.I32();
        double millimetresY = cursor.I32();
        if (cursor.Failed)
        {
            return null;
        }

        if (size >= 108)
        {
            // The second extension has the size of the device in micrometres, which is not rounded as much.
            cursor.Skip(12);
            double x = cursor.I32() / 1000.0;
            double y = cursor.I32() / 1000.0;
            if (!cursor.Failed && x > 0 && y > 0)
            {
                (millimetresX, millimetresY) = (x, y);
            }
        }

        DeviceResolution resolution = deviceX > 0 && deviceY > 0 && millimetresX > 0 && millimetresY > 0
            ? new DeviceResolution(deviceX / millimetresX, deviceY / millimetresY)
            : DeviceResolution.Default;
        double left = frame.Left * resolution.X / 100;
        double top = frame.Top * resolution.Y / 100;
        double width = frame.Width * resolution.X / 100;
        double height = frame.Height * resolution.Y / 100;
        if (!(width > 0 && height > 0))
        {
            // Without a frame the drawing itself is the image; its last pixels belong to it.
            left = bounds.Left;
            top = bounds.Top;
            width = Math.Max(bounds.Width + 1, 1);
            height = Math.Max(bounds.Height + 1, 1);
        }

        return new EmfHeader
        {
            Handles = handles,
            Resolution = resolution,
            DeviceWidth = deviceX > 0 ? (float)deviceX : (float)(left + left + width),
            Frame = new RectangleF((float)left, (float)top, (float)width, (float)height),
            Size = new SizeF((float)(width / resolution.X * PointsPerMillimetre), (float)(height / resolution.Y * PointsPerMillimetre)),
        };
    }
}
