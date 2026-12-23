// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Export.Svg.Emf;

/// <summary>The page of a metafile on its reference device (spec 29 FR-SVG-111, FR-SVG-115).</summary>
/// <param name="Size">The page in points.</param>
/// <param name="Dpi">The pixels per inch of the device.</param>
/// <remarks>
/// The device is the smallest one that holds the page and whose sides are whole numbers of both pixels and millimetres: 127 millimetres are five inches.
/// Readers that take the size from the millimetres, which are whole numbers, then lose nothing. The logical space has 1440 units per inch (1/20 point).
/// </remarks>
internal readonly record struct EmfDevice(SizeF Size, int Dpi)
{
    /// <summary>The logical units of a point.</summary>
    public const int UnitsPerPoint = 20;

    private const double PointsPerInch = 72.0;

    /// <summary>Gets the width of the device in units of five inches.</summary>
    public int UnitsX => Units(Size.Width);

    /// <summary>Gets the height of the device in units of five inches.</summary>
    public int UnitsY => Units(Size.Height);

    /// <summary>Gets a length in 0.01 mm.</summary>
    public static int ToFrame(float points)
    {
        return Math.Max(1, (int)Math.Round(points * (2540.0 / PointsPerInch), MidpointRounding.AwayFromZero));
    }

    /// <summary>Gets a length in device pixels, at least 1.</summary>
    public int ToPixels(float points)
    {
        return Math.Max(1, (int)Math.Ceiling((points * (double)Dpi / PointsPerInch) - 1e-3));
    }

    private static int Units(float points)
    {
        return Math.Max(1, (int)Math.Ceiling((points / (5 * PointsPerInch)) - 1e-6));
    }
}

/// <summary>Writes the header record ([MS-EMF] section 2.3.4.2) with both extensions and the description, and completes it when the file is.</summary>
internal static class EmfHeaderWriter
{
    /// <summary>The size of the header without the description.</summary>
    public const int FixedBytes = 108;

    /// <summary>The longest title in the description; the field has no limit of its own.</summary>
    public const int MaxTitleLength = 1024;

    private const uint Signature = 0x464D4520;
    private const uint Version = 0x00010000;
    private const int BytesPosition = 48;

    /// <summary>Starts a metafile with its header.</summary>
    /// <param name="writer">The writer; nothing was written yet.</param>
    /// <param name="device">The page and the reference device.</param>
    /// <param name="title">The title in the description.</param>
    public static void Begin(EmfRecordWriter writer, EmfDevice device, string title)
    {
        ArgumentNullException.ThrowIfNull(writer);
        string description = Describe(title);
        EmfBuffer data = writer.Begin(EmfRecordType.Header);

        // The bounds in device pixels, the last ones included; then the frame in 0.01 mm, whose size is the size of the picture.
        data.I32(0);
        data.I32(0);
        data.I32(device.ToPixels(device.Size.Width) - 1);
        data.I32(device.ToPixels(device.Size.Height) - 1);
        data.I32(0);
        data.I32(0);
        data.I32(EmfDevice.ToFrame(device.Size.Width));
        data.I32(EmfDevice.ToFrame(device.Size.Height));
        data.U32(Signature);
        data.U32(Version);

        // The bytes, the records and the handles are known at the end.
        data.U32(0);
        data.U32(0);
        data.U32(0);
        data.U32((uint)description.Length);
        data.U32(FixedBytes);
        data.U32(0);
        data.I32(5 * device.Dpi * device.UnitsX);
        data.I32(5 * device.Dpi * device.UnitsY);
        data.I32(127 * device.UnitsX);
        data.I32(127 * device.UnitsY);

        // No pixel format and no OpenGL records.
        data.U32(0);
        data.U32(0);
        data.U32(0);
        data.I32(127_000 * device.UnitsX);
        data.I32(127_000 * device.UnitsY);
        data.Text(description);
        writer.End();
    }

    /// <summary>Ends the metafile: writes the last record and the counts in the header.</summary>
    /// <param name="writer">The writer.</param>
    public static void Complete(EmfRecordWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        EmfBuffer data = writer.Begin(EmfRecordType.Eof);

        // No palette; the last field repeats the size of the record.
        data.U32(0);
        data.U32(16);
        data.U32(20);
        writer.End();
        data.Patch(BytesPosition, (uint)data.Length);
        data.Patch(BytesPosition + 4, (uint)writer.Records);
        data.Patch(BytesPosition + 8, (uint)Math.Min(writer.Handles, ushort.MaxValue));
    }

    // FR-SVG-112: the application, NUL, the title, two NULs.
    private static string Describe(string title)
    {
        string clean = title.Replace('\0', ' ');
        if (clean.Length > MaxTitleLength)
        {
            clean = clean[..(char.IsHighSurrogate(clean[MaxTitleLength - 1]) ? MaxTitleLength - 1 : MaxTitleLength)];
        }

        return "PowerSharp\0" + clean + "\0\0";
    }
}
