// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Scene;

/// <summary>The measures of an arrowhead in points (FR-SCN-104, spec 24 section 6.5.3), measured in pictures of PowerPoint 16.0 build 20625.</summary>
/// <param name="Type">The kind; never <see cref="LineEndType.None"/>.</param>
/// <param name="Length">The length along the axis; for the open arrow from its apex to the ends of its center lines.</param>
/// <param name="HalfWidth">Half of the width across the axis; for the open arrow to the ends of its center lines.</param>
/// <param name="Inset">Where the notch of a stealth head or the apex of the center lines of an open arrow is, from the tip.</param>
/// <param name="Shortening">How far from the tip the line starts.</param>
/// <param name="Reach">How far from the tip the path has the point that the axis runs through.</param>
/// <param name="LineWidth">The width of the line, which the open arrow is drawn with.</param>
internal readonly record struct ArrowheadShape(LineEndType Type, float Length, float HalfWidth, float Inset, float Shortening, float Reach, float LineWidth)
{
    /// <summary>Heads of thinner lines are as large as on a line of this width.</summary>
    private const float MinWidth = 2;

    private static ReadOnlySpan<float> Factors => [2, 3, 5];

    private static ReadOnlySpan<float> ArrowLengths => [2, 3, 4.5f];

    private static ReadOnlySpan<float> ArrowHalfWidths => [1.25f, 1.75f, 2.5f];

    /// <summary>Gets the head of a line, or <see langword="null"/> when the end is plain.</summary>
    internal static ArrowheadShape? Of(LineEnd? end, StrokeStyle style)
    {
        // PowerPoint puts no cap on an end with a head. A square one would show beside narrow heads, so the line starts later by its length.
        return Of(end, style.Width) is not { } shape ? null
            : style.Cap == StrokeCap.Square && shape.Type is LineEndType.Arrow or LineEndType.Stealth ? shape with { Shortening = shape.Shortening + (style.Width / 2) }
            : shape;
    }

    /// <summary>Gets the head of a line with flat caps, or <see langword="null"/> when the end is plain.</summary>
    internal static ArrowheadShape? Of(LineEnd? end, float lineWidth)
    {
        if (end is null || end.Type is LineEndType.None or not (LineEndType.Triangle or LineEndType.Stealth or LineEndType.Diamond or LineEndType.Oval or LineEndType.Arrow))
        {
            return null;
        }

        int width = Math.Clamp((int)(end.Width ?? LineDefaults.EndWidth), 0, 2);
        int length = Math.Clamp((int)(end.Length ?? LineDefaults.EndLength), 0, 2);
        float unit = Math.Max(lineWidth, MinWidth);
        float along = Factors[length] * unit;
        float half = Factors[width] * unit / 2;
        switch (end.Type)
        {
            case LineEndType.Triangle:
                return new ArrowheadShape(end.Type, along, half, along, along - (unit / 2), along, lineWidth);
            case LineEndType.Stealth:
                float notch = (length + 1) * unit;
                return new ArrowheadShape(end.Type, along, half, notch, notch, notch, lineWidth);
            case LineEndType.Arrow:
                along = ArrowLengths[length] * unit;
                half = ArrowHalfWidths[width] * unit;

                // The miter of the center lines reaches the end of the path.
                float apex = lineWidth / 2 * MathF.Sqrt((along * along) + (half * half)) / half;
                return new ArrowheadShape(end.Type, along, half, apex, apex, apex, lineWidth);
            default:
                return new ArrowheadShape(end.Type, along, half, 0, 0, along / 2, lineWidth);
        }
    }
}

/// <summary>Draws arrowheads as paths of their own, with the paint of the line (FR-SCN-104). Dashes, compound lines and caps do not change them.</summary>
internal static class ArrowheadEmitter
{
    internal static void Emit(DisplayListBuilder builder, ArrowheadShape shape, List<ArrowheadPlacement> places, PaintId paint)
    {
        foreach (ArrowheadPlacement place in places)
        {
            PathId path = builder.AddPath(GetPath(shape, place));
            if (shape.Type == LineEndType.Arrow)
            {
                builder.StrokePath(path, builder.AddStroke(new StrokeStyle(shape.LineWidth, StrokeCap.Round, StrokeJoin.Miter)), paint);
            }
            else
            {
                builder.FillPath(path, paint, FillRule.NonZero);
            }
        }
    }

    /// <summary>Gets the outline of a head, or the center lines of an open arrow.</summary>
    internal static Path GetPath(ArrowheadShape shape, ArrowheadPlacement place)
    {
        var builder = new PathBuilder();
        switch (shape.Type)
        {
            case LineEndType.Triangle:
                _ = builder.MoveTo(At(0, 0)).LineTo(At(shape.Length, shape.HalfWidth)).LineTo(At(shape.Length, -shape.HalfWidth)).Close();
                break;
            case LineEndType.Stealth:
                _ = builder.MoveTo(At(0, 0)).LineTo(At(shape.Length, shape.HalfWidth)).LineTo(At(shape.Inset, 0)).LineTo(At(shape.Length, -shape.HalfWidth)).Close();
                break;
            case LineEndType.Diamond:
                float half = shape.Length / 2;
                _ = builder.MoveTo(At(-half, 0)).LineTo(At(0, shape.HalfWidth)).LineTo(At(half, 0)).LineTo(At(0, -shape.HalfWidth)).Close();
                break;
            case LineEndType.Oval:
                float rotation = (float)DeterministicMath.Atan2(place.Axis.Y, place.Axis.X);
                _ = builder.MoveTo(At(shape.Length / 2, 0)).ArcTo(place.Tip, new Vector2(shape.Length / 2, shape.HalfWidth), rotation, 0, MathF.Tau).Close();
                break;
            default:
                float end = shape.Inset + shape.Length;
                _ = builder.MoveTo(At(end, shape.HalfWidth)).LineTo(At(shape.Inset, 0)).LineTo(At(end, -shape.HalfWidth));
                break;
        }

        return builder.ToPath();

        Vector2 At(float along, float across)
        {
            return place.Tip + (place.Axis * along) + (new Vector2(-place.Axis.Y, place.Axis.X) * across);
        }
    }
}
