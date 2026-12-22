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

    /// <summary>Returns the points of an axis, in document order; the ancestors and the preceding points come nearest first.</summary>
    /// <param name="context">The context point.</param>
    /// <param name="axis">The axis.</param>
    /// <returns>The points. Outside the node tree only <c>self</c>, <c>none</c> and <c>root</c> give any.</returns>
    internal IReadOnlyList<SmartArtPoint> Select(SmartArtPoint context, AxisType axis)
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
            AxisType.Descendant => _order.GetRange(place.Index + 1, place.End - place.Index - 1),
            AxisType.DescendantOrSelf => _order.GetRange(place.Index, place.End - place.Index),
            AxisType.Parent => place.Parent is { } parent ? [_order[parent.Index]] : [],
            AxisType.Ancestor => [.. Ancestors(place)],
            AxisType.AncestorOrSelf => [context, .. Ancestors(place)],
            AxisType.FollowingSibling => [.. siblings.Skip(place.Position + 1)],
            AxisType.PrecedingSibling => [.. siblings.Take(place.Position).Reverse()],
            AxisType.Following => _order.GetRange(place.End, _order.Count - place.End),
            AxisType.Preceding => Preceding(place),
            _ => [],
        };
    }

    private IEnumerable<SmartArtPoint> Ancestors(Place place)
    {
        for (Place? above = place.Parent; above is not null; above = above.Parent)
        {
            yield return _order[above.Index];
        }
    }

    private List<SmartArtPoint> Preceding(Place place)
    {
        var ancestors = new HashSet<SmartArtPoint>(Ancestors(place), ReferenceEqualityComparer.Instance);
        var found = new List<SmartArtPoint>();
        for (int i = place.Index - 1; i >= 0; i--)
        {
            if (!ancestors.Contains(_order[i]))
            {
                found.Add(_order[i]);
            }
        }

        return found;
    }

    // Position is the one in the child sequence of the parent; End is the index after the last point below this one.
    private sealed class Place(Place? parent, int index, int position)
    {
        internal Place? Parent { get; } = parent;

        internal int Index { get; } = index;

        internal int Position { get; } = position;

        internal int End { get; set; } = index + 1;

        internal List<SmartArtPoint> Children { get; } = [];
    }
}
