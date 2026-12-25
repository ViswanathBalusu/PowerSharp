// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats;
using PowerSharp.Formatting;
using PowerSharp.Import.Pdf.Color;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Diagnostics;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Import.Pdf.Conversion.Editable;

/// <summary>Maps solid paints and lines (spec 31 section 5.1, FR-IMP-292, FR-IMP-293, SR-IMP-005, SR-IMP-006).</summary>
/// <param name="guard">Receives PS3119.</param>
internal sealed class PaintMapper(LimitGuard guard)
{
    /// <summary>The width in points of the thinnest line: 3,175 EMU.</summary>
    public const double HairlineWidth = 0.25;

    // Beyond this the width of a line depends too much on its direction for one number.
    private const double MaxAnisotropy = 1.5;

    private const double PresetTolerance = 0.05;
    private const double PhaseTolerance = 1e-6;

    // The shortest dash and gap that can be written, in line widths.
    private const double MinDash = 1e-5;

    // Ratios are 32-bit numbers of hundred thousandths.
    private const double MaxRatio = 20_000;

    /// <summary>Makes a solid fill.</summary>
    /// <param name="color">The color.</param>
    /// <param name="alpha">The opacity.</param>
    /// <returns>The fill.</returns>
    public static SolidFill ToSolid(PdfRgb color, double alpha)
    {
        return new SolidFill(ToColor(color, alpha));
    }

    /// <summary>Makes a color.</summary>
    /// <param name="color">The color.</param>
    /// <param name="alpha">The opacity.</param>
    /// <returns>The color, without an opacity when it is opaque.</returns>
    public static ColorSpec ToColor(PdfRgb color, double alpha)
    {
        var result = ColorSpec.FromSrgb(color.R, color.G, color.B);
        return alpha < 1 ? result.WithAlpha(Ratio.FromFraction(Math.Max(0, alpha))) : result;
    }

    /// <summary>Tells whether a line has to become an area: its width depends on the direction, it is wider than a line can be, or it is painted with a pattern.</summary>
    /// <param name="stroke">The line.</param>
    /// <param name="toSlide">The matrix from the page to the slide in points.</param>
    /// <returns>The answer.</returns>
    public static bool NeedsOutline(PdfStroke stroke, in PdfMatrix toSlide)
    {
        ArgumentNullException.ThrowIfNull(stroke);
        if (stroke.Paint.Pattern is not null)
        {
            return true;
        }

        PdfMatrix matrix = stroke.Matrix * toSlide;
        if (stroke.IsHairline || !matrix.IsInvertible)
        {
            return false;
        }

        // The singular values are the sum and the difference of these.
        double turn = DeterministicMath.Hypot(matrix.A + matrix.D, matrix.B - matrix.C) / 2;
        double mirror = DeterministicMath.Hypot(matrix.A - matrix.D, matrix.B + matrix.C) / 2;
        return turn + mirror > MaxAnisotropy * Math.Abs(turn - mirror) || Length.FromPoints(Math.Min(stroke.Width * matrix.MeanScale, 1e6)) > LineProperties.MaxWidth;
    }

    /// <summary>Maps a line with a solid paint.</summary>
    /// <param name="stroke">The line.</param>
    /// <param name="toSlide">The matrix from the page to the slide in points.</param>
    /// <returns>The line of the shape.</returns>
    public LineProperties MapLine(PdfStroke stroke, in PdfMatrix toSlide)
    {
        ArgumentNullException.ThrowIfNull(stroke);
        double scale = (stroke.Matrix * toSlide).MeanScale;
        double width = stroke.IsHairline || !(scale > 0) ? HairlineWidth : stroke.Width * scale;
        long emu = Math.Clamp(Length.FromPoints(Math.Min(width, 1e6)).Emu, 1, LineProperties.MaxWidth.Emu);
        return new LineProperties(
            width: new Length(emu),
            cap: stroke.Cap switch { PdfLineCap.Round => LineCap.Round, PdfLineCap.Square => LineCap.Square, _ => LineCap.Flat },
            fill: ToSolid(stroke.Paint.Color, stroke.Alpha),
            dash: scale > 0 ? MapDash(stroke, width / scale) : LineDash.Solid,
            join: stroke.Join switch
            {
                PdfLineJoin.Round => LineJoin.Round,
                PdfLineJoin.Bevel => LineJoin.Bevel,
                _ => LineJoin.Miter(ToRatio(Math.Max(1, stroke.MiterLimit))),
            });
    }

    private static Ratio ToRatio(double value)
    {
        return Ratio.FromFraction(Math.Clamp(value, 0, MaxRatio));
    }

    // The dash that lies closest to a preset one, when every length is within the tolerance.
    private static PresetDash? FindPreset(ReadOnlySpan<double> lengths)
    {
        PresetDash? best = null;
        double least = PresetTolerance;
        for (PresetLineDash preset = PresetLineDash.Dot; preset <= PresetLineDash.SystemDashDotDot; preset++)
        {
            ReadOnlySpan<int> pattern = PresetDashTable.GetDashArray(preset);
            if (lengths.Length % pattern.Length != 0)
            {
                continue;
            }

            double error = 0;
            for (int i = 0; i < lengths.Length; i++)
            {
                double wanted = pattern[i % pattern.Length];
                error = Math.Max(error, Math.Abs(lengths[i] - wanted) / wanted);
            }

            if (error <= least)
            {
                least = error;
                best = LineDash.Preset(preset);
            }
        }

        return best;
    }

    private LineDash MapDash(PdfStroke stroke, double width)
    {
        IReadOnlyList<double> source = stroke.Dash.Lengths;
        int count = source.Count % 2 == 0 ? source.Count : source.Count * 2;
        if (count == 0)
        {
            return LineDash.Solid;
        }

        if ((count / 2) + 1 > ResourceLimits.Server.MaxCustomDashStops)
        {
            guard.Aggregator?.Report(DiagnosticDescriptors.PdfLimitReached);
            return LineDash.Solid;
        }

        // A round cap lies inside of the dash in DrawingML and outside of it in PDF.
        double cap = stroke.Cap == PdfLineCap.Round ? 1 : 0;
        double period = 0;
        double[] lengths = new double[count];
        for (int i = 0; i < count; i++)
        {
            double length = Math.Min(source[i % source.Count] / width, MaxRatio);
            lengths[i] = i % 2 == 0 ? length + cap : Math.Max(0, length - cap);
            period += source[i % source.Count] / width;
        }

        double phase = period > 0 && double.IsFinite(period) ? stroke.Dash.Phase / width % period : 0;
        if (!(phase > PhaseTolerance * period && phase < period * (1 - PhaseTolerance)))
        {
            return FindPreset(lengths) is { } preset ? preset : ToCustom(lengths);
        }

        // The pattern starts inside of a dash or a gap; what is in front of the start goes to the end.
        int first = 0;
        while (phase >= source[first % source.Count] / width && first < count - 1)
        {
            phase -= source[first % source.Count] / width;
            first++;
        }

        if (first % 2 != 0 && stroke.Cap != PdfLineCap.Butt)
        {
            // A custom dash cannot start with a gap, and a dash without a length would show the caps. The line starts with the next dash instead.
            (first, phase) = ((first + 1) % count, 0);
        }

        List<double> turned = first % 2 == 0 ? [] : [0];
        turned.Add(Math.Max(0, lengths[first] - phase));
        for (int i = 1; i < count; i++)
        {
            turned.Add(lengths[(first + i) % count]);
        }

        if (phase > PhaseTolerance * period)
        {
            turned.Add(Math.Min(phase, lengths[first]));
        }

        if (turned.Count % 2 != 0)
        {
            turned.Add(0);
        }

        return ToCustom([.. turned]);
    }

    private static CustomDash ToCustom(ReadOnlySpan<double> lengths)
    {
        var stops = new DashStop[lengths.Length / 2];
        for (int i = 0; i < stops.Length; i++)
        {
            stops[i] = new DashStop(ToRatio(Math.Max(MinDash, lengths[2 * i])), ToRatio(Math.Max(MinDash, lengths[(2 * i) + 1])));
        }

        return LineDash.Custom(stops);
    }
}
