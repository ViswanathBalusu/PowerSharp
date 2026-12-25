// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using System.Text;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Imaging.Metafiles.EmfPlus;

/// <summary>The brush types of [MS-EMFPLUS] section 2.1.1.3.</summary>
internal enum EmfPlusBrushKind
{
    Solid = 0,
    Hatch = 1,
    Texture = 2,
    PathGradient = 3,
    LinearGradient = 4,
}

/// <summary>A brush. Colors are 0xAARRGGBB.</summary>
internal sealed record EmfPlusBrush(EmfPlusBrushKind Kind)
{
    /// <summary>Gets the solid color, the color of the hatch lines, the start color or the center color.</summary>
    internal uint Color { get; init; }

    /// <summary>Gets the color between hatch lines, the end color or the mean surround color.</summary>
    internal uint Second { get; init; }

    internal uint Hatch { get; init; }

    /// <summary>Gets the wrap mode: tile, flip x, flip y, flip both or clamp.</summary>
    internal uint Wrap { get; init; }

    internal Matrix3x2 Transform { get; init; } = Matrix3x2.Identity;

    internal EmfPlusImage? Image { get; init; }

    internal RectangleF Rectangle { get; init; }

    /// <summary>Gets the positions of blend factors or preset colors.</summary>
    internal float[] Positions { get; init; } = [];

    internal float[] Factors { get; init; } = [];

    internal uint[] Colors { get; init; } = [];

    /// <summary>Gets a value that tells whether the factors change downwards and not to the right.</summary>
    internal bool IsVertical { get; init; }

    internal bool IsGammaCorrected { get; init; }

    internal bool HasSeveralSurroundColors { get; init; }

    /// <summary>Gets the colors of the points of the boundary of a path gradient.</summary>
    internal uint[] SurroundColors { get; init; } = [];

    internal Path? Boundary { get; init; }

    internal Vector2 Center { get; init; }

    internal Vector2 Focus { get; init; }
}

/// <summary>A pen. Lengths of dashes and compound lines are in widths of the pen.</summary>
internal sealed record EmfPlusPen(EmfPlusBrush Brush)
{
    internal float Width { get; init; }

    internal uint Unit { get; init; }

    internal Matrix3x2 Transform { get; init; } = Matrix3x2.Identity;

    internal int StartCap { get; init; }

    internal int EndCap { get; init; }

    internal int Join { get; init; }

    internal float MiterLimit { get; init; } = 10f;

    internal float[] Dashes { get; init; } = [];

    internal float DashOffset { get; init; }

    internal int DashCap { get; init; }

    internal bool IsInset { get; init; }

    internal float[] Compound { get; init; } = [];

    internal EmfPlusCap? CustomStart { get; init; }

    internal EmfPlusCap? CustomEnd { get; init; }
}

/// <summary>A custom line cap in widths of the pen: its end is at the origin and y points outwards.</summary>
internal sealed record EmfPlusCap(Path? Fill, Path? Line, float Inset, float LineWidth);

/// <summary>An operation of a region tree.</summary>
internal enum EmfPlusRegionKind
{
    Empty,
    Infinite,
    Path,
    And,
    Or,
    Xor,
    Exclude,
    Complement,
}

/// <summary>A node of a region in world units.</summary>
internal sealed record EmfPlusRegion(EmfPlusRegionKind Kind, Path? Path = null, EmfPlusRegion? Left = null, EmfPlusRegion? Right = null);

/// <summary>An image: a compressed file, a metafile, or raw pixels.</summary>
internal sealed record EmfPlusImage(byte[] Data)
{
    internal bool IsMetafile { get; init; }

    /// <summary>Gets a value that tells whether <see cref="Data"/> is an image file.</summary>
    internal bool IsCompressed { get; init; }

    internal int Width { get; init; }

    internal int Height { get; init; }

    internal int Stride { get; init; }

    internal uint Format { get; init; }
}

/// <summary>A font.</summary>
internal sealed record EmfPlusFont(string Family, float Size, uint Unit, uint Style);

/// <summary>An object that nothing in the player reads.</summary>
internal sealed record EmfPlusOther;

/// <summary>Reads the objects of [MS-EMFPLUS] section 2.2.1 (FR-IMG-453 to FR-IMG-456, FR-IMG-461).</summary>
internal static class EmfPlusObjects
{
    private const int MaxRegionDepth = 32;
    private const int MaxRegionNodes = 4096;

    /// <summary>Reads an object, or returns <see langword="null"/> when it is damaged.</summary>
    internal static object? Read(int type, ReadOnlySpan<byte> data)
    {
        var cursor = new MetafileCursor(data);
        object? value = type switch
        {
            1 => ReadBrush(ref cursor),
            2 => ReadPen(ref cursor),
            3 => ReadPath(ref cursor),
            4 => ReadRegion(ref cursor),
            5 => ReadImage(ref cursor),
            6 => ReadFont(ref cursor),
            7 => EmfPlusStringFormat.Read(ref cursor),
            8 => new EmfPlusOther(),
            9 => ReadCap(ref cursor),
            _ => null,
        };
        return cursor.Failed ? null : value;
    }

    /// <summary>Reads points: floats, 16-bit integers when bit 0x4000 is set, or differences of 7 or 15 bits when bit 0x800 is set.</summary>
    internal static Vector2[] ReadPoints(ref MetafileCursor cursor, uint count, uint flags)
    {
        bool relative = (flags & 0x800) != 0;
        bool compressed = (flags & 0x4000) != 0;
        if (cursor.Failed || (ulong)count * (relative ? 2u : compressed ? 4u : 8u) > (ulong)cursor.Remaining)
        {
            cursor.Fail();
            return [];
        }

        var points = new Vector2[count];
        Vector2 at = default;
        for (int i = 0; i < points.Length; i++)
        {
            if (relative)
            {
                float x = ReadDifference(ref cursor);
                at += new Vector2(x, ReadDifference(ref cursor));
                points[i] = at;
            }
            else
            {
                points[i] = compressed ? cursor.PointS() : cursor.PointF();
            }
        }

        return points;
    }

    /// <summary>Reads x, y, width and height as floats or as 16-bit integers.</summary>
    internal static RectangleF ReadRectangle(ref MetafileCursor cursor, bool compressed)
    {
        Vector2 at = compressed ? cursor.PointS() : cursor.PointF();
        Vector2 size = compressed ? cursor.PointS() : cursor.PointF();
        return new RectangleF(at.X, at.Y, size.X, size.Y);
    }

    private static int ReadDifference(ref MetafileCursor cursor)
    {
        // The high bit of the first byte tells apart 7 and 15 bits, which are signed.
        int first = cursor.U8();
        if ((first & 0x80) == 0)
        {
            return (first << 25) >> 25;
        }

        int value = ((first & 0x7F) << 8) | cursor.U8();
        return (value << 17) >> 17;
    }

    private static EmfPlusBrush? ReadBrush(ref MetafileCursor cursor)
    {
        cursor.Skip(4);
        uint kind = cursor.U32();
        switch (kind)
        {
            case 0:
                return new EmfPlusBrush(EmfPlusBrushKind.Solid) { Color = cursor.U32() };
            case 1:
                uint hatch = cursor.U32();
                uint color = cursor.U32();
                return new EmfPlusBrush(EmfPlusBrushKind.Hatch) { Hatch = hatch, Color = color, Second = cursor.U32() };
            case 2:
                uint flags = cursor.U32();
                uint wrap = cursor.U32();
                Matrix3x2 transform = (flags & 2) != 0 ? cursor.Matrix() : Matrix3x2.Identity;
                return new EmfPlusBrush(EmfPlusBrushKind.Texture) { Wrap = wrap, Transform = transform, Image = cursor.Remaining > 0 ? ReadImage(ref cursor) : null };
            case 3:
                return ReadPathGradient(ref cursor);
            case 4:
                return ReadLinearGradient(ref cursor);
            default:
                return null;
        }
    }

    private static EmfPlusBrush? ReadLinearGradient(ref MetafileCursor cursor)
    {
        const uint Vertical = 0x10;
        uint flags = cursor.U32();
        uint wrap = cursor.U32();
        RectangleF rectangle = ReadRectangle(ref cursor, false);
        uint start = cursor.U32();
        uint end = cursor.U32();
        cursor.Skip(8);
        Matrix3x2 transform = (flags & 2) != 0 ? cursor.Matrix() : Matrix3x2.Identity;
        bool isVertical = (flags & (Vertical | 0x8 | 0x4)) == Vertical;
        if ((flags & Vertical) != 0 && !isVertical)
        {
            // Two directions at once cannot be shown; the factors to the right come second.
            _ = ReadBlend(ref cursor, false);
        }

        (float[] positions, float[] factors, uint[] colors)? blend = (flags & 4) != 0 ? ReadBlend(ref cursor, true)
            : (flags & (Vertical | 0x8)) != 0 ? ReadBlend(ref cursor, false) : ([], [], []);
        return blend is not { } values ? null : new EmfPlusBrush(EmfPlusBrushKind.LinearGradient)
        {
            Wrap = wrap,
            Rectangle = rectangle,
            Color = start,
            Second = end,
            Transform = transform,
            Positions = values.positions,
            Factors = values.factors,
            Colors = values.colors,
            IsVertical = isVertical,
            IsGammaCorrected = (flags & 0x80) != 0,
        };
    }

    private static EmfPlusBrush? ReadPathGradient(ref MetafileCursor cursor)
    {
        uint flags = cursor.U32();
        uint wrap = cursor.U32();
        uint center = cursor.U32();
        Vector2 at = cursor.PointF();
        uint count = cursor.U32();
        if (count == 0 || count > (uint)cursor.Remaining / 4)
        {
            return null;
        }

        Vector4 sum = Vector4.Zero;
        uint first = 0;
        bool several = false;
        uint[] surrounds = new uint[count];
        for (uint i = 0; i < count; i++)
        {
            uint color = cursor.U32();
            first = i == 0 ? color : first;
            several |= color != first;
            surrounds[i] = color;
            sum += new Vector4(color & 0xFF, (color >> 8) & 0xFF, (color >> 16) & 0xFF, color >> 24);
        }

        sum = (sum / count) + new Vector4(0.5f);
        uint surround = several ? (uint)sum.X | ((uint)sum.Y << 8) | ((uint)sum.Z << 16) | ((uint)sum.W << 24) : first;
        uint size = cursor.U32();
        Path? boundary;
        if ((flags & 1) != 0)
        {
            var part = new MetafileCursor(cursor.Take(size));
            boundary = ReadPath(ref part);
            if (part.Failed)
            {
                return null;
            }
        }
        else
        {
            // [MS-EMFPLUS] section 2.2.2.6 calls this a closed cardinal spline; GDI+ paints the inside of the polygon.
            var builder = new PathBuilder();
            Emf.EmfDrawing.AddLines(builder, ReadPoints(ref cursor, size, 0), true);
            boundary = builder.ToPath();
        }

        Matrix3x2 transform = (flags & 2) != 0 ? cursor.Matrix() : Matrix3x2.Identity;
        (float[] positions, float[] factors, uint[] colors)? blend = (flags & (4 | 8)) != 0 ? ReadBlend(ref cursor, (flags & 4) != 0) : ([], [], []);
        Vector2 focus = default;
        if ((flags & 0x40) != 0)
        {
            cursor.Skip(4);
            focus = cursor.PointF();
        }

        return boundary is not { IsEmpty: false } || blend is not { } values ? null : new EmfPlusBrush(EmfPlusBrushKind.PathGradient)
        {
            Wrap = wrap,
            Color = center,
            Second = surround,
            HasSeveralSurroundColors = several,
            SurroundColors = surrounds,
            Center = at,
            Focus = focus,
            Boundary = boundary,
            Transform = transform,
            Positions = values.positions,
            Factors = values.factors,
            Colors = values.colors,
            IsGammaCorrected = (flags & 0x80) != 0,
        };
    }

    // Positions, and then a factor or a color for each of them.
    private static (float[] Positions, float[] Factors, uint[] Colors)? ReadBlend(ref MetafileCursor cursor, bool colors)
    {
        uint count = cursor.U32();
        if (cursor.Failed || count == 0 || count > (uint)cursor.Remaining / 8)
        {
            return null;
        }

        float[] positions = ReadFloats(ref cursor, count);
        if (!colors)
        {
            return (positions, ReadFloats(ref cursor, count), []);
        }

        uint[] values = new uint[count];
        for (int i = 0; i < values.Length; i++)
        {
            values[i] = cursor.U32();
        }

        return (positions, [], values);
    }

    private static float[] ReadFloats(ref MetafileCursor cursor, uint count)
    {
        if (cursor.Failed || count > (uint)cursor.Remaining / 4)
        {
            cursor.Fail();
            return [];
        }

        float[] values = new float[count];
        for (int i = 0; i < values.Length; i++)
        {
            values[i] = cursor.F32();
        }

        return values;
    }

    private static EmfPlusPen? ReadPen(ref MetafileCursor cursor)
    {
        cursor.Skip(8);
        uint flags = cursor.U32();
        uint unit = cursor.U32();
        float width = cursor.F32();
        Matrix3x2 transform = (flags & 1) != 0 ? cursor.Matrix() : Matrix3x2.Identity;
        int startCap = (flags & 2) != 0 ? cursor.I32() : 0;
        int endCap = (flags & 4) != 0 ? cursor.I32() : 0;
        int join = (flags & 8) != 0 ? cursor.I32() : 0;
        float miterLimit = (flags & 0x10) != 0 ? cursor.F32() : 10f;

        // The lengths of the named styles were measured with GDI+; the document names the styles only.
        float[] dashes = (flags & 0x20) == 0 ? [] : cursor.I32() switch
        {
            1 => [3f, 1f],
            2 => [1f, 1f],
            3 => [3f, 1f, 1f, 1f],
            4 => [3f, 1f, 1f, 1f, 1f, 1f],
            _ => [],
        };
        int dashCap = (flags & 0x40) != 0 ? cursor.I32() : 0;
        float dashOffset = (flags & 0x80) != 0 ? cursor.F32() : 0f;
        dashes = (flags & 0x100) != 0 ? ReadFloats(ref cursor, cursor.U32()) : dashes;
        bool inset = (flags & 0x200) != 0 && cursor.I32() == 1;
        float[] compound = (flags & 0x400) != 0 ? ReadFloats(ref cursor, cursor.U32()) : [];
        EmfPlusCap? start = null;
        EmfPlusCap? end = null;
        if ((flags & 0x800) != 0 && (start = ReadSizedCap(ref cursor)) is null)
        {
            return null;
        }

        if ((flags & 0x1000) != 0 && (end = ReadSizedCap(ref cursor)) is null)
        {
            return null;
        }

        return ReadBrush(ref cursor) is not { } brush ? null : new EmfPlusPen(brush)
        {
            Width = Math.Abs(width),
            Unit = unit,
            Transform = transform,
            StartCap = startCap,
            EndCap = endCap,
            Join = join,
            MiterLimit = miterLimit,
            Dashes = dashes,
            DashCap = dashCap,
            DashOffset = dashOffset,
            IsInset = inset,
            Compound = compound,
            CustomStart = start,
            CustomEnd = end,
        };
    }

    private static EmfPlusCap? ReadSizedCap(ref MetafileCursor cursor)
    {
        var part = new MetafileCursor(cursor.Take(cursor.U32()));
        EmfPlusCap? cap = ReadCap(ref part);
        return part.Failed ? null : cap;
    }

    private static EmfPlusCap? ReadCap(ref MetafileCursor cursor)
    {
        cursor.Skip(4);
        uint type = cursor.U32();
        if (type == 1)
        {
            float width = cursor.F32();
            float height = cursor.F32();
            float middle = cursor.F32();
            bool filled = cursor.U32() != 0;
            cursor.Skip(16);
            float scale = cursor.F32();
            if (cursor.Failed)
            {
                return null;
            }

            PathBuilder arrow = new PathBuilder().MoveTo(new Vector2(-width / 2f, -height)).LineTo(Vector2.Zero).LineTo(new Vector2(width / 2f, -height));
            if (!filled)
            {
                return new EmfPlusCap(null, arrow.ToPath(), 0f, scale);
            }

            // The line ends where the arrow is as wide as the line.
            arrow = middle != 0 ? arrow.LineTo(new Vector2(0, middle - height)).Close() : arrow.Close();
            return new EmfPlusCap(arrow.ToPath(), null, width > 0 ? Math.Min(height, height / width) : 0f, scale);
        }

        if (type != 0)
        {
            return null;
        }

        uint flags = cursor.U32();
        cursor.Skip(4);
        float inset = cursor.F32();
        cursor.Skip(16);
        float lineWidth = cursor.F32();
        cursor.Skip(16);
        Path? fill = null;
        Path? line = null;
        if ((flags & 1) != 0)
        {
            var part = new MetafileCursor(cursor.Take(cursor.U32()));
            fill = ReadPath(ref part);
        }

        if ((flags & 2) != 0)
        {
            var part = new MetafileCursor(cursor.Take(cursor.U32()));
            line = ReadPath(ref part);
        }

        return cursor.Failed ? null : new EmfPlusCap(fill, line, inset, lineWidth);
    }

    private static Path? ReadPath(ref MetafileCursor cursor)
    {
        const int Start = 0;
        const int Line = 1;
        const int Bezier = 3;
        const int Close = 0x80;
        cursor.Skip(4);
        uint count = cursor.U32();
        uint flags = cursor.U32();
        Vector2[] points = ReadPoints(ref cursor, count, flags);
        byte[] types = ReadTypes(ref cursor, points.Length, (flags & 0x800) != 0);
        if (cursor.Failed)
        {
            return null;
        }

        var builder = new PathBuilder();
        for (int i = 0; i < points.Length; i++)
        {
            int type = types[i] & 0xF;
            if (i == 0 || type == Start)
            {
                _ = builder.MoveTo(points[i]);
            }
            else if (type == Line)
            {
                _ = builder.LineTo(points[i]);
            }
            else if (type == Bezier && i + 2 < points.Length)
            {
                _ = builder.CubicTo(points[i], points[i + 1], points[i + 2]);
                i += 2;
            }
            else
            {
                cursor.Fail();
                return null;
            }

            if ((types[i] & Close) != 0)
            {
                _ = builder.Close();
            }
        }

        return builder.ToPath();
    }

    private static byte[] ReadTypes(ref MetafileCursor cursor, int count, bool runs)
    {
        if (!runs)
        {
            return cursor.Take(count).ToArray();
        }

        // Pairs of a run length in the low six bits and the type of the points of the run.
        byte[] types = new byte[count];
        int at = 0;
        while (at < count && !cursor.Failed)
        {
            int length = cursor.U8() & 0x3F;
            byte type = cursor.U8();
            if (length == 0 || length > count - at)
            {
                cursor.Fail();
                break;
            }

            types.AsSpan(at, length).Fill(type);
            at += length;
        }

        return types;
    }

    private static EmfPlusRegion? ReadRegion(ref MetafileCursor cursor)
    {
        cursor.Skip(8);
        int nodes = 0;
        return ReadRegionNode(ref cursor, 0, ref nodes);
    }

    private static EmfPlusRegion? ReadRegionNode(ref MetafileCursor cursor, int depth, ref int nodes)
    {
        uint type = cursor.U32();
        if (cursor.Failed || depth > MaxRegionDepth || ++nodes > MaxRegionNodes)
        {
            return null;
        }

        switch (type)
        {
            case >= 1 and <= 5:
                EmfPlusRegion? left = ReadRegionNode(ref cursor, depth + 1, ref nodes);
                EmfPlusRegion? right = left is null ? null : ReadRegionNode(ref cursor, depth + 1, ref nodes);
                EmfPlusRegionKind kind = type switch
                {
                    1 => EmfPlusRegionKind.And,
                    2 => EmfPlusRegionKind.Or,
                    3 => EmfPlusRegionKind.Xor,
                    4 => EmfPlusRegionKind.Exclude,
                    _ => EmfPlusRegionKind.Complement,
                };
                return right is null ? null : new EmfPlusRegion(kind, null, left, right);
            case 0x10000000:
                return new EmfPlusRegion(EmfPlusRegionKind.Path, ClipRegion.BuildPath([ReadRectangle(ref cursor, false)]));
            case 0x10000001:
                var part = new MetafileCursor(cursor.Take(cursor.U32()));
                return ReadPath(ref part) is { } path ? new EmfPlusRegion(EmfPlusRegionKind.Path, path) : null;
            case 0x10000002:
                return new EmfPlusRegion(EmfPlusRegionKind.Empty);
            case 0x10000003:
                return new EmfPlusRegion(EmfPlusRegionKind.Infinite);
            default:
                return null;
        }
    }

    private static EmfPlusImage? ReadImage(ref MetafileCursor cursor)
    {
        cursor.Skip(4);
        uint kind = cursor.U32();
        if (kind == 2)
        {
            cursor.Skip(4);
            uint size = cursor.U32();
            return new EmfPlusImage(cursor.Take(Math.Min(size, (uint)cursor.Remaining)).ToArray()) { IsMetafile = true };
        }

        if (kind != 1)
        {
            return null;
        }

        int width = cursor.I32();
        int height = cursor.I32();
        int stride = cursor.I32();
        uint format = cursor.U32();
        bool compressed = cursor.U32() == 1;
        byte[] data = cursor.Take(cursor.Remaining).ToArray();
        return data.Length == 0 ? null : new EmfPlusImage(data) { Width = width, Height = height, Stride = stride, Format = format, IsCompressed = compressed };
    }

    private static EmfPlusFont? ReadFont(ref MetafileCursor cursor)
    {
        cursor.Skip(4);
        float size = cursor.F32();
        uint unit = cursor.U32();
        uint style = cursor.U32();
        cursor.Skip(4);
        ReadOnlySpan<byte> name = cursor.Take(cursor.U32() * 2L);
        return cursor.Failed ? null : new EmfPlusFont(Encoding.Unicode.GetString(name).TrimEnd('\0'), size, unit, style);
    }
}
