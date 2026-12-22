// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Paths;

namespace PowerSharp.Imaging.Metafiles;

/// <summary>The line styles of [MS-EMF] section 2.1.25.</summary>
internal enum PenLineStyle
{
    Solid = 0,
    Dash = 1,
    Dot = 2,
    DashDot = 3,
    DashDotDot = 4,
    Null = 5,
    InsideFrame = 6,
    User = 7,
    Alternate = 8,
}

/// <summary>A logical pen (FR-IMG-396, spec 14 section 6.7.3).</summary>
internal sealed class GdiPen
{
    /// <summary>The most entries of a user style ([MS-EMF] section 2.2.20 gives the count; the array is in the record).</summary>
    internal const int MaxStyleEntries = 16;

    // The shortest dash that is stored: a round cap on it is a dot.
    private const float ShortestDash = 1f / 256f;

    internal PenLineStyle Style { get; init; }

    /// <summary>Gets a value that tells whether the pen is one of the extended kind, whose wide lines may be dashed.</summary>
    internal bool IsExtended { get; init; }

    internal bool IsGeometric { get; init; }

    /// <summary>Gets the width in logical units.</summary>
    internal float Width { get; init; }

    internal uint Color { get; init; }

    internal StrokeCap Cap { get; init; } = StrokeCap.Round;

    internal StrokeJoin Join { get; init; } = StrokeJoin.Round;

    /// <summary>Gets the lengths of a user style in logical units, or in style units of one device pixel for a cosmetic pen.</summary>
    internal float[] UserStyle { get; init; } = [];

    /// <summary>Gets the brush of a geometric pen that is not solid.</summary>
    internal GdiBrush? Brush { get; init; }

    internal bool IsNull => Style == PenLineStyle.Null || Brush is { Kind: GdiBrushKind.Null };

    /// <summary>Creates a pen from the style bits of a record.</summary>
    internal static GdiPen Create(uint style, float width, uint color, bool extended, GdiBrush? brush = null, float[]? userStyle = null)
    {
        return new GdiPen
        {
            Style = (style & 0xF) <= 8 ? (PenLineStyle)(style & 0xF) : PenLineStyle.Solid,
            IsExtended = extended,
            IsGeometric = !extended || (style & 0xF0000) == 0x10000,
            Width = Math.Abs(width),
            Color = color,
            Cap = (style & 0xF00) switch { 0x100 => StrokeCap.Square, 0x200 => StrokeCap.Flat, _ => StrokeCap.Round },
            Join = (style & 0xF000) switch { 0x1000 => StrokeJoin.Bevel, 0x2000 => StrokeJoin.Miter, _ => StrokeJoin.Round },
            UserStyle = userStyle ?? [],
            Brush = brush,
        };
    }

    /// <summary>Gets the stroke of the pen.</summary>
    /// <param name="scale">How many device pixels one logical unit is, on average.</param>
    /// <param name="unit">The length of a logical unit in the space of the stroke of a geometric pen.</param>
    /// <param name="miterLimit">The miter limit of the device context.</param>
    /// <param name="pixel">The size of a pixel of the output in device units, which measures the dashes of thin lines.</param>
    /// <param name="likeGdi">Tells whether the file is drawn as GDI does (<see cref="GdiPlayer.DrawsLikeGdi"/>).</param>
    /// <param name="isGeometric">Tells whether the pen has a shape of its own; it is one device pixel wide otherwise.</param>
    internal StrokeStyle CreateStroke(float scale, float unit, float miterLimit, float pixel, bool likeGdi, out bool isGeometric)
    {
        isGeometric = IsGeometric && Width * scale > 1f;
        float limit = Math.Max(1f, miterLimit);
        if (!isGeometric)
        {
            if (Style == PenLineStyle.User)
            {
                return new StrokeStyle(0f, StrokeCap.Flat, StrokeJoin.Miter, limit, UserDashes(IsGeometric ? scale : pixel, 0f));
            }

            ReadOnlySpan<float> pixels = Style switch
            {
                PenLineStyle.Dash => likeGdi ? [18, 6] : [3, 1],
                PenLineStyle.Dot => likeGdi ? [3, 3] : [1, 1],
                PenLineStyle.DashDot => likeGdi ? [9, 6, 3, 6] : [3, 1, 1, 1],
                PenLineStyle.DashDotDot => likeGdi ? [9, 3, 3, 3, 3, 3] : [3, 1, 1, 1, 1, 1],
                PenLineStyle.Alternate => [1, 1],
                _ => [],
            };
            float[] pattern = new float[pixels.Length];
            for (int i = 0; i < pattern.Length; i++)
            {
                pattern[i] = pixels[i] * pixel;
            }

            return new StrokeStyle(0f, StrokeCap.Flat, StrokeJoin.Miter, limit, pattern);
        }

        float width = Width * unit;

        // Only extended pens are dashed when they are wider than a pixel.
        ReadOnlySpan<float> units = !IsExtended ? [] : Style switch
        {
            PenLineStyle.Dash => [3, 1],
            PenLineStyle.Dot => [1, 1],
            PenLineStyle.DashDot => [3, 1, 1, 1],
            PenLineStyle.DashDotDot => [3, 1, 1, 1, 1, 1],
            _ => [],
        };

        // The caps of a dash are inside its length, so the line between them is shorter and the gap longer.
        float caps = Cap == StrokeCap.Flat ? 0f : width;
        float[] dashes = new float[units.Length];
        for (int i = 0; i < dashes.Length; i++)
        {
            dashes[i] = (units[i] * width) + ((i & 1) == 0 ? -caps : caps);
            dashes[i] = Math.Max(dashes[i], width * ShortestDash);
        }

        if (Style == PenLineStyle.User)
        {
            dashes = UserDashes(unit, caps);
        }

        return new StrokeStyle(width, Cap, IsExtended || likeGdi ? Join : StrokeJoin.Miter, limit, dashes);
    }

    /// <summary>Gets the mean scale of a matrix: the square root of the area that a unit square covers.</summary>
    internal static float MeanScale(in Matrix3x2 matrix)
    {
        float scale = MathF.Sqrt(MathF.Abs((matrix.M11 * matrix.M22) - (matrix.M12 * matrix.M21)));
        return float.IsFinite(scale) ? scale : 0f;
    }

    // A pattern with an odd number of entries is used twice, so that dashes and gaps change places.
    private float[] UserDashes(float scale, float caps)
    {
        float total = 0f;
        foreach (float entry in UserStyle)
        {
            total += entry;
        }

        if (UserStyle.Length == 0 || !(total * scale > 0f))
        {
            return [];
        }

        float[] result = new float[UserStyle.Length % 2 == 0 ? UserStyle.Length : UserStyle.Length * 2];
        float shortest = total * scale * ShortestDash;
        for (int i = 0; i < result.Length; i++)
        {
            float length = (UserStyle[i % UserStyle.Length] * scale) + ((i & 1) == 0 ? -caps : caps);
            result[i] = Math.Max(length, shortest);
        }

        return result;
    }
}
