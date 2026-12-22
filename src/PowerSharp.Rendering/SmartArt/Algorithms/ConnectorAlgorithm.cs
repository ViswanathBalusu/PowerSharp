// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.SmartArt;

namespace PowerSharp.Rendering.SmartArt.Algorithms;

/// <summary>
/// The straight connectors of <c>conn</c>: an arrow or a line between two neighbors, with the paddings of its constraints. Bends, curves and arrowheads
/// (FR-SMA-177) follow with T18.21.01; until then every connector is straight.
/// </summary>
internal static class ConnectorAlgorithm
{
    // PowerPoint draws a connector without a height this thick, in millimeters.
    private const double LeastThickness = 0.1;

    /// <summary>Adds the connectors of a container whose other children are placed.</summary>
    /// <param name="pass">The layout.</param>
    /// <param name="item">The container.</param>
    /// <param name="placed">The other children; the connectors are added in the order of the presentation tree.</param>
    /// <param name="isRing">Whether the last child is a neighbor of the first.</param>
    internal static void Add(LayoutPass pass, LayoutItem item, List<PlacedBlock> placed, bool isRing)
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
                double width = pass.Solver.Get(child, ConstraintType.Width);
                placed.Add(new PlacedBlock(pass.Arrange(child, new LayoutSlot(width, HeightOf(pass, child, width), width, 0, Probe: true)), 0, 0));
            }
        }

        Connect(pass, item, placed, isRing);
    }

    /// <summary>Puts the connectors, which only have their size so far, between their neighbors.</summary>
    internal static void Connect(LayoutPass pass, LayoutItem item, List<PlacedBlock> placed, bool isRing)
    {
        for (int i = 0; i < placed.Count; i++)
        {
            LayoutItem connector = placed[i].Block.Item;
            if (connector.Algorithm != AlgorithmType.Connector)
            {
                continue;
            }

            PlacedBlock? from = Neighbor(placed, i, -1, isRing);
            PlacedBlock? to = Neighbor(placed, i, 1, isRing);
            placed[i] = from is null || to is null || from == to
                ? new PlacedBlock(new LayoutBlock(connector, 0, 0, 0, 0), from?.CenterX ?? 0, from?.CenterY ?? 0)
                : Connect(pass, connector, placed[i].Block.Height, Locate(from, Name(connector, ParameterId.SourceNode)), Locate(to, Name(connector, ParameterId.DestinationNode)));
        }
    }

    private static PlacedBlock Connect(LayoutPass pass, LayoutItem connector, double height, BlockBounds from, BlockBounds to)
    {
        (double x1, double y1) = Site(connector, ParameterId.BeginPoints, from, to);
        (double x2, double y2) = Site(connector, ParameterId.EndPoints, to, from);
        double distance = Math.Sqrt(((x2 - x1) * (x2 - x1)) + ((y2 - y1) * (y2 - y1)));
        double angle = double.Atan2Pi(y2 - y1, x2 - x1) * 180;
        pass.Solver.Connection = (connector, distance);
        pass.Solver.Store.Forget();
        double begin = pass.Solver.Get(connector, ConstraintType.BeginPadding);
        double end = pass.Solver.Get(connector, ConstraintType.EndPadding);
        pass.Solver.Connection = null;
        pass.Solver.Store.Forget();
        double length = Math.Max(0, distance - begin - end);
        double part = distance > 0 ? (begin + (length / 2)) / distance : 0;
        double centerX = x1 + ((x2 - x1) * part);
        double centerY = y1 + ((y2 - y1) * part);
        bool isLine = connector.Parameters.GetEnum(ParameterId.ConnectorDimension, DiagramConnectorDimension.TwoDimensional) == DiagramConnectorDimension.OneDimensional;
        double thickness = isLine ? 0 : Math.Max(LeastThickness, height);
        var block = new LayoutBlock(connector, 0, 0, length, thickness, pass.ArrangeInside(connector, length, thickness));
        return new PlacedBlock(block, centerX - (length / 2), centerY - (thickness / 2)) { Rotation = angle < 0 ? angle + 360 : angle };
    }

    private static double HeightOf(LayoutPass pass, LayoutItem connector, double width)
    {
        pass.Solver.Give(connector, width, double.NaN);
        double height = pass.Solver.Get(connector, ConstraintType.Height);
        pass.Solver.Give(connector, double.NaN, double.NaN);
        return height;
    }

    private static string? Name(LayoutItem connector, ParameterId id)
    {
        return connector.Parameters.TryGetValue(id, out string? name) ? name : null;
    }

    private static PlacedBlock? Neighbor(List<PlacedBlock> placed, int index, int step, bool isRing)
    {
        for (int i = 1; i < placed.Count; i++)
        {
            int at = index + (i * step);
            if (at < 0 || at >= placed.Count)
            {
                if (!isRing)
                {
                    return null;
                }

                at = ((at % placed.Count) + placed.Count) % placed.Count;
            }

            if (!SpaceAlgorithm.IsGap(placed[at].Block.Item))
            {
                return placed[at];
            }
        }

        return null;
    }

    // The place of the named item in a neighbor, or of the neighbor itself.
    private static BlockBounds Locate(PlacedBlock neighbor, string? name)
    {
        if (!string.IsNullOrEmpty(name))
        {
            var pending = new Stack<(PlacedBlock Block, double X, double Y)>();
            pending.Push((neighbor, 0, 0));
            while (pending.TryPop(out (PlacedBlock Block, double X, double Y) next))
            {
                PlacedBlock block = next.Block.Move(next.X, next.Y);
                if (string.Equals(block.Block.Item.Name, name, StringComparison.Ordinal))
                {
                    return BlockBounds.Of([block]);
                }

                for (int i = block.Block.Children.Count - 1; i >= 0; i--)
                {
                    pending.Push((block.Block.Children[i], block.X, block.Y));
                }
            }
        }

        return BlockBounds.Of([neighbor]);
    }

    private static (double X, double Y) Site(LayoutItem connector, ParameterId id, BlockBounds from, BlockBounds to)
    {
        double centerX = (from.Left + from.Right) / 2;
        double centerY = (from.Top + from.Bottom) / 2;
        IReadOnlyList<DiagramConnectorPoint> points = connector.Parameters.GetConnectorPoints(id);
        switch (points.Count == 0 ? DiagramConnectorPoint.Automatic : points[0])
        {
            case DiagramConnectorPoint.Center:
                return (centerX, centerY);
            case DiagramConnectorPoint.BottomCenter:
                return (centerX, from.Bottom);
            case DiagramConnectorPoint.TopCenter:
                return (centerX, from.Top);
            case DiagramConnectorPoint.MiddleLeft:
                return (from.Left, centerY);
            case DiagramConnectorPoint.MiddleRight:
                return (from.Right, centerY);
            case DiagramConnectorPoint.BottomLeft:
                return (from.Left, from.Bottom);
            case DiagramConnectorPoint.BottomRight:
                return (from.Right, from.Bottom);
            case DiagramConnectorPoint.TopLeft:
                return (from.Left, from.Top);
            case DiagramConnectorPoint.TopRight:
                return (from.Right, from.Top);
        }

        // Where the line between the centers leaves the box.
        double x = ((to.Left + to.Right) / 2) - centerX;
        double y = ((to.Top + to.Bottom) / 2) - centerY;
        double part = Math.Min(x == 0 ? 1 : from.Width / 2 / Math.Abs(x), y == 0 ? 1 : from.Height / 2 / Math.Abs(y));
        part = Math.Min(1, part);
        return (centerX + (x * part), centerY + (y * part));
    }
}
