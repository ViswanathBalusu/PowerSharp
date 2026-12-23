// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Imaging.Metafiles.Emf;

/// <summary>Plays the bitmap and gradient records (FR-IMG-402 to FR-IMG-404, spec 14 section 6.7.7).</summary>
internal static class EmfBitmaps
{
    /// <summary>Plays a record.</summary>
    /// <returns><see langword="false"/> when the record is damaged.</returns>
    internal static bool Play(GdiPlayer player, uint type, ref MetafileCursor cursor, int offset)
    {
        if (player.IsMuted)
        {
            return true;
        }

        cursor.Skip(16);
        return type switch
        {
            76 or 77 => PlayBlt(player, type == 77, ref cursor, offset),
            78 => PlayMaskBlt(player, ref cursor, offset),
            79 => PlayPlgBlt(player, ref cursor, offset),
            80 => PlaySetToDevice(player, ref cursor, offset),
            81 => PlayStretch(player, ref cursor, offset),
            114 or 116 => PlayBlend(player, type == 114, ref cursor, offset),
            _ => PlayGradient(player, ref cursor),
        };
    }

    /// <summary>Reads the four offsets and sizes of a bitmap. The parts have to be inside the record.</summary>
    internal static DibSource ReadSource(ref MetafileCursor cursor, uint usage)
    {
        uint infoOffset = cursor.U32();
        uint infoSize = cursor.U32();
        uint bitsOffset = cursor.U32();
        uint bitsSize = cursor.U32();
        if (cursor.Failed || infoSize == 0)
        {
            return default;
        }

        ReadOnlySpan<byte> info = cursor.At(infoOffset, infoSize);
        ReadOnlySpan<byte> bits = cursor.At(bitsOffset, bitsSize);
        return cursor.Failed ? default : new DibSource(info, bits, usage);
    }

    /// <summary>Places a part of a bitmap on a rectangle in logical units. Negative sizes turn the image over.</summary>
    internal static BlitPlacement Place(GdiPlayer player, Vector2 at, Vector2 size, RectangleF source, bool isBlt = true)
    {
        var placement = new BlitPlacement(Normalize(ref source, new Matrix3x2(size.X, 0, 0, size.Y, at.X, at.Y)) * player.LogicalToDevice, source);
        return isBlt ? RtlLayout.KeepOrientation(player.Dc, placement) : placement;
    }

    /// <summary>Turns a source rectangle whose origin is the lower left corner of the bitmap into one from the top.</summary>
    internal static RectangleF FromBottom(RectangleF source, int height, bool topDown)
    {
        // A top-down bitmap from row 0 on counts from the top; that and the rest were measured with StretchDIBits.
        return topDown && source.Y == 0 ? source : source with { Y = height - source.Y - source.Height };
    }

    private static bool PlayBlt(GdiPlayer player, bool stretches, ref MetafileCursor cursor, int offset)
    {
        Vector2 at = cursor.PointL();
        Vector2 size = cursor.PointL();
        byte operation = (byte)(cursor.U32() >> 16);
        Vector2 from = cursor.PointL();
        Matrix3x2 transform = cursor.Matrix();
        cursor.Skip(4);
        uint usage = cursor.U32();
        DibSource source = ReadSource(ref cursor, usage);
        Vector2 extent = stretches && !cursor.Failed ? cursor.PointL() : size;
        if (cursor.Failed)
        {
            return false;
        }

        BlitPlacement placement = Place(player, at, size, SourceRectangle(from, extent, transform));
        player.BeginDrawing();
        RasterOperations.Draw(player, operation, source, placement, offset);
        return true;
    }

    private static bool PlayStretch(GdiPlayer player, ref MetafileCursor cursor, int offset)
    {
        Vector2 at = cursor.PointL();
        Vector2 from = cursor.PointL();
        Vector2 extent = cursor.PointL();
        MetafileCursor parts = cursor;
        cursor.Skip(16);
        uint usage = cursor.U32();
        byte operation = (byte)(cursor.U32() >> 16);
        Vector2 size = cursor.PointL();
        DibSource source = ReadSource(ref parts, usage);
        if (cursor.Failed || parts.Failed)
        {
            return false;
        }

        var rectangle = new RectangleF(from.X, from.Y, extent.X, extent.Y);
        if (!source.IsEmpty)
        {
            if (!source.TryGetSize(out _, out int height, out bool topDown))
            {
                return false;
            }

            rectangle = FromBottom(rectangle, height, topDown);
        }

        player.BeginDrawing();
        RasterOperations.Draw(player, operation, source, Place(player, at, size, rectangle, false), offset);
        return true;
    }

    private static bool PlaySetToDevice(GdiPlayer player, ref MetafileCursor cursor, int offset)
    {
        Vector2 at = cursor.PointL();
        Vector2 from = cursor.PointL();
        Vector2 size = cursor.PointL();
        MetafileCursor parts = cursor;
        cursor.Skip(16);
        uint usage = cursor.U32();
        uint start = cursor.U32();
        uint scans = cursor.U32();
        DibSource source = ReadSource(ref parts, usage);
        return !cursor.Failed && !parts.Failed && SetToDevice(player, source, at, from, size, start, scans, offset);
    }

    /// <summary>Copies pixels one to one to the device. Only the origin of the destination is in logical units.</summary>
    internal static bool SetToDevice(GdiPlayer player, in DibSource source, Vector2 at, Vector2 from, Vector2 size, uint start, uint scans, int offset)
    {
        if (source.IsEmpty || !source.TryGetSize(out _, out int height, out _) || size.X < 0 || size.Y < 0)
        {
            return false;
        }

        if (start != 0 || (scans != 0 && scans < (uint)height))
        {
            // Only a band of the bitmap is in the record.
            player.Session.Approximated("bitmap in bands");
            return true;
        }

        var rectangle = new RectangleF(from.X, height - from.Y - size.Y, size.X, size.Y);
        var corner = Vector2.Transform(at, player.LogicalToDevice);
        player.BeginDrawing();
        RasterOperations.Draw(
            player, RasterOperations.SourceCopy, source, new BlitPlacement(new Matrix3x2(size.X, 0, 0, size.Y, corner.X, corner.Y), rectangle), offset);
        return true;
    }

    private static bool PlayBlend(GdiPlayer player, bool alpha, ref MetafileCursor cursor, int offset)
    {
        const uint SourceAlpha = 1;
        Vector2 at = cursor.PointL();
        Vector2 size = cursor.PointL();
        uint function = cursor.U32();
        Vector2 from = cursor.PointL();
        Matrix3x2 transform = cursor.Matrix();
        cursor.Skip(4);
        uint usage = cursor.U32();
        DibSource source = ReadSource(ref cursor, usage);
        Vector2 extent = cursor.PointL();
        if (cursor.Failed || source.IsEmpty)
        {
            return false;
        }

        PixelTreatment treatment = !alpha ? PixelTreatment.KeyColor : function >> 24 == SourceAlpha ? PixelTreatment.PremultipliedAlpha : PixelTreatment.None;
        uint key = alpha ? 0 : player.Dc.Palette.Resolve(function);
        BlitPlacement placement = Place(player, at, size, SourceRectangle(from, extent, transform));
        player.BeginDrawing();
        if (player.Canvas.Images.Get(source, player.Dc.Palette, treatment, offset, key) is { } image)
        {
            RasterOperations.DrawImage(player.Canvas, player.Dc, image, placement, alpha ? ((function >> 16) & 0xFF) / 255f : 1f);
        }

        return true;
    }

    private static bool PlayMaskBlt(GdiPlayer player, ref MetafileCursor cursor, int offset)
    {
        Vector2 at = cursor.PointL();
        Vector2 size = cursor.PointL();
        uint operations = cursor.U32();
        Vector2 from = cursor.PointL();
        Matrix3x2 transform = cursor.Matrix();
        cursor.Skip(4);
        uint usage = cursor.U32();
        DibSource source = ReadSource(ref cursor, usage);
        Vector2 maskFrom = cursor.PointL();
        uint maskUsage = cursor.U32();
        DibSource mask = ReadSource(ref cursor, maskUsage);
        if (cursor.Failed)
        {
            return false;
        }

        BlitPlacement placement = Place(player, at, size, SourceRectangle(from, size, transform));
        BlitPlacement maskPlacement = Place(player, at, size, new RectangleF(maskFrom.X, maskFrom.Y, size.X, size.Y));
        player.BeginDrawing();
        byte foreground = (byte)(operations >> 16);
        if (mask.IsEmpty)
        {
            RasterOperations.Draw(player, foreground, source, placement, offset);
            return true;
        }

        DrawMasked(player, foreground, source, placement, mask, maskPlacement, false, offset);
        DrawMasked(player, (byte)(operations >> 24), source, placement, mask, maskPlacement, true, offset);
        return true;
    }

    private static bool PlayPlgBlt(GdiPlayer player, ref MetafileCursor cursor, int offset)
    {
        Vector2 a = cursor.PointL();
        Vector2 b = cursor.PointL();
        Vector2 c = cursor.PointL();
        Vector2 from = cursor.PointL();
        Vector2 extent = cursor.PointL();
        Matrix3x2 transform = cursor.Matrix();
        cursor.Skip(4);
        uint usage = cursor.U32();
        DibSource source = ReadSource(ref cursor, usage);
        Vector2 maskFrom = cursor.PointL();
        uint maskUsage = cursor.U32();
        DibSource mask = ReadSource(ref cursor, maskUsage);
        if (cursor.Failed || source.IsEmpty)
        {
            return false;
        }

        // The points are the corners of the upper left, the upper right and the lower left of the source.
        Matrix3x2 corners = new Matrix3x2(b.X - a.X, b.Y - a.Y, c.X - a.X, c.Y - a.Y, a.X, a.Y) * player.LogicalToDevice;
        RectangleF rectangle = SourceRectangle(from, extent, transform);
        var placement = new BlitPlacement(Normalize(ref rectangle, corners), rectangle);
        player.BeginDrawing();
        if (mask.IsEmpty)
        {
            RasterOperations.Draw(player, RasterOperations.SourceCopy, source, placement, offset);
            return true;
        }

        var maskRectangle = new RectangleF(maskFrom.X, maskFrom.Y, extent.X, extent.Y);
        var maskPlacement = new BlitPlacement(Normalize(ref maskRectangle, corners), maskRectangle);
        DrawMasked(player, RasterOperations.SourceCopy, source, placement, mask, maskPlacement, false, offset);
        return true;
    }

    // Draws one operation where the mask has ones, or zeros when it is inverted.
    internal static void DrawMasked(
        GdiPlayer player, byte operation, in DibSource source, in BlitPlacement placement, in DibSource mask, in BlitPlacement maskPlacement, bool inverted, int offset)
    {
        const uint White = 0xFFFFFF;
        if (operation == RasterOperations.Destination)
        {
            return;
        }

        MetafileCanvas canvas = player.Canvas;
        MetafileImage? shape = canvas.Images.Get(mask, player.Dc.Palette, PixelTreatment.Monochrome, offset, inverted ? White : 0, inverted ? 0 : White);
        if (shape is not { } image)
        {
            return;
        }

        RectangleF s = maskPlacement.Source;
        var normalized = new RectangleF(s.X / image.Width, s.Y / image.Height, s.Width / image.Width, s.Height / image.Height);
        if (!new RectangleF(0, 0, 1, 1).Contains(normalized))
        {
            player.Session.Approximated("repeated mask bitmap");
        }

        DisplayListBuilder content = canvas.Builder.BeginSubList();
        if (RectangleF.Intersect(normalized, new RectangleF(0, 0, 1, 1)) is { IsEmpty: false } visible)
        {
            Matrix3x2 part = new Matrix3x2(
                visible.Width / normalized.Width, 0, 0, visible.Height / normalized.Height,
                (visible.X - normalized.X) / normalized.Width, (visible.Y - normalized.Y) / normalized.Height) * maskPlacement.ToDevice;
            content.DrawImage(image.Id, part, visible, ImageInterpolation.Nearest, 1f);
        }

        SubListId id = content.EndSubList();
        canvas.Builder.PushLayer(new LayerParams(1f, mask: SoftMask.CreateLuminosity(id, new ColorF(0, 0, 0, 1))));
        RasterOperations.Draw(player, operation, source, placement, offset);
        canvas.Builder.PopLayer();
    }

    private static bool PlayGradient(GdiPlayer player, ref MetafileCursor cursor)
    {
        const int VertexBytes = 16;
        uint vertexCount = cursor.U32();
        uint meshCount = cursor.U32();
        uint mode = cursor.U32();
        int perMesh = mode == 2 ? 3 : 2;
        if (cursor.Failed || mode > 2 || vertexCount > (uint)cursor.Remaining / VertexBytes
            || meshCount > ((uint)cursor.Remaining - (vertexCount * VertexBytes)) / (uint)(perMesh * 4))
        {
            return false;
        }

        Matrix3x2 toDevice = player.LogicalToDevice;
        var logical = new Vector2[vertexCount];
        var vertices = new GradientVertex[vertexCount];
        for (int i = 0; i < vertices.Length; i++)
        {
            logical[i] = cursor.PointL();
            float red = cursor.U16();
            float green = cursor.U16();
            float blue = cursor.U16();
            cursor.Skip(2);
            vertices[i] = new GradientVertex(Vector2.Transform(logical[i], toDevice), new Vector3(red, green, blue) / 65535f);
        }

        int[] indexes = new int[meshCount * perMesh];
        for (int i = 0; i < indexes.Length; i++)
        {
            uint index = cursor.U32();
            if (index >= vertexCount)
            {
                return false;
            }

            indexes[i] = (int)index;
        }

        player.BeginDrawing();
        if (mode == 2)
        {
            GouraudTriangles.Draw(player.Canvas, vertices, indexes);
            return true;
        }

        for (int i = 0; i < indexes.Length; i += 2)
        {
            Vector2 a = logical[indexes[i]];
            Vector2 b = logical[indexes[i + 1]];
            PointF end = mode == 0 ? new PointF(b.X, a.Y) : new PointF(a.X, b.Y);
            var stops = GradientStops.Create(
                [new GradientStop(0f, ToColor(vertices[indexes[i]].Color)), new GradientStop(1f, ToColor(vertices[indexes[i + 1]].Color))]);
            player.Canvas.Fill(
                PathTransform.Transform(GdiArcs.Rectangle(new GdiBox(a.X, a.Y, b.X, b.Y)), toDevice), FillRule.NonZero,
                new LinearGradientPaint(new PointF(a.X, a.Y), end, stops, transform: toDevice));
        }

        return true;
    }

    private static ColorF ToColor(Vector3 color)
    {
        return new ColorF(color.X, color.Y, color.Z, 1f);
    }

    // The source rectangle of a record is in the logical units of the source device context.
    private static RectangleF SourceRectangle(Vector2 from, Vector2 extent, in Matrix3x2 transform)
    {
        if (transform.IsIdentity || transform is { M11: 0, M22: 0 })
        {
            return new RectangleF(from.X, from.Y, extent.X, extent.Y);
        }

        var corner = Vector2.Transform(from, transform);
        return new RectangleF(corner.X, corner.Y, extent.X * transform.M11, extent.Y * transform.M22);
    }

    private static Matrix3x2 Normalize(ref RectangleF source, Matrix3x2 toDestination)
    {
        if (source.Width < 0)
        {
            source = source with { X = source.X + source.Width, Width = -source.Width };
            toDestination = new Matrix3x2(-1, 0, 0, 1, 1, 0) * toDestination;
        }

        if (source.Height < 0)
        {
            source = source with { Y = source.Y + source.Height, Height = -source.Height };
            toDestination = new Matrix3x2(1, 0, 0, -1, 0, 1) * toDestination;
        }

        return toDestination;
    }
}
