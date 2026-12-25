// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using PowerSharp.Formats;
using PowerSharp.Formatting;
using PowerSharp.Import.Pdf.Color;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Conversion.Picture;
using PowerSharp.Import.Pdf.Diagnostics;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Paint;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Import.Pdf.Conversion.Editable;

/// <summary>What an area is painted with.</summary>
/// <param name="Color">The color, when there is neither a pattern nor a shading.</param>
/// <param name="Alpha">The opacity.</param>
/// <param name="Pattern">The pattern, or <see langword="null"/>.</param>
/// <param name="Shading">The mark of the operator <c>sh</c>, or <see langword="null"/>.</param>
internal sealed record EditablePaint(PdfRgb Color, double Alpha, PdfPattern? Pattern = null, ShadingMark? Shading = null)
{
    /// <summary>Gets a value that tells whether it is one color.</summary>
    public bool IsSolid => Pattern is null && Shading is null;

    /// <summary>Takes a paint.</summary>
    /// <param name="paint">The paint.</param>
    /// <param name="alpha">The opacity.</param>
    /// <returns>The paint of an area.</returns>
    public static EditablePaint From(PdfPaint paint, double alpha)
    {
        ArgumentNullException.ThrowIfNull(paint);
        return new EditablePaint(paint.Color, alpha, paint.Pattern);
    }
}

/// <summary>
/// Makes the fills of shapes (spec 31 FR-IMP-295 to FR-IMP-297, SR-IMP-007, SR-IMP-008): colors, gradients, and pictures of what a gradient cannot show.
/// </summary>
/// <param name="raster">Draws pictures when there is a rasterizer.</param>
/// <param name="images">The images of the presentation.</param>
/// <param name="toSlide">The matrix from the page to the slide in points.</param>
/// <param name="visible">The part of the page on the slide in points.</param>
/// <param name="guard">Receives PS3110.</param>
internal sealed class PatternFillConverter(RasterApproximation raster, ImageCollection images, PdfMatrix toSlide, PdfRectangle visible, LimitGuard guard)
{
    // A tile has at least this many pixels in each direction, so that the edges in small cells stay where they are.
    private const int MinTilePixels = 64;
    private const double MaxTileDpi = 2400;
    private const double MinTile = 0.05;
    private const double AxisTolerance = 1e-4;
    private const double PointsPerInch = 72;

    // A PNG file states its resolution in whole pixels for each meter.
    private const double MetersPerInch = 0.0254;

    private const int AverageSamples = 1024;
    private const int AverageGrid = 16;
    private const int AverageDepth = 4;

    /// <summary>Makes a fill.</summary>
    /// <param name="paint">The paint.</param>
    /// <param name="bounds">The bounds of the shape on the slide in points.</param>
    /// <returns>The fill; <see cref="Fill.None"/> when nothing is painted.</returns>
    public Fill Convert(EditablePaint paint, in PdfRectangle bounds)
    {
        ArgumentNullException.ThrowIfNull(paint);
        if (paint.IsSolid)
        {
            return PaintMapper.ToSolid(paint.Color, paint.Alpha);
        }

        PdfShading? shading = paint.Shading?.Shading ?? paint.Pattern?.Shading;
        PdfMatrix matrix = (paint.Shading?.Matrix ?? paint.Pattern!.Matrix) * toSlide;
        PdfRgb? background = paint.Shading is null ? shading?.Background : null;
        if (shading is not null && GradientConverter.Convert(shading, matrix, background, paint.Alpha, bounds) is { } gradient)
        {
            return gradient;
        }

        if (raster.IsAvailable && toSlide.TryInvert(out PdfMatrix toPage))
        {
            return (paint.Pattern?.Tiling is { } tiling ? CreateTile(paint, tiling, matrix, toPage, bounds) : null) ?? CreatePicture(paint, toPage, bounds);
        }

        guard.Aggregator?.Report(DiagnosticDescriptors.PdfPaintApproximated);
        return GetAverage(paint) is { } average ? new SolidFill(average) : Fill.None;
    }

    /// <summary>Tells whether a paint has to be drawn, because no fill of a shape shows it.</summary>
    /// <param name="paint">The paint.</param>
    /// <param name="bounds">The bounds of the shape on the slide in points.</param>
    /// <returns><see langword="true"/> for tiles and for shadings that are no gradient of a slide.</returns>
    public bool IsDrawn(EditablePaint paint, in PdfRectangle bounds)
    {
        ArgumentNullException.ThrowIfNull(paint);
        if (paint.IsSolid)
        {
            return false;
        }

        PdfShading? shading = paint.Shading?.Shading ?? paint.Pattern?.Shading;
        return shading is null
            || GradientConverter.Convert(shading, (paint.Shading?.Matrix ?? paint.Pattern!.Matrix) * toSlide, paint.Shading is null ? shading.Background : null, paint.Alpha, bounds) is null;
    }

    /// <summary>Gets the average color of a paint.</summary>
    /// <param name="paint">The paint.</param>
    /// <returns>The color, or <see langword="null"/> when nothing is painted.</returns>
    public static ColorSpec? GetAverage(EditablePaint paint)
    {
        ArgumentNullException.ThrowIfNull(paint);
        if (paint.IsSolid)
        {
            return PaintMapper.ToColor(paint.Color, paint.Alpha);
        }

        var sum = new ColorSum();
        double alpha = paint.Alpha;
        if ((paint.Shading?.Shading ?? paint.Pattern?.Shading) is { } shading)
        {
            AddShading(ref sum, shading);
        }
        else if (paint.Pattern?.Tiling is { } tiling)
        {
            AddMarks(ref sum, tiling.Cell.Marks, tiling.Box, 0);
            alpha *= Math.Min(1, sum.Weight / (tiling.XStep * tiling.YStep));
        }

        return sum.Weight > 0 ? PaintMapper.ToColor(sum.Color, alpha) : null;
    }

    private static void AddShading(ref ColorSum sum, PdfShading shading)
    {
        switch (shading)
        {
            case AxialShading axial:
                AddRamp(ref sum, shading.Color, axial.First, axial.Last);
                break;

            case RadialShading radial:
                AddRamp(ref sum, shading.Color, radial.First, radial.Last);
                break;

            case FunctionShading function:
                for (int i = 0; i < AverageGrid * AverageGrid; i++)
                {
                    double x = function.Domain.X0 + (function.Domain.Width * ((i % AverageGrid) + 0.5) / AverageGrid);
                    double y = function.Domain.Y0 + (function.Domain.Height * ((i / AverageGrid) + 0.5) / AverageGrid);
                    sum.Add(shading.Color.Evaluate([x, y]), 1);
                }

                break;

            case TriangleShading triangles:
                AddCorners(ref sum, shading.Color, triangles.Values);
                break;

            case PatchShading patches:
                AddCorners(ref sum, shading.Color, patches.Values);
                break;
        }
    }

    private static void AddRamp(ref ColorSum sum, ShadingColor color, double first, double last)
    {
        for (int i = 0; i < AverageGrid; i++)
        {
            sum.Add(color.Evaluate([first + ((last - first) * (i + 0.5) / AverageGrid)]), 1);
        }
    }

    private static void AddCorners(ref ColorSum sum, ShadingColor color, ImmutableArray<float> values)
    {
        int corners = values.Length / color.ValueCount;
        double[] corner = new double[color.ValueCount];
        for (int i = 0; i < corners; i += (corners / AverageSamples) + 1)
        {
            for (int k = 0; k < corner.Length; k++)
            {
                corner[k] = values[(i * corner.Length) + k];
            }

            sum.Add(color.Evaluate(corner), 1);
        }
    }

    // Each area counts with the size of its box, and a line with its length and width. Images do not count: this is only an estimate.
    private static void AddMarks(ref ColorSum sum, IReadOnlyList<PageMark> marks, in PdfRectangle box, int depth)
    {
        for (int i = 0; i < Math.Min(marks.Count, AverageSamples); i++)
        {
            switch (marks[i])
            {
                case PathMark path:
                    PdfRectangle area = path.Path.Bounds.Intersect(box);
                    if (path.Fill is { Pattern: null } fill && !area.IsEmpty)
                    {
                        sum.Add(fill.Color, area.Width * area.Height * path.Alpha);
                    }

                    if (path.Stroke is { Paint.Pattern: null } stroke)
                    {
                        double length = Math.Max(path.Path.Bounds.Width, path.Path.Bounds.Height);
                        sum.Add(stroke.Paint.Color, Math.Min(length * stroke.Width * stroke.Matrix.MeanScale, box.Width * box.Height) * stroke.Alpha);
                    }

                    break;

                case GroupMark group when depth < AverageDepth:
                    AddMarks(ref sum, group.Marks, box, depth + 1);
                    break;
            }
        }
    }

    private static PathMark CreateArea(EditablePaint paint, PdfPath path)
    {
        return new PathMark(new GraphicsState { FillAlpha = paint.Alpha }, null, path) { Fill = new PdfPaint(paint.Color, paint.Pattern) };
    }

    // A picture of what the paint shows in the bounds of the shape, stretched over it.
    private Fill CreatePicture(EditablePaint paint, in PdfMatrix toPage, in PdfRectangle bounds)
    {
        PdfRectangle area = bounds.Intersect(visible);
        if (area.IsEmpty)
        {
            return Fill.None;
        }

        var square = PdfPath.FromRectangle(area, toPage);
        PageMark mark = CreateArea(paint, square);
        if (paint.Shading is { } shading)
        {
            var state = new GraphicsState { FillAlpha = paint.Alpha, Matrix = shading.Matrix, Clip = ClipChain.Intersect(null, square, PdfFillRule.NonZero) };
            mark = new ShadingMark(state, null, shading.Shading);
        }

        PagePicture picture = raster.RenderArea([mark], toSlide, area);
        var place = new RelativeRect(
            Part(area.X0 - bounds.X0, bounds.Width), Part(area.Y0 - bounds.Y0, bounds.Height), Part(bounds.X1 - area.X1, bounds.Width), Part(bounds.Y1 - area.Y1, bounds.Height));
        return new PictureFill(new Blip(images.Add(picture.Data).Reference), RelativeRect.None, new StretchMode(place), null, rotateWithShape: true);

        static Ratio Part(double distance, double size)
        {
            return Ratio.FromFraction(Math.Clamp(distance / size, 0, 1));
        }
    }

    // A picture of one cell that repeats, when the cells stand upright on the slide.
    private PictureFill? CreateTile(EditablePaint paint, TilingPattern tiling, in PdfMatrix matrix, in PdfMatrix toPage, in PdfRectangle bounds)
    {
        double width = tiling.XStep * Math.Abs(matrix.A);
        double height = tiling.YStep * Math.Abs(matrix.D);
        if (!(Math.Abs(matrix.B) + Math.Abs(matrix.C) <= AxisTolerance * (Math.Abs(matrix.A) + Math.Abs(matrix.D)))
            || !(width >= MinTile && height >= MinTile)
            || (width >= bounds.Width && height >= bounds.Height))
        {
            return null;
        }

        PdfRectangle cell = (matrix with { B = 0, C = 0 }).TransformBounds(new PdfRectangle(tiling.Box.X0, tiling.Box.Y0, tiling.Box.X0 + tiling.XStep, tiling.Box.Y0 + tiling.YStep));
        double dpi = Math.Min(MaxTileDpi, MinTilePixels * PointsPerInch / Math.Min(width, height));
        PagePicture picture = raster.RenderArea([CreateArea(paint, PdfPath.FromRectangle(cell, toPage))], toSlide, cell, dpi);
        double stated = Math.Round(picture.Dpi / MetersPerInch) * MetersPerInch;
        var mode = new TileMode(
            PageToSlideTransform.ToEmu(Start(cell.X0 - bounds.X0, width)),
            PageToSlideTransform.ToEmu(Start(cell.Y0 - bounds.Y0, height)),
            Ratio.FromFraction(width * stated / PointsPerInch / picture.Width),
            Ratio.FromFraction(height * stated / PointsPerInch / picture.Height),
            TileFlip.None,
            RectAlignment.TopLeft);
        return new PictureFill(new Blip(images.Add(picture.Data).Reference), RelativeRect.None, mode, null, rotateWithShape: true);

        // The first cell that reaches into the shape.
        static double Start(double offset, double step)
        {
            return offset - (Math.Ceiling(offset / step) * step);
        }
    }

    private struct ColorSum
    {
        private double _red;
        private double _green;
        private double _blue;

        public double Weight { get; private set; }

        public readonly PdfRgb Color => new(ToByte(_red), ToByte(_green), ToByte(_blue));

        public void Add(PdfRgb color, double weight)
        {
            if (weight > 0 && double.IsFinite(weight))
            {
                _red += color.R * weight;
                _green += color.G * weight;
                _blue += color.B * weight;
                Weight += weight;
            }
        }

        private readonly byte ToByte(double sum)
        {
            return (byte)Math.Clamp(Math.Round(sum / Weight), 0, 255);
        }
    }
}
