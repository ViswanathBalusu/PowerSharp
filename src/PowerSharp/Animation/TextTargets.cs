// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Animation;

/// <summary>
/// Keeps the paragraph and character ranges of targets on their text while paragraphs come and go (FR-ANI-093). As in PowerPoint, the effect of a paragraph that is removed is removed with it, and a new paragraph gets
/// one in a build by paragraph.
/// </summary>
internal sealed partial class TextTargets
{
    /// <summary>What PowerPoint writes for the whole text of a shape without its fill and line, whatever the text is.</summary>
    public static readonly CharacterRangeSubTarget WholeText = new(uint.MaxValue, uint.MaxValue);

    private readonly SlideTiming _timing;
    private readonly Shape _shape;
    private readonly uint _shapeId;
    private readonly List<TimeNode> _nodes;

    private TextTargets(SlideTiming timing, Shape shape, List<TimeNode> nodes)
    {
        _timing = timing;
        _shape = shape;
        _shapeId = shape.Id;
        _nodes = nodes;
    }

    /// <summary>Finds the targets with a range of the text of a shape.</summary>
    /// <param name="body">The text.</param>
    /// <returns>The targets, or <see langword="null"/> when there is none.</returns>
    public static TextTargets? Find(TextBody body)
    {
        if (body.Parent is not Shape { HasId: true } shape || shape.FindAncestor<SlideBase>() is not { } page || SlideTiming.Of(page) is not { IsReadOnly: false, RootOrNull: { } root } timing)
        {
            return null;
        }

        List<TimeNode> nodes = [.. EffectNodes.NodesOf(root).Where(node => EffectNodes.TargetOf(node) is ShapeTarget { Sub: ParagraphRangeSubTarget or CharacterRangeSubTarget } target && target.ShapeId == shape.Id && target.Sub != WholeText)];
        return nodes.Count == 0 ? null : new TextTargets(timing, shape, nodes);
    }

    /// <summary>Follows an insertion.</summary>
    /// <param name="paragraph">The index of the first new paragraph.</param>
    /// <param name="paragraphs">The number of new paragraphs.</param>
    /// <param name="offset">The offset of the new text.</param>
    /// <param name="characters">The length of the new text with its paragraph breaks.</param>
    public void Insert(int paragraph, int paragraphs, int offset, int characters)
    {
        Change((start, end, isParagraphs) => Inserted(start, end, isParagraphs ? paragraph : offset, isParagraphs ? paragraphs : characters));
        for (int i = 0; i < paragraphs; i++)
        {
            AddToBuilds(paragraph + i, paragraph + paragraphs);
        }
    }

    /// <summary>Follows a removal.</summary>
    /// <param name="paragraph">The index of the first removed paragraph.</param>
    /// <param name="paragraphs">The number of removed paragraphs.</param>
    /// <param name="offset">The offset of the removed text.</param>
    /// <param name="characters">The length of the removed text with its paragraph breaks.</param>
    public void Remove(int paragraph, int paragraphs, int offset, int characters)
    {
        Change((start, end, isParagraphs) => Removed(start, end, isParagraphs ? paragraph : offset, isParagraphs ? paragraphs : characters));
    }

    /// <summary>Follows the move of a paragraph.</summary>
    /// <param name="from">The index that it had.</param>
    /// <param name="to">The index that it has.</param>
    /// <param name="fromOffset">The offset that its text had.</param>
    /// <param name="toOffset">The offset that its text has.</param>
    /// <param name="characters">The length of its text with the paragraph break.</param>
    public void Move(int from, int to, int fromOffset, int toOffset, int characters)
    {
        Change((start, end, isParagraphs) => isParagraphs ? Moved(start, end, from, to, 1) : Moved(start, end, fromOffset, toOffset, characters));
    }

    private static (long Start, long End)? Inserted(long start, long end, long at, long count)
    {
        return at <= start ? (start + count, end + count) : at <= end ? (start, end + count) : (start, end);
    }

    private static (long Start, long End)? Removed(long start, long end, long at, long count)
    {
        long before = Math.Clamp(start - at, 0, count);
        long inside = Math.Max(0, Math.Min(end + 1, at + count) - Math.Max(start, at));
        long length = end - start + 1 - inside;
        return length == 0 ? null : (start - before, start - before + length - 1);
    }

    private static (long Start, long End)? Moved(long start, long end, long from, long to, long count)
    {
        if (start >= from && end < from + count)
        {
            return (start + to - from, end + to - from);
        }

        // A range that holds the old and the new place keeps its extent.
        return from >= start && from + count - 1 <= end && to >= start && to + count - 1 <= end
            ? (start, end)
            : Removed(start, end, from, count) is { } left ? Inserted(left.Start, left.End, to, count) : null;
    }

    private void Change(Func<long, long, bool, (long Start, long End)?> map)
    {
        var emptied = new HashSet<TimeNode>(ReferenceEqualityComparer.Instance);
        foreach (TimeNode node in _nodes)
        {
            ShapeSubTarget sub = ((ShapeTarget)EffectNodes.TargetOf(node)!).Sub!;
            (uint start, uint end) = sub is ParagraphRangeSubTarget paragraphs ? (paragraphs.Start, paragraphs.End) : (((CharacterRangeSubTarget)sub).Start, ((CharacterRangeSubTarget)sub).End);
            if (map(start, end, sub is ParagraphRangeSubTarget) is not { } mapped)
            {
                _ = emptied.Add(node);
                continue;
            }

            uint newStart = (uint)Math.Min(mapped.Start, uint.MaxValue);
            uint newEnd = (uint)Math.Min(mapped.End, uint.MaxValue);
            if ((newStart, newEnd) == (start, end))
            {
                continue;
            }

            var target = new ShapeTarget(_shapeId, sub is ParagraphRangeSubTarget ? new ParagraphRangeSubTarget(newStart, newEnd) : new CharacterRangeSubTarget(newStart, newEnd));
            switch (node)
            {
                case BehaviorNode behavior:
                    behavior.Target = target;
                    break;
                case MediaTimeNode media:
                    media.Target = target;
                    break;
                default:
                    break;
            }
        }

        int removed = 0;
        foreach (TimeNode node in emptied)
        {
            // An effect goes when nothing is left that it animates; otherwise only the behavior goes.
            var effect = node.Parent as TimeNode;
            while (effect is not null && !BehaviorTargets.IsEffect(effect))
            {
                effect = effect.Parent as TimeNode;
            }

            if (effect is not null && EffectNodes.NodesOf(effect).All(inner => EffectNodes.TargetOf(inner) is null || emptied.Contains(inner)))
            {
                EffectNodes.Remove(_timing, effect);
                removed += effect.Parent is null ? 1 : 0;
            }
            else
            {
                EffectNodes.Detach(node);
            }
        }

        TimingMaintenance.ReportRemoved(_shape, removed);
    }
}
