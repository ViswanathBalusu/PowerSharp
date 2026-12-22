// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Imaging.Metafiles;

/// <summary>Reads the RegionData object of [MS-EMF] section 2.2.24: a header of 32 bytes and rectangles that do not overlap.</summary>
internal static class RegionData
{
    private const int HeaderBytes = 32;

    /// <summary>Reads the rectangles, or returns <see langword="null"/> when the data is damaged.</summary>
    internal static RectangleF[]? Read(ReadOnlySpan<byte> data)
    {
        var cursor = new MetafileCursor(data);
        uint size = cursor.U32();
        uint type = cursor.U32();
        uint count = cursor.U32();
        cursor.Skip(HeaderBytes - 12);
        if (cursor.Failed || size != HeaderBytes || type != 1 || count > (uint)cursor.Remaining / 16)
        {
            return null;
        }

        var rectangles = new RectangleF[count];
        for (int i = 0; i < rectangles.Length; i++)
        {
            GdiBox box = cursor.BoxL();
            rectangles[i] = RectangleF.FromEdges(
                Math.Min(box.Left, box.Right), Math.Min(box.Top, box.Bottom), Math.Max(box.Left, box.Right), Math.Max(box.Top, box.Bottom));
        }

        return rectangles;
    }

    /// <summary>Maps rectangles to a region in device space.</summary>
    internal static ClipRegion ToRegion(RectangleF[] rectangles, in Matrix3x2 toDevice)
    {
        if (toDevice.M12 != 0 || toDevice.M21 != 0)
        {
            return ClipRegion.FromPath(PathTransform.Transform(ClipRegion.BuildPath(rectangles), toDevice), FillRule.NonZero);
        }

        var mapped = new RectangleF[rectangles.Length];
        for (int i = 0; i < mapped.Length; i++)
        {
            RectangleF r = rectangles[i];
            var a = Vector2.Transform(new Vector2(r.Left, r.Top), toDevice);
            var b = Vector2.Transform(new Vector2(r.Right, r.Bottom), toDevice);
            mapped[i] = RectangleF.FromEdges(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));
        }

        return ClipRegion.FromRectangles(mapped);
    }
}
