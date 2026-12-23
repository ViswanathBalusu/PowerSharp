// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Paths;
using PowerSharp.Imaging.Metafiles.Emf;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Imaging.Metafiles.EmfPlus;

/// <summary>Plays EMF+ records (FR-IMG-451 to FR-IMG-462, spec 14 section 6.8).</summary>
internal sealed class EmfPlusPlayer
{
    /// <summary>The number of entries of the object table ([MS-EMFPLUS] section 3.1.1).</summary>
    internal const int MaxObjects = 64;

    private const uint Compressed = 0x4000;

    private readonly MetafileCanvas _canvas;
    private readonly GdiPlayer _gdi;
    private readonly EmfPlusReader _reader;
    private readonly EmfPlusPaints _paints;
    private readonly EmfPlusStrokes _strokes;
    private readonly MetafileText? _text;
    private readonly object?[] _objects = new object?[MaxObjects];
    private readonly Stack<(uint Index, State State)> _saved = [];
    private State _state = new();
    private ClipRegion? _clipSource;
    private ClipRegion? _baseSource;
    private ClipRegion _effectiveClip = ClipRegion.Unbounded;

    internal EmfPlusPlayer(GdiPlayer gdi, EmfPlusReader reader)
    {
        _gdi = gdi;
        _canvas = gdi.Canvas;
        _reader = reader;
        _paints = new EmfPlusPaints(_canvas);
        _strokes = new EmfPlusStrokes(_canvas, _paints);
        _text = _canvas.Session.Fonts is { } fonts ? new MetafileText(new LogFontResolver(fonts)) : null;
    }

    /// <summary>Gets a value that tells whether EMF records draw now: they do from a GetDC record to the next EMF+ record.</summary>
    internal bool DrawsGdi { get; private set; }

    private Matrix3x2 ToDevice
    {
        get
        {
            var page = Matrix3x2.CreateScale(UnitScale(_state.PageUnit, _reader.DpiX) * _state.PageScale, UnitScale(_state.PageUnit, _reader.DpiY) * _state.PageScale);
            return MappingTransform.Multiply(MappingTransform.Multiply(_state.World, page), _state.Container);
        }
    }

    /// <summary>Plays the records of the comment at an offset.</summary>
    internal void Play(int offset)
    {
        foreach (EmfPlusRecord record in _reader.GetRecords(offset))
        {
            _canvas.Session.CancellationToken.ThrowIfCancellationRequested();
            DrawsGdi = record.Type == 0x4004;
            if (record.Type == EmfPlusReader.ObjectRecord)
            {
                // A table holds 64 objects; a number above it is damage.
                if ((record.Flags & 0xFF) < MaxObjects)
                {
                    _objects[record.Flags & 0xFF] = record.Object;
                }
                else
                {
                    _canvas.Session.Malformed(record.Offset);
                }

                continue;
            }

            var cursor = new MetafileCursor(record.Data);
            if (!PlayRecord(record.Type, record.Flags, ref cursor) || cursor.Failed)
            {
                _canvas.Session.Malformed(record.Offset);
            }
        }
    }

    // The factor from a unit to device pixels (spec 14 section 6.8.1).
    private float UnitScale(uint unit, float dpi)
    {
        return unit switch
        {
            1 => _reader.IsVideo ? 1f : dpi / 100f,
            3 => dpi / 72f,
            4 => dpi,
            5 => dpi / 300f,
            6 => dpi / 25.4f,
            _ => 1f,
        };
    }

    private bool PlayRecord(ushort type, ushort flags, ref MetafileCursor cursor)
    {
        switch (type)
        {
            case 0x4009:
                uint color = cursor.U32();
                if (!cursor.Failed)
                {
                    BeginDrawing();
                    _canvas.Fill(ClipRegion.BuildPath([_gdi.Frame]), FillRule.NonZero, new PowerSharp.Graphics.Paints.SolidPaint(EmfPlusPaints.ToColor(color)));
                }

                return true;
            case 0x400A or 0x400C or 0x400E or 0x4010 or 0x4013 or 0x4014 or 0x4016:
                return PlayFill(type, flags, ref cursor);
            case 0x400B or 0x400D or 0x400F or 0x4011 or 0x4012 or 0x4015 or (>= 0x4017 and <= 0x4019):
                return PlayStroke(type, flags, ref cursor);
            case 0x401A or 0x401B:
                return PlayImage(type == 0x401B, flags, ref cursor);
            case EmfPlusReader.DrawString:
                return PlayDrawString(flags, ref cursor);
            case 0x4036:
                return PlayDriverString(flags, ref cursor);
            case (>= 0x4025 and <= 0x4030) or 0x401D or 0x4021 or 0x4023:
                return PlayState(type, flags, ref cursor);
            case >= 0x4031 and <= 0x4035:
                return PlayClip(type, flags, ref cursor);
            case 0x4037:
                _canvas.Session.Approximated("EMF+ StrokeFillPath");
                return true;
            case 0x4038:
                return EmfPlusEffects.Ignore(_canvas.Session, ref cursor);
            default:
                // Headers, comments, and settings that only change how pixels are computed.
                return true;
        }
    }

    private T? Get<T>(uint index)
        where T : class
    {
        return index < MaxObjects ? _objects[index] as T : null;
    }

    // Bit 0x8000 tells whether the number is a color or the index of a brush.
    private EmfPlusBrush? GetBrush(uint flags, uint value)
    {
        return (flags & 0x8000) != 0 ? new EmfPlusBrush(EmfPlusBrushKind.Solid) { Color = value } : Get<EmfPlusBrush>(value);
    }

    private void BeginDrawing()
    {
        if (!ReferenceEquals(_clipSource, _state.Clip) || !ReferenceEquals(_baseSource, _state.BaseClip))
        {
            _clipSource = _state.Clip;
            _baseSource = _state.BaseClip;
            _effectiveClip = CombineOrKeep(_state.BaseClip, _state.Clip, RegionOperation.And);
        }

        _canvas.SetClip(_effectiveClip);
    }

    private bool PlayFill(ushort type, ushort flags, ref MetafileCursor cursor)
    {
        const ushort FillRegion = 0x4013;
        const ushort FillPath = 0x4014;
        if (GetBrush(flags, cursor.U32()) is not { } brush)
        {
            return false;
        }

        FillRule rule = FillRule.EvenOdd;
        Path? path;
        switch (type)
        {
            case 0x400A:
                path = ReadRectangles(ref cursor, flags);
                rule = FillRule.NonZero;
                break;
            case 0x400C:
                var builder = new PathBuilder();
                EmfDrawing.AddLines(builder, EmfPlusObjects.ReadPoints(ref cursor, cursor.U32(), flags), true);
                path = builder.ToPath();
                break;
            case 0x400E:
                path = Ellipse(EmfPlusObjects.ReadRectangle(ref cursor, (flags & Compressed) != 0));
                break;
            case 0x4010:
                path = ReadArc(ref cursor, flags, true);
                break;
            case FillPath:
                path = Get<Path>(flags & 0xFFu);
                break;
            case FillRegion:
                return Get<EmfPlusRegion>(flags & 0xFFu) is { } region && Fill(region, brush);
            default:
                float tension = cursor.F32();
                path = Spline(EmfPlusObjects.ReadPoints(ref cursor, cursor.U32(), flags), tension, true, 0, int.MaxValue);
                rule = (flags & 0x2000) != 0 ? FillRule.NonZero : FillRule.EvenOdd;
                break;
        }

        if (cursor.Failed || path is null)
        {
            return false;
        }

        BeginDrawing();
        Matrix3x2 toDevice = ToDevice;
        _paints.Fill(PathTransform.Transform(path, toDevice), rule, brush, toDevice, _state.RenderingOrigin);
        return true;
    }

    private bool Fill(EmfPlusRegion region, EmfPlusBrush brush)
    {
        BeginDrawing();
        Matrix3x2 toDevice = ToDevice;
        ClipRegion shape = ToClip(region, toDevice);
        if (shape.TryGetPath(out FillRule rule) is { } path)
        {
            _paints.Fill(path, rule, brush, toDevice, _state.RenderingOrigin);
            return true;
        }

        int depth = _canvas.Builder.ScopeDepth;
        shape.Open(_canvas.Builder);
        _paints.Fill(ClipRegion.BuildPath([ClipRegion.Universe]), FillRule.NonZero, brush, toDevice, _state.RenderingOrigin);
        _canvas.Builder.CloseScopesTo(depth);
        return true;
    }

    private bool PlayStroke(ushort type, ushort flags, ref MetafileCursor cursor)
    {
        uint penId = type == 0x4015 ? cursor.U32() : flags & 0xFFu;
        Path? path;
        switch (type)
        {
            case 0x400B:
                path = ReadRectangles(ref cursor, flags);
                break;
            case 0x400D:
                var lines = new PathBuilder();
                EmfDrawing.AddLines(lines, EmfPlusObjects.ReadPoints(ref cursor, cursor.U32(), flags), (flags & 0x2000) != 0);
                path = lines.ToPath();
                break;
            case 0x400F:
                path = Ellipse(EmfPlusObjects.ReadRectangle(ref cursor, (flags & Compressed) != 0));
                break;
            case 0x4011 or 0x4012:
                path = ReadArc(ref cursor, flags, type == 0x4011);
                break;
            case 0x4015:
                path = Get<Path>(flags & 0xFFu);
                break;
            case 0x4017:
                float tension = cursor.F32();
                path = Spline(EmfPlusObjects.ReadPoints(ref cursor, cursor.U32(), flags), tension, true, 0, int.MaxValue);
                break;
            case 0x4018:
                tension = cursor.F32();
                uint first = cursor.U32();
                uint segments = cursor.U32();
                Vector2[] points = EmfPlusObjects.ReadPoints(ref cursor, cursor.U32(), flags);
                path = first < (uint)points.Length ? Spline(points, tension, false, (int)first, (int)Math.Min(segments, int.MaxValue)) : null;
                break;
            default:
                points = EmfPlusObjects.ReadPoints(ref cursor, cursor.U32(), flags);
                var curve = new PathBuilder();
                for (int i = 0; i + 3 < points.Length; i += 3)
                {
                    _ = i == 0 ? curve.MoveTo(points[0]) : curve;
                    _ = curve.CubicTo(points[i + 1], points[i + 2], points[i + 3]);
                }

                path = curve.ToPath();
                break;
        }

        if (cursor.Failed || path is null || Get<EmfPlusPen>(penId) is not { } pen)
        {
            return false;
        }

        BeginDrawing();
        _strokes.Stroke(path, pen, ToDevice, pen.Unit == 0 ? 0f : UnitScale(pen.Unit, _reader.DpiX), _state.RenderingOrigin);
        return true;
    }

    private bool PlayImage(bool parallelogram, ushort flags, ref MetafileCursor cursor)
    {
        cursor.Skip(8);
        RectangleF source = EmfPlusObjects.ReadRectangle(ref cursor, false);
        Matrix3x2 place;
        if (parallelogram)
        {
            if ((flags & 0x2000) != 0)
            {
                _canvas.Session.Approximated("image effect");
            }

            uint count = cursor.U32();
            Vector2[] p = EmfPlusObjects.ReadPoints(ref cursor, count, flags);
            if (p.Length != 3)
            {
                return false;
            }

            place = new Matrix3x2(p[1].X - p[0].X, p[1].Y - p[0].Y, p[2].X - p[0].X, p[2].Y - p[0].Y, p[0].X, p[0].Y);
        }
        else
        {
            RectangleF r = EmfPlusObjects.ReadRectangle(ref cursor, (flags & Compressed) != 0);
            place = new Matrix3x2(r.Width, 0, 0, r.Height, r.X, r.Y);
        }

        if (cursor.Failed || Get<EmfPlusImage>(flags & 0xFFu) is not { } image)
        {
            return false;
        }

        place *= ToDevice;
        BeginDrawing();
        if (image.IsMetafile)
        {
            // The part of a metafile that is drawn is taken to be all of it.
            return MappingTransform.IsFinite(place) && MetafileInterpreter.PlayNested(_canvas, image.Data, place);
        }

        if (_paints.GetImage(image) is not { } resource)
        {
            return _canvas.Session.Blobs is null;
        }

        if (source.Width < 0)
        {
            source = source with { X = source.X + source.Width, Width = -source.Width };
            place = new Matrix3x2(-1, 0, 0, 1, 1, 0) * place;
        }

        if (source.Height < 0)
        {
            source = source with { Y = source.Y + source.Height, Height = -source.Height };
            place = new Matrix3x2(1, 0, 0, -1, 0, 1) * place;
        }

        var normalized = new RectangleF(source.X / resource.Width, source.Y / resource.Height, source.Width / resource.Width, source.Height / resource.Height);
        _canvas.DrawImage(resource, normalized, place, _state.Interpolation);
        return true;
    }

    // Text in a layout rectangle (FR-IMG-458). In the vertical direction the lines are turned by a quarter and follow one another to the right,
    // or to the left in text from right to left.
    private bool PlayDrawString(ushort flags, ref MetafileCursor cursor)
    {
        uint brushValue = cursor.U32();
        uint formatId = cursor.U32();
        uint count = cursor.U32();
        RectangleF box = EmfPlusObjects.ReadRectangle(ref cursor, false);
        if (cursor.Failed || count > (uint)cursor.Remaining / 2)
        {
            return false;
        }

        string value = System.Text.Encoding.Unicode.GetString(cursor.Take(Math.Min(count, EmfPlusStringLayout.MaxLength) * 2L));
        if (Get<EmfPlusFont>(flags & 0xFFu) is not { } font || GetBrush(flags, brushValue) is not { } brush
            || !MappingTransform.IsFinite(new Matrix3x2(box.X, box.Y, box.Width, box.Height, 0, 0)))
        {
            return false;
        }

        if (_text is null)
        {
            _canvas.Session.Approximated("text without fonts");
            return true;
        }

        EmfPlusStringFormat format = Get<EmfPlusStringFormat>(formatId) ?? new EmfPlusStringFormat();
        var request = new LogFont { Face = font.Family, Weight = (font.Style & 1) != 0 ? 700 : 400, Italic = (font.Style & 2) != 0 };
        float em = font.Unit == 0 ? font.Size : font.Size * UnitScale(font.Unit, _reader.DpiY) / (UnitScale(_state.PageUnit, _reader.DpiY) * _state.PageScale);
        if (value.Length == 0 || !(em > 0) || !float.IsFinite(em) || _text.Fonts.Resolve(font.Family, request.Weight >= 600, request.Italic) is not { } face)
        {
            return true;
        }

        bool vertical = (format.Flags & EmfPlusStringFormat.Vertical) != 0;
        bool reversed = (format.Flags & EmfPlusStringFormat.RightToLeft) != 0;
        float length = Math.Max(vertical ? box.Height : box.Width, 0f);
        float across = Math.Max(vertical ? box.Width : box.Height, 0f);
        (List<EmfPlusLine> lines, bool trimmed) = EmfPlusStringLayout.Create(_text, face, request, format, value, em, length, across);
        if (trimmed)
        {
            _canvas.Session.Approximated("string trimming with an ellipsis");
        }

        BeginDrawing();
        Matrix3x2 toDevice = ToDevice;
        DisplayListBuilder builder = _canvas.Builder;
        int depth = builder.ScopeDepth;
        if ((format.Flags & EmfPlusStringFormat.NoClip) == 0 && box.Width > 0 && box.Height > 0)
        {
            builder.PushClip(builder.AddPath(PathTransform.Transform(ClipRegion.BuildPath([box]), toDevice)), FillRule.NonZero);
        }

        (float height, float ascent) = EmfPlusStringLayout.LineMetrics(face.Face, em);
        var decoration = new LogFont { Underline = (font.Style & 4) != 0, StrikeOut = (font.Style & 8) != 0 };
        for (int i = 0; i < lines.Count; i++)
        {
            EmfPlusLine line = lines[i];
            Matrix3x2 lineToWorld;
            if (vertical)
            {
                // The baseline is as far from the left side of its column as the descent and the extra eighth of an em.
                int column = reversed ? lines.Count - 1 - i : i;
                float x = box.X + (line.Baseline - (i * height) - ascent) + (column * height) + (em / 8f) + (height - ascent);
                lineToWorld = new Matrix3x2(0, 1, -1, 0, x, box.Y);
            }
            else
            {
                lineToWorld = Matrix3x2.CreateTranslation(box.X, box.Y + line.Baseline);
            }

            Matrix3x2 place = lineToWorld * toDevice;
            if (!Matrix3x2.Invert(place, out _) || !MappingTransform.IsFinite(place)
                || !Matrix3x2.Invert(lineToWorld, out Matrix3x2 worldToLine) || _paints.CreatePaint(brush, worldToLine, default) is not { } paint)
            {
                continue;
            }

            using BuilderScope scope = builder.Transform(place);
            foreach (EmfPlusSegment segment in line.Segments)
            {
                MetafileText.DrawPieces(_canvas, segment.Pieces, em, 1f, new Vector2(line.Left + segment.Start, 0f), paint);
            }

            FontMetrics metrics = face.Face.Metrics;
            float unit = em / face.Face.UnitsPerEm;
            List<RectangleF> marks = MetafileText.DecorationLines(decoration, metrics, unit, line.Left, 0f, line.Width);
            foreach ((float start, float width) in line.Underlines)
            {
                marks.AddRange(MetafileText.DecorationLines(new LogFont { Underline = true }, metrics, unit, line.Left + start, 0f, width));
            }

            if (marks.Count > 0)
            {
                _canvas.Fill(ClipRegion.BuildPath([.. marks]), FillRule.NonZero, paint);
            }
        }

        builder.CloseScopesTo(depth);
        return true;
    }

    private bool PlayDriverString(ushort flags, ref MetafileCursor cursor)
    {
        const uint Characters = 1;
        const uint Vertical = 2;
        const uint RealizedAdvance = 4;
        uint brushValue = cursor.U32();
        uint options = cursor.U32();
        bool hasMatrix = cursor.U32() != 0;
        uint count = cursor.U32();
        if (cursor.Failed || count > (uint)cursor.Remaining / 2)
        {
            return false;
        }

        ushort[] glyphs = new ushort[count];
        for (int i = 0; i < glyphs.Length; i++)
        {
            glyphs[i] = cursor.U16();
        }

        bool realized = (options & RealizedAdvance) != 0;
        Vector2[] positions = EmfPlusObjects.ReadPoints(ref cursor, realized ? Math.Min(count, 1) : count, 0);
        Matrix3x2 matrix = hasMatrix ? cursor.Matrix() : Matrix3x2.Identity;
        if (cursor.Failed || Get<EmfPlusFont>(flags & 0xFFu) is not { } font || GetBrush(flags, brushValue) is not { } brush)
        {
            return false;
        }

        if (count == 0)
        {
            return true;
        }

        bool byCharacter = (options & Characters) != 0;
        if (_text?.Fonts.Resolve(font.Family, (font.Style & 1) != 0, (font.Style & 2) != 0) is not { } face || (!byCharacter && !face.IsRequested))
        {
            _canvas.Session.Approximated(_text is null ? "text without fonts" : "glyph indexes of a font that is not available");
            return true;
        }

        if ((options & Vertical) != 0)
        {
            _canvas.Session.Approximated("vertical EMF+ text");
        }

        if (byCharacter)
        {
            for (int i = 0; i < glyphs.Length; i++)
            {
                glyphs[i] = face.Face.TryGetGlyph(glyphs[i], out ushort glyph) || (face.Face.IsSymbolFont && face.Face.TryGetGlyph(0xF000 + glyphs[i], out glyph)) ? glyph : (ushort)0;
            }
        }

        // Only the size of the font is in its unit; positions are in world units.
        Matrix3x2 toDevice = ToDevice;
        float em = font.Unit == 0 ? font.Size : font.Size * UnitScale(font.Unit, _reader.DpiY) / Math.Max(GdiPen.MeanScale(toDevice), 1e-6f);
        if (!(em > 0) || !float.IsFinite(em))
        {
            return false;
        }

        float[]? dx = null;
        float[]? dy = null;
        if (!realized)
        {
            dx = new float[glyphs.Length];
            dy = new float[glyphs.Length];
            for (int i = 0; i + 1 < positions.Length; i++)
            {
                dx[i] = positions[i + 1].X - positions[i].X;
                dy[i] = positions[i].Y - positions[i + 1].Y;
            }

            dx[^1] = face.Face.GetGlyphMetrics(glyphs[^1]).Advance * em / face.Face.UnitsPerEm;
        }

        TextPiece piece = MetafileText.CreateGlyphPiece(face, glyphs, em, 1f, dx, dy, 0f);
        Matrix3x2 place = matrix * Matrix3x2.CreateTranslation(positions[0]) * toDevice;
        if (!Matrix3x2.Invert(place, out _) || !MappingTransform.IsFinite(place) || _paints.CreatePaint(brush, matrix.IsIdentity ? Matrix3x2.CreateTranslation(-positions[0]) : Matrix3x2.Identity, default) is not { } paint)
        {
            return true;
        }

        BeginDrawing();
        using (_canvas.Builder.Transform(place))
        {
            MetafileText.DrawPieces(_canvas, [piece], em, 1f, Vector2.Zero, paint);
        }

        return true;
    }

    private bool PlayState(ushort type, ushort flags, ref MetafileCursor cursor)
    {
        const uint PostMultiply = 0x2000;
        switch (type)
        {
            case 0x401D:
                int x = cursor.I32();
                _state.RenderingOrigin = new Vector2(x, cursor.I32());
                return true;
            case 0x4021:
                _state.Interpolation = (flags & 0xFF) switch { 5 => ImageInterpolation.Nearest, 4 or 7 => ImageInterpolation.Bicubic, _ => ImageInterpolation.Bilinear };
                return true;
            case 0x4023:
                if ((flags & 0xFF) == 1)
                {
                    _canvas.Session.Approximated("compositing mode");
                }

                return true;
            case 0x4025:
                return Save(cursor.U32());
            case 0x4026 or 0x4029:
                return Restore(cursor.U32());
            case 0x4027 or 0x4028:
                return BeginContainer(type == 0x4027, (uint)flags >> 8, ref cursor);
            case 0x402A:
                Matrix3x2 world = cursor.Matrix();
                _state.World = cursor.Failed ? _state.World : world;
                return true;
            case 0x402B:
                _state.World = Matrix3x2.Identity;
                return true;
            case 0x4030:
                float scale = cursor.F32();
                if (cursor.Failed || (flags & 0xFF) > 6 || !(scale > 0))
                {
                    return false;
                }

                _state.PageUnit = flags & 0xFFu;
                _state.PageScale = scale;
                return true;
            default:
                Matrix3x2 change = type switch
                {
                    0x402C => cursor.Matrix(),
                    0x402D => Matrix3x2.CreateTranslation(cursor.PointF()),
                    0x402E => Matrix3x2.CreateScale(cursor.PointF()),
                    _ => Rotation(cursor.F32()),
                };
                if (!cursor.Failed)
                {
                    _state.World = (flags & PostMultiply) != 0 ? MappingTransform.Multiply(_state.World, change) : Before(change, _state.World);
                }

                return true;
        }
    }

    private static Matrix3x2 Before(in Matrix3x2 change, in Matrix3x2 world)
    {
        Matrix3x2 product = change * world;
        return MappingTransform.IsFinite(product) ? product : world;
    }

    private static Matrix3x2 Rotation(float degrees)
    {
        (double sin, double cos) = DeterministicMath.SinCos(Math.IEEERemainder(degrees, 360) * Math.PI / 180);
        return new Matrix3x2((float)cos, (float)sin, (float)-sin, (float)cos, 0, 0);
    }

    private bool Save(uint index)
    {
        if (_saved.Count >= _canvas.Session.Limits.MaxStateDepth)
        {
            return false;
        }

        _saved.Push((index, _state.Clone()));
        return true;
    }

    private bool Restore(uint index)
    {
        bool known = false;
        foreach ((uint saved, _) in _saved)
        {
            known |= saved == index;
        }

        if (!known)
        {
            return false;
        }

        uint popped;
        do
        {
            (popped, _state) = _saved.Pop();
        }
        while (popped != index);

        return true;
    }

    // A container is a graphics state of its own inside the current one: its page is the source rectangle placed on the destination rectangle.
    private bool BeginContainer(bool hasRectangles, uint unit, ref MetafileCursor cursor)
    {
        RectangleF destination = hasRectangles ? EmfPlusObjects.ReadRectangle(ref cursor, false) : default;
        RectangleF source = hasRectangles ? EmfPlusObjects.ReadRectangle(ref cursor, false) : default;
        uint index = cursor.U32();
        if (cursor.Failed || (hasRectangles && (source.Width == 0 || source.Height == 0)) || !Save(index))
        {
            return false;
        }

        Matrix3x2 container = ToDevice;
        if (hasRectangles)
        {
            float x = UnitScale(unit, _reader.DpiX);
            float y = UnitScale(unit, _reader.DpiY);
            float width = destination.Width / (source.Width * x);
            float height = destination.Height / (source.Height * y);
            container = Before(new Matrix3x2(width, 0, 0, height, destination.X - (source.X * x * width), destination.Y - (source.Y * y * height)), container);
        }

        _state = new State { Container = container, BaseClip = CombineOrKeep(_state.BaseClip, _state.Clip, RegionOperation.And) };
        return true;
    }

    private bool PlayClip(ushort type, ushort flags, ref MetafileCursor cursor)
    {
        Matrix3x2 toDevice = ToDevice;
        ClipRegion region;
        switch (type)
        {
            case 0x4031:
                _state.Clip = ClipRegion.Unbounded;
                return true;
            case 0x4035:
                Vector2 offset = cursor.PointF();
                _state.Clip = cursor.Failed ? _state.Clip : _state.Clip.Offset(Vector2.TransformNormal(offset, toDevice));
                return true;
            case 0x4032:
                RectangleF rectangle = EmfPlusObjects.ReadRectangle(ref cursor, false);
                region = ToClip(new EmfPlusRegion(EmfPlusRegionKind.Path, ClipRegion.BuildPath([rectangle])), toDevice);
                break;
            case 0x4033:
                if (Get<Path>(flags & 0xFFu) is not { } path)
                {
                    return false;
                }

                region = ToClip(new EmfPlusRegion(EmfPlusRegionKind.Path, path), toDevice);
                break;
            default:
                if (Get<EmfPlusRegion>(flags & 0xFFu) is not { } tree)
                {
                    return false;
                }

                region = ToClip(tree, toDevice);
                break;
        }

        if (cursor.Failed)
        {
            return false;
        }

        switch ((flags >> 8) & 0xF)
        {
            case 0:
                _state.Clip = region;
                return true;
            case 1:
                _state.Clip = CombineOrKeep(_state.Clip, region, RegionOperation.And);
                return true;
            case 2:
                _state.Clip = CombineOrKeep(_state.Clip, region, RegionOperation.Or);
                return true;
            case 3:
                _state.Clip = CombineOrKeep(_state.Clip, region, RegionOperation.Xor);
                return true;
            case 4:
                _state.Clip = CombineOrKeep(_state.Clip, region, RegionOperation.Exclude);
                return true;
            case 5:
                _state.Clip = CombineOrKeep(region, _state.Clip, RegionOperation.Exclude);
                return true;
            default:
                return false;
        }
    }

    private ClipRegion ToClip(EmfPlusRegion region, in Matrix3x2 toDevice)
    {
        switch (region.Kind)
        {
            case EmfPlusRegionKind.Empty:
                return ClipRegion.Empty;
            case EmfPlusRegionKind.Infinite:
                return ClipRegion.Unbounded;
            case EmfPlusRegionKind.Path:
                return ClipRegion.FromPath(PathTransform.Transform(region.Path!, toDevice), FillRule.EvenOdd);
            default:
                ClipRegion left = ToClip(region.Left!, toDevice);
                ClipRegion right = ToClip(region.Right!, toDevice);
                return region.Kind switch
                {
                    EmfPlusRegionKind.And => CombineOrKeep(left, right, RegionOperation.And),
                    EmfPlusRegionKind.Or => CombineOrKeep(left, right, RegionOperation.Or),
                    EmfPlusRegionKind.Xor => CombineOrKeep(left, right, RegionOperation.Xor),
                    EmfPlusRegionKind.Exclude => CombineOrKeep(left, right, RegionOperation.Exclude),
                    _ => CombineOrKeep(right, left, RegionOperation.Exclude),
                };
        }
    }

    private ClipRegion CombineOrKeep(ClipRegion left, ClipRegion right, RegionOperation operation)
    {
        if (ClipRegion.Combine(left, right, operation) is { } result)
        {
            return result;
        }

        _canvas.Session.Approximated("complex region");
        return left;
    }

    private static Path? ReadRectangles(ref MetafileCursor cursor, ushort flags)
    {
        bool compressed = (flags & Compressed) != 0;
        uint count = cursor.U32();
        if (cursor.Failed || count > (uint)cursor.Remaining / (compressed ? 8u : 16u))
        {
            return null;
        }

        var rectangles = new RectangleF[count];
        for (int i = 0; i < rectangles.Length; i++)
        {
            rectangles[i] = EmfPlusObjects.ReadRectangle(ref cursor, compressed);
        }

        return ClipRegion.BuildPath(rectangles);
    }

    private static Path Ellipse(RectangleF r)
    {
        return GdiArcs.Ellipse(new GdiBox(r.X, r.Y, r.X + r.Width, r.Y + r.Height));
    }

    // Angles are in degrees from the x axis towards the y axis, and those of the radials, not the parameters of the ellipse.
    private static Path? ReadArc(ref MetafileCursor cursor, ushort flags, bool pie)
    {
        double start = cursor.F32();
        double sweep = Math.Clamp(cursor.F32(), -360f, 360f);
        RectangleF r = EmfPlusObjects.ReadRectangle(ref cursor, (flags & Compressed) != 0);
        if (cursor.Failed || !(r.Width > 0 && r.Height > 0))
        {
            return null;
        }

        var radii = new Vector2(r.Width / 2f, r.Height / 2f);
        var center = new Vector2(r.X + radii.X, r.Y + radii.Y);
        double from = Parameter(start, radii);
        double turn = Math.Abs(sweep) >= 360 ? Math.CopySign(Math.Tau, sweep) : Parameter(start + sweep, radii) - from;
        if (Math.Abs(sweep) < 360 && sweep != 0 && Math.Sign(turn) != Math.Sign(sweep))
        {
            turn += Math.CopySign(Math.Tau, sweep);
        }

        var builder = new PathBuilder();
        _ = pie && Math.Abs(sweep) < 360 ? builder.MoveTo(center) : builder.MoveTo(GdiArcs.PointAt(center, radii, (float)from));
        _ = builder.ArcTo(center, radii, 0f, (float)from, (float)turn);
        return (pie ? builder.Close() : builder).ToPath();
    }

    private static double Parameter(double degrees, Vector2 radii)
    {
        double whole = Math.Floor(degrees / 360) * Math.Tau;
        (double sin, double cos) = DeterministicMath.SinCos((degrees - (Math.Floor(degrees / 360) * 360)) * Math.PI / 180);
        double angle = DeterministicMath.Atan2(sin * radii.X, cos * radii.Y);
        return whole + (angle < 0 ? angle + Math.Tau : angle);
    }

    // Cardinal splines (spec 14 section 6.8.3).
    private static Path Spline(Vector2[] points, float tension, bool closed, int first, int segments)
    {
        var builder = new PathBuilder();
        if (points.Length < 2)
        {
            return builder.ToPath();
        }

        float third = tension / 3f;
        int count = closed ? points.Length : points.Length - 1;
        int last = (int)Math.Min(count, (long)first + segments);
        for (int i = first; i < last; i++)
        {
            Vector2 from = At(i);
            Vector2 to = At(i + 1);
            _ = i == first ? builder.MoveTo(from) : builder;
            _ = builder.CubicTo(from + (third * (to - At(i - 1))), to - (third * (At(i + 2) - from)), to);
        }

        return (closed ? builder.Close() : builder).ToPath();

        Vector2 At(int index)
        {
            return closed ? points[(index + points.Length) % points.Length] : points[Math.Clamp(index, 0, points.Length - 1)];
        }
    }

    /// <summary>The graphics state ([MS-EMFPLUS] section 3.1.1.2).</summary>
    private sealed class State
    {
        internal Matrix3x2 World { get; set; } = Matrix3x2.Identity;

        internal uint PageUnit { get; set; } = 1;

        internal float PageScale { get; set; } = 1f;

        internal Matrix3x2 Container { get; init; } = Matrix3x2.Identity;

        internal ClipRegion Clip { get; set; } = ClipRegion.Unbounded;

        internal ClipRegion BaseClip { get; init; } = ClipRegion.Unbounded;

        internal Vector2 RenderingOrigin { get; set; }

        internal ImageInterpolation Interpolation { get; set; } = ImageInterpolation.Bilinear;

        internal State Clone()
        {
            return (State)MemberwiseClone();
        }
    }
}
