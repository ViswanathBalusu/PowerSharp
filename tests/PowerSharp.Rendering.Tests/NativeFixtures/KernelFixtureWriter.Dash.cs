// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Numerics;
using System.Text;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster.Strokes;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Tests.NativeFixtures;

/// <content>
/// Dashed strokes (T26.06.03) and hairlines (T26.06.02); <c>native/crates/ps-geom/tests/dash.rs</c> and <c>native/crates/ps-raster/tests/hairline.rs</c> read the inputs from the files.
/// </content>
internal static partial class KernelFixtureWriter
{
    private const int RandomDashes = 200;

    private static readonly float[][] s_dashes = [[8, 4], [3, 3, 12, 5], [40, 1], [0.25f, 7]];

    /// <summary><c>dash.txt</c>.</summary>
    public static string Dashes()
    {
        var text = new StringBuilder(128 * 1024);
        Path[] paths =
        [
            OpenPolyline(0, 20, 20, 0, 40, 20, 41, 3),
            Polygon(0, 0, 30, 0, 30, 20, 0, 20),
            new PathBuilder().MoveTo(new Vector2(0, 0)).CubicTo(new Vector2(30, 0), new Vector2(-10, 20), new Vector2(20, 20)).QuadTo(new Vector2(40, 20), new Vector2(20, 5)).ToPath(),
            new PathBuilder().MoveTo(new Vector2(0, 0)).LineTo(new Vector2(17, 0)).MoveTo(new Vector2(0, 9)).LineTo(new Vector2(17, 9)).LineTo(new Vector2(17, 30)).Close().ToPath(),
        ];
        int index = 0;
        foreach (Path path in paths)
        {
            foreach (float[] dashes in s_dashes)
            {
                // Beyond the pattern in both directions, and on the end of an entry.
                foreach (float offset in new[] { 0f, 5f, -5f, 8f, 1000.5f, -1000.5f })
                {
                    foreach (bool capsOnDashes in new[] { true, false })
                    {
                        StrokeCap cap = s_caps[index % 3];
                        StrokeJoin join = s_joins[index / 3 % 3];
                        AppendDash(text, index++, path, new StrokeStyle(4, cap, join, 4, dashes, offset, capsOnDashes), 0.1f);
                    }
                }
            }
        }

        // Points and subpaths that return to their start, in a dash and in a gap; one dash around a whole subpath; too many dashes.
        var points = new PathBuilder().MoveTo(new Vector2(5, 5)).LineTo(new Vector2(5, 5)).MoveTo(new Vector2(9, 5)).LineTo(new Vector2(9, 5)).Close().ToPath();
        foreach (float offset in new[] { 0f, 9f })
        {
            foreach (bool capsOnDashes in new[] { true, false })
            {
                AppendDash(text, index++, points, new StrokeStyle(4, StrokeCap.Round, StrokeJoin.Round, 4, s_dashes[0], offset, capsOnDashes), 0.1f);
                AppendDash(text, index++, OpenPolyline(0, 0, 10, 0, 10, 0, 0, 0), new StrokeStyle(4, StrokeCap.Square, StrokeJoin.Miter, 4, s_dashes[0], offset, capsOnDashes), 0.1f);
            }
        }

        AppendDash(text, index++, paths[1], new StrokeStyle(4, StrokeCap.Round, StrokeJoin.Miter, 4, [500, 3]), 0.1f);
        AppendDash(text, index++, paths[1], new StrokeStyle(4, StrokeCap.Round, StrokeJoin.Miter, 4, [100, 3]), 0.1f);
        AppendDash(text, index++, paths[1], new StrokeStyle(4, StrokeCap.Round, StrokeJoin.Miter, 4, [5e-6f, 5e-6f]), 0.1f);
        AppendDash(text, index++, paths[0], new StrokeStyle(4, StrokeCap.Round, StrokeJoin.Miter, 4, [5e-6f, 5e-6f]), 0.1f);

        var sequence = new Sequence(43);
        for (int i = 0; i < RandomDashes; i++)
        {
            Path path = RandomStrokePath(sequence);
            var style = new StrokeStyle(
                (float)sequence.Between(0.05, 25),
                s_caps[sequence.Below(3)],
                s_joins[sequence.Below(3)],
                (float)sequence.Between(1, 12),
                RandomLengths(sequence),
                (float)sequence.Between(-300, 300),
                sequence.Below(2) == 0);
            AppendDash(text, index++, path, style, (float)sequence.Between(0.01, 0.5));
        }

        return text.ToString();
    }

    /// <summary><c>hairline.txt</c>.</summary>
    public static string Hairlines()
    {
        var text = new StringBuilder(64 * 1024);
        int index = 0;
        foreach (float width in new[] { 0.25f, 0.75f, 1f, 1e-30f, 30f })
        {
            foreach (Matrix3x2 transform in s_transforms)
            {
                string outline = ThinStrokePolicy.IsThin(width, transform, out float thin, out byte alpha) ? Hex([thin]) + " " + alpha.ToString(CultureInfo.InvariantCulture) : "-";
                text.Append(CultureInfo.InvariantCulture, $"thin.{index++} {Hex([width])} {Hex(transform)} => {outline}\n");
            }
        }

        using var budget = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null), CancellationToken.None);
        using var hairlines = new HairlineRasterizer(budget);
        using var points = new OutlineBuffer<Vector2>(budget, 1024);
        using var contours = new OutlineBuffer<FlatSubpath>(budget, 64);
        Path[] paths =
        [
            OpenPolyline(0, 20, 20, 0, 40, 20, 41, 3),
            Polygon(0, 0, 30, 0, 30, 20, 0, 20),
            new PathBuilder().MoveTo(new Vector2(0, 0)).CubicTo(new Vector2(30, 0), new Vector2(-10, 20), new Vector2(20, 20)).QuadTo(new Vector2(40, 20), new Vector2(20, 5)).ToPath(),
            new PathBuilder().MoveTo(new Vector2(5, 5)).LineTo(new Vector2(5, 5)).MoveTo(new Vector2(9, 5)).LineTo(new Vector2(9, 5)).Close().ToPath(),
        ];
        index = 0;
        foreach (Path path in paths)
        {
            foreach (Matrix3x2 transform in s_transforms)
            {
                Append(path, transform, new StrokeStyle(0, StrokeCap.Round, StrokeJoin.Round, 1.5f + (index % 4)));
                Append(path, transform, new StrokeStyle(0, StrokeCap.Round, StrokeJoin.Round, 4, s_dashes[index % 4], 5 - index, true));
            }
        }

        var sequence = new Sequence(47);
        for (int i = 0; i < 100; i++)
        {
            float[] lengths = sequence.Below(2) == 0 ? RandomLengths(sequence) : [];
            var style = new StrokeStyle(0, StrokeCap.Flat, StrokeJoin.Miter, (float)sequence.Between(1, 12), lengths, (float)sequence.Between(-300, 300));
            Append(RandomStrokePath(sequence), s_transforms[sequence.Below((ulong)s_transforms.Length)], style);
        }

        return text.ToString();

        void Append(Path path, Matrix3x2 transform, StrokeStyle style)
        {
            if (!StrokeTolerance.TryFor(transform, out float tolerance))
            {
                return;
            }

            points.Clear();
            contours.Clear();
            hairlines.Outline(path, style, in transform, tolerance, points, contours);
            text.Append(CultureInfo.InvariantCulture, $"hairline.{index++} {Hex(transform)} {Hex([style.MiterLimit, tolerance])} {Pattern(style)} {Describe(path)} => ");
            text.Append(string.Join('+', contours.WrittenSpan.ToArray().Select(static contour => contour.Count).DefaultIfEmpty(0)));
            text.Append(CultureInfo.InvariantCulture, $" {Sum(points.WrittenSpan):x16}\n");
        }
    }

    private static float[] RandomLengths(Sequence r)
    {
        float[] lengths = new float[2 * (1 + (int)r.Below(3))];
        for (int i = 0; i < lengths.Length; i++)
        {
            lengths[i] = (float)r.Between(0.5, 60);
        }

        return lengths;
    }

    // The offset and the lengths, separated by commas.
    private static string Pattern(StrokeStyle style)
    {
        return Hex([style.DashOffset, .. style.DashArray]).Replace(' ', ',');
    }

    private static ulong Sum(ReadOnlySpan<Vector2> points)
    {
        ulong sum = FnvOffset;
        foreach (Vector2 point in points)
        {
            sum = Fnv(Fnv(sum, (ulong)BitConverter.SingleToUInt32Bits(point.X)), (ulong)BitConverter.SingleToUInt32Bits(point.Y));
        }

        return sum;
    }

    private static void AppendDash(StringBuilder text, int index, Path path, StrokeStyle style, float tolerance)
    {
        Path outline = Stroker.Stroke(path, style, tolerance);
        int[] counts = [.. ContourLengths(outline)];
        text.Append(CultureInfo.InvariantCulture, $"dash.{index} {style.Join} {style.Cap} {(style.CapsOnDashes ? "dashes" : "ends")} {Pattern(style)} {Hex([style.Width, style.MiterLimit, tolerance])} {Describe(path)}");
        text.Append(CultureInfo.InvariantCulture, $" => {counts.Length}:{counts.Sum()} {Sum(outline.Points):x16}\n");
    }
}
