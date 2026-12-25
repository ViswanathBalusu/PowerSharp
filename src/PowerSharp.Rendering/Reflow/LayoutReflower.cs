// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Tables;

namespace PowerSharp.Rendering.Reflow;

/// <summary>
/// Brings the placeholders of masters, layouts and slides to another slide size (T40.18.01, FR-ENH-121): each is anchored to its nearest slide edges by <see cref="ReflowAxis"/>. A placeholder without
/// a place of its own goes on inheriting, so it follows the placeholder of its layout; one with its own place is mapped like the others. Text sizes stay, and all other shapes are the work of
/// <see cref="ShapeReflower"/>.
/// </summary>
internal static class LayoutReflower
{
    /// <summary>Changes the slide size and moves the placeholders, as one change that undo takes back as a whole.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="size">The new size.</param>
    /// <exception cref="ArgumentOutOfRangeException">A dimension is not from 914,400 to 51,206,400 EMU, or the preset is not a member of its enumeration.</exception>
    public static void Reflow(Presentation presentation, SlideSize size)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        SlideSize old = presentation.SlideSize;
        var horizontal = new ReflowAxis(old.Width.Emu, size.Width.Emu);
        var vertical = new ReflowAxis(old.Height.Emu, size.Height.Emu);

        // All places are read before the first change, because a change of a layout moves what inherits from it.
        var moves = new List<Move>();
        foreach (Shape shape in Pages(presentation).SelectMany(static page => page.Shapes.Shapes).Where(static shape => shape is not GroupShape && shape.Placeholder is not null))
        {
            ShapeFrame frame = shape.GetEffectiveFrame().Value;
            if (frame.Extent.Width.Emu <= 0 || frame.Extent.Height.Emu <= 0)
            {
                continue;
            }

            (Point2D offset, Size2D extent) = Map(frame, horizontal, vertical);
            moves.Add(new Move(shape, shape.DeclaredTransform, offset, frame.Extent, extent));
        }

        PresentationVersion stamp = presentation.VersionStamp;
        using var mutation = MutationScope.Begin(stamp);
        stamp.BeginBatch();
        try
        {
            presentation.SetSlideSize(size);
            foreach (Move move in moves)
            {
                move.Apply();
            }
        }
        finally
        {
            stamp.EndBatch(presentation, changed: false);
        }
    }

    // A shape that is turned by about a quarter covers the slide with its height and width exchanged, about the same centre.
    internal static (Point2D Offset, Size2D Extent) Map(ShapeFrame frame, ReflowAxis horizontal, ReflowAxis vertical)
    {
        (long x, long y) = (frame.Offset.X.Emu, frame.Offset.Y.Emu);
        (long width, long height) = (frame.Extent.Width.Emu, frame.Extent.Height.Emu);
        double turn = Math.Abs(frame.Rotation.Degrees % 180);
        bool isUpended = turn is >= 45 and < 135;
        if (isUpended)
        {
            (x, y) = (x + ((width - height) / 2), y + ((height - width) / 2));
            (width, height) = (height, width);
        }

        (x, width) = horizontal.Map(x, width);
        (y, height) = vertical.Map(y, height);
        if (isUpended)
        {
            (x, y) = (x + ((width - height) / 2), y + ((height - width) / 2));
            (width, height) = (height, width);
        }

        return (new Point2D(new Length(x), new Length(y)), new Size2D(new Length(width), new Length(height)));
    }

    internal static IEnumerable<SlideBase> Pages(Presentation presentation)
    {
        foreach (SlideMaster master in presentation.Masters)
        {
            yield return master;
            foreach (SlideLayout layout in master.Layouts)
            {
                yield return layout;
            }
        }

        foreach (Slide slide in presentation.Slides)
        {
            yield return slide;
        }
    }

    /// <summary>The new place of a shape that is no group.</summary>
    internal sealed record Move(Shape Shape, DeclaredTransform? Declared, Point2D Offset, Size2D Before, Size2D Extent)
    {
        public void Apply()
        {
            // Only what the shape declares is written; the rest stays inherited.
            if (Declared is { } declared && (declared.Offset is not null || declared.Extent is not null))
            {
                Shape.DeclaredTransform = new DeclaredTransform(
                    declared.Offset is null ? null : Offset,
                    declared.Extent is null ? null : Extent,
                    declared.Rotation,
                    declared.FlipHorizontal,
                    declared.FlipVertical);
            }

            switch (Shape)
            {
                case Table table:
                    foreach (TableColumn column in table.Columns)
                    {
                        column.Width = Scale(column.Width, Before.Width, Extent.Width);
                    }

                    foreach (TableRow row in table.Rows)
                    {
                        row.Height = Scale(row.Height, Before.Height, Extent.Height);
                    }

                    break;
                case PictureFrame { Fill: { Mode: StretchMode } fill } picture:
                    var crop = CropInsets.FromRelativeRect(fill.SourceRect ?? RelativeRect.None);
                    CropInsets kept = KeepAspect(crop, (double)Extent.Width.Emu / Before.Width.Emu, (double)Extent.Height.Emu / Before.Height.Emu);
                    if (kept != crop)
                    {
                        picture.SetCrop(kept);
                    }

                    break;
                default:
                    break;
            }
        }

        private static Length Scale(Length value, Length from, Length to)
        {
            return from == to ? value : new Length((long)(((Int128)value.Emu * to.Emu) / from.Emu));
        }
    }

    /// <summary>Changes the crop of a picture whose frame has changed its shape, so that the image is not distorted: about the same middle, more of it shows in one direction, or less in the other.</summary>
    /// <param name="crop">The crop.</param>
    /// <param name="width">The new width of the frame as a part of the old one.</param>
    /// <param name="height">The new height of the frame as a part of the old one.</param>
    /// <returns>The crop for the new frame.</returns>
    internal static CropInsets KeepAspect(CropInsets crop, double width, double height)
    {
        if (width == height)
        {
            return crop;
        }

        double shownWidth = 1 - crop.Left.ToFraction() - crop.Right.ToFraction();
        double shownHeight = 1 - crop.Top.ToFraction() - crop.Bottom.ToFraction();
        bool isPadded = crop.Left.Units < 0 || crop.Right.Units < 0 || crop.Top.Units < 0 || crop.Bottom.Units < 0;
        double most = isPadded ? double.MaxValue : 1;
        double wider = Math.Max(1, width / height);
        double higher = Math.Max(1, height / width);
        double shrink = Math.Min(1, Math.Min(most / (shownWidth * wider), most / (shownHeight * higher)));
        (Ratio left, Ratio right) = Around(crop.Left.ToFraction(), shownWidth, shownWidth * wider * shrink, isPadded);
        (Ratio top, Ratio bottom) = Around(crop.Top.ToFraction(), shownHeight, shownHeight * higher * shrink, isPadded);
        var kept = new CropInsets(left, top, right, bottom);
        return PictureFrame.IsValidCrop(kept) ? kept : crop;
    }

    // The insets of a part of the image with the same middle, moved into the image where it would leave it.
    private static (Ratio Before, Ratio After) Around(double inset, double shown, double length, bool isPadded)
    {
        double start = inset + ((shown - length) / 2);
        if (!isPadded)
        {
            start = Math.Clamp(start, 0, Math.Max(0, 1 - length));
        }

        return (CropMath.Round(start), CropMath.Round(1 - start - length));
    }
}
