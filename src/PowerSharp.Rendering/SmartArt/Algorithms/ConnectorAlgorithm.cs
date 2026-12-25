// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes.Geometry;
using PowerSharp.SmartArt;

namespace PowerSharp.Rendering.SmartArt.Algorithms;

/// <summary>A shape that a connector can end at.</summary>
/// <param name="Box">Its place.</param>
/// <param name="Item">The item, whose shape decides where its outline is.</param>
internal readonly record struct ConnectorTarget(BlockBounds Box, LayoutItem Item);

/// <summary>
/// The algorithm <c>conn</c> (FR-SMA-177): a line, an arrow or another shape between two neighbors. It finds the shapes and the points at them;
/// <see cref="ConnectorRouting"/> draws the way between the points.
/// </summary>
internal static class ConnectorAlgorithm
{
    // Parts of the height that an arrow has without constraints of its own.
    private const double DefaultStem = 0.6;
    private const double DefaultHeadWidth = 0.5;

    private const double DefaultBendDistance = 0.5;

    // Boxes that overlap by less, in millimeters, still count as side by side.
    private const double SmallOverlap = 2.54;

    /// <summary>Adds the connectors of a container whose other children are placed.</summary>
    /// <param name="pass">The layout.</param>
    /// <param name="item">The container.</param>
    /// <param name="placed">The other children; the connectors are added in the order of the presentation tree.</param>
    /// <param name="isRing">Whether the last child is a neighbor of the first.</param>
    /// <param name="center">The center of the circle that the children are on.</param>
    internal static void Add(LayoutPass pass, LayoutItem item, List<PlacedBlock> placed, bool isRing, (double X, double Y)? center = null)
    {
        if (!item.Children.Any(static child => child.Algorithm == AlgorithmType.Connector))
        {
            return;
        }

        var known = placed.ToDictionary(static block => block.Block.Item);
        placed.Clear();
        foreach (LayoutItem child in item.Children)
        {
            if (known.TryGetValue(child, out PlacedBlock? block))
            {
                placed.Add(block);
            }
            else if (child.Algorithm == AlgorithmType.Connector)
            {
                placed.Add(Nothing(child));
            }
        }

        Connect(pass, item, placed, isRing, center);
    }

    /// <summary>Puts the connectors, which have the places that a shape there would have, between their neighbors.</summary>
    internal static void Connect(LayoutPass pass, LayoutItem item, List<PlacedBlock> placed, bool isRing, (double X, double Y)? center = null)
    {
        PlacedBlock[] before = [.. placed];

        // PowerPoint connects what shows data and has a shape; connectors count themselves.
        int[] stops = [.. Enumerable.Range(0, before.Length).Where(i => before[i].Block.Item.Instance is { HasShape: true, PresentationOf.Count: > 0 })];
        for (int i = 0; i < before.Length; i++)
        {
            LayoutItem connector = before[i].Block.Item;
            if (connector.Algorithm != AlgorithmType.Connector)
            {
                continue;
            }

            int at = Array.IndexOf(stops, i);
            if (at < 0)
            {
                placed[i] = Nothing(connector);
                continue;
            }

            ConnectorTarget from = Target(before[stops[at > 0 ? at - 1 : isRing ? stops.Length - 1 : 0]]);
            ConnectorTarget to = Target(before[stops[at + 1 < stops.Length ? at + 1 : 0]]);
            if (FindParentAndChild(item, before, connector) is { } family)
            {
                (from, to) = family;
            }

            from = FindNamed(connector, ParameterId.SourceNode, before, i, -1, isRing) ?? from;
            to = FindNamed(connector, ParameterId.DestinationNode, before, i, 1, isRing) ?? to;
            // Heights that follow the width of the connector follow the width that the container left it.
            (double width, double height) = (connector.GivenWidth, connector.GivenHeight);
            pass.Solver.Give(connector, before[i].Block.Width > 0 ? before[i].Block.Width : width, height);
            placed[i] = Connect(pass, connector, from, to, center: center);
            pass.Solver.Give(connector, width, height);
        }
    }

    // A connector for the transition from a parent goes from the shape of the parent to that of the child.
    private static (ConnectorTarget From, ConnectorTarget To)? FindParentAndChild(LayoutItem item, PlacedBlock[] placed, LayoutItem connector)
    {
        if (connector.Instance.PresentationOf[0] is not { Type: PointType.ParentTransition, OwningConnection.Destination: { } child } || Find(child.ModelId) is not { } to)
        {
            return null;
        }

        // A child of the document has no such shape; PowerPoint starts at the container.
        ConnectorTarget? from = child.IsNode && child.Node.ParentNode is { } parent ? Find(parent.ModelId) : null;
        return (from ?? new ConnectorTarget(new BlockBounds(0, 0, item.GivenWidth, item.GivenHeight), item), to);

        ConnectorTarget? Find(string modelId)
        {
            foreach (PlacedBlock block in placed)
            {
                if (block.Block.Item is { Algorithm: not AlgorithmType.Connector, Instance: { HasShape: true, PresentationOf: [var first, ..] } } && first.ModelId == modelId)
                {
                    return Target(block);
                }
            }

            return null;
        }
    }

    private static ConnectorTarget? FindNamed(LayoutItem connector, ParameterId id, PlacedBlock[] placed, int index, int step, bool isRing)
    {
        return Name(connector, id) is { } name && Neighbor(placed, index, step, isRing) is { } neighbor ? Find(neighbor, name) : null;
    }

    private static ConnectorTarget Target(PlacedBlock block)
    {
        return new ConnectorTarget(BlockBounds.Of([block]), block.Block.Item);
    }
    /// <summary>Puts one connector between two shapes.</summary>
    /// <param name="pass">The layout.</param>
    /// <param name="connector">The connector.</param>
    /// <param name="from">The shape at its begin.</param>
    /// <param name="to">The shape at its end.</param>
    /// <param name="scale">How much a hierarchy shrank; only constraints with <c>op="equ"</c> shrink with it.</param>
    /// <param name="center">The center of the circle that the shapes are on.</param>
    internal static PlacedBlock Connect(LayoutPass pass, LayoutItem connector, ConnectorTarget from, ConnectorTarget to, double scale = 1, (double X, double Y)? center = null)
    {
        (ConnectorPoint begin, ConnectorPoint end) = FindPoints(connector, from, to, center);
        double distance = ConnectorRouting.Distance(begin, end);
        pass.Solver.Connection = (connector, distance);
        pass.Solver.Store.Forget();
        double beginPadding = Get(ConstraintType.BeginPadding);
        double endPadding = Get(ConstraintType.EndPadding);
        double height = Math.Max(0, Get(ConstraintType.Height));
        double bend = Get(ConstraintType.BendDistance, distance * DefaultBendDistance);
        ShapeElement? shape = connector.Instance.Shape;
        var look = new ConnectorLook(
            connector.Parameters.GetEnum(ParameterId.ConnectorRouting, DiagramConnectorRouting.Straight),
            connector.Parameters.GetEnum(ParameterId.ConnectorDimension, DiagramConnectorDimension.TwoDimensional),
            shape is not null && PresetShapeTokens.TryParse(shape.Type, out PresetShape preset) ? preset : null,
            HasArrow(connector, ParameterId.BeginArrowheadStyle),
            HasArrow(connector, ParameterId.EndArrowheadStyle),
            height,
            Get(ConstraintType.StemThickness, height * DefaultStem),
            Get(ConstraintType.ArrowheadWidth, height * DefaultHeadWidth),
            Get(ConstraintType.ArrowheadHeight, height),
            connector.Parameters.GetEnum(ParameterId.BendPoint, DiagramBendPoint.Default),
            bend);
        pass.Solver.Connection = null;
        pass.Solver.Store.Forget();
        ConnectorRoute route = ConnectorRouting.Route(look, begin, end, beginPadding, endPadding);
        var block = new LayoutBlock(connector, 0, 0, route.Width, route.Height, pass.ArrangeInside(connector, route.Width, route.Height)) { Geometry = route.Geometry };
        return new PlacedBlock(block, route.CenterX - (route.Width / 2), route.CenterY - (route.Height / 2)) { Rotation = route.Rotation };

        double Get(ConstraintType type, double? otherwise = null)
        {
            if (otherwise is { } value && !pass.Solver.IsSet(connector, type))
            {
                return value;
            }

            double own = pass.Solver.Get(connector, type);
            return scale != 1 && pass.Solver.Store.FindAssignment(connector, type)?.Constraint.Operator == BoolOperator.Equal ? own * scale : own;
        }
    }

    /// <summary>Whether a line has an arrowhead at an end; without the parameter it has one at its end only.</summary>
    internal static bool HasArrow(LayoutItem connector, ParameterId end)
    {
        return connector.Parameters.GetEnum(end, DiagramArrowheadStyle.Automatic) switch
        {
            DiagramArrowheadStyle.Arrow => true,
            DiagramArrowheadStyle.NoArrow => false,
            _ => end == ParameterId.EndArrowheadStyle,
        };
    }

    /// <summary>Makes a connector without a size, as one that connects nothing.</summary>
    internal static PlacedBlock Nothing(LayoutItem connector, double x = 0, double y = 0)
    {
        return new PlacedBlock(new LayoutBlock(connector, 0, 0, 0, 0), x, y);
    }

    internal static string? Name(LayoutItem connector, ParameterId id)
    {
        return connector.Parameters.TryGetValue(id, out string? name) ? name : null;
    }

    /// <summary>Finds the item with a name in a placed block.</summary>
    internal static ConnectorTarget? Find(PlacedBlock neighbor, string? name)
    {
        if (string.IsNullOrEmpty(name))
        {
            return null;
        }

        var pending = new Stack<(PlacedBlock Block, double X, double Y)>();
        pending.Push((neighbor, 0, 0));
        while (pending.TryPop(out (PlacedBlock Block, double X, double Y) next))
        {
            PlacedBlock block = next.Block.Move(next.X, next.Y);
            if (string.Equals(block.Block.Item.Name, name, StringComparison.Ordinal))
            {
                return new ConnectorTarget(BlockBounds.Of([block]), block.Block.Item);
            }

            for (int i = block.Block.Children.Count - 1; i >= 0; i--)
            {
                pending.Push((block.Block.Children[i], block.X, block.Y));
            }
        }

        return null;
    }

    private static PlacedBlock? Neighbor(PlacedBlock[] placed, int index, int step, bool isRing)
    {
        for (int i = 1; i < placed.Length; i++)
        {
            int at = index + (i * step);
            if (at < 0 || at >= placed.Length)
            {
                if (!isRing)
                {
                    return null;
                }

                at = ((at % placed.Length) + placed.Length) % placed.Length;
            }

            if (!SpaceAlgorithm.IsGap(placed[at].Block.Item))
            {
                return placed[at];
            }
        }

        return null;
    }

    // Of the points that the parameters list, the two that are nearest to each other.
    private static (ConnectorPoint Begin, ConnectorPoint End) FindPoints(LayoutItem connector, ConnectorTarget from, ConnectorTarget to, (double X, double Y)? center)
    {
        (ConnectorPoint, ConnectorPoint) nearest = default;
        double least = double.PositiveInfinity;
        foreach (ConnectorPoint begin in Points(connector, ParameterId.BeginPoints, from, to, center))
        {
            foreach (ConnectorPoint end in Points(connector, ParameterId.EndPoints, to, from, center))
            {
                double distance = ConnectorRouting.Distance(begin, end);
                if (distance < least - LayoutPass.Tolerance)
                {
                    (nearest, least) = ((begin, end), distance);
                }
            }
        }

        return nearest;
    }

    private static IEnumerable<ConnectorPoint> Points(LayoutItem connector, ParameterId id, ConnectorTarget from, ConnectorTarget to, (double X, double Y)? center)
    {
        IReadOnlyList<DiagramConnectorPoint> points = connector.Parameters.GetConnectorPoints(id);
        if (points.Count == 0)
        {
            yield return id == ParameterId.BeginPoints ? Facing(from.Box, to.Box).Begin : Facing(to.Box, from.Box).End;
        }

        BlockBounds box = from.Box;
        double centerX = (box.Left + box.Right) / 2;
        double centerY = (box.Top + box.Bottom) / 2;
        foreach (DiagramConnectorPoint point in points)
        {
            yield return point switch
            {
                DiagramConnectorPoint.Center => new ConnectorPoint(centerX, centerY),
                DiagramConnectorPoint.BottomCenter => new ConnectorPoint(centerX, box.Bottom, ConnectorSide.Bottom),
                DiagramConnectorPoint.TopCenter => new ConnectorPoint(centerX, box.Top, ConnectorSide.Top),
                DiagramConnectorPoint.MiddleLeft => new ConnectorPoint(box.Left, centerY, ConnectorSide.Left),
                DiagramConnectorPoint.MiddleRight => new ConnectorPoint(box.Right, centerY, ConnectorSide.Right),
                DiagramConnectorPoint.BottomLeft => new ConnectorPoint(box.Left, box.Bottom),
                DiagramConnectorPoint.BottomRight => new ConnectorPoint(box.Right, box.Bottom),
                DiagramConnectorPoint.TopLeft => new ConnectorPoint(box.Left, box.Top),
                DiagramConnectorPoint.TopRight => new ConnectorPoint(box.Right, box.Top),
                DiagramConnectorPoint.Radial when center is { } middle => OnCircle(from, to, middle),
                _ => Outline(from, ((to.Box.Left + to.Box.Right) / 2) - centerX, ((to.Box.Top + to.Box.Bottom) / 2) - centerY),
            };
        }
    }

    // What PowerPoint takes without parameters: left and right when the boxes stand side by side; else the side of one and the top or bottom of the other when
    // one middle is beyond the edge of the other box; else top and bottom.
    private static (ConnectorPoint Begin, ConnectorPoint End) Facing(BlockBounds from, BlockBounds to)
    {
        (double fromX, double fromY) = ((from.Left + from.Right) / 2, (from.Top + from.Bottom) / 2);
        (double toX, double toY) = ((to.Left + to.Right) / 2, (to.Top + to.Bottom) / 2);
        bool isRight = toX >= fromX;
        bool isBelow = toY >= fromY;
        ConnectorPoint fromSide = isRight ? new(from.Right, fromY, ConnectorSide.Right) : new(from.Left, fromY, ConnectorSide.Left);
        ConnectorPoint toSide = isRight ? new(to.Left, toY, ConnectorSide.Left) : new(to.Right, toY, ConnectorSide.Right);
        ConnectorPoint fromEdge = isBelow ? new(fromX, from.Bottom, ConnectorSide.Bottom) : new(fromX, from.Top, ConnectorSide.Top);
        ConnectorPoint toEdge = isBelow ? new(toX, to.Top, ConnectorSide.Top) : new(toX, to.Bottom, ConnectorSide.Bottom);
        if (from == to)
        {
            return (new(fromX, from.Bottom), new(fromX, from.Bottom));
        }

        if (from.Left <= to.Left && from.Right >= to.Right && from.Top <= to.Top && from.Bottom >= to.Bottom)
        {
            return (new(to.Left, toY), new(to.Left, toY));
        }

        double overlap = isRight ? from.Right - to.Left : to.Right - from.Left;
        if (overlap < SmallOverlap)
        {
            return (fromSide, toSide);
        }

        // Boxes that overlap have no top and bottom that face each other.
        double least = (isBelow ? to.Top - from.Bottom : from.Top - to.Bottom) < 0 ? -LayoutPass.Tolerance : LayoutPass.Tolerance;
        bool endsAtSide = isRight ? to.Left > fromX + least : to.Right < fromX - least;
        bool beginsAtSide = isRight ? from.Right < toX - LayoutPass.Tolerance : from.Left > toX + LayoutPass.Tolerance;
        if (endsAtSide && beginsAtSide)
        {
            double difference = ConnectorRouting.Distance(fromEdge, toSide) - ConnectorRouting.Distance(fromSide, toEdge);
            beginsAtSide = difference > LayoutPass.Tolerance || (difference >= -LayoutPass.Tolerance && !isBelow);
            endsAtSide = !beginsAtSide;
        }

        return beginsAtSide ? (fromSide, toEdge) : endsAtSide ? (fromEdge, toSide) : (fromEdge, toEdge);
    }

    // Where the circle through the shapes leaves a circle as wide as the shape, toward the other one.
    private static ConnectorPoint OnCircle(ConnectorTarget target, ConnectorTarget other, (double X, double Y) center)
    {
        (double x, double y) = Middle(target.Box);
        (double otherX, double otherY) = Middle(other.Box);
        (double fromX, double fromY) = (x - center.X, y - center.Y);
        double radius = Math.Sqrt((fromX * fromX) + (fromY * fromY));
        if (radius <= 0)
        {
            return new ConnectorPoint(x, y);
        }

        double turn = 2 * DeterministicMath.Asin(Math.Min(1, target.Box.Width / 4 / radius));
        bool isClockwise = (fromX * (otherY - center.Y)) - (fromY * (otherX - center.X)) >= 0;
        (double sine, double cosine) = DeterministicMath.SinCos(isClockwise ? turn : -turn);
        return new ConnectorPoint(center.X + (fromX * cosine) - (fromY * sine), center.Y + (fromX * sine) + (fromY * cosine));

        static (double X, double Y) Middle(BlockBounds box)
        {
            return ((box.Left + box.Right) / 2, (box.Top + box.Bottom) / 2);
        }
    }

    // Where a ray from the center leaves the shape. PowerPoint follows the outline of an ellipse; other shapes count as their box.
    private static ConnectorPoint Outline(ConnectorTarget target, double x, double y)
    {
        BlockBounds box = target.Box;
        double centerX = (box.Left + box.Right) / 2;
        double centerY = (box.Top + box.Bottom) / 2;
        double halfWidth = box.Width / 2;
        double halfHeight = box.Height / 2;
        if ((x == 0 && y == 0) || halfWidth <= 0 || halfHeight <= 0)
        {
            return new ConnectorPoint(centerX, centerY);
        }

        double across = Math.Abs(x) / halfWidth;
        double down = Math.Abs(y) / halfHeight;
        bool isEllipse = target.Item.Instance.Shape?.Type == "ellipse";
        double part = 1 / (isEllipse ? Math.Sqrt((across * across) + (down * down)) : Math.Max(across, down));
        ConnectorSide side = isEllipse ? ConnectorSide.None : across > down ? (x > 0 ? ConnectorSide.Right : ConnectorSide.Left) : y > 0 ? ConnectorSide.Bottom : ConnectorSide.Top;
        return new ConnectorPoint(centerX + (x * part), centerY + (y * part), side);
    }
}
