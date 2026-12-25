// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using System.Text;
using PowerSharp.Imaging.Metafiles.EmfPlus;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Imaging.Metafiles.Emf;

/// <summary>
/// Plays the records of an enhanced metafile (FR-IMG-390): this class has the records that change the device context and its objects, and
/// text; drawing, bitmaps and comments have classes of their own.
/// </summary>
internal sealed class EmfPlayer
{
    private readonly GdiPlayer _player;
    private readonly EmfPlusPlayer? _plus;
    private readonly bool _hasDrawing;

    private EmfPlayer(GdiPlayer player, EmfPlusPlayer? plus, bool hasDrawing)
    {
        _player = player;
        _plus = plus;
        _hasDrawing = hasDrawing;
    }

    /// <summary>Plays a metafile onto a canvas whose user space is the device space of the metafile.</summary>
    internal static void Play(MetafileCanvas canvas, EmfHeader header, ReadOnlySpan<byte> data)
    {
        MetafileSession session = canvas.Session;
        canvas.DrawsLikeGdi = DrawingStyle.IsLikeGdi(session, data);
        var player = new GdiPlayer(canvas, header.Resolution, new ObjectTable(header.Handles, session.Limits.MaxMetafileObjects)) { Frame = header.Frame, Idioms = RopIdiomDetector.Find(data), DeviceWidth = header.DeviceWidth };
        EmfPlusPlayer? plus = EmfComments.StartEmfPlus(player, data, out bool hasDrawing);
        new EmfPlayer(player, plus, hasDrawing).Play(data);
    }

    private void Play(ReadOnlySpan<byte> data)
    {
        MetafileSession session = _player.Session;
        var reader = new EmfRecordReader(data);
        while (true)
        {
            EmfReadResult result = reader.Read();
            if (result == EmfReadResult.End || !session.CountRecord(reader.Offset))
            {
                return;
            }

            if (result == EmfReadResult.Damaged)
            {
                session.Malformed(reader.Offset);
                return;
            }

            if (result == EmfReadResult.Skipped)
            {
                session.Malformed(reader.Offset);
                continue;
            }

            if (reader.Type == EmfRecordReader.EndOfFile)
            {
                return;
            }

            var cursor = new MetafileCursor(reader.Record, 8);
            _player.IsMuted = _plus is { DrawsGdi: false };
            if (!PlayRecord(reader.Type, ref cursor, reader.Record, reader.Offset) || cursor.Failed)
            {
                session.Malformed(reader.Offset);
            }
        }
    }

    // Returns false for a damaged record. A record whose fields run past its end leaves the cursor failed and changes nothing.
    private bool PlayRecord(uint type, ref MetafileCursor cursor, ReadOnlySpan<byte> record, int offset)
    {
        switch (type)
        {
            case <= 8 or 15 or (>= 27 and <= 28) or (>= 41 and <= 47) or (>= 54 and <= 57) or (>= 59 and <= 68) or (>= 71 and <= 75) or (>= 85 and <= 92):
                return EmfDrawing.Play(_player, type, ref cursor);
            case (>= 76 and <= 81) or 114 or 116 or 118:
                return EmfBitmaps.Play(_player, type, ref cursor, offset);
            case 70:
                return EmfComments.Play(_player, _plus, _hasDrawing, ref cursor, offset);
            case 83 or 84 or 96 or 97 or 108:
                return PlayText(type, ref cursor, record);
            case (>= 37 and <= 40) or (>= 48 and <= 51) or 82 or (>= 93 and <= 95):
                return PlayObject(type, ref cursor);
            case 53:
                _player.Session.Approximated("flood fill");
                return true;
            default:
                return PlayState(type, ref cursor);
        }
    }

    private bool PlayState(uint type, ref MetafileCursor cursor)
    {
        DeviceContext dc = _player.Dc;
        switch (type)
        {
            case 9 or 10 or 11 or 12 or 13:
                Vector2 pair = cursor.PointL();
                return !cursor.Failed && SetPair(dc, type, pair);
            case 17:
                uint mode = cursor.U32();
                if (mode is < 1 or > 8)
                {
                    return false;
                }

                dc.MapMode = (MapMode)mode;
                return true;
            case 18:
                return Set(cursor.U32(), 1, 2, v => dc.BackgroundMode = (int)v);
            case 19:
                return Set(cursor.U32(), 1, 2, v => dc.PolygonFillMode = (int)v);
            case 20:
                return Set(cursor.U32(), 1, 16, v => dc.Rop2 = (int)v);
            case 21:
                return Set(cursor.U32(), 1, 4, v => dc.StretchMode = (int)v);
            case 22:
                return Set(cursor.U32(), 0, uint.MaxValue, v => dc.TextAlign = v);
            case 24:
                return Set(cursor.U32(), 0, uint.MaxValue, v => dc.TextColor = v);
            case 25:
                return Set(cursor.U32(), 0, uint.MaxValue, v => dc.BackgroundColor = v);
            case 26:
                Vector2 offset = cursor.PointL();
                _player.OffsetClip(offset);
                return true;
            case 28:
                _player.SetMetaRegion();
                return true;
            case 29 or 30:
                GdiBox box = cursor.BoxL();
                if (!cursor.Failed)
                {
                    _player.ClipRectangle(box, type == 29 ? RegionOperation.Exclude : RegionOperation.And);
                }

                return true;
            case 31 or 32:
                float xNumerator = cursor.I32();
                float xDenominator = cursor.I32();
                float yNumerator = cursor.I32();
                float yDenominator = cursor.I32();
                return !cursor.Failed && _player.ScaleExtent(type == 31, new Vector2(xNumerator, yNumerator), new Vector2(xDenominator, yDenominator));
            case 33:
                return _player.Save();
            case 34:
                return _player.Restore(cursor.I32());
            case 35:
                Matrix3x2 world = cursor.Matrix();
                if (!cursor.Failed)
                {
                    dc.World = world;
                }

                return true;
            case 36:
                Matrix3x2 change = cursor.Matrix();
                uint how = cursor.U32();
                return !cursor.Failed && ModifyWorld(dc, change, how);
            case 58:
                float limit = cursor.F32();
                if (cursor.Failed || !(limit > 0))
                {
                    return false;
                }

                dc.MiterLimit = limit;
                return true;
            case 115:
                dc.Layout = cursor.U32();

                return true;
            case 120:
                float extra = cursor.I32();
                int count = cursor.I32();
                dc.BreakExtra = count > 0 ? extra / count : 0f;
                return true;
            default:
                // Printer escapes, color management, OpenGL and the font mapper have no effect here (FR-IMG-407), and neither have unknown records.
                return true;
        }
    }

    private static bool Set(uint value, uint least, uint most, Action<uint> set)
    {
        if (value < least || value > most)
        {
            return false;
        }

        set(value);
        return true;
    }

    private static bool SetPair(DeviceContext dc, uint type, Vector2 value)
    {
        switch (type)
        {
            case 9 or 11:
                if (dc.MapMode is not (MapMode.Isotropic or MapMode.Anisotropic))
                {
                    return true;
                }

                if (value.X == 0 || value.Y == 0)
                {
                    return false;
                }

                if (type == 9)
                {
                    dc.WindowExtent = value;
                }
                else
                {
                    dc.ViewportExtent = value;
                }

                return true;
            case 10:
                dc.WindowOrigin = value;
                return true;
            case 12:
                dc.ViewportOrigin = value;
                return true;
            default:
                dc.BrushOrigin = value;
                return true;
        }
    }

    // The four modes of EMR_MODIFYWORLDTRANSFORM: reset, multiply on the left, multiply on the right, and set.
    private static bool ModifyWorld(DeviceContext dc, in Matrix3x2 change, uint mode)
    {
        switch (mode)
        {
            case 1:
                dc.World = Matrix3x2.Identity;
                return true;
            case 2 or 3:
                Matrix3x2 product = mode == 2 ? change * dc.World : dc.World * change;
                if (!MappingTransform.IsFinite(product))
                {
                    return false;
                }

                dc.World = product;
                return true;
            case 4:
                dc.World = change;
                return true;
            default:
                return false;
        }
    }

    private bool PlayObject(uint type, ref MetafileCursor cursor)
    {
        uint index = cursor.U32();
        if (cursor.Failed)
        {
            return false;
        }

        switch (type)
        {
            case 37:
                return _player.Select(index);
            case 40:
                return _player.Delete(index);
            case 38:
                uint style = cursor.U32();
                float width = cursor.PointL().X;
                uint color = cursor.U32();
                return Add(index, GdiPen.Create(style, width, color, false), cursor);
            case 39:
                uint brushStyle = cursor.U32();
                color = cursor.U32();
                uint hatch = cursor.U32();
                return Add(index, GdiBrush.Create(brushStyle, color, hatch), cursor);
            case 48:
                return _player.Select(index);
            case 49:
                cursor.Skip(2);
                int entries = cursor.U16();
                return ReadPalette(ref cursor, entries) is { } palette && Add(index, palette, cursor);
            case 50:
                uint start = cursor.U32();
                uint count = cursor.U32();
                return start < LogicalPalette.MaxEntries && count <= LogicalPalette.MaxEntries && ReadPalette(ref cursor, (int)count) is { } changes
                    && _player.ReplacePalette(index, old => old.With((int)start, changes));
            case 51:
                uint size = cursor.U32();
                return !cursor.Failed && _player.ReplacePalette(index, old => old.Resize(size));
            case 82:
                return Add(index, ReadFont(ref cursor), cursor);
            case 93 or 94:
                uint usage = cursor.U32();
                DibSource source = EmfBitmaps.ReadSource(ref cursor, usage);
                return !source.IsEmpty && Add(index, GdiBrush.Pattern(source, type == 93), cursor);
            default:
                return ReadExtendedPen(ref cursor) is { } pen && Add(index, pen, cursor);
        }
    }

    private bool Add(uint index, object value, in MetafileCursor cursor)
    {
        return !cursor.Failed && _player.Objects.TrySet(index, value);
    }

    private static LogicalPalette? ReadPalette(ref MetafileCursor cursor, int count)
    {
        ReadOnlySpan<byte> entries = cursor.Take(count * 4L);
        return cursor.Failed ? null : LogicalPalette.Read(entries, count);
    }

    private static LogFont ReadFont(ref MetafileCursor cursor)
    {
        int height = cursor.I32();
        int width = cursor.I32();
        int escapement = cursor.I32();
        cursor.Skip(4);
        int weight = cursor.I32();
        ReadOnlySpan<byte> flags = cursor.Take(8);
        ReadOnlySpan<byte> name = cursor.Take(64);
        if (cursor.Failed)
        {
            return StockObjects.SystemFont;
        }

        string face = Encoding.Unicode.GetString(name);
        int end = face.IndexOf('\0', StringComparison.Ordinal);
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
            Face = end < 0 ? face : face[..end],
        };
    }

    private static GdiPen? ReadExtendedPen(ref MetafileCursor cursor)
    {
        uint infoOffset = cursor.U32();
        uint infoSize = cursor.U32();
        uint bitsOffset = cursor.U32();
        uint bitsSize = cursor.U32();
        uint style = cursor.U32();
        uint width = cursor.U32();
        uint brushStyle = cursor.U32();
        uint color = cursor.U32();
        uint hatch = cursor.U32();
        uint count = cursor.U32();
        float[] lengths = [];
        if ((style & 0xF) == (uint)PenLineStyle.User)
        {
            if (count > GdiPen.MaxStyleEntries || count * 4 > (uint)cursor.Remaining)
            {
                return null;
            }

            lengths = new float[count];
            for (int i = 0; i < lengths.Length; i++)
            {
                lengths[i] = cursor.U32();
            }
        }

        GdiBrush? brush = null;
        if (brushStyle is 3 or 5 or 6)
        {
            var source = new DibSource(cursor.At(infoOffset, infoSize), cursor.At(bitsOffset, bitsSize), color & 0xFFFF);
            brush = source.IsEmpty ? null : GdiBrush.Pattern(source, false);
        }
        else if (brushStyle is 1 or 2)
        {
            brush = GdiBrush.Create(brushStyle, color, hatch);
        }

        return cursor.Failed ? null : GdiPen.Create(style, Math.Min(width, MetafileCursor.MaxCoordinate), color, true, brush, lengths);
    }

    private bool PlayText(uint type, ref MetafileCursor cursor, ReadOnlySpan<byte> record)
    {
        if (type == 108)
        {
            return PlaySmallText(ref cursor);
        }

        cursor.Skip(16);
        bool advanced = cursor.U32() == 2;
        cursor.Skip(8);
        bool unicode = type is 84 or 97;
        uint strings = type >= 96 ? cursor.U32() : 1;

        // A text object has 40 bytes.
        if (cursor.Failed || strings > (uint)cursor.Remaining / 40)
        {
            return false;
        }

        bool complete = true;
        for (uint i = 0; i < strings; i++)
        {
            if (ReadText(ref cursor, record, unicode, advanced) is { } call)
            {
                _player.DrawText(call);
            }
            else
            {
                complete = false;
            }
        }

        return complete;
    }

    private TextCall? ReadText(ref MetafileCursor cursor, ReadOnlySpan<byte> record, bool unicode, bool advanced)
    {
        Vector2 reference = cursor.PointL();
        uint count = cursor.U32();
        uint textOffset = cursor.U32();
        uint options = cursor.U32();
        GdiBox box = cursor.BoxL();
        uint dxOffset = cursor.U32();

        // Damage in one text of several leaves the others readable, so the parts are taken from a cursor of their own.
        var parts = new MetafileCursor(record);
        if (count > (uint)record.Length)
        {
            return null;
        }

        ReadOnlySpan<byte> characters = count == 0 ? default : parts.At(textOffset, unicode ? count * 2 : count);
        float[]? dx = null;
        float[]? dy = null;
        if (dxOffset != 0 && count > 0)
        {
            bool pairs = (options & 0x2000) != 0;
            var spacing = new MetafileCursor(parts.At(dxOffset, count * (pairs ? 8u : 4u)));
            if (!parts.Failed)
            {
                dx = new float[count];
                dy = pairs ? new float[count] : null;
                for (int i = 0; i < dx.Length; i++)
                {
                    dx[i] = Math.Clamp(spacing.I32(), -MetafileCursor.MaxCoordinate, MetafileCursor.MaxCoordinate);
                    if (dy is not null)
                    {
                        dy[i] = Math.Clamp(spacing.I32(), -MetafileCursor.MaxCoordinate, MetafileCursor.MaxCoordinate);
                    }
                }
            }
        }

        if (cursor.Failed || parts.Failed)
        {
            return null;
        }

        ushort[]? glyphs = null;
        string text = "";
        if ((options & TextCall.GlyphIndex) != 0 && unicode)
        {
            glyphs = new ushort[count];
            for (int i = 0; i < glyphs.Length; i++)
            {
                glyphs[i] = (ushort)(characters[i * 2] | (characters[(i * 2) + 1] << 8));
            }
        }
        else
        {
            text = unicode ? Encoding.Unicode.GetString(characters) : CharsetEncoding.Decode(characters, _player.Dc.Font.Charset, ref dx, ref dy);
        }

        return new TextCall
        {
            Text = text,
            Glyphs = glyphs,
            Reference = reference,
            Rectangle = box,
            Options = options,
            Dx = dx,
            Dy = dy,
            IsAdvanced = advanced,
        };
    }

    private bool PlaySmallText(ref MetafileCursor cursor)
    {
        const uint NoRectangle = 0x100;
        const uint SmallCharacters = 0x200;
        Vector2 reference = cursor.PointL();
        uint count = cursor.U32();
        uint options = cursor.U32();
        bool advanced = cursor.U32() == 2;
        cursor.Skip(8);
        GdiBox? box = (options & NoRectangle) == 0 ? cursor.BoxL() : null;
        bool small = (options & SmallCharacters) != 0;
        ReadOnlySpan<byte> characters = cursor.Take(small ? count : count * 2L);
        if (cursor.Failed)
        {
            return false;
        }

        // The small form has the low bytes of the UTF-16 code units.
        string text = small ? Encoding.Latin1.GetString(characters) : Encoding.Unicode.GetString(characters);
        ushort[]? glyphs = null;
        if ((options & TextCall.GlyphIndex) != 0)
        {
            glyphs = new ushort[text.Length];
            for (int i = 0; i < glyphs.Length; i++)
            {
                glyphs[i] = text[i];
            }

            text = "";
        }

        _player.DrawText(new TextCall { Text = text, Glyphs = glyphs, Reference = reference, Rectangle = box, Options = options, IsAdvanced = advanced });
        return true;
    }
}
