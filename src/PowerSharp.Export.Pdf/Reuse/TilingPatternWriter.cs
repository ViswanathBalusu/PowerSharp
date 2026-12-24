// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Threading;
using PowerSharp.Export.Pdf.Content;
using PowerSharp.Export.Pdf.Images;
using PowerSharp.Export.Pdf.Transparency;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Export.Pdf.Reuse;

/// <summary>
/// Writes <see cref="PatternPaint"/> as colored tiling patterns (spec 27 FR-PDF-130, FR-PDF-132, FR-PDF-135, SR-PDF-045; ISO 32000-2
/// section 8.7.3), one pattern object for each distinct paint at each distinct effective matrix, and names it in the resources of the
/// content that paints with it.
/// </summary>
/// <remarks>
/// <para>
/// <b>The pattern.</b> The dictionary is <c>/Type /Pattern /PatternType 1 /PaintType 1 /TilingType 1</c> with the tile rectangle as
/// <c>/BBox</c> and its width and height as <c>/XStep</c> and <c>/YStep</c> (SR-PDF-045), and the tile sub-list, drawn in tile space, as the
/// content stream: the commands are those of a page without its flip, because the matrix below carries the flip of the page. The pattern
/// has resources of its own and names nothing of its parent (FR-PDF-135); like a Form XObject it starts from an unknown graphics state, so
/// its content writer writes every state operator it needs. Values are rounded to 1/10,000 as everything else (FR-PDF-030); the box and
/// the steps come from the same rounded numbers, so the box is exactly one step wide and high.
/// </para>
/// <para>
/// <b>The matrix.</b> A pattern matrix maps pattern space to the default coordinate space of the content stream that names the pattern
/// (ISO 32000-2 section 8.7.3.1), not to the space at the point of use. The caller therefore gives the <i>effective matrix</i>: the paint
/// transform, which maps tile space to the space of the command, followed by the current transformation matrix at the point of use relative
/// to the start of the content stream (<see cref="PdfContentWriter.CurrentTransform"/>; on a page it includes the flip, in a Form XObject
/// or pattern it starts from the identity). That is <c>/Matrix</c>, rounded to 1/10,000.
/// </para>
/// <para>
/// <b>Interning.</b> The pattern depends on the paint and on the effective matrix, because the matrix depends on the CTM (FR-PDF-132). The
/// key is the tile source (the identity of the tile sub-list as <see cref="FormXObjectRegistry"/> keys sub-lists, so a sub-list that several
/// pages hold as one object is one source), the tile rectangle and the six rounded matrix entries, so equal text in the file means one
/// object, however many pages and Form XObjects paint with it. The object is numbered at its first use and written at once, like a Form
/// XObject, so no other object may be open when <see cref="TryUse"/> is called, which holds while pages are emitted.
/// </para>
/// <para>
/// <b>Image tiles.</b> The content of a pattern with an image tile draws the image over the tile rectangle: a raster image as the image XObject
/// of the <see cref="PdfPictureWriter"/> of the document (S27.08), with the size, interpolation, colors and soft mask of every other picture,
/// and a vector image as its Form XObject, which the box clips. The tile source of the key is the number of that object.
/// </para>
/// <para>
/// <b>What is not drawn.</b> A matrix that is not invertible once rounded draws nothing (FR-DLS-037), nor does an image tile smaller than a
/// pixel (<c>PS2715</c>), and <see cref="TryUse"/> says so. A tile that rounds to no width or height throws
/// <see cref="NotSupportedException"/>; the <see cref="PatternIslandWriter"/> of the document draws such fills before they get here. So does an image tile in a document without a materializer. A tile sub-list
/// that paints with a pattern whose tile is itself, directly or through other patterns, is damaged and throws <see cref="InvalidOperationException"/>.
/// </para>
/// <para>An instance is not thread-safe.</para>
/// </remarks>
internal sealed class TilingPatternWriter
{
    private const int InitialPatternCapacity = 1024;
    private const double Units = 10_000;

    private readonly PdfObjectWriter _objects;
    private readonly PdfStreamWriter _streams;
    private readonly PdfContentWriterSettings _settings;
    private readonly PdfStreamFilter _filter;
    private readonly FormXObjectRegistry? _forms;
    private readonly Func<PdfResourceScope, OpacityStateBinding?>? _opacityStates;
    private readonly Dictionary<PatternKey, int> _patterns = [];
    private readonly List<object> _active = [];
    private int _clampedValues;

    /// <summary>Creates a writer.</summary>
    /// <param name="objects">The object layer that numbers the patterns.</param>
    /// <param name="streams">The stream writer that writes them.</param>
    /// <param name="contentSettings">The settings of the content writer of the pages; the tile content uses them with an inherited graphics state.</param>
    /// <param name="filter">The filter of the tile content, as for page content.</param>
    /// <param name="forms">The registry of the Form XObjects, which the tile content may draw and whose sub-list identities name the tiles, or <see langword="null"/> to inline every sub-list.</param>
    /// <param name="opacityStates">Binds the ExtGState registry of the document to the resource scope of one pattern (T27.04.01), or <see langword="null"/> when colors with an alpha below 1 are not supported yet; the binding of the page is never passed on (FR-PDF-135).</param>
    /// <exception cref="ArgumentNullException"><paramref name="objects"/>, <paramref name="streams"/> or <paramref name="contentSettings"/> is <see langword="null"/>.</exception>
    public TilingPatternWriter(
        PdfObjectWriter objects,
        PdfStreamWriter streams,
        PdfContentWriterSettings contentSettings,
        PdfStreamFilter filter,
        FormXObjectRegistry? forms = null,
        Func<PdfResourceScope, OpacityStateBinding?>? opacityStates = null)
    {
        ArgumentNullException.ThrowIfNull(objects);
        ArgumentNullException.ThrowIfNull(streams);
        ArgumentNullException.ThrowIfNull(contentSettings);
        _objects = objects;
        _streams = streams;
        _settings = contentSettings with { InheritsGraphicsState = true, OpacityStates = null };
        _filter = filter;
        _forms = forms;
        _opacityStates = opacityStates;
    }

    /// <summary>Gets or sets the writer of the layer groups (T27.05.02) that the tile content uses; <see langword="null"/> refuses layers that need a group there.</summary>
    public LayerWriter? Layers { get; set; }

    /// <summary>Gets or sets the tracker that learns which patterns have transparency in their tile (T27.05.04, FR-PDF-098); <see langword="null"/> when the document does not track the page groups.</summary>
    public PageTransparencyTracker? Transparency { get; set; }

    /// <summary>Gets the number of tiling patterns written so far.</summary>
    public int PatternCount => _patterns.Count;

    /// <summary>Returns the number of real values that were clamped to the real limit of the profile since the last call, for <c>PS2706</c>, tile content included.</summary>
    /// <returns>The count; it starts again at zero.</returns>
    public int TakeClampedValueCount()
    {
        int count = _clampedValues;
        _clampedValues = 0;
        return count;
    }

    /// <summary>
    /// Asks for the pattern of a paint that is about to be painted: writes it if this paint and matrix are new, and names it in the
    /// resources of the content that paints with it.
    /// </summary>
    /// <param name="page">The page that holds the tile sub-list or tile image in its resources.</param>
    /// <param name="paint">The paint.</param>
    /// <param name="matrix">The effective matrix: the paint transform times the current transformation matrix at the point of use, relative to the start of the content stream that names the pattern.</param>
    /// <param name="depth">The number of sub-lists around the paint, which limits the nesting of the tile content.</param>
    /// <param name="resources">The resources of the page, Form XObject or pattern that paints with it.</param>
    /// <param name="ct">Checked between the commands of the tile.</param>
    /// <param name="name">Receives the resource name for <c>scn</c>, such as <c>P1</c>, or <see langword="null"/> when nothing is drawn.</param>
    /// <param name="placement">Where the content stream that names the pattern is, or <see langword="null"/> when that is not known.</param>
    /// <returns><see langword="true"/> when the pattern is written and <paramref name="name"/> names it; <see langword="false"/> when the paint draws nothing, because the matrix cannot be inverted or an image tile is missing or too small to be seen.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="page"/>, <paramref name="paint"/> or <paramref name="resources"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">Tile content nests deeper than <see cref="PdfPageEmitter.MaxSubListDepth"/>.</exception>
    /// <exception cref="InvalidOperationException">Another object is open, or the tile of a pattern paints with itself.</exception>
    /// <exception cref="NotSupportedException">The tile is too small to write or an image without a materializer for its pixels, or its content uses a construct whose writer belongs to a later story.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was canceled.</exception>
    public bool TryUse(DisplayList page, PatternPaint paint, in PdfMatrix matrix, int depth, PdfResourceScope resources, CancellationToken ct, out string? name, StreamPlacement? placement = null)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(paint);
        ArgumentNullException.ThrowIfNull(resources);
        name = null;
        long[] entries = Quantize(matrix);
        Int128 determinant = ((Int128)entries[0] * entries[3]) - ((Int128)entries[1] * entries[2]);
        if (determinant == 0)
        {
            return false;
        }

        StreamPlacement inside = (placement ?? StreamPlacement.Unknown).Inside(matrix, isShared: true);
        if (paint.TileSubList is not { } tile)
        {
            return TryUseImage(page, paint, matrix, entries, depth, inside, resources, ct, out name);
        }

        object source = _forms is not null ? _forms.KeyOf(page, tile) : page.Resources.SubLists[tile];
        PatternKey key = new(source, paint.TileRect, entries[0], entries[1], entries[2], entries[3], entries[4], entries[5]);
        if (!_patterns.TryGetValue(key, out int number))
        {
            number = Write(page, tile, source, paint.TileRect, entries, depth, inside, ct);
            _patterns.Add(key, number);
        }

        name = resources.Use(PdfResourceKind.Pattern, number);
        return true;
    }

    // FR-PDF-130: the image over the tile rectangle, drawn once in each tile. The image is asked for at every use, because the size that it is
    // written with depends on all of them.
    private bool TryUseImage(DisplayList page, PatternPaint paint, in PdfMatrix matrix, long[] entries, int depth, in StreamPlacement pattern, PdfResourceScope resources, CancellationToken ct, out string? name)
    {
        name = null;
        if (Layers?.Islands?.Images is not { } pictures)
        {
            throw new NotSupportedException("A pattern paint with an image tile needs the image XObjects of S27.08 with a materializer for its pixels.");
        }

        if (!page.Resources.Images.TryGet(paint.TileImage!.Value, out object? resource) || resource is not ImageResource image)
        {
            return false;
        }

        RectangleF rect = paint.TileRect;
        long[] box = Box(rect);
        var cell = new Matrix3x2(rect.Width, 0f, 0f, rect.Height, rect.X, rect.Y);
        PdfResourceScope inside = new();
        int tile;
        string tileName;
        Matrix3x2 placement;
        if (image.VectorContent is { } vector)
        {
            if (_forms is null)
            {
                throw new NotSupportedException("A pattern paint with a vector image tile needs the Form XObjects of T27.07.01.");
            }

            var toPattern = PdfMatrix.From(VectorImage.DestinationTransform(image, cell));
            _ = _forms.TryUse(page, vector, depth + 1, inside, ct, out string? form, pattern.Inside(toPattern, isShared: true), always: true);
            tileName = form!;
            _ = inside.TryGetObject(PdfResourceKind.Form, tileName, out tile);
            placement = VectorImage.DestinationTransform(image, cell);
        }
        else
        {
            var unit = new RectangleF(0f, 0f, 1f, 1f);
            if (!pictures.TryUse(matrix, image, cell, unit, ImageInterpolation.Bilinear, out tile))
            {
                return false;
            }

            tileName = inside.Use(PdfResourceKind.Image, tile);
            placement = ImagePlacementWriter.Matrix(cell, unit);
        }

        PatternKey key = new(new ImageTile(tile), rect, entries[0], entries[1], entries[2], entries[3], entries[4], entries[5]);
        if (!_patterns.TryGetValue(key, out int number))
        {
            number = _objects.AllocateObjectNumber();
            using PooledBufferWriter buffer = new(InitialPatternCapacity);
            PdfContentWriter content = new(buffer, _settings);
            if (content.TryPushTransform(placement))
            {
                ImagePlacementWriter.WriteDo(content, tileName);
                content.PopTransform();
            }

            content.Finish();
            WritePattern(number, content, buffer, box, entries, inside);
            _patterns.Add(key, number);
        }

        name = resources.Use(PdfResourceKind.Pattern, number);
        return true;
    }

    // Rounded to 1/10,000 like every real of the file, after the clamp of the profile, as the entries are written.
    private long[] Quantize(in PdfMatrix matrix)
    {
        return
        [
            ToUnits(matrix.A),
            ToUnits(matrix.B),
            ToUnits(matrix.C),
            ToUnits(matrix.D),
            ToUnits(matrix.E),
            ToUnits(matrix.F),
        ];
    }

    private long ToUnits(double value)
    {
        double limit = _settings.MaxRealMagnitude;
        if (double.IsNaN(value))
        {
            _clampedValues++;
            return 0;
        }

        if (Math.Abs(value) > limit)
        {
            _clampedValues++;
            value = Math.CopySign(limit, value);
        }

        return (long)Math.Round(value * Units, MidpointRounding.AwayFromZero);
    }

    private static void WriteEntries(PdfValueWriter values, (long[] Box, long[] Matrix, PdfResourceScope Resources) pattern)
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
        long[] box = pattern.Box;
        values.WriteReal(box[0] / Units);
        values.WriteReal(box[1] / Units);
        values.WriteReal((box[0] + box[2]) / Units);
        values.WriteReal((box[1] + box[3]) / Units);
        values.EndArray();
        values.WriteName("XStep"u8);
        values.WriteReal(box[2] / Units);
        values.WriteName("YStep"u8);
        values.WriteReal(box[3] / Units);
        values.WriteName("Matrix"u8);
        values.BeginArray();
        foreach (long entry in pattern.Matrix)
        {
            values.WriteReal(entry / Units);
        }

        values.EndArray();
        values.WriteName("Resources"u8);
        pattern.Resources.Write(values);
    }

    private int Write(DisplayList page, SubListId tile, object source, in RectangleF rect, long[] matrix, int depth, StreamPlacement placement, CancellationToken ct)
    {
        if (depth > PdfPageEmitter.MaxSubListDepth)
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture, $"Pattern tiles nest deeper than {PdfPageEmitter.MaxSubListDepth}."),
                nameof(depth));
        }

        long[] box = Box(rect);
        if (_active.Contains(source))
        {
            throw new InvalidOperationException("The tile of a pattern paints with a pattern whose tile it is; the display list is damaged.");
        }

        _active.Add(source);
        try
        {
            // FR-PDF-022: numbered at first reference, which is now; the objects that the tile names get later numbers.
            int number = _objects.AllocateObjectNumber();
            using PooledBufferWriter buffer = new(InitialPatternCapacity);
            PdfResourceScope resources = new();
            PdfContentWriter content = new(buffer, _settings with { OpacityStates = _opacityStates?.Invoke(resources) });
            PdfPageEmitter emitter = new(content, resources, _forms, this, Layers) { Placement = placement };
            emitter.EmitSubList(page, tile, depth, ct);
            WritePattern(number, content, buffer, box, matrix, resources);
            return number;
        }
        finally
        {
            _active.RemoveAt(_active.Count - 1);
        }
    }

    // The box is one step wide and high, from the same rounded numbers (x, y, width, height in units of 1/10,000).
    private long[] Box(in RectangleF rect)
    {
        long[] box = [ToUnits(rect.X), ToUnits(rect.Y), ToUnits(rect.Width), ToUnits(rect.Height)];
        if (box[2] <= 0 || box[3] <= 0)
        {
            throw new NotSupportedException("A pattern tile that is too small to write to PDF needs a raster island (FR-PDF-134, PS2712).");
        }

        return box;
    }

    private void WritePattern(int number, PdfContentWriter content, PooledBufferWriter buffer, long[] box, long[] matrix, PdfResourceScope resources)
    {
        _clampedValues += content.ClampedValueCount;
        _ = _streams.Write(number, buffer.WrittenSpan, _filter, (box, matrix, resources), WriteEntries);

        // FR-PDF-098: a page that paints with a pattern with transparency in its tile has a page group.
        if (Transparency?.Uses(resources) == true)
        {
            Transparency.MarkTransparent(number);
        }
    }

    // The tile source of a pattern with an image tile: the object number of the image or Form XObject.
    private sealed record ImageTile(int Number);

    private readonly record struct PatternKey(object Source, RectangleF Tile, long A, long B, long C, long D, long E, long F);
}
