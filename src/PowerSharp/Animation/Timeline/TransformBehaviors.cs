// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;

namespace PowerSharp.Animation;

/// <summary>A motion along a path or between two points (FR-ANI-417). The points are offsets from the declared center.</summary>
/// <param name="path">The path, or <see langword="null"/>.</param>
/// <param name="from">The first point without a path, or <see langword="null"/> for the place below.</param>
/// <param name="to">The last point without a path; with <paramref name="isOffset"/> the way.</param>
/// <param name="isOffset">Whether <paramref name="to"/> is added to the first point.</param>
/// <param name="mode">How the place joins the one below.</param>
/// <param name="accumulates">Whether each pass goes on from the end of the one before.</param>
/// <param name="movesX">Whether the target moves sideways.</param>
/// <param name="movesY">Whether the target moves up and down.</param>
internal sealed class MotionProgram(FlattenedMotionPath? path, SlidePoint? from, SlidePoint to, bool isOffset, CompositionMode mode, bool accumulates, bool movesX, bool movesY) : BehaviorProgram
{
    /// <inheritdoc/>
    public override VisualChange Change => VisualChange.Motion;

    /// <inheritdoc/>
    public override void Apply(ref SlotValues values, Slot slot, in BehaviorMoment moment)
    {
        SlidePoint point = PointAt(in values, slot, moment.Progress);
        if (accumulates && moment.Iteration > 0)
        {
            SlidePoint end = PointAt(in values, slot, 1);
            point = new SlidePoint(point.X + (end.X * moment.Iteration), point.Y + (end.Y * moment.Iteration));
        }

        double baseX = mode == CompositionMode.Sum ? values.Place.X : slot.Declared.X;
        double baseY = mode == CompositionMode.Sum ? values.Place.Y : slot.Declared.Y;
        values.Place = values.Place with { X = movesX ? baseX + point.X : values.Place.X, Y = movesY ? baseY + point.Y : values.Place.Y };
    }

    private SlidePoint PointAt(in SlotValues values, Slot slot, double progress)
    {
        if (path is not null)
        {
            return path.PointAtFraction(progress);
        }

        SlidePoint start = from ?? (mode == CompositionMode.Sum || isOffset ? SlidePoint.Zero : new SlidePoint(values.Place.X - slot.Declared.X, values.Place.Y - slot.Declared.Y));
        return isOffset
            ? new SlidePoint(start.X + (to.X * progress), start.Y + (to.Y * progress))
            : new SlidePoint(start.X + ((to.X - start.X) * progress), start.Y + ((to.Y - start.Y) * progress));
    }
}

/// <summary>A rotation about the center (FR-ANI-418), in degrees.</summary>
/// <param name="from">The first angle, or <see langword="null"/> for the angle below.</param>
/// <param name="to">The last angle; with <paramref name="isOffset"/> the way.</param>
/// <param name="isOffset">Whether <paramref name="to"/> is added.</param>
/// <param name="mode">How the angle joins the one below.</param>
/// <param name="accumulates">Whether each pass goes on from the end of the one before.</param>
internal sealed class RotationProgram(double? from, double to, bool isOffset, CompositionMode mode, bool accumulates) : BehaviorProgram
{
    /// <inheritdoc/>
    public override VisualChange Change => VisualChange.Motion;

    /// <inheritdoc/>
    public override void Apply(ref SlotValues values, Slot slot, in BehaviorMoment moment)
    {
        double start = from ?? (isOffset ? 0 : values.Rotation);
        double way = isOffset ? to : to - start;
        double angle = start + (way * moment.Progress);
        if (accumulates)
        {
            angle += (start + way) * moment.Iteration;
        }

        values.Rotation = AttributeSandwich.Compose(mode, values.Rotation, angle);
    }
}

/// <summary>A scale about the center (FR-ANI-418). A scale without a start multiplies what is below it.</summary>
/// <param name="from">The first scale, or <see langword="null"/>.</param>
/// <param name="to">The last scale, or <see langword="null"/>.</param>
/// <param name="by">The factor at the end, or <see langword="null"/>.</param>
/// <param name="mode">How the scale joins the one below.</param>
/// <param name="zoomContents">Whether the contents are scaled as a picture, which the state says and the engine does not use.</param>
internal sealed class ScaleProgram((double X, double Y)? from, (double X, double Y)? to, (double X, double Y)? by, CompositionMode mode, bool? zoomContents) : BehaviorProgram
{
    /// <inheritdoc/>
    public override VisualChange Change => VisualChange.Motion;

    /// <summary>Converts a point of a scale.</summary>
    /// <param name="point">The point.</param>
    /// <returns>The factors, or <see langword="null"/>.</returns>
    public static (double X, double Y)? Factors(ScalePoint? point)
    {
        return point is { } scale ? (scale.X.Units / (double)Ratio.UnitsPerWhole, scale.Y.Units / (double)Ratio.UnitsPerWhole) : null;
    }

    /// <inheritdoc/>
    public override void Apply(ref SlotValues values, Slot slot, in BehaviorMoment moment)
    {
        values.ZoomContents = zoomContents ?? values.ZoomContents;
        values.ScaleX = Scale(values.ScaleX, from?.X, to?.X, by?.X, moment.Progress);
        values.ScaleY = Scale(values.ScaleY, from?.Y, to?.Y, by?.Y, moment.Progress);
    }

    private double Scale(double below, double? first, double? last, double? factor, double progress)
    {
        if (first is null && last is null)
        {
            return below * (1 + (((factor ?? 1) - 1) * progress));
        }

        double start = first ?? below;
        double end = last ?? (start * (factor ?? 1));
        return AttributeSandwich.Compose(mode, below, start + ((end - start) * progress));
    }
}
