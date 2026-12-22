// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Lint.Rules;

/// <summary>The grid geometry that PSL4004 and <c>applyBrandKit</c> share (spec 40 FR-ENH-103).</summary>
internal static class GridSnapper
{
    internal const double DefaultMaxOffsetPoints = 0.5;

    // The largest offset from the grid that is not a finding.
    internal static long DefaultMaxOffset => (long)(DefaultMaxOffsetPoints * Length.FromPoints(1).Emu);

    // The visible top-level shapes that the grid applies to: not a title that a title rule places, not a glued connector.
    internal static IEnumerable<Shape> Judged(Slide slide, BrandKit kit)
    {
        Shape? title = TitleRepositioner.TryFind(slide, kit, out Shape? found, out _) ? found : null;
        foreach (Shape shape in slide.Shapes.Shapes)
        {
            if (shape.IsHidden || ReferenceEquals(shape, title) || shape is Connector { Start: not null } or Connector { End: not null })
            {
                continue;
            }

            Rect2D frame = shape.GetSlideBounds(BoundsKind.Frame);
            if (frame.Width.Emu != 0 || frame.Height.Emu != 0)
            {
                yield return shape;
            }
        }
    }

    // The largest distance of an edge from its nearest grid line, and which edge it is.
    internal static (long Offset, string Edge) WorstOffset(Rect2D frame, long spacing)
    {
        (long Offset, string Edge) worst = (0, "left");
        foreach ((long position, string edge) in (ReadOnlySpan<(long, string)>)[
            (frame.X.Emu, "left"),
            (frame.Y.Emu, "top"),
            (frame.X.Emu + frame.Width.Emu, "right"),
            (frame.Y.Emu + frame.Height.Emu, "bottom")])
        {
            long offset = Math.Abs(ToGrid(position, spacing));
            if (offset > worst.Offset)
            {
                worst = (offset, edge);
            }
        }

        return worst;
    }

    // Moves every edge that is within the snap tolerance of a grid line onto it; the size stays when both edges of an axis move alike.
    // A shape with a locked aspect ratio is only moved. False when nothing moves or the shape is locked.
    internal static bool TrySnap(Shape shape, BrandKit kit, out Rect2D snapped)
    {
        Rect2D frame = shape.GetSlideBounds(BoundsKind.Frame);
        snapped = frame;
        long spacing = kit.GridSpacing.Emu;
        if (spacing <= 0 || BrandContent.IsPositionLocked(shape))
        {
            return false;
        }

        bool keepSize = (shape.Locks & (ShapeLockFlags.AspectRatio | ShapeLockFlags.Resize)) != 0;
        (long x, long width) = Axis(frame.X.Emu, frame.Width.Emu, spacing, kit.SnapTolerance.Emu, keepSize);
        (long y, long height) = Axis(frame.Y.Emu, frame.Height.Emu, spacing, kit.SnapTolerance.Emu, keepSize);
        snapped = new Rect2D(new Length(x), new Length(y), new Length(width), new Length(height));
        return snapped != frame;
    }

    private static (long Start, long Size) Axis(long start, long size, long spacing, long tolerance, bool keepSize)
    {
        long low = ToGrid(start, spacing);
        long high = ToGrid(start + size, spacing);
        bool moveLow = Math.Abs(low) <= tolerance;
        bool moveHigh = Math.Abs(high) <= tolerance;
        if (keepSize)
        {
            return (start + (moveLow ? low : moveHigh ? high : 0), size);
        }

        long newStart = start + (moveLow ? low : 0);
        long newSize = start + size + (moveHigh ? high : 0) - newStart;

        // A shape keeps a width or height that it has.
        return newSize > 0 || size == 0 ? (newStart, newSize) : (newStart, size);
    }

    // What to add to a position to reach the nearest grid line.
    private static long ToGrid(long position, long spacing)
    {
        long rest = ((position % spacing) + spacing) % spacing;
        return rest <= spacing / 2 ? -rest : spacing - rest;
    }
}
