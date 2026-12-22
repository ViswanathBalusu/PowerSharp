// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Vision;

/// <summary>Finds where a page shows text, so that badges stay clear of it.</summary>
internal static class TextAreas
{
    // How far glyphs reach from their origins, in ems: enough for the letters of most fonts.
    private const float Ascent = 0.8f;
    private const float Descent = 0.25f;
    private const float Advance = 0.6f;
    private const int DeepestList = 16;

    /// <summary>Lists the rectangles of the runs of text that are in an image.</summary>
    internal static List<PixelBounds> Find(DisplayList page, VisionView view)
    {
        var areas = new List<PixelBounds>();
        Walk(page, page.Commands, page.Payloads, Matrix3x2.Identity, 0, view, areas);
        return areas;
    }

    private static void Walk(DisplayList page, ReadOnlySpan<Command> commands, CommandPayloads payloads, Matrix3x2 transform, int depth, VisionView view, List<PixelBounds> areas)
    {
        var transforms = new Stack<Matrix3x2>();
        foreach (Command command in commands)
        {
            switch (command.Opcode)
            {
                case Opcode.PushTransform:
                    transforms.Push(transform);
                    transform = command.AsPushTransform(payloads).Transform * transform;
                    break;
                case Opcode.PopTransform:
                    transform = transforms.Pop();
                    break;
                case Opcode.DrawList when depth < DeepestList:
                    DrawListView list = command.AsDrawList(payloads);
                    SubList sub = page.Resources.SubLists[list.SubList];
                    Walk(page, sub.Commands, sub.Payloads, list.Transform * transform, depth + 1, view, areas);
                    break;
                case Opcode.DrawGlyphRun when page.Resources.GlyphRuns[command.AsDrawGlyphRun(payloads).GlyphRun] is GlyphRun { GlyphCount: > 0 } run:
                    PixelBounds area = view.ToPixels(GetBounds(run, transform));
                    if (area.Intersects(view.Image))
                    {
                        areas.Add(area);
                    }

                    break;
                default:
                    break;
            }
        }
    }

    private static RectangleF GetBounds(GlyphRun run, Matrix3x2 transform)
    {
        float left = float.PositiveInfinity;
        float top = float.PositiveInfinity;
        float right = float.NegativeInfinity;
        float bottom = float.NegativeInfinity;
        for (int i = 0; i < run.GlyphCount; i++)
        {
            PointF origin = run.GetGlyphOrigin(i);
            left = Math.Min(left, origin.X);
            top = Math.Min(top, origin.Y);
            right = Math.Max(right, origin.X);
            bottom = Math.Max(bottom, origin.Y);
        }

        float em = run.EmSize;
        Span<Vector2> corners =
        [
            new(left, top - (Ascent * em)),
            new(right + (Advance * em), top - (Ascent * em)),
            new(left, bottom + (Descent * em)),
            new(right + (Advance * em), bottom + (Descent * em)),
        ];
        var low = new Vector2(float.PositiveInfinity);
        var high = new Vector2(float.NegativeInfinity);
        foreach (Vector2 corner in corners)
        {
            var placed = Vector2.Transform(corner, transform);
            low = Vector2.Min(low, placed);
            high = Vector2.Max(high, placed);
        }

        return RectangleF.FromEdges(low.X, low.Y, high.X, high.Y);
    }
}
