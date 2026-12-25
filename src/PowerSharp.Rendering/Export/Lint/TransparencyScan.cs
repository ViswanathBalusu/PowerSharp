// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Lint;

/// <summary>
/// Finds the parts of a page that a target without transparency has to draw as images: layers with an opacity, a blend mode, a mask or effects, paints with an alpha, and images with one. It estimates what the PDF exporter
/// decides for PDF/A-1, without decoding images.
/// </summary>
internal sealed class TransparencyScan(DisplayList page, Presentation presentation)
{
    private readonly Dictionary<SubListId, bool> _lists = [];

    /// <summary>Counts the parts and measures them.</summary>
    /// <param name="ct">Cancels the scan.</param>
    /// <returns>The number of parts that do not touch, and the share of the page that they cover, from 0 to 1.</returns>
    public (int Count, double Share) Measure(CancellationToken ct)
    {
        var sheet = new RectangleF(0f, 0f, page.PageSize.Width, page.PageSize.Height);
        var regions = new List<RectangleF>();
        ReadOnlySpan<Command> commands = page.Commands;
        for (int i = 0; i < commands.Length; i++)
        {
            ct.ThrowIfCancellationRequested();
            if (!IsTransparent(commands[i], page.Payloads))
            {
                continue;
            }

            if (RectangleF.Intersect(page.HasCommandBounds ? page.GetCommandBounds(i) : sheet, sheet) is { IsEmpty: false } bounds)
            {
                Add(regions, bounds);
            }

            if (commands[i].Opcode == Opcode.PushLayer)
            {
                i = FindEnd(commands, i);
            }
        }

        double area = 0;
        foreach (RectangleF region in regions)
        {
            area += (double)region.Width * region.Height;
        }

        double whole = (double)sheet.Width * sheet.Height;
        return (regions.Count, whole > 0 ? Math.Min(1, area / whole) : 0);
    }

    // Parts that overlap become one image.
    private static void Add(List<RectangleF> regions, RectangleF region)
    {
        for (int i = 0; i < regions.Count; i++)
        {
            if (regions[i].IntersectsWith(region))
            {
                region = RectangleF.FromEdges(
                    Math.Min(region.Left, regions[i].Left), Math.Min(region.Top, regions[i].Top), Math.Max(region.Right, regions[i].Right), Math.Max(region.Bottom, regions[i].Bottom));
                regions.RemoveAt(i);
                i = -1;
            }
        }

        regions.Add(region);
    }

    private static int FindEnd(ReadOnlySpan<Command> commands, int opening)
    {
        int depth = 0;
        for (int i = opening; i < commands.Length; i++)
        {
            depth += commands[i].Opcode == Opcode.PushLayer ? 1 : commands[i].Opcode == Opcode.PopLayer ? -1 : 0;
            if (depth == 0)
            {
                return i;
            }
        }

        return commands.Length - 1;
    }

    private bool IsTransparent(Command command, CommandPayloads payloads)
    {
        switch (command.Opcode)
        {
            case Opcode.PushLayer:
                LayerParams layer = command.AsPushLayer(payloads).Parameters;
                return layer.Opacity < 1f || layer.Blend != BlendMode.Normal || layer.Composite != CompositeOperator.SourceOver || layer.Mask is not null || layer.Effects is { IsEmpty: false };
            case Opcode.FillPath:
                return IsTransparent(command.AsFillPath().Paint);
            case Opcode.StrokePath:
                return IsTransparent(command.AsStrokePath().Paint);
            case Opcode.DrawImage:
                DrawImageView view = command.AsDrawImage(payloads);
                return view.Opacity > 0f && (view.Opacity < 1f || IsTransparent(view.Image));
            case Opcode.DrawGlyphRun:
                DrawGlyphRunView run = command.AsDrawGlyphRun(payloads);
                return (run.FillPaint is { } fill && IsTransparent(fill)) || (run.StrokePaint is { } stroke && IsTransparent(stroke));
            case Opcode.DrawList:
                return IsTransparent(command.AsDrawList(payloads).SubList);
            default:
                return false;
        }
    }

    private bool IsTransparent(PaintId id)
    {
        return page.Resources[id] switch
        {
            SolidPaint solid => solid.Color.A is > 0f and < 1f,
            LinearGradientPaint linear => HasAlpha(linear.Stops),
            RadialGradientPaint radial => HasAlpha(radial.Stops),
            PatternPaint pattern => (pattern.TileSubList is { } tile && IsTransparent(tile)) || (pattern.TileImage is { } image && IsTransparent(image)),
            ImagePaint image => IsTransparent(image.Image),

            // The gradients that PDF does not have become images whose edges are not opaque.
            _ => true,
        };
    }

    private static bool HasAlpha(GradientStops stops)
    {
        for (int i = 0; i < stops.Count; i++)
        {
            if (stops[i].Color.A < 1f)
            {
                return true;
            }
        }

        return false;
    }

    private bool IsTransparent(SubListId id)
    {
        if (!_lists.TryGetValue(id, out bool result))
        {
            _lists.Add(id, false);
            SubList list = page.Resources.SubLists[id];
            foreach (Command command in list.Commands)
            {
                if (IsTransparent(command, list.Payloads))
                {
                    result = true;
                    break;
                }
            }

            _lists[id] = result;
        }

        return result;
    }

    private bool IsTransparent(ImageId id)
    {
        if (!page.Resources.Images.TryGet(id, out object? resource) || resource is not ImageResource image)
        {
            return false;
        }

        return image.VectorContent is { } vector ? IsTransparent(vector) : !image.Effects.IsEmpty || presentation.Images.Find(image.Source)?.Info.HasAlpha == true;
    }
}
