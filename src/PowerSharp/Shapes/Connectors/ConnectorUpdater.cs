// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes.Effective;

namespace PowerSharp.Shapes;

/// <summary>
/// Lets the connectors follow the shapes they are glued to (FR-SHP-184, T09.11.07): it notes where the glued sites are before the first change of a change batch and routes the connectors whose sites are elsewhere when the
/// batch ends, so that shapes and connectors are one change and one undo step.
/// </summary>
/// <remarks>
/// <para>
/// As in PowerPoint 16.0, a connector that is routed again loses the places of its bends, also when only the size of a shape changed. It is left alone, with its bends, when it moves together with both shapes, as inside
/// a group that is moved, turned or resized, and when nothing moves on the slide, as when shapes are grouped or ungrouped. When only the geometry of a shape changes, and with it the site, the end
/// follows and the bends are kept; PowerPoint leaves the end behind when an adjust value is set through its object model.
/// </para>
/// <para>
/// Undo, redo and the readers set no properties, so nothing follows there. A connector with a custom geometry or another preset stays as it is, and so does one whose route would leave the coordinates of the format.
/// </para>
/// </remarks>
internal sealed class ConnectorUpdater
{
    // Frames are rounded to the EMU when a shape changes its parent.
    private const double Tolerance = 1.01;

    private readonly HashSet<ShapeTree> _trees = new(ReferenceEqualityComparer.Instance);
    private readonly List<Tracked> _tracked = [];
    private bool _isUpdating;

    /// <summary>Call this before the place or the geometry of a shape changes. Outside a change batch it opens one when connectors may have to follow.</summary>
    /// <param name="shape">The shape that is about to change.</param>
    /// <returns>The batch to dispose of after the change; the default, which does nothing, when none is needed.</returns>
    public static ChangeBatch Begin(Shape shape)
    {
        if (shape.Tree is not { IsIdAssignmentDeferred: false } tree
            || tree.Presentation is not { } presentation
            || presentation.ConnectorUpdate == ConnectorUpdate.None)
        {
            return default;
        }

        PresentationVersion stamp = presentation.VersionStamp;
        if (stamp.InBatch)
        {
            (stamp.Connectors ??= new ConnectorUpdater()).Track(tree);
            return default;
        }

        if (!HasGluedConnector(tree))
        {
            return default;
        }

        var batch = ChangeBatch.Begin(shape);
        (stamp.Connectors ??= new ConnectorUpdater()).Track(tree);
        return batch;
    }

    /// <summary>Routes the connectors whose glued sites moved. The change batch is still open.</summary>
    public void Update()
    {
        _isUpdating = true;
        foreach (Tracked tracked in _tracked)
        {
            Update(tracked);
        }
    }

    private static bool HasGluedConnector(ShapeTree tree)
    {
        foreach (Shape shape in ShapeCollection.ListSubtrees(tree.Shapes))
        {
            if (shape is Connector { Start: not null } or Connector { End: not null })
            {
                return true;
            }
        }

        return false;
    }

    private void Track(ShapeTree tree)
    {
        if (_isUpdating || !_trees.Add(tree))
        {
            return;
        }

        List<Shape> shapes = ShapeCollection.ListSubtrees(tree.Shapes);
        Dictionary<uint, Shape>? byId = null;
        foreach (Shape shape in shapes)
        {
            if (shape is not Connector connector || (connector.Start is null && connector.End is null))
            {
                continue;
            }

            if (byId is null)
            {
                byId = new Dictionary<uint, Shape>(shapes.Count);
                foreach (Shape target in shapes)
                {
                    // The first shape with an ID is the one that a reference means (FR-SHP-272).
                    _ = byId.TryAdd(target.Id, target);
                }
            }

            TrackedEnd? start = Measure(connector, connector.Start, Find(connector.Start));
            TrackedEnd? end = Measure(connector, connector.End, Find(connector.End));
            if (start is not null || end is not null)
            {
                _tracked.Add(new Tracked(connector, tree, Corners.Of(connector), start, end));
            }
        }

        Shape? Find(ConnectionEnd? glue)
        {
            return glue is { } end && byId!.TryGetValue(end.ShapeId, out Shape? target) ? target : null;
        }
    }

    private static TrackedEnd? Measure(Connector connector, ConnectionEnd? glue, Shape? target)
    {
        if (glue is not { } end || target is null || ReferenceEquals(target, connector) || ConnectionResolver.Resolve(target, end.SiteIndex) is not { } site)
        {
            return null;
        }

        var corners = Corners.Of(target);
        return new TrackedEnd(end, target, corners, corners.In(connector.ParentGroup), site);
    }

    private static void Update(Tracked before)
    {
        Connector connector = before.Connector;
        if (!ReferenceEquals(connector.Tree, before.Tree) || ConnectorRouter.GetRouting(connector.CurrentGeometry) is not { } routing)
        {
            return;
        }

        // An end that was glued elsewhere or freed in the meantime was placed by whoever did it.
        TrackedEnd? start = MeasureAgain(connector, connector.Start, before.Start);
        TrackedEnd? end = MeasureAgain(connector, connector.End, before.End);
        if (start is null && end is null)
        {
            return;
        }

        bool stays = IsSame(before.Start, start, static end => end.OnSlide) && IsSame(before.End, end, static end => end.OnSlide) && before.Place.IsNear(Corners.Of(connector));
        bool movesAlong = IsSame(before.Start, start, static end => end.InParent) && IsSame(before.End, end, static end => end.InParent);
        bool keepBends = stays && (SiteMoved(before.Start, start) || SiteMoved(before.End, end));
        if ((stays || movesAlong) && !keepBends)
        {
            return;
        }

        try
        {
            if (connector.Presentation!.ConnectorUpdate == ConnectorUpdate.Reroute)
            {
                Rerouter.Reroute(connector, routing);
                return;
            }

            (ResolvedEnd from, ResolvedEnd to) = ConnectionResolver.Resolve(connector);
            ConnectorRouter.Apply(connector, ConnectorRouter.Route(from, to, routing, connector.CurrentGeometry), keepBends);
        }
        catch (ArgumentOutOfRangeException)
        {
            // The shape was moved to the edge of the coordinates; its connector has no place there and stays.
        }
    }

    private static TrackedEnd? MeasureAgain(Connector connector, ConnectionEnd? glue, TrackedEnd? before)
    {
        return before is { } tracked && glue == tracked.Glue && ReferenceEquals(tracked.Target.Tree, connector.Tree) ? Measure(connector, glue, tracked.Target) : null;
    }

    private static bool IsSame(TrackedEnd? before, TrackedEnd? after, Func<TrackedEnd, Corners> getCorners)
    {
        return before is not { } old || after is not { } now || getCorners(old).IsNear(getCorners(now));
    }

    private static bool SiteMoved(TrackedEnd? before, TrackedEnd? after)
    {
        return before is { Site: var old } && after is { Site: var now } && (!Corners.IsNear((old.X, old.Y), (now.X, now.Y)) || old.Side != now.Side);
    }

    private readonly record struct Tracked(Connector Connector, ShapeTree Tree, Corners Place, TrackedEnd? Start, TrackedEnd? End);

    private readonly record struct TrackedEnd(ConnectionEnd Glue, Shape Target, Corners OnSlide, Corners InParent, ResolvedEnd Site);

    /// <summary>The place of a shape: three corners of its own box, which tell its position, size, rotation and flips.</summary>
    private readonly record struct Corners((double X, double Y) TopLeft, (double X, double Y) TopRight, (double X, double Y) BottomLeft)
    {
        public static Corners Of(Shape shape)
        {
            ShapeTransform transform = ConnectionResolver.GetTransform(shape);
            return new Corners(transform.TransformPoint(0.0, 0.0), transform.TransformPoint(transform.LocalWidth, 0.0), transform.TransformPoint(0.0, transform.LocalHeight));
        }

        public static bool IsNear((double X, double Y) a, (double X, double Y) b)
        {
            return Math.Abs(a.X - b.X) < Tolerance && Math.Abs(a.Y - b.Y) < Tolerance;
        }

        public bool IsNear(Corners other)
        {
            return IsNear(TopLeft, other.TopLeft) && IsNear(TopRight, other.TopRight) && IsNear(BottomLeft, other.BottomLeft);
        }

        /// <summary>Gets the corners in the coordinates of the children of a group, which do not change when the group is moved, turned or resized.</summary>
        public Corners In(GroupShape? parent)
        {
            if (parent is null)
            {
                return this;
            }

            ShapeTransform group = ConnectionResolver.GetTransform(parent);
            Rect2D space = EffectiveFrameResolver.Default.GetChildSpace(parent);
            double scaleX = ShapePose.Scale(group.LocalWidth, space.Width);
            double scaleY = ShapePose.Scale(group.LocalHeight, space.Height);
            return new Corners(ToChild(TopLeft), ToChild(TopRight), ToChild(BottomLeft));

            (double X, double Y) ToChild((double X, double Y) point)
            {
                double x = point.X - group.M31;
                double y = point.Y - group.M32;
                return ((((x * group.M11) + (y * group.M12)) / scaleX) + space.X.Emu, (((x * group.M21) + (y * group.M22)) / scaleY) + space.Y.Emu);
            }
        }
    }
}
