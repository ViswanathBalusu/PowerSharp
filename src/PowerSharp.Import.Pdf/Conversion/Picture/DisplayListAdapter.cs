// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using PowerSharp.Formats;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Import.Pdf.Color;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Diagnostics;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Images;
using PowerSharp.Import.Pdf.Paint;
using PowerSharp.Import.Pdf.Text;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using GraphicsPath = PowerSharp.Graphics.Paths.Path;
using GraphicsPathBuilder = PowerSharp.Graphics.Paths.PathBuilder;

namespace PowerSharp.Import.Pdf.Conversion.Picture;

/// <summary>
/// Turns the marks of a page into a display list (spec 31 section 7, RR-IMP-001). Stroke adjustment, flatness, overprint and rendering intents have no effect
/// (RR-IMP-005).
/// </summary>
/// <param name="images">The images of the document, with the blob store that the rasterizer reads.</param>
/// <param name="guard">Receives PS3110 and PS3112.</param>
internal sealed class DisplayListAdapter(ImageStore images, LimitGuard guard)
{
    private const double PointsPerInch = 72;

    /// <summary>Converts marks.</summary>
    /// <param name="marks">The marks in painting order.</param>
    /// <param name="toList">The matrix from page space to the display list, y down.</param>
    /// <param name="size">The size of the display list in points.</param>
    /// <param name="dpi">The resolution at which it will be drawn, on which the interpolation of images and the size of flat patches depend.</param>
    /// <param name="background">The color behind the marks, or <see langword="null"/> for none.</param>
    /// <returns>The display list.</returns>
    public DisplayList Convert(IReadOnlyList<PageMark> marks, in PdfMatrix toList, SizeF size, double dpi, ColorF? background = null)
    {
        ArgumentNullException.ThrowIfNull(marks);
        double scale = dpi / PointsPerInch;
        while (true)
        {
            try
            {
                var builder = new DisplayListBuilder(size, background: background);
                var shared = new SharedResources(images, guard);
                new MarkWriter(shared, builder, toList, new PdfMatrix(scale, 0, 0, scale, 0, 0), new PdfRectangle(0, 0, size.Width, size.Height)).Write(marks, null);
                return builder.Build();
            }
            catch (ResourceLimitExceededException) when (marks.Count > 0)
            {
                // The page has more than a display list can hold. The marks at its end are left out, like those beyond the limit of operators.
                guard.Aggregator?.Report(DiagnosticDescriptors.PdfLimitReached);
                marks = [.. marks.Take(marks.Count / 2)];
            }
        }
    }
}

/// <summary>What the writers of a page and of its sub-lists share.</summary>
/// <param name="images">The images.</param>
/// <param name="guard">Receives diagnostics.</param>
internal sealed class SharedResources(ImageStore images, LimitGuard guard)
{
    /// <summary>Gets the images.</summary>
    public ImageStore Images { get; } = images;

    /// <summary>Gets the guard.</summary>
    public LimitGuard Guard { get; } = guard;

    /// <summary>Gets the sub-lists of soft masks, cells of patterns and glyphs by what they were made from. Each is used in one space only.</summary>
    public Dictionary<object, SubListId> SubLists { get; } = new(ReferenceEqualityComparer.Instance);

    /// <summary>Gets or sets the number of flat patches that the shadings of the page may still use.</summary>
    public int Patches { get; set; } = ShadingAdapter.MaxPatches;
}

/// <summary>Writes marks into one builder: the page or a sub-list.</summary>
/// <param name="shared">What is shared by the page.</param>
/// <param name="builder">The builder.</param>
/// <param name="toList">The matrix from the space of the marks to that of the list.</param>
/// <param name="toDevice">The matrix from the list to pixels.</param>
/// <param name="area">The part of the list that can be seen.</param>
internal sealed class MarkWriter(SharedResources shared, DisplayListBuilder builder, PdfMatrix toList, PdfMatrix toDevice, PdfRectangle area)
{
    private const double SimilarityTolerance = 1e-4;
    private const double MinDashLength = 1e-3;
    private const double MaxCoordinate = 1e7;
    private const int MaxOverlaps = 8;
    private const double DownscaleForHighQuality = 2;

    private static readonly PdfRgb s_placeholder = new(0xBF, 0xBF, 0xBF);

    /// <summary>Draws a shape with a paint in the space that the builder is in.</summary>
    /// <param name="target">The builder: that of the marks, or of a mask.</param>
    /// <param name="paint">The paint.</param>
    internal delegate void ShapeDrawer(DisplayListBuilder target, PaintId paint);

    /// <summary>Writes marks.</summary>
    /// <param name="marks">The marks.</param>
    /// <param name="outer">The clip that is in force already.</param>
    public void Write(IReadOnlyList<PageMark> marks, ClipChain? outer)
    {
        List<ClipChain> open = [];
        foreach (PageMark mark in marks)
        {
            shared.Guard.Tick();
            if (mark.Clip?.IsEmpty == true)
            {
                continue;
            }

            Align(open, mark.Clip, outer);
            switch (mark)
            {
                case PathMark path:
                    WritePath(path);
                    break;

                case ImageMark image:
                    WriteImage(image);
                    break;

                case ShadingMark shading:
                    WriteShading(shading);
                    break;

                case TextMark text:
                    WriteText(text);
                    break;

                case GroupMark group:
                    bool layer = OpenLayer(group, group.Alpha, group.IsIsolated);
                    Write(group.Marks, group.Clip);
                    CloseLayer(layer);
                    break;
            }
        }

        Align(open, outer, outer);
    }

    /// <summary>Makes a path of the display list.</summary>
    /// <param name="path">The path.</param>
    /// <param name="matrix">The matrix to the space of the command.</param>
    /// <returns>The path, or <see langword="null"/> when its coordinates are far outside of every page.</returns>
    public static GraphicsPath? ToPath(PdfPath path, in PdfMatrix matrix)
    {
        var result = new GraphicsPathBuilder();
        int next = 0;
        foreach (PdfPathVerb verb in path.Verbs)
        {
            int count = verb switch { PdfPathVerb.Close => 0, PdfPathVerb.Cubic => 3, _ => 1 };
            for (int i = 0; i < count; i++)
            {
                PdfPoint point = matrix.Transform(path.Points[next + i]);
                if (!(Math.Abs(point.X) <= MaxCoordinate && Math.Abs(point.Y) <= MaxCoordinate))
                {
                    return null;
                }
            }

            _ = verb switch
            {
                PdfPathVerb.Move => result.MoveTo(Vector(matrix, path.Points[next])),
                PdfPathVerb.Line => result.LineTo(Vector(matrix, path.Points[next])),
                PdfPathVerb.Cubic => result.CubicTo(Vector(matrix, path.Points[next]), Vector(matrix, path.Points[next + 1]), Vector(matrix, path.Points[next + 2])),
                _ => result.Close(),
            };
            next += count;
        }

        return result.ToPath();
    }

    /// <summary>Converts a matrix.</summary>
    /// <param name="matrix">The matrix.</param>
    /// <returns>The same matrix in single precision.</returns>
    public static Matrix3x2 ToMatrix(in PdfMatrix matrix)
    {
        return new Matrix3x2((float)matrix.A, (float)matrix.B, (float)matrix.C, (float)matrix.D, (float)matrix.E, (float)matrix.F);
    }

    /// <summary>Converts a color.</summary>
    /// <param name="color">The color.</param>
    /// <param name="alpha">The opacity.</param>
    /// <returns>The color with the opacity.</returns>
    public static ColorF ToColor(PdfRgb color, double alpha = 1)
    {
        return new ColorF(color.R / 255f, color.G / 255f, color.B / 255f, (float)Math.Clamp(alpha, 0, 1));
    }

    /// <summary>Draws a shape with any paint.</summary>
    /// <param name="paint">The paint.</param>
    /// <param name="alpha">The opacity.</param>
    /// <param name="toCommand">The matrix from the list to the space in which <paramref name="draw"/> runs.</param>
    /// <param name="bounds">A rectangle of the list that contains the shape.</param>
    /// <param name="draw">Draws the shape.</param>
    /// <param name="clip">The area of the shape as a clip in the space of the list, or <see langword="null"/> when it is not known, as for lines.</param>
    /// <param name="rule">The rule of <paramref name="clip"/>.</param>
    public void PaintShape(PdfPaint paint, double alpha, in PdfMatrix toCommand, in PdfRectangle bounds, ShapeDrawer draw, GraphicsPath? clip = null, PdfFillRule rule = PdfFillRule.NonZero)
    {
        if (paint.Pattern is not { } pattern)
        {
            draw(builder, builder.AddPaint(new SolidPaint(ToColor(paint.Color, alpha))));
            return;
        }

        if (alpha < 1)
        {
            builder.PushLayer(new LayerParams((float)alpha));
        }

        if (pattern.Tiling is { } tiling)
        {
            draw(builder, AddTiling(tiling, pattern.Matrix * toList * toCommand));
        }
        else if (pattern.Shading is { } shading)
        {
            var adapter = new ShadingAdapter(shared, builder, toDevice);
            if (shading.Background is null && shading.Box is null && ShadingAdapter.CreateGradient(shading, pattern.Matrix * toList * toCommand) is { } gradient)
            {
                draw(builder, builder.AddPaint(gradient));
            }
            else if (clip is not null)
            {
                builder.PushClip(builder.AddPath(clip), ToRule(rule));
                adapter.Fill(shading, pattern.Matrix * toList, bounds, withBackground: true);
                builder.PopClip();
            }
            else
            {
                DisplayListBuilder mask = builder.BeginSubList();
                draw(mask, mask.AddPaint(new SolidPaint(new ColorF(0, 0, 0, 1))));
                builder.PushLayer(new LayerParams(1, mask: SoftMask.CreateAlpha(mask.EndSubList())));
                adapter.Fill(shading, pattern.Matrix * toList, bounds, withBackground: true);
                builder.PopLayer();
            }
        }

        if (alpha < 1)
        {
            builder.PopLayer();
        }
    }

    /// <summary>Opens a layer for a mark that needs one.</summary>
    /// <param name="mark">The mark.</param>
    /// <param name="alpha">The opacity of the layer.</param>
    /// <param name="isIsolated">Whether it is blended without what is behind it.</param>
    /// <returns>Whether a layer was opened.</returns>
    public bool OpenLayer(PageMark mark, double alpha, bool isIsolated)
    {
        if (alpha >= 1 && mark.BlendMode == PdfBlendMode.Normal && mark.SoftMask?.Content is null && !(isIsolated && mark is GroupMark))
        {
            return false;
        }

        builder.PushLayer(new LayerParams((float)Math.Clamp(alpha, 0, 1), ToBlend(mark.BlendMode), isIsolated, mask: mark.SoftMask?.Content is { } mask ? AddMask(mask) : null));
        return true;
    }

    /// <summary>Closes the layer of <see cref="OpenLayer"/>.</summary>
    /// <param name="isOpen">What it returned.</param>
    public void CloseLayer(bool isOpen)
    {
        if (isOpen)
        {
            builder.PopLayer();
        }
    }

    /// <summary>Decides how the area and the line of one operator are combined (ISO 32000-2 section 11.7.4.4): the line hides the area under it.</summary>
    /// <param name="mark">The mark.</param>
    /// <param name="hasFill">Whether it has an area.</param>
    /// <param name="stroke">Its line, or <see langword="null"/>.</param>
    /// <returns>The opacities of the layer, the area and the line.</returns>
    public (double Layer, double Fill, double Stroke) GetOpacities(PageMark mark, bool hasFill, PdfStroke? stroke)
    {
        double line = stroke?.Alpha ?? 1;
        if (!hasFill || stroke is null || line >= 1)
        {
            return (1, mark.Alpha, line);
        }

        if (mark.Alpha == line)
        {
            return (line, 1, 1);
        }

        shared.Guard.Aggregator?.Report(DiagnosticDescriptors.PdfTransparencyApproximated);
        return (1, mark.Alpha, line);
    }

    /// <summary>Makes the style of a line.</summary>
    /// <param name="stroke">The line.</param>
    /// <param name="scale">The factor from user space to the space of the command.</param>
    /// <returns>The style, or <see langword="null"/> when it is too wide for any page.</returns>
    public static StrokeStyle? ToStroke(PdfStroke stroke, double scale)
    {
        double width = stroke.Width * scale;
        if (!(width <= MaxCoordinate))
        {
            return null;
        }

        IReadOnlyList<double> lengths = stroke.Dash.Lengths;
        float[] dash = new float[lengths.Count % 2 == 0 ? lengths.Count : lengths.Count * 2];
        for (int i = 0; i < dash.Length; i++)
        {
            // A dash without a length is a dot with round caps; the display list wants a length.
            dash[i] = (float)Math.Clamp(lengths[i % lengths.Count] * scale, MinDashLength, MaxCoordinate);
        }

        return new StrokeStyle(
            (float)width,
            stroke.Cap switch { PdfLineCap.Round => StrokeCap.Round, PdfLineCap.Square => StrokeCap.Square, _ => StrokeCap.Flat },
            stroke.Join switch { PdfLineJoin.Round => StrokeJoin.Round, PdfLineJoin.Bevel => StrokeJoin.Bevel, _ => StrokeJoin.Miter },
            (float)Math.Clamp(stroke.MiterLimit, 1, MaxCoordinate),
            dash,
            (float)Math.Min(stroke.Dash.Phase * scale, MaxCoordinate));
    }

    private static FillRule ToRule(PdfFillRule rule)
    {
        return rule == PdfFillRule.EvenOdd ? FillRule.EvenOdd : FillRule.NonZero;
    }

    private static BlendMode ToBlend(PdfBlendMode mode)
    {
        return mode switch
        {
            PdfBlendMode.Multiply => BlendMode.Multiply,
            PdfBlendMode.Screen => BlendMode.Screen,
            PdfBlendMode.Overlay => BlendMode.Overlay,
            PdfBlendMode.Darken => BlendMode.Darken,
            PdfBlendMode.Lighten => BlendMode.Lighten,
            PdfBlendMode.ColorDodge => BlendMode.ColorDodge,
            PdfBlendMode.ColorBurn => BlendMode.ColorBurn,
            PdfBlendMode.HardLight => BlendMode.HardLight,
            PdfBlendMode.SoftLight => BlendMode.SoftLight,
            PdfBlendMode.Difference => BlendMode.Difference,
            PdfBlendMode.Exclusion => BlendMode.Exclusion,
            PdfBlendMode.Hue => BlendMode.Hue,
            PdfBlendMode.Saturation => BlendMode.Saturation,
            PdfBlendMode.Color => BlendMode.Color,
            PdfBlendMode.Luminosity => BlendMode.Luminosity,
            _ => BlendMode.Normal,
        };
    }

    private static Vector2 Vector(in PdfMatrix matrix, PdfPoint point)
    {
        PdfPoint result = matrix.Transform(point);
        return new Vector2((float)result.X, (float)result.Y);
    }

    private static bool IsSimilarity(in PdfMatrix m)
    {
        double x = (m.A * m.A) + (m.B * m.B);
        double y = (m.C * m.C) + (m.D * m.D);
        double limit = SimilarityTolerance * (x + y);
        return Math.Abs(x - y) <= limit && Math.Abs((m.A * m.C) + (m.B * m.D)) <= limit;
    }

    // Closes the clips that do not contain the next mark, and opens those that it adds. A path that cannot be converted lies around the page.
    private void Align(List<ClipChain> open, ClipChain? clip, ClipChain? outer)
    {
        List<ClipChain> wanted = [];
        for (ClipChain? part = clip; part is not null && part != outer; part = part.Parent)
        {
            wanted.Add(part);
        }

        wanted.Reverse();
        int same = 0;
        while (same < open.Count && same < wanted.Count && open[same] == wanted[same])
        {
            same++;
        }

        for (int i = open.Count - 1; i >= same; i--)
        {
            builder.PopClip();
            open.RemoveAt(i);
        }

        for (int i = same; i < wanted.Count; i++)
        {
            GraphicsPath path = ToPath(wanted[i].Path, toList) ?? ToPath(PdfPath.FromRectangle(area, PdfMatrix.Identity), PdfMatrix.Identity)!;
            builder.PushClip(builder.AddPath(path), ToRule(wanted[i].Rule));
            open.Add(wanted[i]);
        }
    }

    private void WritePath(PathMark mark)
    {
        if (ToPath(mark.Path, toList) is not { } path)
        {
            return;
        }

        (double layerAlpha, double fillAlpha, double strokeAlpha) = GetOpacities(mark, mark.Fill is not null, mark.Stroke);
        bool layer = OpenLayer(mark, layerAlpha, isIsolated: true);
        if (mark.Fill is { } fill)
        {
            PathId id = builder.AddPath(path);
            PaintShape(
                fill, fillAlpha, PdfMatrix.Identity, toList.TransformBounds(mark.Path.Bounds), (target, paint) => target.FillPath(id, paint, ToRule(mark.Rule)), path, mark.Rule);
        }

        if (mark.Stroke is { } stroke)
        {
            WriteLine(mark, path, stroke, strokeAlpha);
        }

        CloseLayer(layer);
    }

    private void WriteLine(PathMark mark, GraphicsPath path, PdfStroke stroke, double alpha)
    {
        PdfMatrix userToList = stroke.Matrix * toList;
        if (stroke.IsHairline || IsSimilarity(userToList))
        {
            if (ToStroke(stroke, userToList.MeanScale) is { } style)
            {
                PathId id = builder.AddPath(path);
                StrokeId line = builder.AddStroke(style);
                PaintShape(stroke.Paint, alpha, PdfMatrix.Identity, area, (target, paint) => target.StrokePath(id, line, paint));
            }
        }
        else if (userToList.TryInvert(out PdfMatrix toUser) && ToPath(mark.Path, toList * toUser) is { } user && ToStroke(stroke, 1) is { } style)
        {
            // The width depends on the direction, so the line is drawn in user space.
            PathId id = builder.AddPath(user);
            StrokeId line = builder.AddStroke(style);
            Matrix3x2 transform = ToMatrix(userToList);
            PaintShape(
                stroke.Paint,
                alpha,
                toUser,
                area,
                (target, paint) =>
                {
                    target.PushTransform(transform);
                    target.StrokePath(id, line, paint);
                    target.PopTransform();
                });
        }
    }

    private void WriteImage(ImageMark mark)
    {
        if (shared.Images.Store(mark) is not { } image)
        {
            return;
        }

        PdfMatrix unit = mark.Matrix * toList;
        if (!(Math.Abs(unit.E) <= MaxCoordinate && Math.Abs(unit.F) <= MaxCoordinate && unit.MeanScale <= MaxCoordinate) || !unit.IsInvertible)
        {
            return;
        }

        bool layer = OpenLayer(mark, 1, isIsolated: true);
        if (image.IsPlaceholder)
        {
            GraphicsPath square = ToPath(PdfPath.FromRectangle(new PdfRectangle(0, 0, 1, 1), unit), PdfMatrix.Identity)!;
            builder.FillPath(builder.AddPath(square), builder.AddPaint(new SolidPaint(ToColor(s_placeholder, mark.Alpha))));
        }
        else
        {
            // The unit square of the display list has its origin at the first row of the image.
            Matrix3x2 transform = ToMatrix(new PdfMatrix(1, 0, 0, -1, 0, 1) * unit);
            PdfMatrix pixels = unit * toDevice;
            double down = Math.Max(
                image.Width / Math.Max(DeterministicMath.Hypot(pixels.A, pixels.B), 1e-9), image.Height / Math.Max(DeterministicMath.Hypot(pixels.C, pixels.D), 1e-9));
            ImageInterpolation interpolation = down > DownscaleForHighQuality ? ImageInterpolation.HighQuality : ImageInterpolation.Bilinear;
            ImageId id = builder.AddImage(ImageResource.CreateRaster(image.Blob, image.Format == Primitives.Imaging.ImageFormat.Jpeg ? ImageFormat.Jpeg : ImageFormat.Png, new PowerSharp.Graphics.Geometry.Size2I(image.Width, image.Height)));
            var whole = new RectangleF(0, 0, 1, 1);
            if (image.Pattern is null)
            {
                builder.DrawImage(id, transform, whole, interpolation, (float)Math.Clamp(mark.Alpha, 0, 1));
            }
            else
            {
                // A stencil through which a pattern is painted.
                DisplayListBuilder stencil = builder.BeginSubList();
                stencil.DrawImage(id, transform, whole, interpolation);
                builder.PushLayer(new LayerParams(1, mask: SoftMask.CreateAlpha(stencil.EndSubList())));
                GraphicsPath square = ToPath(PdfPath.FromRectangle(new PdfRectangle(0, 0, 1, 1), unit), PdfMatrix.Identity)!;
                PathId path = builder.AddPath(square);
                PaintShape(
                    mark.Paint, mark.Alpha, PdfMatrix.Identity, unit.TransformBounds(new PdfRectangle(0, 0, 1, 1)), (target, paint) => target.FillPath(path, paint), square);
                builder.PopLayer();
            }
        }

        CloseLayer(layer);
    }

    private void WriteShading(ShadingMark mark)
    {
        PdfRectangle bounds = mark.Clip is null ? area : toList.TransformBounds(mark.Clip.Bounds).Intersect(area);
        if (bounds.IsEmpty)
        {
            return;
        }

        bool layer = OpenLayer(mark, mark.Alpha, isIsolated: true);
        new ShadingAdapter(shared, builder, toDevice).Fill(mark.Shading, mark.Matrix * toList, bounds, withBackground: false);
        CloseLayer(layer);
    }

    private void WriteText(TextMark mark)
    {
        if (mark.IsInvisible)
        {
            return;
        }

        if (mark.Font is not Fonts.Type3Font)
        {
            new GlyphRunAdapter(this, builder, toList, area).Write(mark);
            return;
        }

        bool layer = OpenLayer(mark, mark.Alpha, isIsolated: true);
        foreach (TextGlyph glyph in mark.Glyphs)
        {
            if (glyph.Drawing is { Marks.Count: > 0 } drawing)
            {
                PdfMatrix place = mark.GetGlyphMatrix(glyph) * toList;
                if (!shared.SubLists.TryGetValue(drawing, out SubListId id))
                {
                    DisplayListBuilder content = builder.BeginSubList();
                    PdfRectangle visible = place.TryInvert(out PdfMatrix back) ? back.TransformBounds(area) : area;
                    new MarkWriter(shared, content, PdfMatrix.Identity, place * toDevice, visible).Write(drawing.Marks, null);
                    id = content.EndSubList();
                    shared.SubLists.Add(drawing, id);
                }

                builder.DrawList(id, ToMatrix(place));
            }
        }

        CloseLayer(layer);
    }

    private SoftMask AddMask(PdfMaskContent mask)
    {
        if (!shared.SubLists.TryGetValue(mask, out SubListId id))
        {
            DisplayListBuilder content = builder.BeginSubList();
            new MarkWriter(shared, content, toList, toDevice, area).Write(mask.Content.Marks, null);
            id = content.EndSubList();
            shared.SubLists.Add(mask, id);
        }

        return mask.IsLuminosity ? SoftMask.CreateLuminosity(id, ToColor(mask.Backdrop), mask.Transfer) : SoftMask.CreateAlpha(id, mask.Transfer);
    }

    // The tile is one step large. A cell that is larger than its step reaches into the next tiles, so the tile shows its neighbors too.
    private PaintId AddTiling(TilingPattern tiling, in PdfMatrix matrix)
    {
        if (!shared.SubLists.TryGetValue(tiling, out SubListId id))
        {
            DisplayListBuilder cell = builder.BeginSubList();
            new MarkWriter(shared, cell, PdfMatrix.Identity, matrix * toDevice, tiling.Box).Write(tiling.Cell.Marks, null);
            id = cell.EndSubList();
            int columns = CountOverlaps(tiling.Box.Width, tiling.XStep);
            int rows = CountOverlaps(tiling.Box.Height, tiling.YStep);
            if (columns + rows > 0)
            {
                DisplayListBuilder tile = builder.BeginSubList();
                for (int row = rows; row >= 0; row--)
                {
                    for (int column = columns; column >= 0; column--)
                    {
                        tile.DrawList(id, Matrix3x2.CreateTranslation((float)(-column * tiling.XStep), (float)(-row * tiling.YStep)));
                    }
                }

                id = tile.EndSubList();
            }

            shared.SubLists.Add(tiling, id);
        }

        var rect = new RectangleF((float)tiling.Box.X0, (float)tiling.Box.Y0, (float)tiling.XStep, (float)tiling.YStep);
        return builder.AddPaint(PatternPaint.FromSubList(id, rect, ToMatrix(matrix)));
    }

    private int CountOverlaps(double size, double step)
    {
        double count = Math.Ceiling((size / step) - 1e-6) - 1;
        if (count > MaxOverlaps)
        {
            shared.Guard.Aggregator?.Report(DiagnosticDescriptors.PdfPaintApproximated);
        }

        return (int)Math.Clamp(count, 0, MaxOverlaps);
    }
}
