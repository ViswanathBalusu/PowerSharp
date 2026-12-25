// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Resources;
using PowerSharp.Import.Pdf.Color;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Diagnostics;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Paint;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using GraphicsPaint = PowerSharp.Graphics.Paints.Paint;
using GraphicsPathBuilder = PowerSharp.Graphics.Paths.PathBuilder;

namespace PowerSharp.Import.Pdf.Conversion.Picture;

/// <summary>Draws shadings (spec 31 RR-IMP-007): axial and radial ones as gradients, the others as flat patches.</summary>
/// <param name="shared">What is shared by the page.</param>
/// <param name="builder">The builder.</param>
/// <param name="toDevice">The matrix from the list to pixels.</param>
internal sealed class ShadingAdapter(SharedResources shared, DisplayListBuilder builder, PdfMatrix toDevice)
{
    /// <summary>The most patches of a page. When they are used up the rest is drawn coarser (PS3110).</summary>
    public const int MaxPatches = 200_000;

    private const int MaxStops = 2048;
    private const int FirstSegments = 16;
    private const double MinSegment = 1.0 / 65536;
    private const int FirstCells = 4;
    private const int PatchColorTolerance = 2;
    private const double MaxBend = 0.25;
    private const double PatchOverlap = 0.5;
    private const int MaxDiscs = 1024;
    private const double MaxCoordinate = 1e7;

    /// <summary>Makes a gradient of an axial or radial shading.</summary>
    /// <param name="shading">The shading.</param>
    /// <param name="matrix">The matrix from the shading to the space of the command.</param>
    /// <returns>The gradient, or <see langword="null"/> for a shading that no gradient can show.</returns>
    public static GraphicsPaint? CreateGradient(PdfShading shading, in PdfMatrix matrix)
    {
        ArgumentNullException.ThrowIfNull(shading);
        return shading switch
        {
            AxialShading axial when axial.Start != axial.End => new LinearGradientPaint(
                Point(axial.Start),
                Point(axial.End),
                CreateStops(axial.Color, axial.First, axial.Last, axial.ExtendStart, axial.ExtendEnd),
                transform: MarkWriter.ToMatrix(matrix)),
            RadialShading radial when !IsOpenCone(radial) => new RadialGradientPaint(
                Point(radial.Start),
                (float)radial.StartRadius,
                Point(radial.End),
                (float)radial.EndRadius,
                CreateStops(radial.Color, radial.First, radial.Last, radial.ExtendStart, radial.ExtendEnd),
                transform: MarkWriter.ToMatrix(matrix)),
            _ => null,
        };
    }

    /// <summary>Makes stops between which the color is linear within 1/255 of the shading. An end that does not extend is transparent beyond it.</summary>
    /// <param name="color">The colors.</param>
    /// <param name="first">The input at the start.</param>
    /// <param name="last">The input at the end.</param>
    /// <param name="extendStart">Whether the first color continues in front of the start.</param>
    /// <param name="extendEnd">Whether the last color continues behind the end.</param>
    /// <returns>The stops.</returns>
    public static GradientStops CreateStops(ShadingColor color, double first, double last, bool extendStart, bool extendEnd)
    {
        ArgumentNullException.ThrowIfNull(color);
        List<GradientStop> stops = [];
        PdfRgb start = At(0);
        if (!extendStart)
        {
            stops.Add(new GradientStop(0, MarkWriter.ToColor(start, 0)));
        }

        // In front of the start the last of the stops at 0 counts, so the color comes a little later.
        stops.Add(new GradientStop(extendStart ? 0 : (float)MinSegment, MarkWriter.ToColor(start)));
        PdfRgb from = start;
        for (int i = 0; i < FirstSegments; i++)
        {
            PdfRgb to = At((i + 1.0) / FirstSegments);
            Refine((double)i / FirstSegments, from, (i + 1.0) / FirstSegments, to);
            from = to;
        }

        if (!extendEnd)
        {
            stops.Add(new GradientStop(1, MarkWriter.ToColor(from, 0)));
        }

        return GradientStops.Create(stops.ToArray());

        PdfRgb At(double t)
        {
            return color.Evaluate([first + (t * (last - first))]);
        }

        void Refine(double t0, PdfRgb c0, double t1, PdfRgb c1)
        {
            if (t1 - t0 > MinSegment && stops.Count < MaxStops)
            {
                double middle = (t0 + t1) / 2;
                PdfRgb half = At(middle);
                if (!IsBetween(c0, half, c1, 0.5) || !IsBetween(c0, At((t0 + middle) / 2), c1, 0.25) || !IsBetween(c0, At((middle + t1) / 2), c1, 0.75))
                {
                    Refine(t0, c0, middle, half);
                    Refine(middle, half, t1, c1);
                    return;
                }
            }

            stops.Add(new GradientStop((float)t1, MarkWriter.ToColor(c1)));
        }
    }

    /// <summary>Fills a rectangle of the list with a shading.</summary>
    /// <param name="shading">The shading.</param>
    /// <param name="matrix">The matrix from the shading to the list.</param>
    /// <param name="bounds">The rectangle.</param>
    /// <param name="withBackground">Whether the background is painted: for patterns, not for <c>sh</c>.</param>
    public void Fill(PdfShading shading, in PdfMatrix matrix, in PdfRectangle bounds, bool withBackground)
    {
        ArgumentNullException.ThrowIfNull(shading);
        PathId all = Rectangle(bounds);
        if (withBackground && shading.Background is { } background)
        {
            builder.FillPath(all, builder.AddPaint(new SolidPaint(MarkWriter.ToColor(background))));
        }

        bool isClipped = false;
        if (shading.Box is { } box && MarkWriter.ToPath(PdfPath.FromRectangle(box, matrix), PdfMatrix.Identity) is { } clip)
        {
            builder.PushClip(builder.AddPath(clip));
            isClipped = true;
        }

        if (CreateGradient(shading, matrix) is { } gradient)
        {
            builder.FillPath(all, builder.AddPaint(gradient));
        }
        else
        {
            switch (shading)
            {
                case RadialShading radial:
                    FillDiscs(radial, matrix);
                    break;

                case FunctionShading function:
                    PdfMatrix place = function.Matrix * matrix;
                    PdfRectangle domain = function.Domain;
                    FillSurface(
                        (u, v) => place.Transform(domain.X0 + (u * domain.Width), domain.Y0 + (v * domain.Height)),
                        (u, v) => function.Color.Evaluate([domain.X0 + (u * domain.Width), domain.Y0 + (v * domain.Height)]),
                        bounds,
                        shared.Patches);
                    break;

                case TriangleShading triangles:
                    FillTriangles(triangles, matrix, bounds);
                    break;

                case PatchShading patches:
                    FillPatches(patches, matrix, bounds);
                    break;
            }
        }

        if (isClipped)
        {
            builder.PopClip();
        }
    }

    private static bool IsBetween(PdfRgb a, PdfRgb value, PdfRgb b, double t)
    {
        return Math.Abs(a.R + (t * (b.R - a.R)) - value.R) <= 0.5 && Math.Abs(a.G + (t * (b.G - a.G)) - value.G) <= 0.5 && Math.Abs(a.B + (t * (b.B - a.B)) - value.B) <= 0.5
            || a == b && value == a;
    }

    // Circles that move further than they grow leave a cone. A gradient takes the last circle through a point, also when it lies beyond the end and is not painted.
    private static bool IsOpenCone(RadialShading radial)
    {
        return !radial.ExtendEnd && DeterministicMath.Hypot(radial.End.X - radial.Start.X, radial.End.Y - radial.Start.Y) > Math.Abs(radial.EndRadius - radial.StartRadius);
    }

    private static PointF Point(PdfPoint point)
    {
        return new PointF((float)point.X, (float)point.Y);
    }

    private static int Range(int a, int b, int c, int d, int e)
    {
        return Math.Max(Math.Max(Math.Max(a, b), Math.Max(c, d)), e) - Math.Min(Math.Min(Math.Min(a, b), Math.Min(c, d)), e);
    }

    private static double Distance(PdfPoint a, PdfPoint b)
    {
        return DeterministicMath.Hypot(a.X - b.X, a.Y - b.Y);
    }

    // The overlap at the end of an edge.
    private static (double X, double Y) Outwards(PdfPoint corner, PdfPoint other)
    {
        double length = Distance(corner, other);
        return length > 0 ? ((corner.X - other.X) * PatchOverlap / length, (corner.Y - other.Y) * PatchOverlap / length) : (0, 0);
    }

    // How far the middle of an edge is from the line between its ends.
    private static double Bend(PdfPoint a, PdfPoint middle, PdfPoint b)
    {
        double length = Distance(a, b);
        return length > 0 ? Math.Abs(((b.X - a.X) * (middle.Y - a.Y)) - ((b.Y - a.Y) * (middle.X - a.X))) / length : Distance(a, middle);
    }

    private PathId Rectangle(in PdfRectangle bounds)
    {
        return builder.AddPath(MarkWriter.ToPath(PdfPath.FromRectangle(bounds, PdfMatrix.Identity), PdfMatrix.Identity) ?? PowerSharp.Graphics.Paths.Path.Empty);
    }

    // The circles one after the other, as section 8.7.4.5.4 describes the shading.
    private void FillDiscs(RadialShading radial, PdfMatrix matrix)
    {
        double length = Distance(radial.Start, radial.End) * (matrix * toDevice).MeanScale;
        int count = (int)Math.Clamp(Math.Ceiling(length), FirstSegments, MaxDiscs);
        if (radial.ExtendStart || length > MaxDiscs)
        {
            shared.Guard.Aggregator?.Report(DiagnosticDescriptors.PdfPaintApproximated);
        }

        for (int i = 0; i <= count; i++)
        {
            double t = (double)i / count;
            double radius = radial.StartRadius + (t * (radial.EndRadius - radial.StartRadius));
            var center = new Vector2((float)(radial.Start.X + (t * (radial.End.X - radial.Start.X))), (float)(radial.Start.Y + (t * (radial.End.Y - radial.Start.Y))));
            var disc = new GraphicsPathBuilder();
            _ = disc.MoveTo(center with { X = center.X + (float)radius }).ArcTo(center, new Vector2((float)radius), 0, 0, MathF.Tau).Close();
            builder.PushTransform(MarkWriter.ToMatrix(matrix));
            builder.FillPath(
                builder.AddPath(disc.ToPath()), builder.AddPaint(new SolidPaint(MarkWriter.ToColor(radial.Color.Evaluate([radial.First + (t * (radial.Last - radial.First))])))));
            builder.PopTransform();
        }
    }

    private void FillTriangles(TriangleShading shading, PdfMatrix matrix, in PdfRectangle bounds)
    {
        int values = shading.Color.ValueCount;
        int count = shading.Triangles.Length / 3;
        for (int i = 0; i < count; i++)
        {
            int a = shading.Triangles[3 * i];
            int b = shading.Triangles[(3 * i) + 1];
            int c = shading.Triangles[(3 * i) + 2];
            PdfPoint pa = matrix.Transform(shading.Points[a]);
            PdfPoint pb = matrix.Transform(shading.Points[b]);
            PdfPoint pc = matrix.Transform(shading.Points[c]);

            // The square is a triangle whose side u = 0 is the first corner.
            FillSurface(
                (u, v) => Blend(pa, pb, pc, u * (1 - v), u * v),
                (u, v) =>
                {
                    Span<double> color = stackalloc double[values];
                    for (int k = 0; k < values; k++)
                    {
                        double first = shading.Values[(a * values) + k];
                        color[k] = first + (u * (1 - v) * (shading.Values[(b * values) + k] - first)) + (u * v * (shading.Values[(c * values) + k] - first));
                    }

                    return shading.Color.Evaluate(color);
                },
                bounds,
                shared.Patches / (count - i));
        }

        static PdfPoint Blend(PdfPoint a, PdfPoint b, PdfPoint c, double s, double t)
        {
            return new PdfPoint(a.X + (s * (b.X - a.X)) + (t * (c.X - a.X)), a.Y + (s * (b.Y - a.Y)) + (t * (c.Y - a.Y)));
        }
    }

    private void FillPatches(PatchShading shading, PdfMatrix matrix, in PdfRectangle bounds)
    {
        int values = shading.Color.ValueCount;
        for (int i = 0; i < shading.Count; i++)
        {
            var points = new PdfPoint[PatchShading.PointsPerPatch];
            for (int k = 0; k < points.Length; k++)
            {
                points[k] = matrix.Transform(shading.Points[(i * PatchShading.PointsPerPatch) + k]);
            }

            int start = i * 4 * values;
            FillSurface(
                (u, v) => Bezier(points, u, v),
                (u, v) =>
                {
                    // The corners are p00, p03, p33 and p30: u goes along the first index.
                    Span<double> color = stackalloc double[values];
                    for (int k = 0; k < values; k++)
                    {
                        color[k] = ((1 - u) * (((1 - v) * shading.Values[start + k]) + (v * shading.Values[start + values + k])))
                            + (u * ((v * shading.Values[start + (2 * values) + k]) + ((1 - v) * shading.Values[start + (3 * values) + k])));
                    }

                    return shading.Color.Evaluate(color);
                },
                bounds,
                shared.Patches / (shading.Count - i));
        }
    }

    private static PdfPoint Bezier(PdfPoint[] points, double u, double v)
    {
        Span<double> bu = stackalloc double[4];
        Span<double> bv = stackalloc double[4];
        Basis(u, bu);
        Basis(v, bv);
        double x = 0;
        double y = 0;
        for (int i = 0; i < 4; i++)
        {
            for (int j = 0; j < 4; j++)
            {
                double weight = bu[i] * bv[j];
                x += weight * points[(4 * i) + j].X;
                y += weight * points[(4 * i) + j].Y;
            }
        }

        return new PdfPoint(x, y);

        static void Basis(double t, Span<double> basis)
        {
            double s = 1 - t;
            basis[0] = s * s * s;
            basis[1] = 3 * t * s * s;
            basis[2] = 3 * t * t * s;
            basis[3] = t * t * t;
        }
    }

    // Divides the unit square until each cell has one color or is as small as a pixel. Cells are divided in the order of their size, so that a budget that is used up
    // leaves the same quality everywhere.
    private void FillSurface(Func<double, double, PdfPoint> place, Func<double, double, PdfRgb> color, PdfRectangle bounds, int budget)
    {
        PdfRectangle visible = toDevice.TransformBounds(bounds);
        Queue<(double U0, double V0, double U1, double V1)> cells = new();
        for (int i = 0; i < FirstCells * FirstCells; i++)
        {
            (int row, int column) = Math.DivRem(i, FirstCells);
            cells.Enqueue(((double)row / FirstCells, (double)column / FirstCells, (row + 1.0) / FirstCells, (column + 1.0) / FirstCells));
        }

        // Every surface may use a few patches, so that none is left out.
        budget = Math.Max(budget, FirstCells * FirstCells);
        int drawn = 0;
        Span<PdfPoint> corners = stackalloc PdfPoint[4];
        while (cells.TryDequeue(out (double U0, double V0, double U1, double V1) cell))
        {
            shared.Guard.Tick();
            double um = (cell.U0 + cell.U1) / 2;
            double vm = (cell.V0 + cell.V1) / 2;
            corners[0] = Device(cell.U0, cell.V0);
            corners[1] = Device(cell.U1, cell.V0);
            corners[2] = Device(cell.U1, cell.V1);
            corners[3] = Device(cell.U0, cell.V1);
            PdfPoint middle = Device(um, vm);
            if (!(Math.Abs(middle.X) <= MaxCoordinate && Math.Abs(middle.Y) <= MaxCoordinate))
            {
                continue;
            }

            PdfPoint south = Device(um, cell.V0);
            PdfPoint east = Device(cell.U1, vm);
            PdfPoint north = Device(um, cell.V1);
            PdfPoint west = Device(cell.U0, vm);
            var box = PdfRectangle.Around([corners[0], corners[1], corners[2], corners[3], south, east, north, west, middle]);
            double bend = Math.Max(
                Math.Max(Bend(corners[0], south, corners[1]), Bend(corners[1], east, corners[2])), Math.Max(Bend(corners[3], north, corners[2]), Bend(corners[0], west, corners[3])));
            double slack = bend + 1;
            if (box.X1 + slack < visible.X0 || box.X0 - slack > visible.X1 || box.Y1 + slack < visible.Y0 || box.Y0 - slack > visible.Y1)
            {
                continue;
            }

            PdfRgb shade = color(um, vm);
            if (box.Width > 1 || box.Height > 1)
            {
                PdfRgb a = color(cell.U0, cell.V0);
                PdfRgb b = color(cell.U1, cell.V0);
                PdfRgb c = color(cell.U1, cell.V1);
                PdfRgb d = color(cell.U0, cell.V1);
                bool isFlat = bend <= MaxBend && Range(a.R, b.R, c.R, d.R, shade.R) <= PatchColorTolerance && Range(a.G, b.G, c.G, d.G, shade.G) <= PatchColorTolerance
                    && Range(a.B, b.B, c.B, d.B, shade.B) <= PatchColorTolerance;
                if (!isFlat)
                {
                    if (drawn + cells.Count + 4 <= budget)
                    {
                        cells.Enqueue((cell.U0, cell.V0, um, vm));
                        cells.Enqueue((cell.U0, vm, um, cell.V1));
                        cells.Enqueue((um, cell.V0, cell.U1, vm));
                        cells.Enqueue((um, vm, cell.U1, cell.V1));
                        continue;
                    }

                    shared.Guard.Aggregator?.Report(DiagnosticDescriptors.PdfPaintApproximated);
                }
            }

            drawn++;
            DrawCell(corners, shade);
        }

        shared.Patches = Math.Max(0, shared.Patches - drawn);

        PdfPoint Device(double u, double v)
        {
            return toDevice.Transform(place(u, v));
        }
    }

    // Neighbors overlap by a part of a pixel, because the edges of two patches side by side would let the background through.
    private void DrawCell(ReadOnlySpan<PdfPoint> corners, PdfRgb color)
    {
        if (!toDevice.TryInvert(out PdfMatrix back))
        {
            return;
        }

        var path = new GraphicsPathBuilder();
        for (int i = 0; i < corners.Length; i++)
        {
            PdfPoint corner = corners[i];
            (double x0, double y0) = Outwards(corner, corners[(i + 3) % 4]);
            (double x1, double y1) = Outwards(corner, corners[(i + 1) % 4]);
            PdfPoint point = back.Transform(corner.X + x0 + x1, corner.Y + y0 + y1);
            var vector = new Vector2((float)point.X, (float)point.Y);
            if (!float.IsFinite(vector.X) || !float.IsFinite(vector.Y))
            {
                return;
            }

            _ = i == 0 ? path.MoveTo(vector) : path.LineTo(vector);
        }

        builder.FillPath(builder.AddPath(path.Close().ToPath()), builder.AddPaint(new SolidPaint(MarkWriter.ToColor(color))));
    }
}
