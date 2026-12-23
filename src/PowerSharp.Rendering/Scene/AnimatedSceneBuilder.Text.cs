// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using PowerSharp.Animation;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Animation;
using PowerSharp.RichText;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Scene;

/// <content>Ranges of text (RR-ANI-007).</content>
internal sealed partial class AnimatedSceneBuilder
{
    /// <summary>Gets the states of the ranges of a text, or <see langword="null"/> when it is drawn as a whole.</summary>
    /// <param name="element">The shape.</param>
    /// <param name="body">The text, which can be another one than that of the shape: a cell of a table.</param>
    internal IReadOnlyList<TextRangeState>? GetRanges(ElementContext element, TextBody body)
    {
        if (FindOverride(element.Shape) is not { } change || !ReferenceEquals(body, element.TextBody))
        {
            return null;
        }

        // A reveal takes the place of the ranges of an animation.
        IReadOnlyList<TextRangeState>? ranges = change.Reveal is { } reveal ? TextRevealEmitter.GetRanges(body, reveal) : change.Animation?.TextRanges;
        return ranges?.Any(static range => !range.IsStatic) == true ? ranges : null;
    }

    /// <summary>Tells whether every range of a text is hidden and nothing lies outside of them.</summary>
    internal bool IsHidden(ElementContext element, TextBody body)
    {
        return GetRanges(element, body) is { } ranges
            && ranges.All(static range => IsHidden(range))
            && GetParagraphs(body, ranges).All(static paragraph => paragraph.All(static piece => piece.State is not null || piece.End <= piece.Start));
    }

    /// <summary>
    /// Draws a text whose ranges have states of their own. The text is laid out as a whole, so that hidden ranges keep their room. A range is animated about the center of its own box, and its filter runs over that box; the bullet or number of a
    /// paragraph goes with the start of its text.
    /// </summary>
    /// <param name="element">The shape.</param>
    /// <param name="text">The text and its place.</param>
    /// <param name="isStacked">Whether the characters stand one below the other.</param>
    /// <param name="clip">What is shown of the frame of the layout, or <see langword="null"/> for everything.</param>
    /// <param name="ranges">The states of the ranges.</param>
    internal void EmitText(ElementContext element, SceneText text, bool isStacked, RectangleF? clip, IReadOnlyList<TextRangeState> ranges)
    {
        List<TextPiece>[] paragraphs = GetParagraphs(text.Body, ranges);
        List<AnimatedLine>[] lines = GetLines(element, text, isStacked, paragraphs);
        Dictionary<TextRangeState, RectangleF> boxes = GetBoxes(text, paragraphs, lines);
        ILookup<int, PositionedBullet> bullets = text.Layout.Bullets.ToLookup(static bullet => bullet.LineIndex);
        var links = new TextLinkEmitter(element.Page, text);
        using var flow = new TextFlow(element, text);
        for (int i = 0; i < paragraphs.Length; i++)
        {
            if (lines[i].Count == 0)
            {
                continue;
            }

            flow.Enter(i);
            TextRangeState? first = paragraphs[i][0].State;
            if (!IsHidden(first))
            {
                foreach ((PositionedBullet bullet, TextLineFrame frame) in lines[i].SelectMany(line => bullets[line.Index].Select(bullet => (bullet, line.Frame))))
                {
                    using EmissionScope label = flow.OpenLabel();
                    Emit(first, () =>
                    {
                        EffectiveRunProperties? run = TextBodyEmitter.GetRun(bullet, frame);
                        using EmissionScope effects = TextEffectEmitter.Open(run is null ? null : TextEffectEmitter.Get(run), run?.Outline, frame);
                        BulletEmitter.Emit(bullet, frame);
                    });
                }
            }

            flow.BeginText();
            foreach (TextPiece piece in paragraphs[i].Where(static piece => !IsHidden(piece.State)))
            {
                (List<AnimatedLine> own, int paragraph) = (lines[i], i);
                Emit(piece.State, () =>
                {
                    foreach (AnimatedLine line in own)
                    {
                        TextSegment[] segments = [.. line.Segments.Where(segment => segment.Unit.Start >= piece.Start && (segment.Unit.Start < piece.End || piece.IsLast))];
                        if (segments.Length > 0)
                        {
                            TextUnitEmitter.Emit(segments, line.Frame, flow.UnitMarkers, paragraph, links);
                        }
                    }
                });
            }
        }

        void Emit(TextRangeState? state, Action draw)
        {
            RectangleF box = state is not null && boxes.TryGetValue(state, out RectangleF own) ? own : default;
            using AnimatedScope animated = state is null
                ? new AnimatedScope(null, EmissionScope.Open(_page.Builder), default)
                : Open(state, new Vector2(box.X + (box.Width / 2), box.Y + (box.Height / 2)), box, static box => box);
            using ColorModeFilter.TextColorScope color = ColorModeFilter.OpenText(_page.Builder, GetText(state?.Colors));
            using BuilderScope place = _page.Builder.Transform(text.Transform);
            using BuilderScope clipping = TextClipEmitter.Push(_page.Builder, clip);
            draw();
        }
    }

    // The paragraphs cut at the ends of the ranges. A range counts from the start of the body, where one character stands between two paragraphs.
    private static List<TextPiece>[] GetParagraphs(TextBody body, IReadOnlyList<TextRangeState> ranges)
    {
        var paragraphs = new List<TextPiece>[body.Paragraphs.Count];
        int start = 0;
        for (int i = 0; i < paragraphs.Length; i++)
        {
            int length = body.Paragraphs[i].Items.Sum(static item => item.AgentLength);
            var pieces = new List<TextPiece>();
            int at = 0;
            foreach (TextRangeState range in ranges)
            {
                long rangeEnd = (long)range.Start + range.Length - start;
                int from = Math.Max(range.Start - start, 0);
                int to = (int)Math.Min(rangeEnd, length);

                // A paragraph without characters can still have a bullet of a larger range.
                if (to < from || (to == from && !(length == 0 && range.Start <= start && rangeEnd >= 0)))
                {
                    continue;
                }

                if (from > at)
                {
                    pieces.Add(new TextPiece(at, from, null, IsLast: false));
                }

                pieces.Add(new TextPiece(from, to, range, IsLast: false));
                at = to;
            }

            if (at < length || pieces.Count == 0)
            {
                pieces.Add(new TextPiece(at, length, null, IsLast: false));
            }

            pieces[^1] = pieces[^1] with { IsLast = true };
            paragraphs[i] = pieces;
            start += length + 1;
        }

        return paragraphs;
    }

    private static List<AnimatedLine>[] GetLines(ElementContext element, SceneText text, bool isStacked, List<TextPiece>[] paragraphs)
    {
        TextLayout layout = text.Layout;
        var cuts = new Dictionary<int, int[]>();
        for (int i = 0; i < paragraphs.Length; i++)
        {
            cuts.Add(i, [.. paragraphs[i].Select(static piece => piece.Start)]);
        }

        var units = new TextUnits(text.Body, element.Page.Options.ElementMarkers, cuts);
        ILookup<int, PositionedGlyphRun> runs = layout.GlyphRuns.ToLookup(static run => run.LineIndex);
        ILookup<int, PositionedInlineObject> objects = layout.InlineObjects.ToLookup(static placed => placed.LineIndex);
        ILookup<int, TextDecoration> decorations = layout.GetDecorations().ToLookup(static decoration => decoration.LineIndex);
        var lines = new List<AnimatedLine>[paragraphs.Length];
        for (int i = 0; i < lines.Length; i++)
        {
            lines[i] = [];
        }

        for (int i = 0; i < layout.Lines.Count; i++)
        {
            if (text.Lines?.Contains(i) != false)
            {
                TextLineFrame frame = TextLineFrame.Of(element, layout, i, text.Transform) with { IsStacked = isStacked };
                lines[layout.Lines[i].ParagraphIndex].Add(new AnimatedLine(i, frame, layout.Lines[i].Bounds, units.GetSegments(layout, i, runs[i], objects[i], decorations[i])));
            }
        }

        return lines;
    }

    // The boxes of the ranges on the slide.
    private static Dictionary<TextRangeState, RectangleF> GetBoxes(SceneText text, List<TextPiece>[] paragraphs, List<AnimatedLine>[] lines)
    {
        var boxes = new Dictionary<TextRangeState, RectangleF>(ReferenceEqualityComparer.Instance);
        for (int i = 0; i < paragraphs.Length; i++)
        {
            foreach (TextPiece piece in paragraphs[i])
            {
                if (piece.State is not { } state)
                {
                    continue;
                }

                foreach (AnimatedLine line in lines[i])
                {
                    foreach (TextSegment segment in line.Segments.Where(segment => segment.Unit.Start >= piece.Start && segment.Unit.Start < piece.End))
                    {
                        Add(state, RectangleF.FromEdges(Math.Min(segment.Left, segment.Right), line.Bounds.Y, Math.Max(segment.Left, segment.Right), line.Bounds.Bottom));
                    }
                }
            }

            if (paragraphs[i][0].State is { } first)
            {
                foreach (PositionedBullet bullet in text.Layout.Bullets.Where(bullet => lines[i].Any(line => line.Index == bullet.LineIndex)))
                {
                    Add(first, bullet.Bounds);
                }
            }
        }

        foreach ((TextRangeState state, RectangleF box) in boxes.ToArray())
        {
            boxes[state] = PathTransform.Transform(TransitionFrame.Rectangle(box.Left, box.Top, box.Right, box.Bottom), text.Transform).Bounds;
        }

        return boxes;

        void Add(TextRangeState state, RectangleF box)
        {
            boxes[state] = boxes.TryGetValue(state, out RectangleF before) ? VisualBounds.Unite(before, box) : box;
        }
    }

    /// <summary>A part of a paragraph with one state.</summary>
    /// <param name="Start">Where it starts in the paragraph.</param>
    /// <param name="End">Where it ends.</param>
    /// <param name="State">Its state, or <see langword="null"/> when it looks as the shape does.</param>
    /// <param name="IsLast">Whether it is the last one, which gets what stands for no character.</param>
    private sealed record TextPiece(int Start, int End, TextRangeState? State, bool IsLast);

    private sealed record AnimatedLine(int Index, TextLineFrame Frame, RectangleF Bounds, List<TextSegment> Segments);
}
