// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.SmartArt.Constraints;
using PowerSharp.SmartArt;

namespace PowerSharp.Rendering.SmartArt.Algorithms;

/// <summary>The algorithm <c>cycle</c>: children on a circle or a part of it (FR-SMA-173).</summary>
/// <remarks>
/// Measured in PowerPoint 16.0 build 20625: the circle is the largest whose children fit the box, but not larger than the box itself when it is whole, and
/// <c>diam</c> only makes it smaller. Children shrink until no two of their boxes overlap, turned or not. The rectangle around the children is aligned, not the circle.
/// </remarks>
internal static class CycleAlgorithm
{
    internal static LayoutBlock Arrange(LayoutPass pass, LayoutItem item, LayoutSlot slot)
    {
        return pass.Flow(item, slot, (scale, probe) => Place(pass, item, slot, scale, probe));
    }

    /// <summary>Gets the angle of a child in degrees, clockwise from the top.</summary>
    /// <param name="index">The index of the child on the circle.</param>
    /// <param name="count">The number of children on the circle.</param>
    /// <param name="start">The angle of the first child.</param>
    /// <param name="span">The angle that the children fill. A whole circle has a step after the last child too.</param>
    internal static double GetAngle(double index, int count, double start, double span)
    {
        int steps = Math.Abs(span) >= 360 ? count : Math.Max(1, count - 1);
        return start + (index * span / steps);
    }

    private static LayoutBlock Place(LayoutPass pass, LayoutItem item, LayoutSlot slot, double scale, bool probe)
    {
        bool hasCenter = item.Parameters.GetEnum(ParameterId.CenterShapeMapping, DiagramCenterShapeMapping.None) == DiagramCenterShapeMapping.FirstNode;
        bool turns = item.Parameters.GetEnum(ParameterId.RotationPath, DiagramRotationPath.None) == DiagramRotationPath.AlongPath;
        double start = item.Parameters.GetDouble(ParameterId.StartAngle, 0);
        start = double.IsFinite(start) ? start % 360 : 0;
        double span = Reversal.OfCycle(item);

        LayoutBlock? center = null;
        var ring = new List<LayoutBlock>();
        foreach (LayoutItem child in item.Children)
        {
            if (SpaceAlgorithm.IsGap(child))
            {
                continue;
            }

            (double width, double height) = pass.SizeOf(child, slot, scale, scale);
            LayoutBlock block = pass.ArrangeChild(child, width, height, slot, probe);
            if (hasCenter && center is null)
            {
                center = block;
            }
            else
            {
                ring.Add(block);
            }
        }

        var points = new (double X, double Y)[ring.Count];
        for (int i = 0; i < points.Length; i++)
        {
            points[i] = PointAt(GetAngle(i, ring.Count, start, span));
        }

        double radius = FindRadius(pass, slot, ring, points, center, Math.Abs(span) >= 360);
        if (pass.Solver.IsSet(item, ConstraintType.Diameter))
        {
            radius = Math.Min(radius, Math.Max(0, pass.Solver.Get(item, ConstraintType.Diameter)) / 2);
        }

        bool fits = radius >= 0;
        radius = Math.Max(0, radius);
        var placed = new List<PlacedBlock>(item.Children.Count);
        if (center is not null)
        {
            placed.Add(CenterAt(center, 0, 0));
        }

        for (int i = 0; i < ring.Count; i++)
        {
            double angle = GetAngle(i, ring.Count, start, span);
            placed.Add(CenterAt(ring[i], points[i].X * radius, points[i].Y * radius) with
            {
                Rotation = turns ? angle : 0,
                RadialShift = GetRadialShift(ring[i].Item, i, ring.Count, start, span, radius),
            });
        }

        fits = fits && !HasOverlap(pass, placed);
        var bounds = BlockBounds.Of(placed);
        double moveX = Alignment.Horizontal(item, slot.Width, bounds.Width) - bounds.Left;
        double moveY = Alignment.Vertical(item, slot.Height, bounds.Height) - bounds.Top;
        for (int i = 0; i < placed.Count; i++)
        {
            placed[i] = placed[i].Move(moveX, moveY);
        }

        ConnectorAlgorithm.Add(pass, item, placed, isRing: true, (moveX, moveY));
        return new LayoutBlock(item, bounds.Left + moveX, bounds.Top + moveY, bounds.Width, bounds.Height, placed) { Fits = fits };
    }

    // The largest radius at which the children fit the box, or a negative number when they do not fit at all.
    private static double FindRadius(LayoutPass pass, LayoutSlot slot, List<LayoutBlock> ring, (double X, double Y)[] points, LayoutBlock? center, bool isWhole)
    {
        double radius = isWhole && ring.Count > 1 ? Math.Min(slot.Width, slot.Height) / 2 : double.PositiveInfinity;
        for (int i = 0; i < ring.Count; i++)
        {
            for (int j = 0; j < ring.Count && pass.Solver.Count(); j++)
            {
                Limit(points[i].X - points[j].X, slot.Width - ((ring[i].Width + ring[j].Width) / 2));
                Limit(points[i].Y - points[j].Y, slot.Height - ((ring[i].Height + ring[j].Height) / 2));
            }

            if (center is not null)
            {
                Limit(Math.Abs(points[i].X), slot.Width - ((ring[i].Width + center.Width) / 2));
                Limit(Math.Abs(points[i].Y), slot.Height - ((ring[i].Height + center.Height) / 2));
            }
        }

        return double.IsPositiveInfinity(radius) ? 0 : radius;

        void Limit(double distance, double available)
        {
            if (available < -LayoutPass.Tolerance)
            {
                radius = -1;
            }
            else if (distance > 1e-9)
            {
                radius = Math.Min(radius, Math.Max(0, available) / distance);
            }
        }
    }

    private static bool HasOverlap(LayoutPass pass, List<PlacedBlock> placed)
    {
        for (int i = 0; i < placed.Count; i++)
        {
            for (int j = i + 1; j < placed.Count && pass.Solver.Count(); j++)
            {
                if (Math.Abs(placed[i].CenterX - placed[j].CenterX) < ((placed[i].Block.Width + placed[j].Block.Width) / 2) - LayoutPass.Tolerance
                    && Math.Abs(placed[i].CenterY - placed[j].CenterY) < ((placed[i].Block.Height + placed[j].Block.Height) / 2) - LayoutPass.Tolerance)
                {
                    return true;
                }
            }
        }

        return false;
    }

    // custRadScaleRad scales the radius, and custRadScaleInc moves along the circle by a part of the angle between two children.
    private static (double X, double Y) GetRadialShift(LayoutItem child, int index, int count, double start, double span, double radius)
    {
        if (child.Custom is not { } custom || (custom.RadialScale is null && custom.RadialIncrement is null))
        {
            return default;
        }

        (double fromX, double fromY) = PointAt(GetAngle(index, count, start, span));
        (double toX, double toY) = PointAt(GetAngle(index + LayoutUnits.FromCustomFactor(custom.RadialIncrement ?? 0), count, start, span));
        double scale = LayoutUnits.FromCustomFactor(custom.RadialScale ?? 100_000);
        return (radius * ((toX * scale) - fromX), radius * ((toY * scale) - fromY));
    }

    private static PlacedBlock CenterAt(LayoutBlock block, double x, double y)
    {
        return new PlacedBlock(block, x - (block.Width / 2) - block.X, y - (block.Height / 2) - block.Y);
    }

    private static (double X, double Y) PointAt(double degrees)
    {
        (double sine, double cosine) = DeterministicMath.SinCosDegrees(degrees);
        return (sine, -cosine);
    }
}
