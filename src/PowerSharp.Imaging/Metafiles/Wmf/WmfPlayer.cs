// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Graphics.Paths;
using PowerSharp.Imaging.Metafiles.Emf;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Imaging.Metafiles.Wmf;

/// <summary>
/// Plays the records of a Windows metafile through the device context that enhanced metafiles use (FR-IMG-481 to FR-IMG-484). The parameters of a
/// record are in reverse order: y comes before x, and bottom and right before top and left.
/// </summary>
internal sealed class WmfPlayer
{
    internal const ushort SetMapMode = 0x0103;
    internal const ushort SetWindowOrigin = 0x020B;
    internal const ushort SetWindowExtent = 0x020C;
    internal const ushort Escape = 0x0626;

    private readonly GdiPlayer _player;

    private WmfPlayer(GdiPlayer player)
    {
        _player = player;
    }

    /// <summary>Plays a metafile onto a canvas whose user space is the reference device of the file.</summary>
    internal static void Play(MetafileCanvas canvas, WmfFile file, ReadOnlySpan<byte> data)
    {
        MetafileSession session = canvas.Session;
        Vector2 device = new Vector2(file.Size.Width, file.Size.Height) / file.DeviceToPoints.M11;
        if (file.Enhanced is not null && MetafileInterpreter.PlayNested(canvas, file.Enhanced, Matrix3x2.CreateScale(device.X, device.Y)))
        {
            return;
        }

        canvas.DrawsLikeGdi = DrawingStyle.IsLikeGdi(session, data, file.Start);
        var player = new GdiPlayer(canvas, DeviceResolution.Default, new ObjectTable(int.MaxValue, session.Limits.MaxMetafileObjects)) { ArcsFollowDevice = true };
        DeviceContext dc = player.Dc;
        dc.MapMode = file.Mode;
        dc.WindowOrigin = file.Origin;
        dc.WindowExtent = file.Extent;
        dc.ViewportExtent = device;
        new WmfPlayer(player).Play(data, file.Start);
    }

    private void Play(ReadOnlySpan<byte> data, int start)
    {
        MetafileSession session = _player.Session;
        var reader = new WmfReader(data, start);
        bool damaged;
        while (reader.Read(out damaged))
        {
            if (!session.CountRecord(reader.Offset))
            {
                return;
            }

            var cursor = new MetafileCursor(reader.Parameters);
            if (!PlayRecord(reader.Function, reader.Words, ref cursor, reader.Offset) || cursor.Failed)
            {
                session.Malformed(reader.Offset);
            }
        }

        if (damaged)
        {
            session.Malformed(reader.Offset);
        }
    }

    private bool PlayRecord(ushort function, int words, ref MetafileCursor cursor, int offset)
    {
        // The high byte of the bitmap records is a count that depends on their form.
        switch (function & 0xFF)
        {
            case 0x22 when function >> 8 == 0x09:
            case 0x23 when function >> 8 == 0x0B:
            case 0x40 when function >> 8 == 0x09:
            case 0x41 when function >> 8 == 0x0B:
                return PlayBlt((function & 0x40) != 0, (function & 1) != 0, words == (function >> 8) + 3, ref cursor, offset);
            default:
                break;
        }

        switch (function)
        {
            case 0x0325 or 0x0324:
                Vector2[] points = cursor.Points(cursor.U16(), false);
                if (!cursor.Failed && points.Length >= 2)
                {
                    var figure = new PathBuilder();
                    EmfDrawing.AddLines(figure, points, function == 0x0324);
                    _player.Draw(figure.ToPath(), function == 0x0324);
                }

                return true;
            case 0x0538:
                return PlayPolygons(ref cursor);
            case 0x0521 or 0x0A32:
                return PlayText(function == 0x0A32, ref cursor);
            case 0x061D:
                byte operation = Operation(ref cursor);
                Vector2 size = ReversedPoint(ref cursor);
                Vector2 at = ReversedPoint(ref cursor);
                if (!cursor.Failed)
                {
                    _player.BeginDrawing();
                    RasterOperations.Draw(_player, operation, default, EmfBitmaps.Place(_player, at, size, default), offset);
                }

                return true;
            case 0x0D33:
                uint usage = cursor.U16();
                uint scans = cursor.U16();
                uint start = cursor.U16();
                Vector2 from = ReversedPoint(ref cursor);
                size = ReversedPoint(ref cursor);
                at = ReversedPoint(ref cursor);
                var source = DibSource.FromPacked(cursor.Take(cursor.Remaining), usage);
                return !cursor.Failed && EmfBitmaps.SetToDevice(_player, source, at, from, size, start, scans, offset);
            case 0x0F43:
                return PlayStretch(ref cursor, offset);
            case 0x0419 or 0x0548:
                _player.Session.Approximated("flood fill");
                return true;
            case Escape:
                return true;
            case (>= 0x00F7 and <= 0x01F9) or (>= 0x02FA and <= 0x02FC) or 0x06FF or 0x0142 or 0x012D or 0x0234 or 0x012C or 0x0037 or 0x0436 or 0x0139:
                return PlayObject(function, ref cursor);
            case 0x0228 or 0x0429 or 0x012A or 0x012B:
                return PlayRegion(function, ref cursor);
            case 0x0213 or 0x0214 or 0x0418 or 0x041B or 0x041F or 0x061C or 0x0817 or 0x081A or 0x0830:
                return PlayShape(function, ref cursor);
            default:
                return PlayState(function, ref cursor);
        }
    }

    private bool PlayState(ushort function, ref MetafileCursor cursor)
    {
        DeviceContext dc = _player.Dc;
        switch (function)
        {
            case 0x001E:
                return _player.Save();
            case 0x0127:
                return _player.Restore(cursor.I16());
            case 0x0102:
                int value = cursor.U16();
                dc.BackgroundMode = value is 1 or 2 ? value : dc.BackgroundMode;
                return value is 1 or 2;
            case SetMapMode:
                value = cursor.U16();
                dc.MapMode = value is >= 1 and <= 8 ? (MapMode)value : dc.MapMode;
                return value is >= 1 and <= 8;
            case 0x0104:
                value = cursor.U16();
                dc.Rop2 = value is >= 1 and <= 16 ? value : dc.Rop2;
                return value is >= 1 and <= 16;
            case 0x0106:
                value = cursor.U16();
                dc.PolygonFillMode = value is 1 or 2 ? value : dc.PolygonFillMode;
                return value is 1 or 2;
            case 0x0107:
                value = cursor.U16();
                dc.StretchMode = value is >= 1 and <= 4 ? value : dc.StretchMode;
                return value is >= 1 and <= 4;
            case 0x0108:
                dc.CharacterExtra = cursor.I16();
                return true;
            case 0x012E:
                dc.TextAlign = cursor.U16();
                return true;
            case 0x020A:
                float count = cursor.U16();
                float extra = cursor.I16();
                dc.BreakExtra = count > 0 ? extra / count : 0f;
                return true;
            case 0x0201:
                dc.BackgroundColor = cursor.U32();
                return true;
            case 0x0209:
                dc.TextColor = cursor.U32();
                return true;
            case 0x0149:
                dc.Layout = cursor.U16();
                if ((dc.Layout & 1) != 0)
                {
                    _player.Session.Approximated("right-to-left layout");
                }

                return true;
            case 0x0415 or 0x0416:
                GdiBox box = ReversedBox(ref cursor);
                if (!cursor.Failed)
                {
                    _player.ClipRectangle(box, function == 0x0415 ? RegionOperation.Exclude : RegionOperation.And);
                }

                return true;
            case 0x0410 or 0x0412:
                float yDenominator = cursor.I16();
                float yNumerator = cursor.I16();
                float xDenominator = cursor.I16();
                float xNumerator = cursor.I16();
                return !cursor.Failed && _player.ScaleExtent(function == 0x0412, new Vector2(xNumerator, yNumerator), new Vector2(xDenominator, yDenominator));
            case (>= 0x020B and <= 0x020F) or 0x0211 or 0x0220:
                Vector2 pair = ReversedPoint(ref cursor);
                return !cursor.Failed && SetPair(dc, function, pair);
            default:
                // Records without an effect on the drawing, and unknown ones.
                return true;
        }
    }

    private bool SetPair(DeviceContext dc, ushort function, Vector2 value)
    {
        switch (function)
        {
            case SetWindowOrigin:
                dc.WindowOrigin = value;
                return true;
            case 0x020D:
                dc.ViewportOrigin = value;
                return true;
            case 0x020F:
                dc.WindowOrigin += value;
                return true;
            case 0x0211:
                dc.ViewportOrigin += value;
                return true;
            case 0x0220:
                _player.OffsetClip(value);
                return true;
            default:
                if (dc.MapMode is not (MapMode.Isotropic or MapMode.Anisotropic))
                {
                    return true;
                }

                if (value.X == 0 || value.Y == 0)
                {
                    return false;
                }

                if (function == SetWindowExtent)
                {
                    dc.WindowExtent = value;
                }
                else
                {
                    dc.ViewportExtent = value;
                }

                return true;
        }
    }

    private bool PlayShape(ushort function, ref MetafileCursor cursor)
    {
        if (function == 0x041F)
        {
            uint color = cursor.U32();
            Vector2 pixel = ReversedPoint(ref cursor);
            if (!cursor.Failed)
            {
                _player.SetPixel(pixel, color);
            }

            return true;
        }

        if (function is 0x0418 or 0x041B)
        {
            GdiBox shape = ReversedBox(ref cursor);
            if (!cursor.Failed && function == 0x0418)
            {
                _player.Ellipse(shape);
            }
            else if (!cursor.Failed)
            {
                _player.Rectangle(shape);
            }

            return true;
        }

        Vector2 first = ReversedPoint(ref cursor);
        if (cursor.Failed)
        {
            return false;
        }

        if (function == 0x0213)
        {
            _player.LineTo(first);
            return true;
        }

        if (function == 0x0214)
        {
            _player.MoveTo(first);
            return true;
        }

        if (function == 0x061C)
        {
            GdiBox rounded = ReversedBox(ref cursor);
            if (!cursor.Failed)
            {
                _player.RoundRectangle(rounded, first);
            }

            return true;
        }

        // The end comes before the start.
        Vector2 start = ReversedPoint(ref cursor);
        GdiBox box = ReversedBox(ref cursor);
        if (!cursor.Failed)
        {
            _player.Arc(box, start, first, function switch { 0x0830 => ArcClosing.Chord, 0x081A => ArcClosing.Pie, _ => ArcClosing.None });
        }

        return true;
    }

    private bool PlayPolygons(ref MetafileCursor cursor)
    {
        int count = cursor.U16();
        ReadOnlySpan<byte> counts = cursor.Take(count * 2L);
        if (cursor.Failed)
        {
            return false;
        }

        var sizes = new MetafileCursor(counts);
        var builder = new PathBuilder();
        for (int i = 0; i < count; i++)
        {
            Vector2[] points = cursor.Points(sizes.U16(), false);
            if (cursor.Failed)
            {
                return false;
            }

            EmfDrawing.AddLines(builder, points, true);
        }

        _player.Draw(builder.ToPath(), true);
        return true;
    }

    private bool PlayText(bool extended, ref MetafileCursor cursor)
    {
        Vector2 reference = extended ? ReversedPoint(ref cursor) : default;
        int count = cursor.U16();
        uint options = extended ? cursor.U16() : 0u;
        GdiBox? box = (options & (TextCall.Opaque | TextCall.Clipped)) != 0 ? cursor.BoxS() : null;
        ReadOnlySpan<byte> characters = cursor.Take(count);
        if (cursor.Failed)
        {
            return false;
        }

        if ((count & 1) != 0 && cursor.Remaining > 0)
        {
            cursor.Skip(1);
        }

        float[]? dx = null;
        if (!extended)
        {
            reference = ReversedPoint(ref cursor);
        }
        else if (count > 0 && cursor.Remaining >= count * 2)
        {
            dx = new float[count];
            for (int i = 0; i < dx.Length; i++)
            {
                dx[i] = cursor.I16();
            }
        }

        if (cursor.Failed)
        {
            return false;
        }

        ushort[]? glyphs = null;
        string text = "";
        if ((options & TextCall.GlyphIndex) != 0)
        {
            glyphs = new ushort[characters.Length];
            for (int i = 0; i < glyphs.Length; i++)
            {
                glyphs[i] = characters[i];
            }
        }
        else
        {
            float[]? none = null;
            text = CharsetEncoding.Decode(characters, _player.Dc.Font.Charset, ref dx, ref none);
        }

        _player.DrawText(new TextCall { Text = text, Glyphs = glyphs, Reference = reference, Rectangle = box, Options = options, Dx = dx });
        return true;
    }

    private bool PlayBlt(bool independent, bool stretches, bool withoutBitmap, ref MetafileCursor cursor, int offset)
    {
        byte operation = Operation(ref cursor);
        Vector2 extent = stretches ? ReversedPoint(ref cursor) : default;
        Vector2 from = ReversedPoint(ref cursor);
        if (withoutBitmap)
        {
            cursor.Skip(2);
        }

        Vector2 size = ReversedPoint(ref cursor);
        Vector2 at = ReversedPoint(ref cursor);
        if (cursor.Failed)
        {
            return false;
        }

        if (!stretches)
        {
            extent = size;
        }

        ReadOnlySpan<byte> bitmap = withoutBitmap ? default : cursor.Take(cursor.Remaining);
        byte[] converted = [];
        if (!independent && !bitmap.IsEmpty)
        {
            DeviceContext dc = _player.Dc;
            if (DeviceBitmap.ToDib(bitmap, 10, dc.Palette.Resolve(dc.TextColor), dc.Palette.Resolve(dc.BackgroundColor), out bool isUnsupported) is not { } dib)
            {
                if (isUnsupported)
                {
                    _player.Session.Approximated("device-dependent bitmap");
                }

                return isUnsupported;
            }

            converted = dib;
        }

        DibSource source = bitmap.IsEmpty ? default : DibSource.FromPacked(independent ? bitmap : converted, 0);
        if (independent && source.IsMonochrome)
        {
            DeviceContext colors = _player.Dc;
            source = new DibSource(source.Recolor(colors.Palette.Resolve(colors.TextColor), colors.Palette.Resolve(colors.BackgroundColor)), source.Bits, 0);
        }

        BlitPlacement placement = EmfBitmaps.Place(_player, at, size, new RectangleF(from.X, from.Y, extent.X, extent.Y));
        _player.BeginDrawing();
        RasterOperations.Draw(_player, operation, source, placement, offset);
        return true;
    }

    private bool PlayStretch(ref MetafileCursor cursor, int offset)
    {
        byte operation = Operation(ref cursor);
        uint usage = cursor.U16();
        Vector2 extent = ReversedPoint(ref cursor);
        Vector2 from = ReversedPoint(ref cursor);
        Vector2 size = ReversedPoint(ref cursor);
        Vector2 at = ReversedPoint(ref cursor);
        if (cursor.Failed)
        {
            return false;
        }

        var source = DibSource.FromPacked(cursor.Take(cursor.Remaining), usage);
        var rectangle = new RectangleF(from.X, from.Y, extent.X, extent.Y);
        if (RasterOperations.UsesSource(operation))
        {
            if (!source.TryGetSize(out _, out int height, out bool topDown))
            {
                return false;
            }

            rectangle = EmfBitmaps.FromBottom(rectangle, height, topDown);
        }

        _player.BeginDrawing();
        RasterOperations.Draw(_player, operation, source, EmfBitmaps.Place(_player, at, size, rectangle), offset);
        return true;
    }

    // Every record that creates an object fills a slot, also when the object cannot be read: the indexes of the later ones depend on it.
    private bool PlayObject(ushort function, ref MetafileCursor cursor)
    {
        ObjectTable table = _player.Objects;
        switch (function)
        {
            case 0x012D or 0x012C or 0x0234:
                return _player.Select(cursor.U16());
            case 0x01F0:
                return _player.Delete(cursor.U16());
            case 0x02FA:
                uint style = cursor.U16();
                float width = cursor.PointS().X;
                return table.TryAdd(GdiPen.Create(style, width, cursor.U32(), false));
            case 0x02FC:
                style = cursor.U16();
                uint color = cursor.U32();
                return table.TryAdd(GdiBrush.Create(style, color, cursor.U16()));
            case 0x02FB:
                return table.TryAdd(ReadFont(ref cursor));
            case 0x00F7:
                cursor.Skip(2);
                int count = cursor.U16();
                ReadOnlySpan<byte> entries = cursor.Take(count * 4L);
                return table.TryAdd((cursor.Failed ? null : LogicalPalette.Read(entries, count)) ?? LogicalPalette.Default);
            case 0x0037 or 0x0436:
                int first = cursor.U16();
                count = cursor.U16();
                entries = cursor.Take(count * 4L);
                if (cursor.Failed || LogicalPalette.Read(entries, count) is not { } changes)
                {
                    return false;
                }

                _player.Dc.Palette = _player.Dc.Palette.With(first, changes);
                return true;
            case 0x0139:
                if (_player.Dc.Palette.Resize(cursor.U16()) is not { } resized)
                {
                    return false;
                }

                _player.Dc.Palette = resized;
                return true;
            case 0x0142:
                const uint Pattern = 3;
                bool isPattern = cursor.U16() == Pattern;
                uint usage = cursor.U16();
                var tile = DibSource.FromPacked(cursor.Take(cursor.Remaining), isPattern ? 0 : usage);
                return AddPattern(tile, isPattern && tile.IsMonochrome);
            case 0x01F9:
                ReadOnlySpan<byte> bitmap = cursor.Take(cursor.Remaining);
                byte[] dib = DeviceBitmap.ToDib(bitmap, 32, 0, 0xFFFFFF, out bool isUnsupported) ?? [];
                if (isUnsupported)
                {
                    _player.Session.Approximated("device-dependent bitmap");
                    return table.TryAdd(GdiBrush.Null);
                }

                return AddPattern(DibSource.FromPacked(dib, 0), true);
            case 0x06FF:
                GdiRegion? region = ReadRegion(ref cursor);
                return table.TryAdd(region ?? new GdiRegion([])) && region is not null;
            default:
                return true;
        }
    }

    private bool AddPattern(in DibSource source, bool monochrome)
    {
        return _player.Objects.TryAdd(source.IsEmpty ? GdiBrush.Null : GdiBrush.Pattern(source, monochrome)) && !source.IsEmpty;
    }

    private static LogFont ReadFont(ref MetafileCursor cursor)
    {
        int height = cursor.I16();
        int width = cursor.I16();
        int escapement = cursor.I16();
        cursor.Skip(2);
        int weight = cursor.I16();
        ReadOnlySpan<byte> flags = cursor.Take(8);
        if (cursor.Failed)
        {
            return StockObjects.SystemFont;
        }

        ReadOnlySpan<byte> name = cursor.Take(Math.Min(cursor.Remaining, 32));
        int end = name.IndexOf((byte)0);
        float[]? none = null;
        return new LogFont
        {
            Height = height,
            Width = width,
            Escapement = escapement,
            Weight = weight,
            Italic = flags[0] != 0,
            Underline = flags[1] != 0,
            StrikeOut = flags[2] != 0,
            Charset = flags[3],
            PitchAndFamily = flags[7],
            Face = CharsetEncoding.Decode(end < 0 ? name : name[..end], flags[3], ref none, ref none),
        };
    }

    private static GdiRegion? ReadRegion(ref MetafileCursor cursor)
    {
        cursor.Skip(10);
        int scans = cursor.U16();
        cursor.Skip(10);
        var rectangles = new List<RectangleF>();
        for (int i = 0; i < scans && !cursor.Failed; i++)
        {
            int count = cursor.U16();
            float top = cursor.I16();
            float bottom = cursor.I16();
            for (int j = 0; j + 1 < count && !cursor.Failed; j += 2)
            {
                float left = cursor.I16();
                float right = cursor.I16();
                if (right > left && bottom > top)
                {
                    rectangles.Add(RectangleF.FromEdges(left, top, right, bottom));
                }
            }

            cursor.Skip(2);
        }

        return cursor.Failed ? null : new GdiRegion([.. rectangles]);
    }

    private bool PlayRegion(ushort function, ref MetafileCursor cursor)
    {
        if (_player.Objects.Get(cursor.U16()) is not GdiRegion region)
        {
            return false;
        }

        if (function == 0x012A)
        {
            _player.InvertRegion(region.Rectangles);
            return true;
        }

        if ((function == 0x012B ? _player.Dc.Brush : _player.Objects.Get(cursor.U16())) is not GdiBrush brush)
        {
            return false;
        }

        if (function == 0x0429)
        {
            Vector2 thickness = ReversedPoint(ref cursor);
            _player.FrameRegion(region.Rectangles, brush, thickness);
        }
        else
        {
            _player.FillRegion(region.Rectangles, brush);
        }

        return true;
    }

    private static byte Operation(ref MetafileCursor cursor)
    {
        return (byte)(cursor.U32() >> 16);
    }

    private static Vector2 ReversedPoint(ref MetafileCursor cursor)
    {
        float y = cursor.I16();
        return new Vector2(cursor.I16(), y);
    }

    private static GdiBox ReversedBox(ref MetafileCursor cursor)
    {
        Vector2 second = ReversedPoint(ref cursor);
        Vector2 first = ReversedPoint(ref cursor);
        return new GdiBox(first.X, first.Y, second.X, second.Y);
    }
}
