// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Tags;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Scene;

/// <summary>A click region of a page.</summary>
/// <param name="Target">Where it leads. Regions with the same object are parts of one hyperlink.</param>
/// <param name="Region">The region, in a space of its own.</param>
/// <param name="ToPage">The matrix from that space to the page, in points, y down.</param>
/// <param name="ElementRef">The ref of the innermost element whose marker is open around the link, or <see langword="null"/> without markers.</param>
internal sealed record LinkRegion(LinkTarget Target, Path Region, Matrix3x2 ToPage, string? ElementRef)
{
    /// <summary>
    /// Gets the parallelograms that the region covers on the page: one for each rectangle of a region that is made of them, as that of a line of text, and
    /// one around any other region.
    /// </summary>
    internal IReadOnlyList<LinkQuad> GetQuads()
    {
        RectangleF bounds = Region.Bounds;
        var boxes = new List<RectangleF>();
        foreach (Subpath subpath in Region.EnumerateSubpaths())
        {
            // A rectangle as large as the region holds the others, as the outer one of a frame does.
            if (!IsRectangle(subpath, out RectangleF box) || box == bounds)
            {
                return [Map(bounds)];
            }

            boxes.Add(box);
        }

        return boxes.ConvertAll(Map);
    }

    // The rectangles of LinkRegionEmitter.GetPath and of the plain shapes: four corners, closed, with level and upright sides.
    private static bool IsRectangle(Subpath subpath, out RectangleF box)
    {
        ReadOnlySpan<Vector2> p = subpath.Points;
        box = default;
        if (!subpath.Verbs.SequenceEqual([PathVerb.MoveTo, PathVerb.LineTo, PathVerb.LineTo, PathVerb.LineTo, PathVerb.Close])
            || !((p[0].Y == p[1].Y && p[1].X == p[2].X && p[2].Y == p[3].Y && p[3].X == p[0].X)
                || (p[0].X == p[1].X && p[1].Y == p[2].Y && p[2].X == p[3].X && p[3].Y == p[0].Y)))
        {
            return false;
        }

        var low = Vector2.Min(p[0], p[2]);
        var high = Vector2.Max(p[0], p[2]);
        box = RectangleF.FromEdges(low.X, low.Y, high.X, high.Y);
        return true;
    }

    private LinkQuad Map(RectangleF box)
    {
        return new LinkQuad(
            Vector2.Transform(new Vector2(box.Left, box.Top), ToPage),
            Vector2.Transform(new Vector2(box.Right, box.Top), ToPage),
            Vector2.Transform(new Vector2(box.Right, box.Bottom), ToPage),
            Vector2.Transform(new Vector2(box.Left, box.Bottom), ToPage));
    }
}

/// <summary>A parallelogram in page points, y down, with its corners clockwise from the top left one of the unrotated region.</summary>
internal readonly record struct LinkQuad(Vector2 TopLeft, Vector2 TopRight, Vector2 BottomRight, Vector2 BottomLeft);

/// <summary>Finds the click regions in a display list, for the exporters that write links apart from the drawing.</summary>
internal static class LinkRegions
{
    /// <summary>Gets the links in drawing order, those of the lists that the page draws included; the later ones lie above the others.</summary>
    /// <remarks>A link that is cut off as a whole, for example of a shape beside the slide that a notes page shows, is left out.</remarks>
    internal static IReadOnlyList<LinkRegion> Of(DisplayList list)
    {
        if (list.Resources.LinkCount == 0)
        {
            return [];
        }

        var walk = new Walk(list);
        walk.Visit(list.Commands, list.Payloads, Matrix3x2.Identity, null, null);
        return walk.Found;
    }

    private sealed class Walk(DisplayList list)
    {
        private readonly Dictionary<SubListId, bool> _hasLinks = [];

        internal List<LinkRegion> Found { get; } = [];

        internal void Visit(ReadOnlySpan<Command> commands, CommandPayloads payloads, Matrix3x2 matrix, RectangleF? clip, string? element)
        {
            var matrices = new Stack<Matrix3x2>();
            var clips = new Stack<RectangleF?>();
            var elements = new Stack<string?>();
            foreach (Command command in commands)
            {
                switch (command.Opcode)
                {
                    case Opcode.PushTransform:
                        matrices.Push(matrix);
                        matrix = command.AsPushTransform(payloads).Transform * matrix;
                        break;
                    case Opcode.PopTransform:
                        matrix = matrices.Pop();
                        break;
                    case Opcode.PushClip:
                        clips.Push(clip);
                        RectangleF box = GetBounds(list.Resources[command.AsPushClip().Path], matrix);
                        clip = clip is { } around ? Intersect(around, box) : box;
                        break;
                    case Opcode.PushClipGlyphs:
                        clips.Push(clip);
                        break;
                    case Opcode.PopClip:
                        clip = clips.Pop();
                        break;
                    case Opcode.BeginElement:
                        elements.Push(element);
                        element = command.AsBeginElement(payloads).ElementRef;
                        break;
                    case Opcode.EndElement:
                        element = elements.Pop();
                        break;
                    case Opcode.DrawList:
                        DrawListView view = command.AsDrawList(payloads);
                        if (HasLinks(view.SubList))
                        {
                            SubList drawn = list.Resources.SubLists[view.SubList];
                            Visit(drawn.Commands, drawn.Payloads, view.Transform * matrix, clip, element);
                        }

                        break;
                    case Opcode.Link:
                        LinkView link = command.AsLink();
                        Path region = list.Resources[link.Region];
                        if (list.Resources[link.Target] is LinkTarget target && (clip is not { } visible || Touches(visible, GetBounds(region, matrix))))
                        {
                            Found.Add(new LinkRegion(target, region, matrix, element));
                        }

                        break;
                    default:
                        break;
                }
            }
        }

        // Lists without links are most of them and can be drawn very often.
        private bool HasLinks(SubListId id)
        {
            if (!_hasLinks.TryGetValue(id, out bool found))
            {
                SubList drawn = list.Resources.SubLists[id];
                foreach (Command command in drawn.Commands)
                {
                    if (command.Opcode == Opcode.Link || (command.Opcode == Opcode.DrawList && HasLinks(command.AsDrawList(drawn.Payloads).SubList)))
                    {
                        found = true;
                        break;
                    }
                }

                _hasLinks.Add(id, found);
            }

            return found;
        }

        private static RectangleF GetBounds(Path path, Matrix3x2 matrix)
        {
            return PathTransform.Transform(LinkRegionEmitter.GetPath([path.Bounds]), matrix).Bounds;
        }

        private static RectangleF Intersect(RectangleF a, RectangleF b)
        {
            float left = Math.Max(a.Left, b.Left);
            float top = Math.Max(a.Top, b.Top);
            return RectangleF.FromEdges(left, top, Math.Max(left, Math.Min(a.Right, b.Right)), Math.Max(top, Math.Min(a.Bottom, b.Bottom)));
        }

        private static bool Touches(RectangleF a, RectangleF b)
        {
            return a.Left <= b.Right && b.Left <= a.Right && a.Top <= b.Bottom && b.Top <= a.Bottom;
        }
    }
}
