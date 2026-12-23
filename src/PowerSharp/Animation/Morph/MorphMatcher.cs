// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Pictures;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Transitions;

namespace PowerSharp.Animation.Morph;

/// <summary>Two shapes that a Morph transition takes to be one.</summary>
/// <param name="Outgoing">The shape of the slide that leaves.</param>
/// <param name="Incoming">The shape of the slide that comes.</param>
public sealed record MorphPair(Shape Outgoing, Shape Incoming);

/// <summary>Pairs the shapes of two slides for Morph without rendering them (spec 20 FR-ANI-570, FR-ANI-576).</summary>
public static class MorphMatcher
{
    private const int MaxShapes = 2000;

    /// <summary>Matches the shapes of the slide that leaves with those of the slide that comes.</summary>
    /// <param name="outgoing">The slide that leaves.</param>
    /// <param name="incoming">The slide that comes.</param>
    /// <param name="granularity">What the transition morphs; the shapes are matched the same way for each value.</param>
    /// <returns>The pairs, each shape in at most one, in the order of the incoming shapes.</returns>
    public static IReadOnlyList<MorphPair> Match(Slide outgoing, Slide incoming, MorphGranularity granularity = MorphGranularity.ByObject)
    {
        ArgumentNullException.ThrowIfNull(outgoing);
        ArgumentNullException.ThrowIfNull(incoming);
        _ = granularity;
        List<Shape> from = [.. outgoing.Shapes.Descendants().Where(static one => !one.IsHidden).Take(MaxShapes)];
        List<Shape> to = [.. incoming.Shapes.Descendants().Where(static one => !one.IsHidden).Take(MaxShapes)];
        var pairs = new Dictionary<Shape, Shape>(ReferenceEqualityComparer.Instance);
        var used = new HashSet<Shape>(ReferenceEqualityComparer.Instance);

        void Pair(Func<Shape, Shape, bool> same)
        {
            foreach (Shape shape in to)
            {
                if (pairs.ContainsKey(shape))
                {
                    continue;
                }

                Shape? best = null;
                double nearest = double.MaxValue;
                foreach (Shape other in from)
                {
                    if (!used.Contains(other) && same(other, shape) && Distance(other, shape) is var distance && distance < nearest)
                    {
                        best = other;
                        nearest = distance;
                    }
                }

                if (best is not null)
                {
                    pairs.Add(shape, best);
                    _ = used.Add(best);
                }
            }
        }

        Pair(static (a, b) => a.Name.StartsWith("!!", StringComparison.Ordinal) && string.Equals(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
        Pair(static (a, b) => a.CreationId is { } id && b.CreationId == id);
        Pair(static (a, b) => a.Kind == b.Kind && a.Name.Length > 0 && string.Equals(a.Name, b.Name, StringComparison.Ordinal));
        Pair(static (a, b) => a.Kind == b.Kind && TextOf(a) is { Length: > 0 } text && text == TextOf(b));
        Pair(static (a, b) => a is PictureFrame { Image: { } first } && b is PictureFrame { Image: { } second } && first.Equals(second));
        Pair(static (a, b) => a is AutoShape { Geometry: { } first } && b is AutoShape { Geometry: { } second } && first.Equals(second));
        return [.. to.Where(pairs.ContainsKey).Select(shape => new MorphPair(pairs[shape], shape))];
    }

    private static string? TextOf(Shape shape)
    {
        return shape is AutoShape { TextBody: { } body } ? string.Join('\n', body.Paragraphs.Select(static one => one.Text)) : null;
    }

    private static double Distance(Shape first, Shape second)
    {
        Primitives.Geometry.Point2D a = first.GetSlideBounds().Center;
        Primitives.Geometry.Point2D b = second.GetSlideBounds().Center;
        double x = a.X.Emu - (double)b.X.Emu;
        double y = a.Y.Emu - (double)b.Y.Emu;
        return (x * x) + (y * y);
    }
}
