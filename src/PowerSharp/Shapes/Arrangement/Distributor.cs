// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Shapes.Arrangement;

/// <summary>Distribution with equal gaps, which are negative when the shapes overlap (spec 09 section 6.13, FR-SHP-233, FR-SHP-234).</summary>
internal static class Distributor
{
    public static void Distribute(ShapeTree tree, IReadOnlyList<Shape> shapes, DistributeDirection direction, DistributeOptions options)
    {
        Aligner.Plan plan = CreatePlan(tree, shapes, direction, options);
        plan.Targets?.Move(plan.Moves);
    }

    /// <summary>The translations that a distribution makes; computed without changing anything.</summary>
    public static Aligner.Plan CreatePlan(ShapeTree tree, IReadOnlyList<Shape> shapes, DistributeDirection direction, DistributeOptions options)
    {
        ModelProperty.ThrowIfUndefined(direction, nameof(direction));
        ModelProperty.ThrowIfUndefined(options.RelativeTo, nameof(options));
        if (options.RelativeTo == AlignReference.KeyShape)
        {
            throw new ArgumentException("Distribution is relative to the selection or the slide, not to a key shape.", nameof(options));
        }

        if (ArrangementTargets.Create(tree, shapes, options.Bounds) is not { } targets)
        {
            return new Aligner.Plan(null, []);
        }

        bool page = options.RelativeTo == AlignReference.Slide;
        int count = shapes.Count;
        Length? spacing = options.Spacing;
        if (!page && spacing is null && count < 3)
        {
            return new Aligner.Plan(null, []);
        }

        bool horizontal = direction == DistributeDirection.Horizontal;
        var items = new (Shape Shape, double Lead, double Size, int Z)[count];
        for (int i = 0; i < count; i++)
        {
            Rect2D bounds = targets.Measure(shapes[i]);
            (double lead, double trail) = Edges(bounds, horizontal);
            items[i] = (shapes[i], lead, trail - lead, targets.ZIndex(shapes[i]));
        }

        // The z-order positions differ, so the order is total.
        Array.Sort(items, static (a, b) => a.Lead != b.Lead ? a.Lead.CompareTo(b.Lead) : a.Z.CompareTo(b.Z));

        double start = items[0].Lead;
        double end = items[count - 1].Lead + items[count - 1].Size;
        if (page)
        {
            (start, end) = Edges(targets.MeasurePage(), horizontal);
        }

        double sizes = 0;
        foreach ((_, _, double size, _) in items)
        {
            sizes += size;
        }

        // One shape on the page is centred: it starts half the free space after the leading edge.
        double gap = count > 1 ? (end - start - sizes) / (count - 1) : 0;
        double before = count > 1 ? 0 : (end - start - sizes) / 2.0;
        if (spacing is { } fixedGap)
        {
            // From the first shape, or with the whole run centred on the page (FR-SHP-235).
            gap = fixedGap.Emu;
            before = page ? (end - start - sizes - ((count - 1) * gap)) / 2.0 : 0;
        }
        var moves = new List<(Shape, Length, Length)>(count);
        for (int i = 0; i < count; i++)
        {
            // With the selection the outer shapes stay, also when rounding would say otherwise; a fixed gap keeps only the first.
            if (page || (i > 0 && (spacing is not null || i < count - 1)))
            {
                Length delta = ArrangementTargets.Round(start + before + (i * gap) - items[i].Lead);
                moves.Add((items[i].Shape, horizontal ? delta : Length.Zero, horizontal ? Length.Zero : delta));
            }

            before += items[i].Size;
        }

        return new Aligner.Plan(targets, moves);
    }

    private static (double Lead, double Trail) Edges(Rect2D bounds, bool horizontal)
    {
        return horizontal ? (bounds.Left.Emu, bounds.Right.Emu) : (bounds.Top.Emu, bounds.Bottom.Emu);
    }
}
