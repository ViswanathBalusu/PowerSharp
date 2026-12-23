// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Animation;
using PowerSharp.Animation.Formulas;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Transitions;

namespace PowerSharp.Rendering.Animation;

/// <summary>What a filter does with a target: what is seen of it, where it goes, and how opaque it is.</summary>
/// <param name="Region">What is seen, by the even-odd rule in the box of the target, or <see langword="null"/> for the whole box.</param>
/// <param name="Placement">Where the target goes in its box, whose edges cut it off.</param>
/// <param name="Opacity">The opacity.</param>
internal readonly record struct RevealMask(Path? Region, Matrix3x2 Placement, double Opacity)
{
    /// <summary>Gets the mask that shows everything.</summary>
    internal static RevealMask Whole { get; } = new(null, Matrix3x2.Identity, 1);

    /// <summary>Gets whether nothing is seen.</summary>
    internal bool IsEmpty => Opacity <= 0 || Region is { IsEmpty: true };
}

/// <summary>
/// The regions that filters and transitions share (FR-ANI-441). Every function gets the size of a box whose corner is the origin and a progress from 0 to 1, and returns one path, which is meant for the even-odd rule: its figures do
/// not overlap (RR-ANI-013). At 0 the path is empty or has no area; at 1 it covers the box.
/// </summary>
internal static class RevealMasks
{
    internal const int BlindBands = 6;
    internal const int CheckerColumns = 16;
    internal const int DissolveCells = 64;
    internal const int BarCount = 64;
    internal const int StripSteps = 16;
    private const int PixelCells = 24;
    private const double Tolerance = 1e-9;

    /// <summary>Gets what a filter shows. What an exit takes away grows as what an entrance with the same filter brings.</summary>
    /// <remarks>
    /// That an exit is the complement and not the entrance played backward is read from the files of PowerPoint: Peek Out moves a shape down beyond its bottom edge under <c>wipe(down)</c>, so the top part has to stay.
    /// </remarks>
    /// <param name="filter">The state of the filter.</param>
    /// <param name="size">The size of the box of the target.</param>
    /// <returns>The mask.</returns>
    internal static RevealMask Of(FilterState filter, SizeF size)
    {
        double shown = Math.Clamp(filter.Progress, 0, 1);
        if (shown >= 1)
        {
            return RevealMask.Whole;
        }

        if (shown <= 0)
        {
            return new RevealMask(Path.Empty, Matrix3x2.Identity, 0);
        }

        switch (filter.Kind)
        {
            case FilterKind.Slide:
                return Slide(filter.Parameter, size, shown);
            case FilterKind.Stretch:
                return Stretch(filter.Parameter, size, shown);
        }

        if (GetRegion(filter, size, filter.IsOut ? 1 - shown : shown) is not { } region)
        {
            // Fade, an image as a mask, which the file does not have, and what is not known.
            return new RevealMask(null, Matrix3x2.Identity, shown);
        }

        return new RevealMask(filter.IsOut ? Complement(region, size) : region, Matrix3x2.Identity, 1);
    }

    /// <summary>Gets the rest of the box, or what a figure that reaches out of it leaves.</summary>
    internal static Path Complement(Path region, SizeF size)
    {
        // The frame is larger than the box and than every figure, so that both stay one inside the other; the box cuts it off.
        RectangleF bounds = region.IsEmpty ? default : region.Bounds;
        float margin = size.Width + size.Height;
        var builder = new PathBuilder();
        AddRectangle(builder, Math.Min(0, bounds.Left) - margin, Math.Min(0, bounds.Top) - margin, Math.Max(size.Width, bounds.Right) + margin, Math.Max(size.Height, bounds.Bottom) + margin);
        Append(builder, region);
        return builder.ToPath();
    }

    /// <summary>A straight front that moves over the box.</summary>
    /// <param name="size">The box.</param>
    /// <param name="motion">Where the front goes.</param>
    /// <param name="q">The progress.</param>
    internal static Path Wipe(SizeF size, SideDirection motion, double q)
    {
        double w = size.Width;
        double h = size.Height;
        return motion switch
        {
            SideDirection.Left => TransitionFrame.Rectangle(w * (1 - q), 0, w, h),
            SideDirection.Right => TransitionFrame.Rectangle(0, 0, w * q, h),
            SideDirection.Up => TransitionFrame.Rectangle(0, h * (1 - q), w, h),
            _ => TransitionFrame.Rectangle(0, 0, w, h * q),
        };
    }

    /// <summary>Bands that open downward, or to the right when they stand.</summary>
    internal static Path Blinds(SizeF size, bool isVertical, double q)
    {
        var builder = new PathBuilder();
        double thickness = (isVertical ? size.Width : size.Height) / (double)BlindBands;
        for (int i = 0; i < BlindBands; i++)
        {
            AddBand(builder, size, isVertical, i * thickness, (i + q) * thickness);
        }

        return builder.ToPath();
    }

    /// <summary>Squares that open to the right one column after the other, or downward one row after the other; every second row is moved by half a square.</summary>
    internal static Path Checkerboard(SizeF size, bool isVertical, double q)
    {
        double along = isVertical ? size.Height : size.Width;
        double across = isVertical ? size.Width : size.Height;
        var builder = new PathBuilder();
        double cell = along / CheckerColumns;
        int rows = cell > 0 ? (int)Math.Min(Math.Ceiling((across / cell) - Tolerance), 1024) : 0;
        for (int row = 0; row < rows; row++)
        {
            double shift = row % 2 == 0 ? 0 : -0.5;
            for (int column = 0; column < CheckerColumns + (row % 2); column++)
            {
                double open = Math.Clamp(2 * (q - (column / (2.0 * CheckerColumns))), 0, 1);
                double start = Math.Clamp((column + shift) * cell, 0, along);
                double end = Math.Clamp((column + shift + open) * cell, 0, along);
                if (end > start)
                {
                    double top = row * cell;
                    double bottom = Math.Min((row + 1) * cell, across);
                    AddRectangle(builder, isVertical ? top : start, isVertical ? start : top, isVertical ? bottom : end, isVertical ? end : bottom);
                }
            }
        }

        return builder.ToPath();
    }

    /// <summary>A circle that grows until it holds the box.</summary>
    internal static Path Circle(SizeF size, double q)
    {
        double w = size.Width;
        double h = size.Height;
        return Sectors(size, Math.Sqrt((w * w) + (h * h)) / 2 * q, 1, 0, 2 * Math.PI);
    }

    internal static Path Diamond(SizeF size, double q)
    {
        float cx = size.Width / 2;
        float cy = size.Height / 2;
        float x = (float)(size.Width * q);
        float y = (float)(size.Height * q);
        return TransitionFrame.Polygon([new(cx, cy - y), new(cx + x, cy), new(cx, cy + y), new(cx - x, cy)]);
    }

    internal static Path Plus(SizeF size, double q)
    {
        float left = (float)(size.Width * (1 - q) / 2);
        float right = size.Width - left;
        float top = (float)(size.Height * (1 - q) / 2);
        float bottom = size.Height - top;
        (float w, float h) = (size.Width, size.Height);
        return TransitionFrame.Polygon(
            [new(left, 0), new(right, 0), new(right, top), new(w, top), new(w, bottom), new(right, bottom), new(right, h), new(left, h), new(left, bottom), new(0, bottom), new(0, top), new(left, top)]);
    }

    /// <summary>A rectangle with the proportions of the box.</summary>
    internal static Path Box(SizeF size, double q)
    {
        double x = size.Width * (1 - q) / 2;
        double y = size.Height * (1 - q) / 2;
        return TransitionFrame.Rectangle(x, y, size.Width - x, size.Height - y);
    }

    /// <summary>A door that opens from the middle, or closes from the sides.</summary>
    /// <param name="size">The box.</param>
    /// <param name="isVertical">Whether the edges of the door stand.</param>
    /// <param name="isIn">Whether it closes from the sides.</param>
    /// <param name="q">The progress.</param>
    internal static Path Barn(SizeF size, bool isVertical, bool isIn, double q)
    {
        double extent = isVertical ? size.Width : size.Height;
        var builder = new PathBuilder();
        if (isIn)
        {
            AddBand(builder, size, isVertical, 0, extent * q / 2);
            AddBand(builder, size, isVertical, extent * (1 - (q / 2)), extent);
        }
        else
        {
            AddBand(builder, size, isVertical, extent * (1 - q) / 2, extent * (1 + q) / 2);
        }

        return builder.ToPath();
    }

    /// <summary>Stairs that move into a corner.</summary>
    internal static Path Strips(SizeF size, CornerDirection motion, double q)
    {
        bool toLeft = motion is CornerDirection.LeftUp or CornerDirection.LeftDown;
        bool toTop = motion is CornerDirection.LeftUp or CornerDirection.RightUp;
        var builder = new PathBuilder();
        double height = size.Height / (double)StripSteps;
        for (int i = 0; i < StripSteps; i++)
        {
            // The step is as far as the diagonal front is in the middle of its row.
            double reach = Math.Clamp((2 * q) - ((i + 0.5) / StripSteps), 0, 1) * size.Width;
            if (reach > 0)
            {
                double top = toTop ? size.Height - ((i + 1) * height) : i * height;
                AddRectangle(builder, toLeft ? size.Width - reach : 0, top, toLeft ? size.Width : reach, top + height);
            }
        }

        return builder.ToPath();
    }

    /// <summary>Two hands that go from the top down both sides.</summary>
    internal static Path Wedge(SizeF size, double q)
    {
        return Sectors(size, Reach(size), 1, -Math.PI * q, 2 * Math.PI * q);
    }

    /// <summary>Hands that go around from equal distances, the first from the top.</summary>
    internal static Path Wheel(SizeF size, int spokes, bool isClockwise, double q)
    {
        double sweep = 2 * Math.PI / spokes * q;
        return Sectors(size, Reach(size), spokes, isClockwise ? 0 : -sweep, sweep);
    }

    internal static Path Dissolve(SizeF size, SeededRandom random, double q)
    {
        double cell = Math.Max(size.Width, size.Height) / (double)DissolveCells;
        return cell > 0 ? Cells(size, random, q, CountOf(size.Width / cell), CountOf(size.Height / cell), cell, cell) : Path.Empty;
    }

    internal static Path RandomBars(SizeF size, bool isVertical, SeededRandom random, double q, int count = BarCount)
    {
        double thickness = (isVertical ? size.Width : size.Height) / (double)count;
        var builder = new PathBuilder();
        for (int i = 0; i < count;)
        {
            int end = i;
            while (end < count && random.DoubleAt((ulong)end) < q)
            {
                end++;
            }

            // Neighbors are one band, so that no seam shows between them.
            if (end > i)
            {
                AddBand(builder, size, isVertical, i * thickness, end * thickness);
            }

            i = end + 1;
        }

        return builder.ToPath();
    }

    private static Path? GetRegion(FilterState filter, SizeF size, double q)
    {
        FilterParameter? parameter = filter.Parameter;
        bool isIn = parameter is FilterParameter.In;
        switch (filter.Kind)
        {
            case FilterKind.Barn:
                return Barn(size, parameter is FilterParameter.InVertical or FilterParameter.OutVertical, parameter is FilterParameter.InHorizontal or FilterParameter.InVertical, q);
            case FilterKind.Blinds:
                return Blinds(size, parameter is FilterParameter.Vertical, q);
            case FilterKind.Box:
                return Centered(Box);
            case FilterKind.Checkerboard:
                return Checkerboard(size, parameter is FilterParameter.Down, q);
            case FilterKind.Circle:
                return Centered(Circle);
            case FilterKind.Diamond:
                return Centered(Diamond);
            case FilterKind.Plus:
                return Centered(Plus);
            case FilterKind.Dissolve:
                return Dissolve(size, RandomOf(filter), q);
            case FilterKind.Pixelate:
                double pixel = Math.Max(size.Width, size.Height) / (double)PixelCells;
                return pixel > 0 ? Cells(size, RandomOf(filter), q, CountOf(size.Width / pixel), CountOf(size.Height / pixel), pixel, pixel) : Path.Empty;
            case FilterKind.RandomBar:
                return RandomBars(size, parameter is FilterParameter.Vertical, RandomOf(filter), q);
            case FilterKind.Strips:
                return Strips(size, parameter switch
                {
                    FilterParameter.DownRight => CornerDirection.RightDown,
                    FilterParameter.UpLeft => CornerDirection.LeftUp,
                    FilterParameter.UpRight => CornerDirection.RightUp,
                    _ => CornerDirection.LeftDown,
                }, q);
            case FilterKind.Wedge:
                return Wedge(size, q);
            case FilterKind.Wheel:
                return Wheel(size, Math.Clamp(filter.Spokes ?? 1, 1, WheelOptions.MaxSpokes), isClockwise: true, q);
            case FilterKind.Wipe:
                // The word names the edge where the wipe begins.
                return Wipe(size, parameter switch
                {
                    FilterParameter.Up => SideDirection.Down,
                    FilterParameter.Down => SideDirection.Up,
                    FilterParameter.Right => SideDirection.Left,
                    _ => SideDirection.Right,
                }, q);
            default:
                return null;
        }

        // A figure that comes from outside leaves a shrinking one in the middle.
        Path Centered(Func<SizeF, double, Path> figure)
        {
            return isIn ? Complement(figure(size, 1 - q), size) : figure(size, q);
        }
    }

    private static SeededRandom RandomOf(FilterState filter)
    {
        return new SeededRandom(unchecked((ulong)filter.Seed));
    }

    // The target moves in from an edge of its box.
    private static RevealMask Slide(FilterParameter? parameter, SizeF size, double shown)
    {
        float away = (float)(1 - shown);
        Vector2 offset = parameter switch
        {
            FilterParameter.FromTop => new(0, -size.Height * away),
            FilterParameter.FromBottom => new(0, size.Height * away),
            FilterParameter.FromRight => new(size.Width * away, 0),
            _ => new(-size.Width * away, 0),
        };
        return new RevealMask(null, Matrix3x2.CreateTranslation(offset), 1);
    }

    // The target grows from an edge, or from the middle to both sides.
    private static RevealMask Stretch(FilterParameter? parameter, SizeF size, double shown)
    {
        float s = (float)shown;
        Matrix3x2 place = parameter switch
        {
            FilterParameter.FromTop or FilterParameter.Up => Matrix3x2.CreateScale(1, s),
            FilterParameter.FromBottom or FilterParameter.Down => Matrix3x2.CreateScale(1, s, new Vector2(0, size.Height)),
            FilterParameter.FromLeft or FilterParameter.Left => Matrix3x2.CreateScale(s, 1),
            FilterParameter.FromRight or FilterParameter.Right => Matrix3x2.CreateScale(s, 1, new Vector2(size.Width, 0)),
            FilterParameter.Vertical => Matrix3x2.CreateScale(1, s, new Vector2(0, size.Height / 2)),
            _ => Matrix3x2.CreateScale(s, 1, new Vector2(size.Width / 2, 0)),
        };
        return new RevealMask(null, place, 1);
    }

    private static int CountOf(double cells)
    {
        return (int)Math.Ceiling(cells - Tolerance);
    }

    /// <summary>Cells of a grid whose random number lies below the progress; neighbors in a row are one rectangle.</summary>
    internal static Path Cells(SizeF size, SeededRandom random, double q, int columns, int rows, double cellWidth, double cellHeight)
    {
        var builder = new PathBuilder();
        for (int row = 0; row < rows; row++)
        {
            for (int column = 0; column < columns;)
            {
                int end = column;
                while (end < columns && random.DoubleAt((ulong)((row * columns) + end)) < q)
                {
                    end++;
                }

                if (end > column)
                {
                    AddRectangle(builder, column * cellWidth, row * cellHeight, Math.Min(end * cellWidth, size.Width), Math.Min((row + 1) * cellHeight, size.Height));
                }

                column = end + 1;
            }
        }

        return builder.ToPath();
    }

    // Longer than the way from the middle to a corner.
    private static double Reach(SizeF size)
    {
        return size.Width + size.Height;
    }

    /// <summary>Makes sectors about the center of the box.</summary>
    /// <param name="size">The box.</param>
    /// <param name="radius">The radius.</param>
    /// <param name="count">The number of sectors, at equal distances.</param>
    /// <param name="start">Where the first one starts, clockwise from the top.</param>
    /// <param name="sweep">The angle of each, clockwise.</param>
    private static Path Sectors(SizeF size, double radius, int count, double start, double sweep)
    {
        var center = new Vector2(size.Width / 2, size.Height / 2);
        var radii = new Vector2((float)radius);
        var builder = new PathBuilder();
        if (!(radius > 0 && sweep > 0))
        {
            return Path.Empty;
        }

        bool isWhole = sweep >= (2 * Math.PI) - Tolerance;
        for (int i = 0; i < count; i++)
        {
            double from = start + (2 * Math.PI * i / count) - (Math.PI / 2);
            (double sin, double cos) = DeterministicMath.SinCos(from);
            Vector2 first = center + new Vector2((float)(radius * cos), (float)(radius * sin));
            _ = isWhole ? builder.MoveTo(first) : builder.MoveTo(center).LineTo(first);
            _ = builder.ArcTo(center, radii, 0, (float)from, (float)sweep).Close();
        }

        return builder.ToPath();
    }

    private static void AddBand(PathBuilder builder, SizeF size, bool isVertical, double from, double to)
    {
        if (isVertical)
        {
            AddRectangle(builder, from, 0, to, size.Height);
        }
        else
        {
            AddRectangle(builder, 0, from, size.Width, to);
        }
    }

    private static void AddRectangle(PathBuilder builder, double left, double top, double right, double bottom)
    {
        _ = builder.MoveTo(new((float)left, (float)top)).LineTo(new((float)right, (float)top)).LineTo(new((float)right, (float)bottom)).LineTo(new((float)left, (float)bottom)).Close();
    }

    private static void Append(PathBuilder builder, Path path)
    {
        ReadOnlySpan<Vector2> points = path.Points;
        foreach (PathVerb verb in path.Verbs)
        {
            _ = verb switch
            {
                PathVerb.MoveTo => builder.MoveTo(points[0]),
                PathVerb.LineTo => builder.LineTo(points[0]),
                PathVerb.QuadTo => builder.QuadTo(points[0], points[1]),
                PathVerb.CubicTo => builder.CubicTo(points[0], points[1], points[2]),
                _ => builder.Close(),
            };
            points = points[verb.PointCount()..];
        }
    }
}
