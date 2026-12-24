// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using PowerSharp.Export.Pdf.Content;
using PowerSharp.Export.Pdf.Images;
using PowerSharp.Export.Pdf.Transparency;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paints.Evaluation;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Geometry;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Pdf.Reuse;

/// <summary>Where the copies of an image paint go, in the space of the paint.</summary>
/// <param name="Origin">The top left corner of the first copy.</param>
/// <param name="Size">The size of one copy.</param>
/// <param name="Columns">The copies of one period across: 2 when every other copy is mirrored.</param>
/// <param name="Rows">The copies of one period down.</param>
internal readonly record struct ImagePaintLayout(Vector2 Origin, Vector2 Size, int Columns, int Rows)
{
    /// <summary>Gets the tile that repeats, in the space of the pattern.</summary>
    public RectangleF Period => new(0f, 0f, Size.X * Columns, Size.Y * Rows);

    /// <summary>Gets the matrix from the unit square to a copy, mirrored where the column or row is odd.</summary>
    /// <param name="column">The column, 0 or 1.</param>
    /// <param name="row">The row, 0 or 1.</param>
    /// <returns>The matrix into the space of the pattern, whose origin is <see cref="Origin"/>.</returns>
    public Matrix3x2 Cell(int column, int row)
    {
        bool mirrorX = column == 1;
        bool mirrorY = row == 1;
        return new Matrix3x2(
            mirrorX ? -Size.X : Size.X,
            0f,
            0f,
            mirrorY ? -Size.Y : Size.Y,
            (column + (mirrorX ? 1 : 0)) * Size.X,
            (row + (mirrorY ? 1 : 0)) * Size.Y);
    }
}

/// <summary>
/// Image paints (spec 27 FR-PDF-133, SR-PDF-046): tiled and mirrored modes are tiling patterns with one, two or four copies of the image;
/// a paint that does not tile is drawn once, clipped to the shape.
/// </summary>
internal sealed class ImagePaintWriter
{
    // The step of the pattern of a paint that does not tile, which a stroke needs: far beyond the size of a page.
    private const float SingleStep = 30_000f;

    private readonly PdfObjectWriter _objects;
    private readonly PdfStreamWriter _streams;
    private readonly PdfContentWriterSettings _settings;
    private readonly PdfStreamFilter _filter;
    private readonly PageTransparencyTracker? _transparency;
    private readonly Dictionary<(int Image, ImagePaintLayout Layout, PdfMatrix Matrix, bool Single), int> _patterns = [];

    public ImagePaintWriter(PdfObjectWriter objects, PdfStreamWriter streams, PdfContentWriterSettings settings, PdfStreamFilter filter, PageTransparencyTracker? transparency)
    {
        _objects = objects;
        _streams = streams;
        _settings = settings with { OpacityStates = null };
        _filter = filter;
        _transparency = transparency;
    }

    /// <summary>Gets the number of patterns written.</summary>
    public int PatternCount => _patterns.Count;

    /// <summary>Places the copies of a paint over the box of a shape, as the rasterizer does.</summary>
    /// <param name="paint">The paint.</param>
    /// <param name="image">The picture of the paint.</param>
    /// <param name="shape">The box of the path in the current space.</param>
    /// <param name="layout">The copies.</param>
    /// <returns><see langword="false"/> when the paint draws nothing.</returns>
    public static bool TryLayout(ImagePaint paint, ImageResource image, RectangleF shape, out ImagePaintLayout layout)
    {
        layout = default;
        if (!Matrix3x2.Invert(paint.Transform, out Matrix3x2 toPaint))
        {
            return false;
        }

        var corner1 = Vector2.Transform(new Vector2(shape.Left, shape.Top), toPaint);
        var corner2 = Vector2.Transform(new Vector2(shape.Right, shape.Top), toPaint);
        var corner3 = Vector2.Transform(new Vector2(shape.Right, shape.Bottom), toPaint);
        var corner4 = Vector2.Transform(new Vector2(shape.Left, shape.Bottom), toPaint);
        var min = Vector2.Min(Vector2.Min(corner1, corner2), Vector2.Min(corner3, corner4));
        var max = Vector2.Max(Vector2.Max(corner1, corner2), Vector2.Max(corner3, corner4));
        SizeF natural = ImagePaintEvaluator.GetNaturalSize(image);
        var box = new RectangleF(min.X, min.Y, max.X - min.X, max.Y - min.Y);
        if (!natural.IsFinite || natural.IsEmpty || !box.IsFinite)
        {
            return false;
        }

        var mapping = new TileMapping(paint.TileMode, paint.Alignment, box, natural, paint.ScaleX, paint.ScaleY);
        var size = new Vector2((float)mapping.TileWidth, (float)mapping.TileHeight);
        layout = new ImagePaintLayout(
            new Vector2((float)mapping.OriginX, (float)mapping.OriginY),
            size,
            mapping.XAddressing == TileAddressing.Mirror ? 2 : 1,
            mapping.YAddressing == TileAddressing.Mirror ? 2 : 1);
        return size.X >= 1e-3f && size.Y >= 1e-3f && float.IsFinite(size.X) && float.IsFinite(size.Y);
    }

    /// <summary>Gets the pattern of a paint and names it in the resources.</summary>
    /// <param name="page">The page that holds the picture.</param>
    /// <param name="paint">The paint.</param>
    /// <param name="image">The picture.</param>
    /// <param name="layout">The copies, from <see cref="TryLayout"/>.</param>
    /// <param name="current">The matrix from the current space to the default space of the content stream.</param>
    /// <param name="pictures">The pictures of the document.</param>
    /// <param name="forms">The Form XObjects, for vector pictures.</param>
    /// <param name="depth">The nesting depth.</param>
    /// <param name="resources">The resources of the content stream.</param>
    /// <param name="ct">A token that cancels the work.</param>
    /// <param name="placement">Where the content stream is, or <see langword="null"/> when that is not known.</param>
    /// <returns>The name, or <see langword="null"/> when the paint draws nothing.</returns>
    public string? Use(
        DisplayList page,
        ImagePaint paint,
        ImageResource image,
        in ImagePaintLayout layout,
        in PdfMatrix current,
        PdfPictureWriter pictures,
        FormXObjectRegistry? forms,
        int depth,
        PdfResourceScope resources,
        CancellationToken ct,
        StreamPlacement? placement = null)
    {
        Matrix3x2 toCurrent = Matrix3x2.CreateTranslation(layout.Origin) * paint.Transform;

        // FR-PDF-130: the matrix of a pattern maps to the default space of the content stream that uses it.
        PdfMatrix matrix = PdfMatrix.From(toCurrent).Then(current);
        if (matrix.A * matrix.D == matrix.B * matrix.C)
        {
            return null;
        }

        var inside = new PdfResourceScope();
        var copies = new List<(string Name, Matrix3x2 Cell)>();
        int key = 0;
        for (int row = 0; row < layout.Rows; row++)
        {
            for (int column = 0; column < layout.Columns; column++)
            {
                Matrix3x2 cell = layout.Cell(column, row);
                if (image.VectorContent is { } vector)
                {
                    StreamPlacement form = (placement ?? StreamPlacement.Unknown)
                        .Inside(PdfMatrix.From(VectorImage.DestinationTransform(image, cell)).Then(matrix), isShared: true);
                    if (forms is null || !forms.TryUse(page, vector, depth + 1, inside, ct, out string? name, form, always: true))
                    {
                        return null;
                    }

                    _ = inside.TryGetObject(PdfResourceKind.Form, name!, out key);
                    copies.Add((name!, VectorImage.DestinationTransform(image, cell)));
                }
                else
                {
                    var unit = new RectangleF(0f, 0f, 1f, 1f);
                    if (!pictures.TryUse(current, image, cell * toCurrent, unit, ImageInterpolation.Bilinear, out key))
                    {
                        return null;
                    }

                    copies.Add((inside.Use(PdfResourceKind.Image, key), ImagePlacementWriter.Matrix(cell, unit)));
                }
            }
        }

        bool single = paint.TileMode == ImageTileMode.None;
        if (!_patterns.TryGetValue((key, layout, matrix, single), out int number))
        {
            number = Write(layout, matrix, single, image.VectorContent is not null, copies, inside);
            _patterns.Add((key, layout, matrix, single), number);
            if (_transparency?.Uses(inside) == true)
            {
                _transparency.MarkTransparent(number);
            }
        }

        return resources.Use(PdfResourceKind.Pattern, number);
    }

    private int Write(in ImagePaintLayout layout, PdfMatrix matrix, bool single, bool clip, List<(string Name, Matrix3x2 Cell)> copies, PdfResourceScope inside)
    {
        int number = _objects.AllocateObjectNumber();
        using var buffer = new PooledBufferWriter(256);
        var content = new PdfContentWriter(buffer, _settings);
        foreach ((string name, Matrix3x2 cell) in copies)
        {
            // A vector picture is drawn in its own coordinates and can reach outside its cell.
            bool clipped = clip && content.TrySaveState();
            if (content.TryPushTransform(cell))
            {
                ImagePlacementWriter.WriteDo(content, name);
                content.PopTransform();
            }

            if (clipped)
            {
                content.RestoreState();
            }
        }

        content.Finish();
        var period = new Vector2(layout.Size.X * layout.Columns, layout.Size.Y * layout.Rows);
        Vector2 step = single ? new Vector2(SingleStep, SingleStep) : period;
        _ = _streams.Write(number, buffer.WrittenSpan, _filter, (period, step, matrix, inside), WriteEntries);
        return number;
    }

    private static void WriteEntries(PdfValueWriter values, (Vector2 Box, Vector2 Step, PdfMatrix Matrix, PdfResourceScope Resources) pattern)
    {
        values.WriteName("Type"u8);
        values.WriteName("Pattern"u8);
        values.WriteName("PatternType"u8);
        values.WriteInteger(1);
        values.WriteName("PaintType"u8);
        values.WriteInteger(1);
        values.WriteName("TilingType"u8);
        values.WriteInteger(1);
        values.WriteName("BBox"u8);
        values.BeginArray();
        values.WriteReal(0);
        values.WriteReal(0);
        values.WriteReal(pattern.Box.X);
        values.WriteReal(pattern.Box.Y);
        values.EndArray();
        values.WriteName("XStep"u8);
        values.WriteReal(pattern.Step.X);
        values.WriteName("YStep"u8);
        values.WriteReal(pattern.Step.Y);
        values.WriteName("Matrix"u8);
        values.BeginArray();
        PdfMatrix matrix = pattern.Matrix;
        values.WriteReal(matrix.A);
        values.WriteReal(matrix.B);
        values.WriteReal(matrix.C);
        values.WriteReal(matrix.D);
        values.WriteReal(matrix.E);
        values.WriteReal(matrix.F);
        values.EndArray();
        values.WriteName("Resources"u8);
        pattern.Resources.Write(values);
    }
}
