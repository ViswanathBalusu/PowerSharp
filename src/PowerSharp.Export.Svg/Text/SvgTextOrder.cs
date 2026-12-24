// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Text;

namespace PowerSharp.Export.Svg.Text;

/// <summary>Neighboring commands that draw the text of one line in the order from left to right, which is not the order in which it is read.</summary>
/// <param name="End">The index after the last command.</param>
/// <param name="Pieces">The ranges of the commands in reading order; together they are all commands of the line.</param>
/// <param name="CanMove">Whether the pieces can be drawn in that order: none of them covers a part of another one in a way that shows.</param>
internal sealed record SvgTextLine(int End, IReadOnlyList<(int Start, int End)> Pieces, bool CanMove);

/// <summary>
/// Finds the order in which the text of a page is read (spec 29 TR-SVG-010). A display list holds the glyph runs of a line from left to right, and their
/// embedding levels. The text content of an SVG document is in the order of its elements, so the runs of a line with right-to-left text are written in the order
/// that the levels give (Unicode Standard Annex #9, rule L2, undone).
/// </summary>
internal static class SvgTextOrder
{
    // Two runs of a line stand on baselines closer than this part of the larger em size, so that raised and lowered text belongs to it and the next line does not.
    private const float BaselineReach = 0.5f;

    // How far, as a part of the em size, a run may begin before the end of the one on its left: only what is lost in rounding.
    private const float Slack = 0.02f;

    // How far, as a part of the em size, the ink of one run may reach into that of another and still count as beside it.
    private const float InkSlack = 0.001f;

    /// <summary>Finds the lines of a command stream whose reading order is another one than their drawing order.</summary>
    /// <param name="page">The list that holds the resources of the commands.</param>
    /// <param name="commands">The commands.</param>
    /// <param name="payloads">Their payloads.</param>
    /// <returns>The lines by the index of their first command, or <see langword="null"/> when there are none.</returns>
    public static Dictionary<int, SvgTextLine>? Find(DisplayList page, ReadOnlySpan<Command> commands, CommandPayloads payloads)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (!HasRightToLeftRun(page, commands, payloads))
        {
            return null;
        }

        Dictionary<int, SvgTextLine>? lines = null;
        var levels = new Stack<Level>();
        var level = new Level(0, canBePiece: false);
        for (int i = 0; i < commands.Length; i++)
        {
            Command command = commands[i];
            switch (command.Opcode)
            {
                case Opcode.DrawGlyphRun:
                    if (page.Resources[command.AsDrawGlyphRun(payloads).GlyphRun] is GlyphRun { GlyphCount: > 0 } run)
                    {
                        level.Add(Piece.Of(page, command.AsDrawGlyphRun(payloads), run, i), ref lines);
                    }

                    break;
                case Opcode.BeginElement or Opcode.BeginArtifact or Opcode.BeginTag or Opcode.PushLayer:
                    levels.Push(level);
                    level = new Level(i, canBePiece: true) { IsLayer = command.Opcode == Opcode.PushLayer };
                    break;
                case Opcode.PushTransform or Opcode.PushClip or Opcode.PushClipGlyphs:
                    levels.Push(level);
                    level = new Level(i, canBePiece: false);
                    break;
                case Opcode.EndElement or Opcode.EndArtifact or Opcode.EndTag or Opcode.PopLayer or Opcode.PopTransform or Opcode.PopClip:
                    if (levels.Count == 0)
                    {
                        // The emitter reports a list that is not balanced.
                        return lines;
                    }

                    Level inner = level;
                    level = levels.Pop();
                    level.Close(inner, i + 1, ref lines);
                    break;
                case Opcode.Link:
                    break;
                default:
                    level.Draws = true;
                    break;
            }
        }

        level.EndLine(ref lines);
        return lines;
    }

    /// <summary>Puts glyph runs that follow each other in drawing order into reading order, line by line.</summary>
    /// <typeparam name="T">The type of the items.</typeparam>
    /// <param name="items">The items.</param>
    /// <param name="get">Gets the run of an item and its transform.</param>
    public static void Sort<T>(List<T> items, Func<T, (GlyphRun Run, Matrix3x2 Transform)> get)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(get);
        Span<T> span = CollectionsMarshal.AsSpan(items);
        for (int start = 0; start < span.Length;)
        {
            int end = start;
            Matrix3x2 transform = get(span[start]).Transform;
            var levels = new List<int>();
            Place last = default;
            for (; end < span.Length; end++)
            {
                (GlyphRun run, Matrix3x2 place) = get(span[end]);
                var next = Place.Of(run);
                if (end > start && (place != transform || !last.IsFollowedBy(next)))
                {
                    break;
                }

                last = next;
                levels.Add(run.BidiLevel);
            }

            int[] order = Order(levels);
            T[] line = span[start..end].ToArray();
            for (int i = 0; i < line.Length; i++)
            {
                span[start + i] = line[order[i]];
            }

            start = end;
        }
    }

    /// <summary>Undoes the reordering of a line for display.</summary>
    /// <param name="levels">The embedding levels of its runs from left to right.</param>
    /// <returns>The positions of the runs in the order of the text.</returns>
    internal static int[] Order(IReadOnlyList<int> levels)
    {
        int[] order = new int[levels.Count];
        int highest = 0;
        int lowest = int.MaxValue;
        for (int i = 0; i < order.Length; i++)
        {
            order[i] = i;
            highest = Math.Max(highest, levels[i]);
            lowest = (levels[i] & 1) != 0 ? Math.Min(lowest, levels[i]) : lowest;
        }

        // Rule L2 reverses from the highest level down to the lowest odd one; the way back starts with the last of these steps.
        for (int level = lowest; level <= highest; level++)
        {
            for (int start = 0; start < order.Length; start++)
            {
                int end = start;
                while (end < order.Length && levels[order[end]] >= level)
                {
                    end++;
                }

                order.AsSpan(start, end - start).Reverse();
                start = end;
            }
        }

        return order;
    }

    private static bool IsInOrder(int[] order)
    {
        for (int i = 0; i < order.Length; i++)
        {
            if (order[i] != i)
            {
                return false;
            }
        }

        return true;
    }

    private static bool HasRightToLeftRun(DisplayList page, ReadOnlySpan<Command> commands, CommandPayloads payloads)
    {
        foreach (Command command in commands)
        {
            if (command.Opcode == Opcode.DrawGlyphRun && page.Resources[command.AsDrawGlyphRun(payloads).GlyphRun] is GlyphRun { IsRightToLeft: true })
            {
                return true;
            }
        }

        return false;
    }

    // Where runs stand on a line.
    private readonly record struct Place(double Start, double End, float Baseline, float EmSize, bool IsLevel)
    {
        public static Place Of(GlyphRun run)
        {
            double end = run.Origin.X;
            foreach (float advance in run.Positions.Advances)
            {
                end += advance;
            }

            return new Place(run.Origin.X, end, run.Origin.Y, run.EmSize, run.Orientation == GlyphOrientation.Horizontal);
        }

        public bool IsFollowedBy(Place next)
        {
            float size = Math.Max(EmSize, next.EmSize);
            return IsLevel && next.IsLevel && next.Start >= End - (Slack * size) && Math.Abs(next.Baseline - Baseline) <= BaselineReach * size;
        }
    }

    // A run, or a scope with runs of one line in it, and the other drawing between it and its neighbor.
    private struct Piece
    {
        public int Start;
        public int End;
        public Place Place;
        public int Level;

        // The extent of the ink along the line, and the paint of all of it; no paint when it takes more than one, or a stroke.
        public double Left;
        public double Right;
        public PaintId? Paint;
        public bool ShowsNothing;

        public static Piece Of(DisplayList page, DrawGlyphRunView view, GlyphRun run, int index)
        {
            bool strokes = view.Stroke is not null && view.StrokePaint is not null;
            BoundsTracker.Box ink = BoundsTracker.OfGlyphRun(run, strokes ? page.Resources[view.Stroke!.Value] : null, Matrix3x2.Identity);
            return new Piece
            {
                Start = index,
                End = index + 1,
                Place = Place.Of(run),
                Level = run.BidiLevel,
                Left = ink.Left,
                Right = ink.Right,

                // A paint has one color at a place, so it does not matter which of two runs that share it is on top. An image can be laid out by the run.
                Paint = !strokes && view.FillPaint is { } paint && page.Resources[paint].Kind != PaintKind.Image ? paint : null,
                ShowsNothing = !strokes && view.FillPaint is null,
            };
        }

        public void CoverEverything()
        {
            (Left, Right, Paint, ShowsNothing) = (double.NegativeInfinity, double.PositiveInfinity, null, false);
        }
    }

    // The commands between the start and the end of a scope.
    private sealed class Level(int start, bool canBePiece)
    {
        private readonly List<Piece> _line = [];
        private int _lines;

        // Whether something was drawn before a line.
        private bool _drawsMore;

        public bool IsLayer { get; init; }

        // Whether anything but text was drawn since the last piece.
        public bool Draws { get; set; }

        public void Add(Piece piece, ref Dictionary<int, SvgTextLine>? lines)
        {
            if (_line.Count > 0 && _line[^1].Place.IsFollowedBy(piece.Place))
            {
                // The picture of a color glyph comes before its invisible run, the outline of a letter after its run.
                ref Piece last = ref CollectionsMarshal.AsSpan(_line)[^1];
                if (piece.ShowsNothing)
                {
                    piece.Start = last.End;
                    if (Draws)
                    {
                        piece.CoverEverything();
                    }
                }
                else
                {
                    last.End = piece.Start;
                    if (Draws)
                    {
                        last.CoverEverything();
                    }
                }
            }
            else
            {
                EndLine(ref lines);
                _lines++;
                _drawsMore |= Draws;
            }

            Draws = false;
            _line.Add(piece);
        }

        // Takes the scope that ends before a command.
        public void Close(Level inner, int end, ref Dictionary<int, SvgTextLine>? lines)
        {
            if (inner._lines == 0)
            {
                Draws |= inner.Draws;
                return;
            }

            if (inner._lines == 1 && inner._line.Count > 0 && inner.CanBePiece)
            {
                Add(inner.ToPiece(end), ref lines);
            }
            else
            {
                EndLine(ref lines);
                _lines += inner._lines;
                Draws = false;
            }

            inner.EndLine(ref lines);
        }

        public void EndLine(ref Dictionary<int, SvgTextLine>? lines)
        {
            if (_line.Count > 1)
            {
                int[] order = Order(_line.ConvertAll(static piece => piece.Level));
                if (!IsInOrder(order))
                {
                    lines ??= [];
                    lines.Add(_line[0].Start, new SvgTextLine(_line[^1].End, Array.ConvertAll(order, position => (_line[position].Start, _line[position].End)), CanMove()));
                }
            }

            _line.Clear();
        }

        private bool CanBePiece => canBePiece;

        private Piece ToPiece(int end)
        {
            Piece piece = _line[0];
            bool isTextOnly = !IsLayer && !Draws && !_drawsMore;
            foreach (Piece other in _line)
            {
                piece.Left = Math.Min(piece.Left, other.Left);
                piece.Right = Math.Max(piece.Right, other.Right);
                piece.Paint = piece.Paint == other.Paint ? piece.Paint : null;
                piece.ShowsNothing &= other.ShowsNothing;
                piece.Level = Math.Min(piece.Level, other.Level);
            }

            piece.Place = piece.Place with { End = _line[^1].Place.End };
            piece.Start = start;
            piece.End = end;
            if (!isTextOnly)
            {
                // The effects of a layer reach beyond its text.
                piece.CoverEverything();
            }

            return piece;
        }

        // Whether no piece reaches into one before it that has another paint. The largest right edge, and the largest one of the pieces with another paint than that one's.
        private bool CanMove()
        {
            double farthest = double.NegativeInfinity;
            double other = double.NegativeInfinity;
            PaintId? paint = null;
            foreach (Piece piece in _line)
            {
                if (piece.ShowsNothing)
                {
                    continue;
                }

                bool isSame = piece.Paint is not null && piece.Paint == paint;
                double reach = isSame ? other : farthest;
                if (piece.Left < reach - (InkSlack * piece.Place.EmSize))
                {
                    return false;
                }

                if (isSame)
                {
                    farthest = Math.Max(farthest, piece.Right);
                }
                else if (piece.Right >= farthest)
                {
                    (other, farthest, paint) = (farthest, piece.Right, piece.Paint);
                }
                else
                {
                    other = Math.Max(other, piece.Right);
                }
            }

            return true;
        }
    }
}
