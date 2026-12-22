// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Imaging.Metafiles.Wmf;

/// <summary>Splits a Windows metafile into its records and checks their sizes (FR-IMG-481).</summary>
internal ref struct WmfReader
{
    private const int MinimumWords = 3;

    private readonly ReadOnlySpan<byte> _data;
    private int _next;

    internal WmfReader(ReadOnlySpan<byte> data, int start)
    {
        _data = data;
        _next = start;
    }

    internal int Offset { get; private set; }

    internal ushort Function { get; private set; }

    /// <summary>Gets the size of the record in words, which tells apart the two forms of the bitmap records.</summary>
    internal int Words { get; private set; }

    /// <summary>Gets the fields after the size and the function.</summary>
    internal ReadOnlySpan<byte> Parameters { get; private set; }

    /// <summary>Reads the next record.</summary>
    /// <param name="damaged">Receives whether the size of the record leaves no way to go on.</param>
    /// <returns><see langword="false"/> at the end, at the record that ends the file and at a damaged record.</returns>
    internal bool Read(out bool damaged)
    {
        Offset = _next;
        var cursor = new MetafileCursor(_data, _next);
        damaged = false;
        if (cursor.Remaining == 0)
        {
            return false;
        }

        uint words = cursor.U32();
        Function = cursor.U16();
        if (!cursor.Failed && Function == 0)
        {
            return false;
        }

        if (cursor.Failed || words < MinimumWords || (words - MinimumWords) * 2UL > (ulong)cursor.Remaining)
        {
            damaged = true;
            return false;
        }

        Words = (int)words;
        Parameters = cursor.Take((words - MinimumWords) * 2L);
        _next = cursor.Position;
        return true;
    }
}

/// <summary>
/// What the headers of a Windows metafile and a first look at its records tell (FR-IMG-480, FR-IMG-484, spec 14 section 6.1.8): its size, the
/// mapping it starts with, and an enhanced metafile that it carries.
/// </summary>
internal sealed class WmfFile
{
    private const uint PlaceableKey = 0x9AC6CDD7;
    private const int PlaceableBytes = 22;
    private const int HeaderBytes = 18;
    private const double PointsPerInch = 72;

    private WmfFile()
    {
    }

    /// <summary>Gets the offset of the first record.</summary>
    internal int Start { get; private init; }

    /// <summary>Gets the natural size in points.</summary>
    internal SizeF Size { get; private set; }

    /// <summary>Gets the logical coordinates of the top left corner.</summary>
    internal Vector2 Origin { get; private set; }

    /// <summary>Gets the size in logical units. A negative one turns the axis over.</summary>
    internal Vector2 Extent { get; private set; }

    internal MapMode Mode { get; private set; } = MapMode.Anisotropic;

    /// <summary>Gets the enhanced metafile that stands for the records, or <see langword="null"/>.</summary>
    internal byte[]? Enhanced { get; private set; }

    /// <summary>Gets the matrix from the reference device, which has 96 pixels per inch, to points.</summary>
    internal Matrix3x2 DeviceToPoints { get; } = Matrix3x2.CreateScale((float)(PointsPerInch / 96));

    /// <summary>Reads the headers, or returns <see langword="null"/> when the data is no metafile or does not state a size.</summary>
    internal static WmfFile? Read(ReadOnlySpan<byte> data, MetafileSession session)
    {
        var cursor = new MetafileCursor(data);
        GdiBox box = default;
        double inch = 0;
        int start = 0;
        if (cursor.U32() == PlaceableKey)
        {
            cursor.Skip(2);
            box = cursor.BoxS();
            inch = cursor.U16();
            cursor.Skip(4);
            int stored = cursor.U16();
            start = PlaceableBytes;

            // The checksum is the exclusive or of the ten words before it.
            var words = new MetafileCursor(data);
            int sum = 0;
            for (int i = 0; i < 10; i++)
            {
                sum ^= words.U16();
            }

            if (!cursor.Failed && sum != stored)
            {
                session.Malformed(0);
            }
        }

        cursor = new MetafileCursor(data, start);
        ushort type = cursor.U16();
        ushort headerWords = cursor.U16();
        ushort version = cursor.U16();
        if (cursor.Failed || type is not (1 or 2) || headerWords != HeaderBytes / 2 || version is not (0x0100 or 0x0300) || data.Length < start + HeaderBytes)
        {
            return null;
        }

        var file = new WmfFile { Start = start + HeaderBytes };
        file.Look(data, session);
        if (inch > 0 && box.Width != 0 && box.Height != 0)
        {
            file.Mode = MapMode.Anisotropic;
            file.Size = new SizeF((float)(Math.Abs(box.Width) / inch * PointsPerInch), (float)(Math.Abs(box.Height) / inch * PointsPerInch));
            file.Origin = new Vector2(box.Left, box.Top);
            file.Extent = new Vector2(box.Width, box.Height);
            return file;
        }

        if (file.Extent.X == 0 || file.Extent.Y == 0)
        {
            return null;
        }

        double perInch = MappingTransform.UnitMillimetres(file.Mode) is > 0 and double unit ? 25.4 / unit : file.Mode == MapMode.Text ? 96 : 1440;
        file.Size = new SizeF((float)(Math.Abs(file.Extent.X) / perInch * PointsPerInch), (float)(Math.Abs(file.Extent.Y) / perInch * PointsPerInch));
        return file;
    }

    // Finds the first window, the mapping mode it is for, and the parts of an embedded enhanced metafile.
    private void Look(ReadOnlySpan<byte> data, MetafileSession session)
    {
        var reader = new WmfReader(data, Start);
        List<byte>? parts = null;
        long records = 0;
        bool hasOrigin = false;
        while (reader.Read(out _) && ++records <= session.Limits.MaxMetafileRecords)
        {
            if ((records & 0xFFF) == 0)
            {
                session.CancellationToken.ThrowIfCancellationRequested();
            }

            var cursor = new MetafileCursor(reader.Parameters);
            switch (reader.Function)
            {
                case WmfPlayer.SetMapMode when Extent == Vector2.Zero:
                    int mode = cursor.U16();
                    Mode = mode is >= 1 and <= 8 ? (MapMode)mode : Mode;
                    break;
                case WmfPlayer.SetWindowOrigin when !hasOrigin:
                    float y = cursor.I16();
                    Origin = new Vector2(cursor.I16(), y);
                    hasOrigin = true;
                    break;
                case WmfPlayer.SetWindowExtent when Extent == Vector2.Zero:
                    y = cursor.I16();
                    Extent = new Vector2(cursor.I16(), y);
                    break;
                case WmfPlayer.Escape:
                    ReadPart(ref cursor, ref parts, data.Length);
                    break;
                default:
                    break;
            }
        }
    }

    // [MS-WMF] section 2.3.6.1: the enhanced metafile is cut into parts of at most 8,192 bytes.
    private void ReadPart(ref MetafileCursor cursor, ref List<byte>? parts, int limit)
    {
        const ushort MetafileComment = 0x000F;
        const uint CommentIdentifier = 0x43464D57;
        if (cursor.U16() != MetafileComment)
        {
            return;
        }

        cursor.Skip(2);
        if (cursor.U32() != CommentIdentifier || cursor.U32() != 1)
        {
            return;
        }

        cursor.Skip(4 + 2 + 4 + 4);
        uint size = cursor.U32();
        uint remaining = cursor.U32();
        uint total = cursor.U32();
        ReadOnlySpan<byte> bytes = cursor.Take(size);
        if (cursor.Failed || total > (uint)limit)
        {
            parts = null;
            return;
        }

        parts ??= [];
        if (parts.Count + (long)size + remaining != total)
        {
            parts = null;
            return;
        }

        parts.AddRange(bytes);
        if (remaining == 0)
        {
            byte[] complete = [.. parts];
            parts = null;
            Enhanced ??= Emf.EmfHeader.IsEmf(complete) ? complete : null;
        }
    }
}
