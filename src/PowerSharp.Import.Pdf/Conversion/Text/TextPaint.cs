// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Formats;
using PowerSharp.Formatting;
using PowerSharp.Import.Pdf.Color;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Diagnostics;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Paint;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Import.Pdf.Conversion.Text;

/// <summary>Makes the fills and outlines of text (spec 31 FR-IMP-319, FR-IMP-320, SR-IMP-005..007).</summary>
/// <param name="options">The options.</param>
/// <param name="toSlide">The matrix from page space to slide points.</param>
/// <param name="guard">Receives PS3110.</param>
internal sealed class TextPaint(TextConversionOptions options, PdfMatrix toSlide, LimitGuard guard)
{
    // SR-IMP-006: the width of the thinnest line, in EMU.
    private const long HairlineWidth = 3175;
    private const double MaxLineWidth = 1584;

    // Text is small, so a gradient needs few colors (section 6.6 step 5: at most 10 stops).
    private const int MaxStops = 10;
    private const int Samples = 5;

    private static readonly double[] s_ends = [0, 1];

    /// <summary>Makes the fill of text.</summary>
    /// <param name="style">The format of the text.</param>
    /// <param name="bounds">Its box in the coordinates of the frame.</param>
    /// <param name="frame">Its direction.</param>
    /// <returns>The fill.</returns>
    public Fill CreateFill(RunStyle style, in PdfRectangle bounds, TextFrame frame)
    {
        ArgumentNullException.ThrowIfNull(style);
        ArgumentNullException.ThrowIfNull(frame);
        if (frame.IsInvisible)
        {
            return Fill.Solid(ToColor(PdfRgb.Black, options.InvisibleText == InvisibleTextPolicy.MakeVisible ? 1 : 0));
        }

        return style.Fill is null ? Fill.None : CreateFill(style.Fill, style.Alpha, bounds, frame);
    }

    /// <summary>Makes the outline of text.</summary>
    /// <param name="style">The format of the text.</param>
    /// <param name="bounds">Its box in the coordinates of the frame.</param>
    /// <param name="frame">Its direction.</param>
    /// <returns>The line, or <see langword="null"/> when the glyphs have none.</returns>
    public LineProperties? CreateOutline(RunStyle style, in PdfRectangle bounds, TextFrame frame)
    {
        ArgumentNullException.ThrowIfNull(style);
        ArgumentNullException.ThrowIfNull(frame);
        if (style.Stroke is not { } stroke || frame.IsInvisible)
        {
            return null;
        }

        LineCap cap = stroke.Cap switch
        {
            PdfLineCap.Round => LineCap.Round,
            PdfLineCap.Square => LineCap.Square,
            _ => LineCap.Flat,
        };
        LineJoin join = stroke.Join switch
        {
            PdfLineJoin.Round => LineJoin.Round,
            PdfLineJoin.Bevel => LineJoin.Bevel,
            _ => LineJoin.Miter(Ratio.FromFraction(Math.Clamp(stroke.MiterLimit, 1, 1000))),
        };
        return new LineProperties(GetWidth(stroke, toSlide), cap, CompoundLine.Single, fill: CreateFill(stroke.Paint, stroke.Alpha, bounds, frame), join: join);
    }

    /// <summary>Gets the width of a line.</summary>
    /// <param name="stroke">The line.</param>
    /// <param name="toSlide">The matrix from page space to slide points.</param>
    /// <returns>The width.</returns>
    public static Length GetWidth(PdfStroke stroke, in PdfMatrix toSlide)
    {
        ArgumentNullException.ThrowIfNull(stroke);
        return ToWidth(stroke.Width * (stroke.Matrix * toSlide).MeanScale);
    }

    /// <summary>Makes a line width.</summary>
    /// <param name="points">The width in points.</param>
    /// <returns>The width; that of a hairline when it is smaller.</returns>
    public static Length ToWidth(double points)
    {
        return double.IsFinite(points) && points * Length.EmuPerPoint > HairlineWidth ? Length.FromPoints(Math.Min(points, MaxLineWidth)) : new Length(HairlineWidth);
    }

    /// <summary>Makes a color.</summary>
    /// <param name="color">The color.</param>
    /// <param name="alpha">The opacity.</param>
    /// <returns>The color.</returns>
    public static ColorSpec ToColor(PdfRgb color, double alpha)
    {
        var result = ColorSpec.FromSrgb(color.R, color.G, color.B);
        return alpha < 1 ? result.AddTransform(ColorTransform.Alpha(Ratio.FromFraction(Math.Clamp(alpha, 0, 1)))) : result;
    }

    /// <summary>Makes a fill.</summary>
    /// <param name="paint">The paint.</param>
    /// <param name="alpha">The opacity.</param>
    /// <param name="bounds">The box in the coordinates of the frame.</param>
    /// <param name="frame">The direction.</param>
    /// <returns>A solid fill or a gradient.</returns>
    public Fill CreateFill(PdfPaint paint, double alpha, in PdfRectangle bounds, TextFrame frame)
    {
        ArgumentNullException.ThrowIfNull(paint);
        ArgumentNullException.ThrowIfNull(frame);
        if (paint.Pattern is not { } pattern)
        {
            return Fill.Solid(ToColor(paint.Color, alpha));
        }

        var onSlide = PdfRectangle.Around(
            [frame.ToSlide(bounds.X0, bounds.Y0), frame.ToSlide(bounds.X1, bounds.Y0), frame.ToSlide(bounds.X1, bounds.Y1), frame.ToSlide(bounds.X0, bounds.Y1)]);
        if (options.CreateFill?.Invoke(paint, onSlide, alpha) is { } made and (SolidFill or GradientFill))
        {
            return made;
        }

        if (pattern.Shading is AxialShading axial && CreateGradient(axial, pattern.Matrix * toSlide, bounds, frame, alpha) is { } gradient)
        {
            return gradient;
        }

        guard.Aggregator?.Report(DiagnosticDescriptors.PdfPaintApproximated);
        return Fill.Solid(ToColor(GetAverage(pattern), alpha));
    }

    // The gradient runs from corner to corner of the box, seen in its direction (section 6.6 step 5).
    private static GradientFill? CreateGradient(AxialShading axial, in PdfMatrix toSlide, in PdfRectangle bounds, TextFrame frame, double alpha)
    {
        PdfPoint start = frame.FromSlide(toSlide.Transform(axial.Start));
        PdfPoint end = frame.FromSlide(toSlide.Transform(axial.End));
        double x = end.X - start.X;
        double y = end.Y - start.Y;
        double square = (x * x) + (y * y);
        if (!(square > 0) || !double.IsFinite(square) || bounds.IsEmpty)
        {
            return null;
        }

        double first = double.PositiveInfinity;
        double last = double.NegativeInfinity;
        foreach (PdfPoint corner in (ReadOnlySpan<PdfPoint>)[new(bounds.X0, bounds.Y0), new(bounds.X1, bounds.Y0), new(bounds.X1, bounds.Y1), new(bounds.X0, bounds.Y1)])
        {
            double t = (((corner.X - start.X) * x) + ((corner.Y - start.Y) * y)) / square;
            first = Math.Min(first, t);
            last = Math.Max(last, t);
        }

        // The box is wider than the pattern when the text goes on beyond it; the ends of the pattern then need stops of their own.
        List<double> places = [.. Enumerable.Range(0, MaxStops - 2).Select(i => first + ((last - first) * i / (MaxStops - 3)))];
        places.AddRange(s_ends.Where(t => t > first && t < last));
        GradientStop[] stops = [.. places.Order().Select(t => new GradientStop(Ratio.FromFraction((t - first) / (last - first)), ToColor(At(axial, t), alpha)))];
        double angle = DeterministicMath.Atan2(y, x) * 180 / Math.PI;
        return Fill.LinearGradient(Angle.FromDegrees(angle < 0 ? angle + 360 : angle), stops) with { RotateWithShape = true };
    }

    private static PdfRgb At(AxialShading axial, double t)
    {
        Span<double> values = stackalloc double[1];
        values[0] = axial.First + (Math.Clamp(t, 0, 1) * (axial.Last - axial.First));
        return axial.Color.Evaluate(values);
    }

    private static PdfRgb GetAverage(PdfPattern pattern)
    {
        List<PdfRgb> colors = [];
        switch (pattern.Shading)
        {
            case AxialShading axial:
                AddRange(axial.Color, axial.First, axial.Last);
                break;
            case RadialShading radial:
                AddRange(radial.Color, radial.First, radial.Last);
                break;
            case null when pattern.Tiling is { } tiling:
                colors.AddRange(tiling.Cell.Marks.OfType<PathMark>().Select(static mark => mark.Fill ?? mark.Stroke?.Paint).OfType<PdfPaint>()
                    .Where(static paint => paint.Pattern is null).Select(static paint => paint.Color));
                break;
            default:
                break;
        }

        // Nothing tells the color of meshes and pictures without drawing them.
        return colors.Count == 0 ? pattern.Color : new PdfRgb(Mean(static color => color.R), Mean(static color => color.G), Mean(static color => color.B));

        void AddRange(ShadingColor color, double first, double last)
        {
            Span<double> values = stackalloc double[1];
            for (int i = 0; i < Samples; i++)
            {
                values[0] = first + ((last - first) * i / (Samples - 1));
                colors.Add(color.Evaluate(values));
            }
        }

        byte Mean(Func<PdfRgb, byte> get)
        {
            return (byte)Math.Round(colors.Average(color => get(color)));
        }
    }
}
