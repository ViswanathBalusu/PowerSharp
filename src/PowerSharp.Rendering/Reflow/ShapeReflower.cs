// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Objects;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Reflow;

/// <summary>
/// Brings the shapes that are no placeholders to another slide size, together with the placeholders (T40.18.02, FR-ENH-121). Top-level shapes keep their distance to the nearer edges by the rule of
/// <see cref="ReflowAxis"/>, so that a box goes on standing under the column of its placeholder.
/// </summary>
/// <remarks>
/// Pictures, media, embedded objects, groups, shapes that are as wide as high, turned shapes and shapes with a locked aspect ratio keep their proportions: they get as large as fits into the place that the rule gives, and stay at the
/// edges that they are near. A picture that covers the whole slide goes on covering it, with another crop. The shapes in a group move with it. A connector that is glued at both ends is not moved: it follows
/// its shapes as after any other move (FR-SHP-184), also when <see cref="Presentation.ConnectorUpdate"/> is off, because the shapes were not moved one by one.
/// </remarks>
internal static class ShapeReflower
{
    /// <summary>Changes the slide size and moves the placeholders and all other shapes, as one change that undo takes back as a whole.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="size">The new size.</param>
    /// <exception cref="ArgumentOutOfRangeException">A dimension is not from 914,400 to 51,206,400 EMU, or the preset is not a member of its enumeration.</exception>
    public static void Reflow(Presentation presentation, SlideSize size)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        SlideSize old = presentation.SlideSize;
        var horizontal = new ReflowAxis(old.Width.Emu, size.Width.Emu);
        var vertical = new ReflowAxis(old.Height.Emu, size.Height.Emu);

        // All places are read before the first change.
        var moves = new List<(Shape Shape, LayoutReflower.Move Move, bool IsKept)>();
        foreach (Shape shape in LayoutReflower.Pages(presentation).SelectMany(static page => page.Shapes.Shapes))
        {
            if ((shape.Placeholder is not null && shape is not GroupShape) || shape is Connector { Start: not null, End: not null } || shape.Transform is null)
            {
                continue;
            }

            ShapeFrame frame = shape.GetEffectiveFrame().Value;
            if (frame.Extent.Width.Emu <= 0 && frame.Extent.Height.Emu <= 0)
            {
                continue;
            }

            (Point2D offset, Size2D extent) = LayoutReflower.Map(frame, horizontal, vertical);
            bool isKept = KeepsProportions(shape, frame) && !(shape is PictureFrame && Covers(frame, old));
            if (isKept)
            {
                (offset, extent) = Keep(frame, extent, horizontal, vertical);
            }

            moves.Add((shape, new LayoutReflower.Move(shape, shape.Transform, offset, frame.Extent, extent), isKept));
        }

        ConnectorUpdate update = presentation.ConnectorUpdate;
        PresentationVersion stamp = presentation.VersionStamp;
        using var mutation = MutationScope.Begin(stamp);
        if (update == ConnectorUpdate.None)
        {
            presentation.ConnectorUpdate = ConnectorUpdate.FollowEndpoints;
        }

        stamp.BeginBatch();
        try
        {
            LayoutReflower.Reflow(presentation, size);
            foreach ((Shape shape, LayoutReflower.Move move, bool isKept) in moves)
            {
                if (isKept)
                {
                    DeclaredTransform declared = move.Declared!;
                    shape.Transform = new DeclaredTransform(move.Offset, move.Extent, declared.Rotation, declared.FlipHorizontal, declared.FlipVertical);
                }
                else
                {
                    move.Apply();
                }
            }
        }
        finally
        {
            stamp.EndBatch(presentation, changed: false);
            presentation.ConnectorUpdate = update;
        }
    }

    private static bool KeepsProportions(Shape shape, ShapeFrame frame)
    {
        return shape is GroupShape or OleObjectFrame or PictureFrame
            || (shape.Locks & ShapeLockFlags.AspectRatio) != 0
            || (shape is AutoShape && (frame.Extent.Width == frame.Extent.Height || frame.Rotation.Degrees % 90 != 0));
    }

    private static bool Covers(ShapeFrame frame, SlideSize slide)
    {
        return frame.Rotation.Degrees == 0
            && frame.Offset.X.Emu <= 0
            && frame.Offset.Y.Emu <= 0
            && frame.Offset.X.Emu + frame.Extent.Width.Emu >= slide.Width.Emu
            && frame.Offset.Y.Emu + frame.Extent.Height.Emu >= slide.Height.Emu;
    }

    // The largest frame with the old proportions in the mapped one, at the same edges.
    private static (Point2D Offset, Size2D Extent) Keep(ShapeFrame frame, Size2D mapped, ReflowAxis horizontal, ReflowAxis vertical)
    {
        (long width, long height) = (frame.Extent.Width.Emu, frame.Extent.Height.Emu);
        double scale = Math.Min(width == 0 ? double.MaxValue : (double)mapped.Width.Emu / width, height == 0 ? double.MaxValue : (double)mapped.Height.Emu / height);
        long newWidth = (long)Math.Round(width * scale, MidpointRounding.AwayFromZero);
        long newHeight = (long)Math.Round(height * scale, MidpointRounding.AwayFromZero);

        // A shape that is turned by about a quarter stands at the edges with its height and width exchanged, about the same centre.
        bool isUpended = Math.Abs(frame.Rotation.Degrees % 180) is >= 45 and < 135;
        long before = isUpended ? (width - height) / 2 : 0;
        long after = isUpended ? (newWidth - newHeight) / 2 : 0;
        long x = horizontal.Place(frame.Offset.X.Emu + before, isUpended ? height : width, isUpended ? newHeight : newWidth) - after;
        long y = vertical.Place(frame.Offset.Y.Emu - before, isUpended ? width : height, isUpended ? newWidth : newHeight) + after;
        return (new Point2D(new Length(x), new Length(y)), new Size2D(new Length(newWidth), new Length(newHeight)));
    }
}
