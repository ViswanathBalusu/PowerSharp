// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Imaging.Metafiles.Emf;

/// <summary>Plays the drawing, path and region records (FR-IMG-398 to FR-IMG-400).</summary>
internal static class EmfDrawing
{
    /// <summary>Plays a record.</summary>
    /// <returns><see langword="false"/> when the record is damaged.</returns>
    internal static bool Play(GdiPlayer player, uint type, ref MetafileCursor cursor)
    {
        switch (type)
        {
            case 1:
                return true;
            case (>= 2 and <= 6) or (>= 85 and <= 89):
                return PlayPoints(player, type >= 85 ? type - 83 : type, ref cursor, type < 85);
            case 7 or 8 or 90 or 91:
                return PlayPolygons(player, type is 8 or 91, ref cursor, type < 85);
            case 56 or 92:
                return PlayPolyDraw(player, ref cursor, type == 56);
            case 15:
                Vector2 pixel = cursor.PointL();
                uint color = cursor.U32();
                if (!cursor.Failed)
                {
                    player.SetPixel(pixel, color);
                }

                return true;
            case 27:
                Vector2 point = cursor.PointL();
                if (!cursor.Failed)
                {
                    player.MoveTo(point);
                }

                return true;
            case 28:
                player.SetMetaRegion();
                return true;
            case 54:
                point = cursor.PointL();
                if (!cursor.Failed)
                {
                    player.LineTo(point);
                }

                return true;
            case 57:
                uint direction = cursor.U32();
                player.Dc.ArcClockwise = direction == 2;
                return direction is 1 or 2;
            case (>= 41 and <= 47) or 55:
                return PlayShape(player, type, ref cursor);
            case >= 59 and <= 68:
                return PlayPath(player, type, ref cursor);
            default:
                return PlayRegion(player, type, ref cursor);
        }
    }

    // The types are those of the records with 32-bit coordinates.
    private static bool PlayPoints(GdiPlayer player, uint type, ref MetafileCursor cursor, bool wide)
    {
        const uint Bezier = 2;
        const uint Polygon = 3;
        const uint BezierTo = 5;
        const uint PolylineTo = 6;
        cursor.Skip(16);
        uint count = cursor.U32();
        Vector2[] points = cursor.Points(count, wide);
        if (cursor.Failed)
        {
            return false;
        }

        switch (type)
        {
            case Bezier:
                if (points.Length >= 4)
                {
                    player.Draw(Curve(points[0], points.AsSpan(1), out _), false);
                }

                return points.Length % 3 == 1;
            case BezierTo:
                if (points.Length >= 3)
                {
                    Path curve = Curve(player.Dc.Position, points, out Vector2 end);
                    player.ContinueWith(curve, end);
                }

                return points.Length % 3 == 0;
            case PolylineTo:
                if (points.Length > 0)
                {
                    player.ContinueWith(Lines([player.Dc.Position, .. points], false), points[^1]);
                }

                return true;
            default:
                if (points.Length >= 2)
                {
                    player.Draw(Lines(points, type == Polygon), type == Polygon);
                }

                return true;
        }
    }

    private static bool PlayPolygons(GdiPlayer player, bool closed, ref MetafileCursor cursor, bool wide)
    {
        cursor.Skip(16);
        uint count = cursor.U32();
        uint total = cursor.U32();
        if (cursor.Failed || count > (uint)cursor.Remaining / 4)
        {
            return false;
        }

        ReadOnlySpan<byte> counts = cursor.Take(count * 4L);
        Vector2[] points = cursor.Points(total, wide);
        if (cursor.Failed)
        {
            return false;
        }

        var sizes = new MetafileCursor(counts);
        var builder = new PathBuilder();
        int at = 0;
        for (uint i = 0; i < count; i++)
        {
            uint size = sizes.U32();
            if (size > (uint)(points.Length - at))
            {
                return false;
            }

            AddLines(builder, points.AsSpan(at, (int)size), closed);
            at += (int)size;
        }

        player.Draw(builder.ToPath(), closed);
        return true;
    }

    private static bool PlayPolyDraw(GdiPlayer player, ref MetafileCursor cursor, bool wide)
    {
        cursor.Skip(16);
        uint count = cursor.U32();
        Vector2[] points = cursor.Points(count, wide);
        ReadOnlySpan<byte> types = cursor.Take(count);
        if (cursor.Failed)
        {
            return false;
        }

        const int CloseFigure = 1;
        var builder = new PathBuilder();
        Vector2 at = player.Dc.Position;
        Vector2 start = at;
        bool open = false;
        for (int i = 0; i < points.Length; i++)
        {
            int kind = types[i] & ~CloseFigure;
            int used = kind == 4 ? 3 : 1;
            if (kind is not (2 or 4 or 6) || i + used > points.Length)
            {
                return false;
            }

            if (kind == 6)
            {
                start = points[i];
                _ = builder.MoveTo(start);
                open = true;
            }
            else
            {
                if (!open)
                {
                    _ = builder.MoveTo(at);
                    start = at;
                    open = true;
                }

                _ = kind == 2 ? builder.LineTo(points[i]) : builder.CubicTo(points[i], points[i + 1], points[i + 2]);
            }

            i += used - 1;
            at = points[i];
            if ((types[i] & CloseFigure) != 0 && kind != 6)
            {
                _ = builder.Close();
                at = start;
                open = false;
            }
        }

        player.Draw(builder.ToPath(), false);
        player.MoveTo(at);
        return true;
    }

    private static bool PlayShape(GdiPlayer player, uint type, ref MetafileCursor cursor)
    {
        if (type == 41)
        {
            Vector2 center = cursor.PointL();
            uint radius = cursor.U32();
            float start = cursor.F32();
            float sweep = cursor.F32();
            if (!cursor.Failed)
            {
                player.AngleArc(center, Math.Min(radius, MetafileCursor.MaxCoordinate), start, sweep);
            }

            return true;
        }

        GdiBox box = cursor.BoxL();
        if (type is 42 or 43)
        {
            if (!cursor.Failed && type == 42)
            {
                player.Ellipse(box);
            }
            else if (!cursor.Failed)
            {
                player.Rectangle(box);
            }

            return true;
        }

        Vector2 first = cursor.PointL();
        if (type == 44)
        {
            if (!cursor.Failed)
            {
                player.RoundRectangle(box, first);
            }

            return true;
        }

        Vector2 second = cursor.PointL();
        if (cursor.Failed)
        {
            return false;
        }

        if (type == 55)
        {
            player.ArcTo(box, first, second);
        }
        else
        {
            player.Arc(box, first, second, type switch { 46 => ArcClosing.Chord, 47 => ArcClosing.Pie, _ => ArcClosing.None });
        }

        return true;
    }

    private static bool PlayPath(GdiPlayer player, uint type, ref MetafileCursor cursor)
    {
        switch (type)
        {
            case 59:
                player.BeginPath();
                return true;
            case 60:
                player.Bracket.End();
                return true;
            case 61:
                player.Bracket.CloseFigure();
                return true;
            case 62:
                player.PaintBracket(true, false);
                return true;
            case 63:
                player.PaintBracket(true, true);
                return true;
            case 64:
                player.PaintBracket(false, true);
                return true;
            case 65:
                player.FlattenBracket();
                return true;
            case 66:
                player.WidenBracket();
                return true;
            case 67:
                uint mode = cursor.U32();
                if (cursor.Failed || mode is < 1 or > 5)
                {
                    return false;
                }

                player.ClipToBracket(mode);
                return true;
            default:
                player.Bracket.Abort();
                return true;
        }
    }

    private static bool PlayRegion(GdiPlayer player, uint type, ref MetafileCursor cursor)
    {
        if (type == 75)
        {
            uint bytes = cursor.U32();
            uint mode = cursor.U32();
            if (cursor.Failed || mode is < 1 or > 5)
            {
                return false;
            }

            if (bytes == 0)
            {
                // Only a copy may leave the region out, which takes the clip away.
                player.ResetClip();
                return mode == 5;
            }

            // The region of this record is in device units, unlike those of the records that fill: that was measured with GDI.
            return RegionData.Read(cursor.Take(bytes)) is { } region && player.CombineClip(ClipRegion.FromRectangles(region), mode);
        }

        cursor.Skip(16);
        uint size = cursor.U32();
        uint index = type is 71 or 72 ? cursor.U32() : 0;
        Vector2 thickness = type == 72 ? cursor.PointL() : default;
        if (RegionData.Read(cursor.Take(size)) is not { } rectangles || cursor.Failed)
        {
            return false;
        }

        if (type == 73)
        {
            player.InvertRegion(rectangles);
            return true;
        }

        object? brush = type == 74 ? player.Dc.Brush : (index & StockObjects.Flag) != 0 ? StockObjects.Get(index) : player.Objects.Get(index);
        if (brush is not GdiBrush paint)
        {
            return false;
        }

        if (type == 72)
        {
            player.FrameRegion(rectangles, paint, thickness);
        }
        else
        {
            player.FillRegion(rectangles, paint);
        }

        return true;
    }

    private static Path Lines(ReadOnlySpan<Vector2> points, bool closed)
    {
        var builder = new PathBuilder();
        AddLines(builder, points, closed);
        return builder.ToPath();
    }

    internal static void AddLines(PathBuilder builder, ReadOnlySpan<Vector2> points, bool closed)
    {
        if (points.Length < 2)
        {
            return;
        }

        _ = builder.MoveTo(points[0]);
        foreach (Vector2 point in points[1..])
        {
            _ = builder.LineTo(point);
        }

        if (closed)
        {
            _ = builder.Close();
        }
    }

    private static Path Curve(Vector2 start, ReadOnlySpan<Vector2> points, out Vector2 end)
    {
        PathBuilder builder = new PathBuilder().MoveTo(start);
        end = start;
        for (int i = 0; i + 2 < points.Length; i += 3)
        {
            end = points[i + 2];
            _ = builder.CubicTo(points[i], points[i + 1], end);
        }

        return builder.ToPath();
    }
}
