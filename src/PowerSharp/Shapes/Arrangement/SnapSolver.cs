// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Shapes.Arrangement;

/// <summary>A rectangle after snapping, with the guides it now lies on.</summary>
internal sealed record SnapResult(GuideRect Bounds, IReadOnlyList<GuideLine> Guides);

/// <summary>Snaps a moved or resized rectangle to guide lines (spec 09 section 6.13, FR-SHP-237), each axis on its own.</summary>
internal static class SnapSolver
{
    /// <summary>The distance that snaps when none is given: 4 points.</summary>
    public const long DefaultTolerance = 4 * PowerSharp.Primitives.Length.EmuPerPoint;

    /// <summary>Snaps a move: the near edge, the middle and the far edge of an axis look for a line, and the nearest one moves the rectangle.</summary>
    public static SnapResult Move(SmartGuides guides, GuideRect bounds, long tolerance = DefaultTolerance, bool x = true, bool y = true)
    {
        List<GuideLine> used = [];
        GuideRect result = bounds;
        foreach (GuideAxis axis in (ReadOnlySpan<GuideAxis>)[GuideAxis.X, GuideAxis.Y])
        {
            if ((axis == GuideAxis.X ? x : y) && Delta(Indexes(guides, bounds, axis), bounds, axis, GuideLines.All, tolerance) is { } delta)
            {
                result = With(result, axis, result.Low(axis) + delta, result.Extent(axis));
                Collect(Indexes(guides, bounds, axis), result, axis, GuideLines.All, used);
            }
        }

        return new SnapResult(result, used);
    }

    /// <summary>
    /// Snaps a resize: only the named moving edges look for a line, and each keeps the other edge where it is. With <paramref name="aboutCenter"/> the
    /// middle stays, so the nearer of the two edges decides and both move.
    /// </summary>
    public static SnapResult Resize(SmartGuides guides, GuideRect bounds, GuideLines movingX, GuideLines movingY, bool aboutCenter = false, long tolerance = DefaultTolerance)
    {
        List<GuideLine> used = [];
        GuideRect result = bounds;
        foreach ((GuideAxis axis, GuideLines moving) in (ReadOnlySpan<(GuideAxis, GuideLines)>)[(GuideAxis.X, movingX), (GuideAxis.Y, movingY)])
        {
            GuideIndex[] indexes = Indexes(guides, bounds, axis);
            GuideLines snapped = GuideLines.None;
            if (aboutCenter)
            {
                // A far edge moved by d changes the size by 2d about the same middle.
                long? low = Delta(indexes, bounds, axis, moving & GuideLines.Low, tolerance);
                long? high = Delta(indexes, bounds, axis, moving & GuideLines.High, tolerance);
                long? grow = low is { } l && (high is not { } h || Math.Abs(l) <= Math.Abs(h)) ? -l : high;
                if (grow is { } g && bounds.Extent(axis) + (2 * g) > 0)
                {
                    result = With(result, axis, bounds.Low(axis) - g, bounds.Extent(axis) + (2 * g));
                    snapped = moving;
                }
            }
            else
            {
                if (Delta(indexes, bounds, axis, moving & GuideLines.Low, tolerance) is { } low && result.Extent(axis) - low > 0)
                {
                    result = With(result, axis, result.Low(axis) + low, result.Extent(axis) - low);
                    snapped |= GuideLines.Low;
                }

                if (Delta(indexes, bounds, axis, moving & GuideLines.High, tolerance) is { } high && result.Extent(axis) + high > 0)
                {
                    result = With(result, axis, result.Low(axis), result.Extent(axis) + high);
                    snapped |= GuideLines.High;
                }
            }

            if (snapped != GuideLines.None)
            {
                Collect(indexes, result, axis, snapped, used);
            }
        }

        return new SnapResult(result, used);
    }

    // The lines of the neighbours and the equal-spacing lines, which depend on where the rectangle is.
    private static GuideIndex[] Indexes(SmartGuides guides, GuideRect bounds, GuideAxis axis)
    {
        return [guides.Index(axis), EqualSpacingGuides.Collect(guides.Neighbours, bounds, axis)];
    }

    // The smallest movement that puts one of the lines on a guide: alignment before spacing when both are as near.
    private static long? Delta(GuideIndex[] indexes, GuideRect bounds, GuideAxis axis, GuideLines lines, long tolerance)
    {
        long? best = null;
        foreach (GuideIndex index in indexes)
        {
            foreach (GuideLines line in (ReadOnlySpan<GuideLines>)[GuideLines.Low, GuideLines.Center, GuideLines.High])
            {
                if ((lines & line) == 0)
                {
                    continue;
                }

                long at = bounds.Line(axis, line);
                foreach (GuideLine guide in index.Within(at, tolerance))
                {
                    long delta = guide.Coordinate - at;
                    if ((guide.Applies & line) != 0 && (best is not { } b || Math.Abs(delta) < Math.Abs(b)))
                    {
                        best = delta;
                    }
                }
            }
        }

        return best;
    }

    // Every guide the snapped rectangle lies on, once for each line and kind, with the shapes of all equal ones.
    private static void Collect(GuideIndex[] indexes, GuideRect result, GuideAxis axis, GuideLines lines, List<GuideLine> used)
    {
        foreach (GuideIndex index in indexes)
        {
            foreach (GuideLines line in (ReadOnlySpan<GuideLines>)[GuideLines.Low, GuideLines.Center, GuideLines.High])
            {
                if ((lines & line) == 0)
                {
                    continue;
                }

                foreach (GuideLine guide in index.Within(result.Line(axis, line), 0))
                {
                    if ((guide.Applies & line) == 0)
                    {
                        continue;
                    }

                    int same = used.FindIndex(other => other.Axis == axis && other.Kind == guide.Kind && other.Coordinate == guide.Coordinate);
                    if (same < 0)
                    {
                        used.Add(guide);
                    }
                    else
                    {
                        List<Shape> refs = [.. used[same].Refs];
                        foreach (Shape shape in guide.Refs)
                        {
                            if (!refs.Exists(other => ReferenceEquals(other, shape)))
                            {
                                refs.Add(shape);
                            }
                        }

                        used[same] = used[same] with { Refs = refs };
                    }
                }
            }
        }
    }

    private static GuideRect With(GuideRect bounds, GuideAxis axis, long low, long extent)
    {
        return axis == GuideAxis.X ? bounds with { X = low, Width = extent } : bounds with { Y = low, Height = extent };
    }
}
