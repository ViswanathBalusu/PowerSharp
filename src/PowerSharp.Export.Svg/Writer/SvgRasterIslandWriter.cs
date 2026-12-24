// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using PowerSharp.Export.Svg.Diagnostics;
using PowerSharp.Export.Svg.Images;
using PowerSharp.Export.Svg.Text;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster.Islands;

namespace PowerSharp.Export.Svg.Writer;

/// <summary>
/// Writes what SVG cannot express as pictures (spec 29 FR-SVG-047, FR-SVG-048): the commands are rendered to PNG with alpha at the resolution of the option, within the pixel limit, and the
/// text among them lies over the picture invisibly.
/// </summary>
internal sealed class SvgRasterIslandWriter
{
    private readonly IRasterIslandRenderer _renderer;
    private readonly SvgImageWriter _images;
    private readonly SvgTextWriter? _text;
    private readonly SvgProfile _profile;
    private readonly long _pixelLimit;
    private readonly DiagnosticsReporter? _reporter;
    private readonly ResourceBudget? _budget;

    /// <summary>Creates the writer of a document.</summary>
    /// <param name="renderer">Renders the commands.</param>
    /// <param name="images">Writes the pictures.</param>
    /// <param name="profile">The profile.</param>
    /// <param name="dpi">The option <see cref="SvgExportOptions.RasterIslandDpi"/>.</param>
    /// <param name="pixelLimit">The largest number of pixels of a picture; below <see cref="IslandResolution.MinimumPixelLimit"/> the renderer refuses the picture.</param>
    /// <param name="text">Gives the language of the invisible text; <see langword="null"/> writes none.</param>
    /// <param name="reporter">Reports <c>PS2905</c>.</param>
    /// <param name="budget">The budget of the export, which the pixels that are encoded are charged to; <see langword="null"/> for one of their own.</param>
    public SvgRasterIslandWriter(
        IRasterIslandRenderer renderer,
        SvgImageWriter images,
        SvgProfile profile,
        float dpi,
        long pixelLimit,
        SvgTextWriter? text = null,
        DiagnosticsReporter? reporter = null,
        ResourceBudget? budget = null)
    {
        ArgumentNullException.ThrowIfNull(renderer);
        ArgumentNullException.ThrowIfNull(images);
        _renderer = renderer;
        _images = images;
        _profile = profile;
        Dpi = dpi;
        _pixelLimit = pixelLimit;
        _text = text;
        _reporter = reporter;
        _budget = budget;
    }

    /// <summary>Gets the resolution of the pictures on the page.</summary>
    public float Dpi { get; }

    /// <summary>Gets the number of pictures drawn.</summary>
    public int Count { get; private set; }

    /// <summary>Renders commands and writes the picture.</summary>
    /// <param name="body">Receives the elements.</param>
    /// <param name="request">The commands and the rectangle of their space that the picture covers; its resolution is the one that is wanted.</param>
    /// <param name="transform">The matrix from the space of the commands to the space of the elements.</param>
    /// <param name="overlay">Whether the text of the commands is written invisibly over the picture.</param>
    /// <param name="ct">Cancels the work.</param>
    /// <param name="inside">
    /// Whether nothing outside the bounds of a sub-list request may be in the picture: the whole pixels inside them are rendered and stretched over them, instead of the pixels that touch them.
    /// </param>
    public void Write(SvgPageBuffer body, IslandRequest request, Matrix3x2 transform, bool overlay, CancellationToken ct, bool inside = false)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(request);
        var resolution = IslandResolution.Choose(request.Bounds, request.Dpi, Math.Max(_pixelLimit, IslandResolution.MinimumPixelLimit));
        if (resolution.PixelSize.IsEmpty)
        {
            return;
        }

        if (resolution.IsReduced)
        {
            if (_reporter is { } reporter && reporter.IsEnabled(DiagnosticDescriptors.RasterIslandResolutionReducedToPixel3))
            {
                reporter.Report(DiagnosticDescriptors.RasterIslandResolutionReducedToPixel3);
            }

            request = request.SubListId is { } subList
                ? IslandRequest.ForSubList(request.Page, subList, request.Bounds, resolution.Dpi, request.Background)
                : IslandRequest.ForCommandRange(request.Page, request.FirstCommand, request.CommandCount, request.Bounds, resolution.Dpi, request.Background);
        }

        RectangleF? stretched = null;
        if (inside && request.SubListId is { } content)
        {
            if (Inward(request.Bounds, resolution.Dpi) is not { } inner)
            {
                return;
            }

            stretched = request.Bounds;
            request = IslandRequest.ForSubList(request.Page, content, inner, resolution.Dpi, request.Background);
        }

        using (RasterIsland island = _renderer.Render(request, ct))
        {
            if (SvgImageEncoder.EncodePixels(island.Image, ct, _budget) is { } picture)
            {
                RectangleF area = stretched ?? island.Placement;
                _images.WriteRendered(body, picture, new Matrix3x2(area.Width, 0f, 0f, area.Height, area.X, area.Y) * transform);
                Count++;
            }
        }

        if (overlay)
        {
            WriteOverlay(body, FindGlyphRuns(request, _images.DeleteCroppedAreas), transform);
        }
    }

    private void WriteOverlay(SvgPageBuffer body, List<(GlyphRun Run, Matrix3x2 Transform)> runs, Matrix3x2 transform)
    {
        if (_text is null)
        {
            return;
        }

        SvgTextOrder.Sort(runs, static run => run);
        foreach ((GlyphRun run, Matrix3x2 toRequest) in runs)
        {
            SvgOverlayText.Write(body, run, _profile, _text.LanguageOf(run), toRequest * transform);
        }
    }

    /// <summary>Renders the page up to the end of a request, for a picture that replaces all of it (<see cref="SvgPageReplacement"/>).</summary>
    /// <param name="body">Receives the elements, in the space of the page.</param>
    /// <param name="request">The last commands, with what lies under them, over the whole page.</param>
    /// <param name="overlay">Whether the text of the page up to there is written invisibly over the picture.</param>
    /// <param name="ct">Cancels the work.</param>
    public void WriteReplacement(SvgPageBuffer body, IslandRequest request, bool overlay, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        Write(body, request, Matrix3x2.Identity, overlay: false, ct);
        if (overlay)
        {
            List<(GlyphRun Run, Matrix3x2 Transform)> runs = [];
            Collect(request.Page, request.Page.Commands[..(request.FirstCommand + request.CommandCount)], request.Page.Payloads, Matrix3x2.Identity, 0, _images.DeleteCroppedAreas, runs);
            WriteOverlay(body, runs, Matrix3x2.Identity);
        }
    }

    /// <summary>Finds the glyph runs that a request draws.</summary>
    /// <param name="request">The request.</param>
    /// <param name="deleteCroppedAreas">Whether to leave out the runs of cropped vector pictures, which can lie in their deleted parts (FR-SVG-054).</param>
    /// <returns>The runs in drawing order, with the matrix from their space to that of the bounds of the request.</returns>
    public static List<(GlyphRun Run, Matrix3x2 Transform)> FindGlyphRuns(IslandRequest request, bool deleteCroppedAreas = true)
    {
        ArgumentNullException.ThrowIfNull(request);
        List<(GlyphRun, Matrix3x2)> runs = [];
        Matrix3x2 start = request.SubListId is null ? TransformAt(request.Page, request.FirstCommand) : Matrix3x2.Identity;
        Collect(request.Page, request.Commands, request.Payloads, start, 0, deleteCroppedAreas, runs);
        return runs;
    }

    // The whole pixels of the grid of islands that lie inside a rectangle, or null when it holds none.
    private static RectangleF? Inward(RectangleF bounds, float dpi)
    {
        long left = (long)Math.Ceiling(IslandGrid.ToDevice(bounds.Left, dpi));
        long top = (long)Math.Ceiling(IslandGrid.ToDevice(bounds.Top, dpi));
        long right = (long)Math.Floor(IslandGrid.ToDevice(bounds.Right, dpi));
        long bottom = (long)Math.Floor(IslandGrid.ToDevice(bounds.Bottom, dpi));
        if (right <= left || bottom <= top)
        {
            return null;
        }

        float x = IslandGrid.InnerEdge(left, dpi, isLowerEdge: true);
        float y = IslandGrid.InnerEdge(top, dpi, isLowerEdge: true);
        float width = IslandGrid.InnerEdge(right, dpi, isLowerEdge: false) - x;
        float height = IslandGrid.InnerEdge(bottom, dpi, isLowerEdge: false) - y;

        // The sum of the corner and the side is rounded; it must not pass the last grid line.
        while (IslandGrid.ToDevice(x + width, dpi) > right)
        {
            width = MathF.BitDecrement(width);
        }

        while (IslandGrid.ToDevice(y + height, dpi) > bottom)
        {
            height = MathF.BitDecrement(height);
        }

        return new RectangleF(x, y, width, height);
    }

    private static Matrix3x2 TransformAt(DisplayList page, int index)
    {
        var saved = new Stack<Matrix3x2>();
        Matrix3x2 current = Matrix3x2.Identity;
        foreach (Command command in page.Commands[..index])
        {
            Step(command, page.Payloads, saved, ref current);
        }

        return current;
    }

    private static void Step(Command command, CommandPayloads payloads, Stack<Matrix3x2> saved, ref Matrix3x2 current)
    {
        if (command.Opcode == Opcode.PushTransform)
        {
            saved.Push(current);
            current = command.AsPushTransform(payloads).Transform * current;
        }
        else if (command.Opcode == Opcode.PopTransform && saved.Count > 0)
        {
            current = saved.Pop();
        }
    }

    private static void Collect(DisplayList page, ReadOnlySpan<Command> commands, CommandPayloads payloads, Matrix3x2 start, int depth, bool deleteCroppedAreas, List<(GlyphRun, Matrix3x2)> runs)
    {
        var saved = new Stack<Matrix3x2>();
        Matrix3x2 current = start;
        foreach (Command command in commands)
        {
            Step(command, payloads, saved, ref current);
            switch (command.Opcode)
            {
                case Opcode.DrawGlyphRun when page.Resources[command.AsDrawGlyphRun(payloads).GlyphRun] is GlyphRun { GlyphCount: > 0 } run:
                    runs.Add((run, current));
                    break;
                case Opcode.DrawList when depth < SvgPageEmitter.MaxSubListDepth:
                    DrawListView list = command.AsDrawList(payloads);
                    CollectSubList(page, list.SubList, list.Transform * current, depth, deleteCroppedAreas, runs);
                    break;
                case Opcode.DrawImage when depth < SvgPageEmitter.MaxSubListDepth:
                    DrawImageView view = command.AsDrawImage(payloads);
                    if (page.Resources[view.Image] is ImageResource { VectorContent: { } content } image
                        && !(deleteCroppedAreas && SvgCropPolicy.HidesContent(image, view.SourceRect)))
                    {
                        CollectSubList(page, content, VectorImage.DestinationTransform(image, view.Transform, view.SourceRect) * current, depth, deleteCroppedAreas, runs);
                    }

                    break;
                default:
                    break;
            }
        }
    }

    private static void CollectSubList(DisplayList page, SubListId id, Matrix3x2 transform, int depth, bool deleteCroppedAreas, List<(GlyphRun, Matrix3x2)> runs)
    {
        SubList subList = page.Resources.SubLists[id];
        Collect(page, subList.Commands, subList.Payloads, transform, depth + 1, deleteCroppedAreas, runs);
    }
}
