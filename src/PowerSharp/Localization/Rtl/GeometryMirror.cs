// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Tables;

namespace PowerSharp.Localization;

/// <summary>
/// Mirrors the places of the shapes of pages about the vertical middle line of the slide (spec 40 FR-ENH-143, T40.21.01).
/// </summary>
/// <remarks>
/// <para>
/// A shape goes to <c>slide width − x − width</c>. The mirror image of a turned shape is turned the other way. A shape whose outline is not its own mirror image, such as an arrow, a chevron, a callout with a
/// pointer or a freeform, is flipped too; for other shapes a flip would change nothing. Text is never drawn mirrored (a flip does not affect it), and signs that are read, such as the question mark of a button,
/// are not flipped. Pictures and shapes that a caller keeps go to the mirrored place and look as before. The shapes in a group are mirrored in the frame of the group.
/// </para>
/// <para>
/// A connector becomes its exact mirror image, so its route is the old one seen in a mirror, and each glued end goes to the connection site of its shape that is at the mirrored place: the left site of a
/// rectangle becomes the right one.
/// </para>
/// </remarks>
internal static class GeometryMirror
{
    // Preset shapes with a sign in them that would be wrong in a mirror.
    private static readonly HashSet<PresetShape> s_signs =
    [
        PresetShape.ActionButtonDocument, PresetShape.ActionButtonHelp, PresetShape.ActionButtonInformation, PresetShape.ActionButtonMovie, PresetShape.ActionButtonSound, PresetShape.MathNotEqual,
    ];

    /// <summary>Mirrors the shapes of pages.</summary>
    /// <param name="pages">The pages of one presentation, each of them once.</param>
    /// <param name="width">The width of the slides.</param>
    /// <param name="keeps">Tells whether a shape keeps its orientation. For a group this holds for all that is in it.</param>
    /// <param name="ownPlaces">
    /// Whether a placeholder that has its place from its layout gets a place of its own; <see langword="false"/> when the layouts are among the pages, because then it follows them.
    /// </param>
    public static void Apply(IReadOnlyList<SlideBase> pages, Length width, Func<Shape, bool> keeps, bool ownPlaces)
    {
        ArgumentNullException.ThrowIfNull(pages);
        ArgumentNullException.ThrowIfNull(keeps);

        // Everything is read before the first change, because a change of a layout moves what inherits from it, and one of a shape the ends of its connectors.
        var changes = new List<Action>();
        var ends = new List<GluedEnd>();
        foreach (Shape shape in pages.SelectMany(static page => page.Shapes.Shapes))
        {
            Plan(shape, width.Emu, keeps, ownPlaces, changes);
        }

        foreach (Connector connector in pages.SelectMany(static page => page.Shapes.Descendants()).OfType<Connector>())
        {
            Collect(connector, connector.Start, isStart: true, ends);
            Collect(connector, connector.End, isStart: false, ends);
        }

        changes.ForEach(static change => change());
        foreach (GluedEnd end in ends)
        {
            end.Mirror(width.Emu);
        }
    }

    /// <summary>Tells whether the outline of a shape is not its own mirror image, so that it points to a side.</summary>
    internal static bool IsDirectional(Shape shape, Size2D extent)
    {
        if (shape is not AutoShape || (shape.CurrentGeometry is PresetGeometry preset && s_signs.Contains(preset.Preset)))
        {
            return false;
        }

        // A thousandth of the width is no difference that anybody sees.
        double tolerance = Math.Max(1, extent.Width.Emu / 1000.0);
        foreach (EvaluatedPath path in GeometryEvaluator.Evaluate(shape.CurrentGeometry, extent.Width, extent.Height).Paths)
        {
            List<(double X, double Y)> points = PointsOf(path);
            foreach ((double x, double y) in points)
            {
                double mirrored = extent.Width.Emu - x;
                if (!points.Exists(point => Math.Abs(point.X - mirrored) <= tolerance && Math.Abs(point.Y - y) <= tolerance))
                {
                    return true;
                }
            }
        }

        return false;
    }

    // Plans the change of one shape in a space whose vertical middle line is at half of the sum: the slide, or the child space of a group.
    private static void Plan(Shape shape, long sum, Func<Shape, bool> keeps, bool ownPlaces, List<Action> changes)
    {
        ShapeFrame frame = shape.GetEffectiveFrame().Value;
        if (shape is Table table)
        {
            // A table is as wide as its columns, whatever its frame says.
            frame = new ShapeFrame(frame.X, frame.Y, new Length(table.Columns.Sum(static column => column.Width.Emu)), frame.Height, frame.Rotation, frame.FlipHorizontal, frame.FlipVertical);
        }

        bool isKept = keeps(shape) && shape is not Connector;
        if (shape is GroupShape group)
        {
            if (group.DeclaredGroupTransform is { } declared)
            {
                Rect2D children = new(declared.ChildOffset ?? default, declared.ChildExtent ?? default);
                changes.Add(() => group.DeclaredGroupTransform = declared with
                {
                    Offset = declared.Offset is null ? null : Mirror(frame, sum),
                    Rotation = isKept ? declared.Rotation : Negate(declared.Rotation),
                });
                if (!isKept)
                {
                    foreach (Shape child in group.Shapes)
                    {
                        Plan(child, (children.X.Emu * 2) + children.Width.Emu, keeps, ownPlaces: false, changes);
                    }
                }
            }

            return;
        }

        DeclaredTransform? own = shape.DeclaredTransform;
        bool flips = !isKept && (shape is Connector or PictureFrame || IsDirectional(shape, frame.Extent));
        if (own?.Offset is null)
        {
            if (!ownPlaces || shape.Placeholder is null || (frame.Extent.Width.Emu == 0 && frame.Extent.Height.Emu == 0))
            {
                return;
            }

            own = new DeclaredTransform(frame.Offset, frame.Extent, frame.Rotation, frame.FlipHorizontal, frame.FlipVertical);
        }

        var mirrored = new DeclaredTransform(
            Mirror(frame, sum),
            own.Extent,
            isKept ? own.Rotation : Negate(own.Rotation),
            flips ? !(own.FlipHorizontal ?? frame.FlipHorizontal) : own.FlipHorizontal,
            own.FlipVertical);
        changes.Add(() => shape.DeclaredTransform = mirrored);
    }

    private static Point2D Mirror(ShapeFrame frame, long sum)
    {
        return new Point2D(new Length(sum - frame.Offset.X.Emu - frame.Extent.Width.Emu), frame.Offset.Y);
    }

    private static Angle? Negate(Angle? angle)
    {
        return angle is { } turned ? (-turned).Normalize() : null;
    }

    private static List<(double X, double Y)> PointsOf(EvaluatedPath path)
    {
        var points = new List<(double, double)>();
        foreach (EvaluatedSegment segment in path.Segments)
        {
            switch (segment.Kind)
            {
                case SegmentKind.MoveTo or SegmentKind.LineTo:
                    points.Add((segment.X1, segment.Y1));
                    break;
                case SegmentKind.QuadTo:
                    points.Add((segment.X1, segment.Y1));
                    points.Add((segment.X2, segment.Y2));
                    break;
                case SegmentKind.CubicTo:
                    points.Add((segment.X1, segment.Y1));
                    points.Add((segment.X2, segment.Y2));
                    points.Add((segment.X3, segment.Y3));
                    break;
            }
        }

        return points;
    }

    private static void Collect(Connector connector, ConnectionEnd? glue, bool isStart, List<GluedEnd> ends)
    {
        if (glue is { } end && ConnectionResolver.FindTarget(connector, end) is { } target && ConnectionResolver.Resolve(target, end.SiteIndex) is { } place)
        {
            ends.Add(new GluedEnd(connector, isStart, end, target, place.X, place.Y));
        }
    }

    // One end of a connector with the place that it had on the slide.
    private sealed record GluedEnd(Connector Connector, bool IsStart, ConnectionEnd Glue, Shape Target, double X, double Y)
    {
        public void Mirror(long width)
        {
            ResolvedEnd[] sites = ConnectionResolver.ResolveAll(Target);
            int best = Glue.SiteIndex;
            double least = Distance(sites[best]);
            for (int i = 0; i < sites.Length; i++)
            {
                // Sites that differ by the rounding of the arithmetic are one place, and then the end stays where it is.
                if (Distance(sites[i]) < least - 1)
                {
                    least = Distance(sites[i]);
                    best = i;
                }
            }

            if (best != Glue.SiteIndex)
            {
                var end = new ConnectionEnd(Glue.ShapeId, best);
                Connector.SetEndsAsRead(IsStart ? end : Connector.Start, IsStart ? Connector.End : end);
            }

            // An arrow that keeps its orientation can have no site where the connector ends now.
            if (least > Length.EmuPerPoint)
            {
                Rerouter.Reroute(Connector, null);
            }

            double Distance(ResolvedEnd site)
            {
                double x = site.X - (width - X);
                double y = site.Y - Y;
                return Math.Sqrt((x * x) + (y * y));
            }
        }
    }
}
