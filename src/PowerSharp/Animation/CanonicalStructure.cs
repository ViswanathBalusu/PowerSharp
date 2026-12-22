// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.Animation;

/// <summary>Whether a timing has the structure that PowerPoint gives it (spec 20 section 6.2, FR-ANI-260).</summary>
public sealed class CanonicalReport
{
    internal static readonly CanonicalReport Canonical = new(null, null);

    internal CanonicalReport(TimeNode? node, string? reason)
    {
        Node = node;
        Reason = reason;
    }

    /// <summary>Gets whether the timing has the structure.</summary>
    public bool IsCanonical => Reason is null;

    /// <summary>Gets the first node, in document order, that breaks the structure, or <see langword="null"/>.</summary>
    public TimeNode? Node { get; }

    /// <summary>Gets what is wrong with the node, or <see langword="null"/> when nothing is.</summary>
    public string? Reason { get; }
}

/// <content>The check of the structure (T20.09.05).</content>
public sealed partial class SlideTiming
{
    /// <summary>
    /// Gets whether every main and interactive sequence has the levels click group, group and effect, as PowerPoint writes them (FR-ANI-260). Attributes and extensions that are not known do not
    /// matter. <see cref="GetCanonicalReport"/> says what is wrong.
    /// </summary>
    public bool IsCanonical => GetCanonicalReport().IsCanonical;

    /// <summary>Checks the structure of the sequences (spec 20 section 6.2).</summary>
    /// <returns>The first node that breaks the structure and the reason, or a report without them.</returns>
    public CanonicalReport GetCanonicalReport()
    {
        if (IsReadOnly)
        {
            return new CanonicalReport(null, "The timing is beyond a limit and kept as the file has it.");
        }

        if (_root is null)
        {
            return CanonicalReport.Canonical;
        }

        List<TimeNode> nodes = [];
        CollectSubtree(_root, nodes);
        foreach (TimeNode node in nodes)
        {
            if (node.Timing.NodeType is TimeNodeType.MainSequence or TimeNodeType.InteractiveSequence && CheckSequence(node) is { } report)
            {
                return report;
            }
        }

        return CanonicalReport.Canonical;
    }

    private static CanonicalReport? CheckSequence(TimeNode sequence)
    {
        if (sequence is not SequenceTimeNode)
        {
            return new CanonicalReport(sequence, "The node has the type of a sequence and is none.");
        }

        foreach (TimeNode clickGroup in Nodes(sequence))
        {
            if (!IsLevel(clickGroup, TimeNodeType.ClickParagraph))
            {
                return new CanonicalReport(clickGroup, "A sequence holds a node that is no click group.");
            }

            foreach (TimeNode group in Nodes(clickGroup))
            {
                if (!IsLevel(group, TimeNodeType.WithGroup, TimeNodeType.AfterGroup))
                {
                    return new CanonicalReport(group, "A click group holds a node that is no group of effects.");
                }

                foreach (TimeNode effect in Nodes(group))
                {
                    if (effect is not ParallelTimeNode || effect.Timing.NodeType is not (TimeNodeType.ClickEffect or TimeNodeType.WithEffect or TimeNodeType.AfterEffect))
                    {
                        return new CanonicalReport(effect, "A group holds a node that is no effect.");
                    }
                }
            }
        }

        return null;

        static IEnumerable<TimeNode> Nodes(TimeNode node)
        {
            return node.ChildrenOrNull is { } children ? children : [];
        }

        static bool IsLevel(TimeNode node, params TimeNodeType[] types)
        {
            return node is ParallelTimeNode && (node.Timing.NodeType is not { } type || System.Array.IndexOf(types, type) >= 0);
        }
    }
}
