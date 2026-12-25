// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.Animation;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Text.Layout;
using PowerSharp.Text.Unicode;
using PowerSharp.Transitions;

namespace PowerSharp.Rendering.Animation;

/// <summary>A word or character of a text and its box on the slide.</summary>
/// <param name="Text">Its characters.</param>
/// <param name="Start">Where it starts in the text of the body, with one character between two paragraphs.</param>
/// <param name="Box">Its box.</param>
internal sealed record MorphTextUnit(string Text, int Start, RectangleF Box);

/// <summary>Matches the words or characters of two texts and moves them (FR-ANI-574).</summary>
internal static class MorphText
{
    /// <summary>Gets the words (UAX #29) or the grapheme clusters of a text that is laid out, without white space.</summary>
    internal static List<MorphTextUnit> GetUnits(SceneText text, MorphGranularity granularity)
    {
        var units = new List<MorphTextUnit>();
        TextLayout layout = text.Layout;
        ILookup<int, int> lines = Enumerable.Range(0, layout.Lines.Count).ToLookup(line => layout.Lines[line].ParagraphIndex);
        int start = 0;
        for (int i = 0; i < text.Body.Paragraphs.Count; i++)
        {
            Paragraph paragraph = text.Body.Paragraphs[i];
            string content = AgentText.GetText(paragraph);
            (int Line, TextClusterBox Box)[] clusters = [.. lines[i].SelectMany(line => layout.GetClusterBoxes(line).Select(box => (line, box))).OrderBy(static cluster => cluster.box.Start)];
            int next = 0;
            foreach ((int from, int to) in Split(content, granularity))
            {
                while (next < clusters.Length && clusters[next].Box.Start < from)
                {
                    next++;
                }

                if (next < clusters.Length && clusters[next].Box.Start < to && GetBox(clusters, next, to, layout) is { } box)
                {
                    units.Add(new MorphTextUnit(content[from..to], start + from, PathTransform.Transform(TransitionFrame.Rectangle(box.Left, box.Top, box.Right, box.Bottom), text.Transform).Bounds));
                }
            }

            start += paragraph.Items.Sum(static item => item.AgentLength) + 1;
        }

        return units;
    }

    /// <summary>Gets the pairs of equal words or characters of two lists, in the order of the second one. As measured in PowerPoint, their order does not count, and of what one text has more often than the other one the last ones are matched.</summary>
    internal static List<(int Outgoing, int Incoming)> Match(IReadOnlyList<string> outgoing, IReadOnlyList<string> incoming)
    {
        var places = new Dictionary<string, Stack<int>>(StringComparer.Ordinal);
        for (int i = 0; i < outgoing.Count; i++)
        {
            if (!places.TryGetValue(outgoing[i], out Stack<int>? same))
            {
                places.Add(outgoing[i], same = new Stack<int>());
            }

            same.Push(i);
        }

        var pairs = new List<(int, int)>();
        for (int i = incoming.Count - 1; i >= 0; i--)
        {
            if (places.TryGetValue(incoming[i], out Stack<int>? same) && same.TryPop(out int place))
            {
                pairs.Add((place, i));
            }
        }

        pairs.Reverse();
        return pairs;
    }

    /// <summary>Gets the state of a text whose units have gone a part of the way to other places.</summary>
    /// <param name="shape">The shape with the text.</param>
    /// <param name="units">All units of the text.</param>
    /// <param name="ways">The indices of the units that go somewhere, and the boxes that they go to.</param>
    /// <param name="part">The part of the way.</param>
    /// <param name="slide">The size of the slide.</param>
    /// <param name="rest">The opacity of the units that stay.</param>
    internal static SlideAnimationState Move(Shape shape, IReadOnlyList<MorphTextUnit> units, IEnumerable<(int Unit, RectangleF Goal)> ways, double part, SizeF slide, double rest)
    {
        var goals = ways.ToDictionary(static way => way.Unit, static way => way.Goal);
        var ranges = new List<TextRangeState>(units.Count);
        for (int i = 0; i < units.Count; i++)
        {
            MorphTextUnit unit = units[i];
            RectangleF own = unit.Box;
            var range = new TextRangeState(unit.Start, unit.Text.Length);
            if (goals.TryGetValue(i, out RectangleF goal))
            {
                double scale = own.Height > 0 && goal.Height > 0 ? MorphBox.Mix(1, goal.Height / own.Height, part) : 1;
                ranges.Add(range with
                {
                    Offset = new SlidePoint(
                        (goal.X + (goal.Width / 2) - own.X - (own.Width / 2)) * part / slide.Width,
                        (goal.Y + (goal.Height / 2) - own.Y - (own.Height / 2)) * part / slide.Height),
                    ScaleX = scale,
                    ScaleY = scale,
                });
            }
            else if (rest < 1)
            {
                ranges.Add(range with { Opacity = rest });
            }
        }

        var states = new Dictionary<uint, TargetAnimationState> { [shape.Id] = new TargetAnimationState { TextRanges = ranges } };
        return new SlideAnimationState(new TimelinePosition(0, TimeSpan.Zero), states, []);
    }
    private static List<(int Start, int End)> Split(string text, MorphGranularity granularity)
    {
        var ranges = new List<(int, int)>();
        if (granularity == MorphGranularity.ByWord)
        {
            var words = new WordBoundaryEnumerator(text);
            while (words.MoveNext())
            {
                if (!words.Current.IsWhiteSpace())
                {
                    ranges.Add((words.Start, words.End));
                }
            }
        }
        else
        {
            var letters = new GraphemeEnumerator(text);
            while (letters.MoveNext())
            {
                if (!text.AsSpan(letters.Start, letters.End - letters.Start).IsWhiteSpace())
                {
                    ranges.Add((letters.Start, letters.End));
                }
            }
        }

        return ranges;
    }

    // A word that is broken into two lines has the box of its first part.
    private static RectangleF? GetBox((int Line, TextClusterBox Box)[] clusters, int first, int end, TextLayout layout)
    {
        int line = clusters[first].Line;
        float left = float.PositiveInfinity;
        float right = float.NegativeInfinity;
        for (int i = first; i < clusters.Length && clusters[i].Box.Start < end; i++)
        {
            if (clusters[i].Line == line)
            {
                left = Math.Min(left, Math.Min(clusters[i].Box.Left, clusters[i].Box.Right));
                right = Math.Max(right, Math.Max(clusters[i].Box.Left, clusters[i].Box.Right));
            }
        }

        RectangleF bounds = layout.Lines[line].Bounds;
        return right >= left ? RectangleF.FromEdges(left, bounds.Y, right, bounds.Bottom) : null;
    }
}
