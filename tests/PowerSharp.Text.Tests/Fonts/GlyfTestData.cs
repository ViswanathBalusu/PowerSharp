// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Text.Tests.Fonts.OpenType;

namespace PowerSharp.Text.Tests.Fonts;

/// <summary>One point of a test glyph.</summary>
/// <param name="X">The x coordinate in font units.</param>
/// <param name="Y">The y coordinate in font units.</param>
/// <param name="On">Whether the point is on the curve.</param>
internal readonly record struct GlyfPoint(int X, int Y, bool On = true);

/// <summary>One component record of a test composite glyph; the flags that the data implies are set by the builder.</summary>
/// <param name="Glyph">The glyph ID of the component.</param>
/// <param name="Arg1">The x offset, or the point number of the glyph so far when <paramref name="PointMatching"/>.</param>
/// <param name="Arg2">The y offset, or the point number of the component when <paramref name="PointMatching"/>.</param>
/// <param name="PointMatching">Whether the arguments are point numbers instead of offsets.</param>
/// <param name="Words">Whether the arguments are 16-bit; the builder also uses words when a value does not fit in a byte.</param>
/// <param name="Transform">The raw F2DOT14 values of the transform: 1 value (scale), 2 values (x and y scale) or 4 values (xscale, scale01, scale10, yscale); empty for none.</param>
/// <param name="ExtraFlags">Flags that are or-ed in, such as <c>USE_MY_METRICS</c> (0x0200).</param>
internal readonly record struct GlyfComponent(int Glyph, int Arg1 = 0, int Arg2 = 0, bool PointMatching = false, bool Words = false, short[]? Transform = null, int ExtraFlags = 0);

/// <summary>Builds <c>glyf</c> and <c>loca</c> data byte by byte, so that tests can break every field.</summary>
internal static class GlyfTestData
{
    public const int UseMyMetrics = 0x0200;
    public const int ScaledOffset = 0x0800;
    public const int UnscaledOffset = 0x1000;
    public const int HaveInstructions = 0x0100;

    /// <summary>The F2DOT14 value of 1.0.</summary>
    public const short One = 0x4000;

    /// <summary>Makes a path of on-curve points.</summary>
    public static GlyfPoint[] On(params (int X, int Y)[] points)
    {
        return [.. points.Select(static p => new GlyfPoint(p.X, p.Y))];
    }

    /// <summary>The square 0..100 with the first point at the origin, counter-clockwise from there: (0,0), (0,100), (100,100), (100,0).</summary>
    public static GlyfPoint[] Square()
    {
        return On((0, 0), (0, 100), (100, 100), (100, 0));
    }

    /// <summary>The bounding box of the points as the header of a glyph states it.</summary>
    private static (int XMin, int YMin, int XMax, int YMax) Bounds(IEnumerable<GlyfPoint> points)
    {
        GlyfPoint[] all = [.. points];
        return all.Length == 0 ? (0, 0, 0, 0) : (all.Min(static p => p.X), all.Min(static p => p.Y), all.Max(static p => p.X), all.Max(static p => p.Y));
    }

    /// <summary>
    /// A simple glyph. With <paramref name="compact"/> the coordinates use the short and the same-as-before forms and equal flags are
    /// repeated; without it every coordinate is a 16-bit delta and every flag stands alone.
    /// </summary>
    public static byte[] Simple(IReadOnlyList<GlyfPoint[]> contours, bool compact = true, int instructionLength = 0)
    {
        GlyfPoint[] points = [.. contours.SelectMany(static c => c)];
        (int xMin, int yMin, int xMax, int yMax) = Bounds(points);
        FontTableWriter writer = new FontTableWriter().S16(contours.Count).S16(xMin).S16(yMin).S16(xMax).S16(yMax);
        int end = -1;
        foreach (GlyfPoint[] contour in contours)
        {
            end += contour.Length;
            writer.U16(end);
        }

        writer.U16(instructionLength).Zeros(instructionLength);

        var flags = new List<byte>();
        var xs = new FontTableWriter();
        var ys = new FontTableWriter();
        int previousX = 0;
        int previousY = 0;
        foreach (GlyfPoint point in points)
        {
            int flag = point.On ? 0x01 : 0;
            int dx = point.X - previousX;
            int dy = point.Y - previousY;
            previousX = point.X;
            previousY = point.Y;
            if (compact && dx == 0)
            {
                flag |= 0x10;
            }
            else if (compact && Math.Abs(dx) <= 255)
            {
                flag |= 0x02 | (dx > 0 ? 0x10 : 0);
                xs.U8(Math.Abs(dx));
            }
            else
            {
                xs.S16(dx);
            }

            if (compact && dy == 0)
            {
                flag |= 0x20;
            }
            else if (compact && Math.Abs(dy) <= 255)
            {
                flag |= 0x04 | (dy > 0 ? 0x20 : 0);
                ys.U8(Math.Abs(dy));
            }
            else
            {
                ys.S16(dy);
            }

            flags.Add((byte)flag);
        }

        if (compact)
        {
            for (int i = 0; i < flags.Count;)
            {
                int run = 1;
                while (i + run < flags.Count && flags[i + run] == flags[i] && run < 256)
                {
                    run++;
                }

                if (run > 1)
                {
                    writer.U8(flags[i] | 0x08).U8(run - 1);
                }
                else
                {
                    writer.U8(flags[i]);
                }

                i += run;
            }
        }
        else
        {
            foreach (byte flag in flags)
            {
                writer.U8(flag);
            }
        }

        return writer.Bytes(xs.ToArray()).Bytes(ys.ToArray()).ToArray();
    }

    /// <summary>A simple glyph of one contour.</summary>
    public static byte[] Simple(params GlyfPoint[] contour)
    {
        return Simple([contour]);
    }

    /// <summary>A composite glyph; <paramref name="trailing"/> follows the last component (instructions).</summary>
    public static byte[] Composite(IReadOnlyList<GlyfComponent> components, bool withInstructions = false, short[]? header = null)
    {
        FontTableWriter writer = new FontTableWriter().S16(-1);
        foreach (short value in header ?? [0, 0, 100, 100])
        {
            writer.S16(value);
        }

        for (int i = 0; i < components.Count; i++)
        {
            GlyfComponent component = components[i];
            bool words = component.Words || component.Arg1 is < sbyte.MinValue or > sbyte.MaxValue || component.Arg2 is < sbyte.MinValue or > sbyte.MaxValue
                || (component.PointMatching && (component.Arg1 > byte.MaxValue || component.Arg2 > byte.MaxValue));
            int flags = component.ExtraFlags;
            flags |= words ? 0x0001 : 0;
            flags |= component.PointMatching ? 0 : 0x0002;
            flags |= i < components.Count - 1 ? 0x0020 : 0;
            short[] transform = component.Transform ?? [];
            flags |= transform.Length switch
            {
                1 => 0x0008,
                2 => 0x0040,
                4 => 0x0080,
                _ => 0,
            };
            if (i == components.Count - 1 && withInstructions)
            {
                flags |= HaveInstructions;
            }

            writer.U16(flags).U16(component.Glyph);
            if (words)
            {
                writer.S16(component.Arg1).S16(component.Arg2);
            }
            else
            {
                writer.U8(component.Arg1).U8(component.Arg2);
            }

            foreach (short value in transform)
            {
                writer.S16(value);
            }
        }

        if (withInstructions)
        {
            writer.U16(3).Bytes(0xB0, 0x00, 0x2C);
        }

        return writer.ToArray();
    }

    /// <summary>A composite glyph from its components.</summary>
    public static byte[] Composite(params GlyfComponent[] components)
    {
        return Composite(components, false);
    }

    /// <summary>Puts glyphs behind each other, aligned to 4 bytes as fonts do, and writes <c>loca</c> in the short or long format.</summary>
    /// <param name="glyphs">The data of each glyph; an empty array is an empty glyph.</param>
    /// <param name="longFormat">Whether <c>loca</c> has 32-bit entries.</param>
    /// <returns>The <c>glyf</c> table and the <c>loca</c> table.</returns>
    public static (byte[] Glyf, byte[] Loca) Tables(IReadOnlyList<byte[]> glyphs, bool longFormat = true)
    {
        var glyf = new List<byte>();
        var offsets = new List<int> { 0 };
        foreach (byte[] glyph in glyphs)
        {
            glyf.AddRange(glyph);
            while (glyf.Count % 4 != 0)
            {
                glyf.Add(0);
            }

            offsets.Add(glyf.Count);
        }

        return ([.. glyf], Loca(offsets, longFormat));
    }

    /// <summary>A <c>loca</c> table with the given offsets.</summary>
    public static byte[] Loca(IReadOnlyList<int> offsets, bool longFormat)
    {
        var writer = new FontTableWriter();
        foreach (int offset in offsets)
        {
            if (longFormat)
            {
                writer.U32((uint)offset);
            }
            else
            {
                writer.U16(offset / 2);
            }
        }

        return writer.ToArray();
    }

    /// <summary>The F2DOT14 raw value of a number that is a multiple of 1/16384.</summary>
    public static short Raw(double value)
    {
        return (short)Math.Round(value * 16384.0);
    }
}
