// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.SvgConversion;

/// <summary>Paints and strokes of the image as fills and lines of chapter 10 (spec 14 section 6.10).</summary>
internal static class PaintMapper
{
    /// <summary>Gives the fill of a paint, or <see langword="null"/> when DrawingML cannot express it.</summary>
    /// <param name="paint">The paint, in user units.</param>
    /// <param name="space">From user units to EMU on the slide.</param>
    /// <param name="frame">The frame of the shape that the paint fills.</param>
    /// <param name="opacity">The opacity of the layers around the shape.</param>
    internal static Fill? Fill(Graphics.Paints.Paint paint, Matrix3x2 space, Rect2D frame, float opacity)
    {
        return paint switch
        {
            SolidPaint solid => new SolidFill(Color(solid.Color, opacity)),
            LinearGradientPaint { Extend: ExtendMode.Pad } linear => Linear(linear, space, frame, opacity),
            RadialGradientPaint { Extend: ExtendMode.Pad, FocalRadius: 0 } radial when radial.FocalCenter == radial.Center => Radial(radial, space, frame, opacity),
            _ => null,
        };
    }

    /// <summary>Gives the line of a stroke.</summary>
    /// <param name="stroke">The stroke, in user units.</param>
    /// <param name="fill">The fill of the line.</param>
    /// <param name="emuPerUnit">The EMU of a user unit.</param>
    internal static LineProperties Line(StrokeStyle stroke, Fill fill, double emuPerUnit)
    {
        double width = stroke.Width > 0 ? stroke.Width * emuPerUnit : Length.EmuPerInch / 96.0;
        var line = new LineProperties
        {
            Width = new Length(Math.Clamp((long)Math.Round(width), 0, LineProperties.MaxWidth.Emu)),
            Fill = fill,
            Cap = stroke.Cap switch
            {
                StrokeCap.Round => LineCap.Round,
                StrokeCap.Square => LineCap.Square,
                _ => LineCap.Flat,
            },
            Join = stroke.Join switch
            {
                StrokeJoin.Round => new RoundJoin(),
                StrokeJoin.Bevel => new BevelJoin(),
                _ => new MiterJoin(new Ratio((int)Math.Clamp(Math.Round(stroke.MiterLimit * Ratio.UnitsPerWhole), 0, int.MaxValue))),
            },
        };
        if (!stroke.IsDashed || !(stroke.Width > 0))
        {
            return line;
        }

        // DrawingML gives the dashes in line widths; an odd number of lengths repeats once, as SVG says.
        ReadOnlySpan<float> dashes = stroke.DashArray;
        int count = dashes.Length % 2 == 0 ? dashes.Length : dashes.Length * 2;
        var stops = new DashStop[count / 2];
        for (int i = 0; i < stops.Length; i++)
        {
            stops[i] = new DashStop(Percent(dashes[2 * i % dashes.Length] / stroke.Width), Percent(dashes[((2 * i) + 1) % dashes.Length] / stroke.Width));
        }

        return line with { Dash = new CustomDash(stops) };
    }

    private static Ratio Percent(double fraction)
    {
        return new Ratio((int)Math.Clamp(Math.Round(fraction * Ratio.UnitsPerWhole), 0, int.MaxValue));
    }

    private static ColorSpec Color(ColorF color, float opacity)
    {
        static byte Channel(float value)
        {
            return (byte)Math.Clamp(MathF.Round(value * 255), 0, 255);
        }

        var spec = ColorSpec.FromSrgb(Channel(color.R), Channel(color.G), Channel(color.B));
        float alpha = Math.Clamp(color.A * opacity, 0, 1);
        return alpha < 1 ? spec.WithAlpha(Percent(alpha)) : spec;
    }

    // The gradient of DrawingML runs from the first to the last corner of the frame in its direction, so the offsets of the image, which lie on
    // its own gradient vector, are moved to that run.
    private static GradientFill? Linear(LinearGradientPaint paint, Matrix3x2 space, Rect2D frame, float opacity)
    {
        if (!Matrix3x2.Invert(paint.Transform * space, out Matrix3x2 inverse))
        {
            return null;
        }

        var start = new Vector2(paint.Start.X, paint.Start.Y);
        Vector2 vector = new Vector2(paint.End.X, paint.End.Y) - start;
        double length = vector.LengthSquared();
        if (!(length > 0))
        {
            return null;
        }

        double At(double x, double y)
        {
            var user = Vector2.Transform(new Vector2((float)x, (float)y), inverse);
            return Vector2.Dot(user - start, vector) / length;
        }

        double width = Math.Max(frame.Width.Emu, 1);
        double height = Math.Max(frame.Height.Emu, 1);
        double first = At(frame.X.Emu, frame.Y.Emu);
        double alongX = At(frame.X.Emu + width, frame.Y.Emu) - first;
        double alongY = At(frame.X.Emu, frame.Y.Emu + height) - first;
        double from = first + Math.Min(alongX, 0) + Math.Min(alongY, 0);
        double to = first + Math.Max(alongX, 0) + Math.Max(alongY, 0);
        if (!(to - from > 1e-9))
        {
            return null;
        }

        double degrees = DeterministicMath.Atan2(alongY / height, alongX / width) * 180 / Math.PI;
        var angle = Angle.FromDegrees((degrees + 360) % 360);
        return new GradientFill(Stops(paint.Stops, from, to, opacity), new LinearShading(angle, false), null, TileFlip.None, true);
    }

    // A circle gradient of DrawingML runs from its focus to the circle around the frame; it has the circles of the image when the gradient is a
    // circle on the slide and lies at the middle of the frame.
    private static GradientFill? Radial(RadialGradientPaint paint, Matrix3x2 space, Rect2D frame, float opacity)
    {
        Matrix3x2 all = paint.Transform * space;
        var x = new Vector2(all.M11, all.M12);
        var y = new Vector2(all.M21, all.M22);
        double sx = x.Length();
        double sy = y.Length();
        if (!(paint.Radius > 0 && sx > 0 && sy > 0) || Math.Abs(sx - sy) > 0.01 * sx || Math.Abs(Vector2.Dot(x, y)) > 0.01 * sx * sy)
        {
            return null;
        }

        var center = Vector2.Transform(new Vector2(paint.Center.X, paint.Center.Y), all);
        double offX = Math.Abs(center.X - (frame.X.Emu + (frame.Width.Emu / 2.0)));
        double offY = Math.Abs(center.Y - (frame.Y.Emu + (frame.Height.Emu / 2.0)));
        if (offX > 0.01 * frame.Width.Emu || offY > 0.01 * frame.Height.Emu)
        {
            return null;
        }

        double outer = Math.Sqrt(((double)frame.Width.Emu * frame.Width.Emu) + ((double)frame.Height.Emu * frame.Height.Emu)) / 2;
        var half = new Ratio(Ratio.UnitsPerWhole / 2);
        return new GradientFill(
            Stops(paint.Stops, 0, outer / (paint.Radius * sx), opacity),
            new PathShading(PathShadeKind.Circle, new RelativeRect(half, half, half, half)),
            null,
            TileFlip.None,
            true);
    }

    // The stops between two offsets of the image, as positions of 0 to 1; the ends take the colors that the padded gradient has there. DrawingML
    // gradients do not mix colors in sRGB as SVG does, so colors of the image are also sampled between its stops.
    private static List<Formatting.GradientStop> Stops(Graphics.Paints.GradientStops stops, double from, double to, float opacity)
    {
        const int Parts = 4;
        ReadOnlySpan<Graphics.Paints.GradientStop> all = stops.AsSpan();
        var result = new List<Formatting.GradientStop>((all.Length * Parts) + 2) { new(Ratio.Zero, Color(Sample(all, from), opacity)) };

        void Add(double offset, ColorF color)
        {
            if (offset > from && offset < to)
            {
                result.Add(new Formatting.GradientStop(Percent((offset - from) / (to - from)), Color(color, opacity)));
            }
        }

        for (int i = 0; i < all.Length; i++)
        {
            // Between equal colors and across an edge there is nothing to sample.
            if (i > 0 && all[i].Offset > all[i - 1].Offset && !all[i].Color.Equals(all[i - 1].Color))
            {
                for (int part = 1; part < Parts; part++)
                {
                    float offset = all[i - 1].Offset + ((all[i].Offset - all[i - 1].Offset) * part / Parts);
                    Add(offset, Sample(all, offset));
                }
            }

            Add(all[i].Offset, all[i].Color);
        }

        result.Add(new Formatting.GradientStop(new Ratio(Ratio.UnitsPerWhole), Color(Sample(all, to), opacity)));
        return result;
    }
    private static ColorF Sample(ReadOnlySpan<Graphics.Paints.GradientStop> stops, double offset)
    {
        if (offset <= stops[0].Offset)
        {
            return stops[0].Color;
        }

        for (int i = 1; i < stops.Length; i++)
        {
            if (offset < stops[i].Offset)
            {
                ColorF a = stops[i - 1].Color;
                ColorF b = stops[i].Color;
                float t = (float)((offset - stops[i - 1].Offset) / (stops[i].Offset - stops[i - 1].Offset));
                return new ColorF(a.R + ((b.R - a.R) * t), a.G + ((b.G - a.G) * t), a.B + ((b.B - a.B) * t), a.A + ((b.A - a.A) * t));
            }
        }

        return stops[^1].Color;
    }
}
