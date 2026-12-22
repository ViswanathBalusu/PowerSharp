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

    /// <summary>Returns the place of a point of the node tree in document order; a point outside it comes last.</summary>
    /// <param name="point">The point.</param>
    /// <returns>The index.</returns>
    internal int OrderOf(SmartArtPoint point)
    {
        return _places.TryGetValue(point, out Place? place) ? place.Index : int.MaxValue;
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

    /// <summary>Returns the points of an axis, in document order; the ancestors and the preceding points come nearest first.</summary>
    /// <param name="context">The context point.</param>
    /// <param name="axis">The axis.</param>
    /// <returns>The points. Outside the node tree only <c>self</c>, <c>none</c> and <c>root</c> give any.</returns>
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
        if (axis is AxisType.Self or AxisType.None)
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
            AxisType.AncestorOrSelf => Ancestors(place).Prepend(context),
            AxisType.FollowingSibling => Span(siblings, place.Position + 1, siblings.Count, 1),
            AxisType.PrecedingSibling => Span(siblings, place.Position - 1, -1, -1),
            AxisType.Following => Range(place.End, _order.Count),
            AxisType.Preceding => Preceding(place),
            _ => [],
        };
    }

    /// <summary>Returns the number of ancestors of a point of the node tree.</summary>
    /// <param name="point">The point.</param>
    /// <returns>The depth; 0 for the document point and for a point outside the tree.</returns>
    internal int DepthOf(SmartArtPoint point)
    {
        return _places.TryGetValue(point, out Place? place) ? place.Depth : 0;
    }

    private IEnumerable<SmartArtPoint> Range(int from, int to)
    {
        return Span(_order, from, to, 1);
    }

    private static IEnumerable<SmartArtPoint> Span(List<SmartArtPoint> points, int from, int to, int step)
    {
        for (int i = from; step > 0 ? i < to : i > to; i += step)
        {
            yield return points[i];
        }
    }

    private IEnumerable<SmartArtPoint> Ancestors(Place place)
    {
        for (Place? above = place.Parent; above is not null; above = above.Parent)
        {
            yield return _order[above.Index];
        }
    }

    private IEnumerable<SmartArtPoint> Preceding(Place place)
    {
        var ancestors = new HashSet<SmartArtPoint>(Ancestors(place), ReferenceEqualityComparer.Instance);
        for (int i = place.Index - 1; i >= 0; i--)
        {
            if (!ancestors.Contains(_order[i]))
            {
                yield return _order[i];
            }
        }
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
