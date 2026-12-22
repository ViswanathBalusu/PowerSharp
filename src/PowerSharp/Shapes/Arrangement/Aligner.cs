// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Shapes.Arrangement;

/// <summary>Alignment by translation only (spec 09 section 6.13, FR-SHP-230..232, FR-SHP-236).</summary>
internal static class Aligner
{
    /// <summary>The translations that an alignment makes; computed without changing anything.</summary>
    internal readonly record struct Plan(ArrangementTargets? Targets, IReadOnlyList<(Shape Shape, Length X, Length Y)> Moves);

    public static void Align(ShapeTree tree, IReadOnlyList<Shape> shapes, ShapeAlignment alignment, AlignOptions options)
    {
        Plan plan = CreatePlan(tree, shapes, alignment, options);
        plan.Targets?.Move(plan.Moves);
    }

    public static Plan CreatePlan(ShapeTree tree, IReadOnlyList<Shape> shapes, ShapeAlignment alignment, AlignOptions options)
    {
        ModelProperty.ThrowIfUndefined(alignment, nameof(alignment));
        ModelProperty.ThrowIfUndefined(options.RelativeTo, nameof(options));
        if (ArrangementTargets.Create(tree, shapes, options.Bounds) is not { } targets)
        {
            return new Plan(null, []);
        }

        Shape? key = options.RelativeTo == AlignReference.KeyShape ? FindKey(shapes, options.KeyShape) : null;
        var bounds = new Rect2D[shapes.Count];
        for (int i = 0; i < bounds.Length; i++)
        {
            bounds[i] = targets.Measure(shapes[i]);
        }

        Rect2D reference = options.RelativeTo switch
        {
            AlignReference.Slide => targets.MeasurePage(),
            AlignReference.KeyShape => targets.Measure(key!),
            _ => Union(bounds),
        };

        bool horizontal = alignment is ShapeAlignment.Left or ShapeAlignment.Center or ShapeAlignment.Right;
        var moves = new List<(Shape, Length, Length)>(bounds.Length);
        for (int i = 0; i < bounds.Length; i++)
        {
            if (ReferenceEquals(shapes[i], key))
            {
                continue;
            }

            Length delta = ArrangementTargets.Round(Delta(bounds[i], reference, alignment));
            moves.Add((shapes[i], horizontal ? delta : Length.Zero, horizontal ? Length.Zero : delta));
        }

        return new Plan(targets, moves);
    }

    private static Shape FindKey(IReadOnlyList<Shape> shapes, Shape? key)
    {
        for (int i = 0; i < shapes.Count; i++)
        {
            if (ReferenceEquals(shapes[i], key))
            {
                return key!;
            }
        }

        throw new ArgumentException("Key-shape alignment needs AlignOptions.KeyShape to be one of the shapes.", nameof(key));
    }

    // Edges are added as doubles: a rectangle of a damaged file can be near the ends of the 64-bit range.
    private static double Delta(Rect2D own, Rect2D reference, ShapeAlignment alignment)
    {
        return alignment switch
        {
            ShapeAlignment.Left => (double)reference.Left.Emu - own.Left.Emu,
            ShapeAlignment.Right => (double)reference.Right.Emu - own.Right.Emu,
            ShapeAlignment.Center => (((double)reference.Left.Emu + reference.Right.Emu) - ((double)own.Left.Emu + own.Right.Emu)) / 2.0,
            ShapeAlignment.Top => (double)reference.Top.Emu - own.Top.Emu,
            ShapeAlignment.Bottom => (double)reference.Bottom.Emu - own.Bottom.Emu,
            _ => (((double)reference.Top.Emu + reference.Bottom.Emu) - ((double)own.Top.Emu + own.Bottom.Emu)) / 2.0,
        };
    }

    // Unlike Rect2D.Union this counts shapes without width or height.
    private static Rect2D Union(Rect2D[] bounds)
    {
        Length left = bounds[0].Left;
        Length top = bounds[0].Top;
        Length right = bounds[0].Right;
        Length bottom = bounds[0].Bottom;
        for (int i = 1; i < bounds.Length; i++)
        {
            left = new Length(Math.Min(left.Emu, bounds[i].Left.Emu));
            top = new Length(Math.Min(top.Emu, bounds[i].Top.Emu));
            right = new Length(Math.Max(right.Emu, bounds[i].Right.Emu));
            bottom = new Length(Math.Max(bottom.Emu, bounds[i].Bottom.Emu));
        }

        return Rect2D.FromEdges(left, top, right, bottom);
    }
}
