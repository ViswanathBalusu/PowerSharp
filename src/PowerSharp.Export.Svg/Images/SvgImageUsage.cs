// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using PowerSharp.Export.Svg.Writer;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Export.Svg.Images;

/// <summary>How a document draws an image.</summary>
/// <param name="Draws">The number of draws.</param>
/// <param name="Width">The largest width in points on the page.</param>
/// <param name="Height">The largest height in points on the page.</param>
internal readonly record struct SvgImageUse(int Draws, double Width, double Height);

/// <summary>
/// Counts the draws of the raster images of a page and finds their largest placed size before the page is written, because that decides whether an image is
/// shared (spec 29 FR-SVG-055) and how far it is scaled down (FR-SVG-053).
/// </summary>
internal sealed class SvgImageUsage
{
    // Sub-lists that draw sub-lists can multiply; past this many commands the images keep their resolution and are shared.
    private const int MaxCommands = 1_000_000;

    private readonly bool _deleteCroppedAreas;
    private readonly Dictionary<ImageResource, SvgImageUse> _uses = [];
    private readonly Dictionary<SubListId, bool> _hasImages = [];
    private int _commands;

    private SvgImageUsage(bool deleteCroppedAreas)
    {
        _deleteCroppedAreas = deleteCroppedAreas;
    }

    /// <summary>Gets whether every draw was counted.</summary>
    public bool IsComplete => _commands <= MaxCommands;

    /// <summary>Counts the images of a page.</summary>
    /// <param name="page">The page.</param>
    /// <param name="deleteCroppedAreas">See <see cref="SvgCropPolicy"/>.</param>
    /// <param name="ct">Cancels the count.</param>
    /// <returns>The draws.</returns>
    public static SvgImageUsage Count(DisplayList page, bool deleteCroppedAreas, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(page);
        var usage = new SvgImageUsage(deleteCroppedAreas);
        usage.Walk(page, page.Commands, page.Payloads, Matrix3x2.Identity, 0, ct);
        return usage;
    }

    /// <summary>Gets the draws of an image, whose crop <see cref="SvgCropPolicy"/> resolved.</summary>
    /// <param name="image">The image.</param>
    /// <returns>The draws; none for an image that was not counted.</returns>
    public SvgImageUse Get(ImageResource image)
    {
        return _uses.GetValueOrDefault(image);
    }

    private void Walk(DisplayList page, ReadOnlySpan<Command> commands, CommandPayloads payloads, Matrix3x2 start, int depth, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (depth > SvgPageEmitter.MaxSubListDepth)
        {
            return;
        }

        var saved = new Stack<Matrix3x2>();
        Matrix3x2 current = start;
        foreach (Command command in commands)
        {
            if (++_commands > MaxCommands)
            {
                return;
            }

            switch (command.Opcode)
            {
                case Opcode.PushTransform:
                    saved.Push(current);
                    current = command.AsPushTransform(payloads).Transform * current;
                    break;
                case Opcode.PopTransform:
                    current = saved.Count > 0 ? saved.Pop() : start;
                    break;
                case Opcode.PushLayer:
                    if (command.AsPushLayer(payloads).Parameters.Mask is { } mask)
                    {
                        WalkSubList(page, mask.SubList, current, depth, ct);
                    }

                    break;
                case Opcode.DrawImage:
                    {
                        DrawImageView view = command.AsDrawImage(payloads);
                        Add(page, view.Image, view.Transform * current, view.SourceRect, 1, depth, ct);
                        break;
                    }

                case Opcode.DrawList:
                    {
                        DrawListView view = command.AsDrawList(payloads);
                        WalkSubList(page, view.SubList, view.Transform * current, depth, ct);
                        break;
                    }

                case Opcode.FillPath:
                    {
                        FillPathView view = command.AsFillPath();
                        AddPaint(page, view.Paint, page.Resources[view.Path].Bounds, current, depth, ct);
                        break;
                    }

                case Opcode.StrokePath:
                    {
                        StrokePathView view = command.AsStrokePath();
                        AddPaint(page, view.Paint, page.Resources[view.Path].Bounds, current, depth, ct);
                        break;
                    }

                case Opcode.DrawGlyphRun:
                    {
                        DrawGlyphRunView view = command.AsDrawGlyphRun(payloads);
                        if (view.FillPaint is { } fill)
                        {
                            AddPaint(page, fill, default, current, depth, ct);
                        }

                        if (view.StrokePaint is { } stroke)
                        {
                            AddPaint(page, stroke, default, current, depth, ct);
                        }

                        break;
                    }

                default:
                    break;
            }
        }
    }

    private void WalkSubList(DisplayList page, SubListId id, Matrix3x2 transform, int depth, CancellationToken ct)
    {
        if (page.Resources.TryGet(id, out SubList? subList) && HasImages(page, id, subList, 0))
        {
            Walk(page, subList.Commands, subList.Payloads, transform, depth + 1, ct);
        }
    }

    // Most sub-lists are pattern tiles and metafiles without a picture, which need no second look.
    private bool HasImages(DisplayList page, SubListId id, SubList subList, int depth)
    {
        if (_hasImages.TryGetValue(id, out bool known))
        {
            return known;
        }

        if (depth > SvgPageEmitter.MaxSubListDepth)
        {
            return false;
        }

        bool found = false;
        foreach (Command command in subList.Commands)
        {
            found = command.Opcode switch
            {
                Opcode.DrawImage => true,
                Opcode.FillPath => IsImagePaint(page, command.AsFillPath().Paint, depth),
                Opcode.StrokePath => IsImagePaint(page, command.AsStrokePath().Paint, depth),
                Opcode.DrawGlyphRun => IsImagePaint(page, command.AsDrawGlyphRun(subList.Payloads).FillPaint, depth) || IsImagePaint(page, command.AsDrawGlyphRun(subList.Payloads).StrokePaint, depth),
                Opcode.DrawList => Contains(page, command.AsDrawList(subList.Payloads).SubList, depth),
                Opcode.PushLayer => command.AsPushLayer(subList.Payloads).Parameters.Mask is { } mask && Contains(page, mask.SubList, depth),
                _ => false,
            };
            if (found)
            {
                break;
            }
        }

        _hasImages[id] = found;
        return found;
    }

    private bool Contains(DisplayList page, SubListId id, int depth)
    {
        return page.Resources.TryGet(id, out SubList? subList) && HasImages(page, id, subList, depth + 1);
    }

    private bool IsImagePaint(DisplayList page, PaintId? id, int depth)
    {
        return id is { } paint && page.Resources[paint] switch
        {
            ImagePaint => true,
            PatternPaint pattern => pattern.TileImage is not null || (pattern.TileSubList is { } tile && Contains(page, tile, depth)),
            _ => false,
        };
    }

    private void AddPaint(DisplayList page, PaintId id, RectangleF bounds, Matrix3x2 current, int depth, CancellationToken ct)
    {
        switch (page.Resources[id])
        {
            case ImagePaint paint when page.Resources[paint.Image] is ImageResource image && SvgPatternWriter.TryCreateGrid(paint, image, bounds, out SvgTileGrid grid):
                {
                    int copies = paint.TileMode switch { ImageTileMode.FlipXY => 4, ImageTileMode.FlipX or ImageTileMode.FlipY => 2, _ => 1 };
                    Add(page, paint.Image, SvgPatternWriter.ImagePlacement(grid, paint.Transform) * current, new RectangleF(0f, 0f, 1f, 1f), copies, depth, ct);
                    break;
                }

            case PatternPaint { TileImage: { } tile } paint:
                Add(page, tile, Matrix3x2.CreateScale(paint.TileRect.Width, paint.TileRect.Height) * paint.Transform * current, new RectangleF(0f, 0f, 1f, 1f), 1, depth, ct);
                break;
            case PatternPaint { TileSubList: { } tile } paint:
                WalkSubList(page, tile, paint.Transform * current, depth, ct);
                break;
            default:
                break;
        }
    }

    private void Add(DisplayList page, ImageId id, Matrix3x2 placement, RectangleF sourceRect, int copies, int depth, CancellationToken ct)
    {
        if (page.Resources[id] is not ImageResource image)
        {
            return;
        }

        if (image.VectorContent is { } content)
        {
            WalkSubList(page, content, VectorImage.DestinationTransform(image, placement, sourceRect), depth, ct);
            return;
        }

        SvgImagePlacement placed = SvgCropPolicy.Resolve(image, sourceRect, placement, _deleteCroppedAreas);
        SvgImageUse use = _uses.GetValueOrDefault(placed.Image);
        Matrix3x2 m = placed.Transform;
        _uses[placed.Image] = new SvgImageUse(
            use.Draws + copies,
            Math.Max(use.Width, Math.Sqrt(((double)m.M11 * m.M11) + ((double)m.M12 * m.M12))),
            Math.Max(use.Height, Math.Sqrt(((double)m.M21 * m.M21) + ((double)m.M22 * m.M22))));
    }
}
