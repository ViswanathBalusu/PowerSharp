// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;

namespace PowerSharp.SmartArt;

/// <summary>
/// The axes of <c>dgm:forEach</c>, <c>dgm:if</c> and <c>dgm:presOf</c> over the node tree of a data model (FR-SMA-133, spec 18 section 6.3).
/// The child sequence of a node is, for each child in sibling order, its parent transition, the child and its sibling transition.
/// </summary>
/// <remarks>It shows the model as it was when the navigator was made. A transition point that a damaged file lacks is left out.</remarks>
internal sealed class DataNavigator
{
    // The points in document order: a point, then what is below it.
    private readonly List<SmartArtPoint> _order = [];
    private readonly Dictionary<SmartArtPoint, Place> _places = new(ReferenceEqualityComparer.Instance);

    internal DataNavigator(SmartArtDataModel data)
    {
        ArgumentNullException.ThrowIfNull(data);
        NodeTreeIndex tree = data.Tree;
        if (tree.Document is not { } document)
        {
            return;
        }

        // A node is closed, which sets the end of its subtree, after everything below it was added.
        var pending = new Stack<(SmartArtPoint Point, SmartArtNode? Node, Place? Parent, bool Close)>();
        pending.Push((document.Point, document, null, false));
        while (pending.TryPop(out (SmartArtPoint Point, SmartArtNode? Node, Place? Parent, bool Close) next))
        {
            if (next.Close)
            {
                _places[next.Point].End = _order.Count;
                continue;
            }

            var place = new Place(next.Parent, _order.Count, next.Parent?.Children.Count ?? 0);
            if (!_places.TryAdd(next.Point, place))
            {
                continue;
            }

            _order.Add(next.Point);
            next.Parent?.Children.Add(next.Point);
            if (next.Node is null)
            {
                continue;
            }

            pending.Push((next.Point, null, null, true));
            for (int i = next.Node.Children.Count - 1; i >= 0; i--)
            {
                SmartArtNode child = next.Node.Children[i];
                SmartArtConnection connection = tree.Find(child)!.Connection!;
                if (connection.SiblingTransition is { } after)
                {
                    pending.Push((after, null, place, false));
                }

                pending.Push((child.Point, child, place, false));
                if (connection.ParentTransition is { } before)
                {
                    pending.Push((before, null, place, false));
                }
            }
        }
    }

    /// <summary>Returns the child sequence of a point; a transition has none.</summary>
    /// <param name="point">The point.</param>
    /// <returns>The points.</returns>
    internal IReadOnlyList<SmartArtPoint> ChildSequence(SmartArtPoint point)
    {
        return _places.TryGetValue(point, out Place? place) ? place.Children.AsReadOnly() : [];
    }

    /// <summary>Tells whether a point is the sibling transition of the last child of its parent.</summary>
    /// <param name="point">The point.</param>
    /// <returns><see langword="true"/> when it ends a child sequence.</returns>
    internal bool IsLastSiblingTransition(SmartArtPoint point)
    {
        return point.Type == PointType.SiblingTransition
            && _places.TryGetValue(point, out Place? place)
            && place.Position == place.Parent!.Children.Count - 1;
    }

    /// <summary>Returns the points of an axis, in document order, as PowerPoint does for every axis.</summary>
    /// <param name="context">The context point.</param>
    /// <param name="axis">The axis.</param>
    /// <returns>The points; none for the axis <c>none</c>. Outside the node tree only <c>self</c> and <c>root</c> give any.</returns>
    internal IReadOnlyList<SmartArtPoint> Select(SmartArtPoint context, AxisType axis)
    {
        return [.. Walk(context, axis)];
    }

    /// <summary>Returns what <see cref="Select"/> returns, one point at a time, so that a selection can stop early.</summary>
    /// <param name="context">The context point.</param>
    /// <param name="axis">The axis.</param>
    /// <returns>The points.</returns>
    internal IEnumerable<SmartArtPoint> Walk(SmartArtPoint context, AxisType axis)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (axis == AxisType.Self)
        {
            return [context];
        }

        if (axis == AxisType.Root)
        {
            return _order.Count > 0 ? [_order[0]] : [];
        }

        if (!_places.TryGetValue(context, out Place? place))
        {
            return [];
        }

        List<SmartArtPoint> siblings = place.Parent?.Children ?? [];
        return axis switch
        {
            AxisType.Child => place.Children.AsReadOnly(),
            AxisType.Descendant => Range(place.Index + 1, place.End),
            AxisType.DescendantOrSelf => Range(place.Index, place.End),
            AxisType.Parent => place.Parent is { } parent ? [_order[parent.Index]] : [],
            AxisType.Ancestor => Ancestors(place),
            AxisType.AncestorOrSelf => Ancestors(place).Append(context),
            AxisType.FollowingSibling => Span(siblings, place.Position + 1, siblings.Count),
            AxisType.PrecedingSibling => Span(siblings, 0, place.Position),

            // PowerPoint does not leave the parent for these two: they are the siblings with what is below them.
            AxisType.Following => place.Parent is { } above ? Range(place.End, above.End) : [],
            AxisType.Preceding => place.Parent is { } above ? Range(above.Index + 1, place.Index) : [],
            _ => [],
        };
    }

    /// <summary>Returns the level of a point of the node tree, which for a transition is the level of its node.</summary>
    /// <param name="point">The point.</param>
    /// <returns>The level; 0 for the document point and for a point outside the tree.</returns>
    internal int LevelOf(SmartArtPoint point)
    {
        return _places.TryGetValue(point, out Place? place) ? place.Depth : 0;
    }

    /// <summary>Returns the parent of a point of the node tree, which for a transition is the parent of its node.</summary>
    /// <param name="point">The point.</param>
    /// <returns>The parent, or <see langword="null"/> for the document point and for a point outside the tree.</returns>
    internal SmartArtPoint? ParentOf(SmartArtPoint point)
    {
        return _places.TryGetValue(point, out Place? place) && place.Parent is { } parent ? _order[parent.Index] : null;
    }

    private IEnumerable<SmartArtPoint> Range(int from, int to)
    {
        return Span(_order, from, to);
    }

    private static IEnumerable<SmartArtPoint> Span(List<SmartArtPoint> points, int from, int to)
    {
        for (int i = from; i < to; i++)
        {
            yield return points[i];
        }
    }

    // From the document point down.
    private IEnumerable<SmartArtPoint> Ancestors(Place place)
    {
        var above = new Stack<int>(place.Depth);
        for (Place? next = place.Parent; next is not null; next = next.Parent)
        {
            above.Push(next.Index);
        }

        return above.Select(index => _order[index]);
    }

    // Position is the one in the child sequence of the parent; End is the index after the last point below this one.
    private sealed class Place(Place? parent, int index, int position)
    {
        internal Place? Parent { get; } = parent;

        internal int Index { get; } = index;

        internal int Position { get; } = position;

        internal int End { get; set; } = index + 1;

        internal int Depth { get; } = parent is null ? 0 : parent.Depth + 1;

        internal List<SmartArtPoint> Children { get; } = [];
    }
}
