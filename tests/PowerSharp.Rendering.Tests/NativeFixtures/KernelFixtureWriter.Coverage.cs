// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Numerics;
using System.Text;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster.Coverage;
using PowerSharp.Rendering.Raster.Execution;
using PowerSharp.Rendering.Raster.Geometry;

namespace PowerSharp.Rendering.Tests.NativeFixtures;

/// <content>The coverage of polygons (T26.05.04); <c>native/crates/ps-raster/tests/fill_rules.rs</c> repeats the generator.</content>
internal static partial class KernelFixtureWriter
{
    private const int Polygons = 500;

    private const int PolygonsPerBlock = 5;

    private static readonly (string Name, FillRule Rule, bool Antialias)[] s_modes =
    [
        ("nonzero.area", FillRule.NonZero, true),
        ("evenodd.area", FillRule.EvenOdd, true),
        ("nonzero.centre", FillRule.NonZero, false),
        ("evenodd.centre", FillRule.EvenOdd, false),
    ];

    // Polygons on 8 x 8 pixels: each contour is the coordinates of its points.
    private static readonly float[][][] s_smallPolygons =
    [
        [[1, 1, 3.5f, 1, 3.5f, 2.25f, 1, 2.25f]],
        [[0, 0, 8, 0, 0, 8]],
        [[4, 0.25f, 6.25f, 7.5f, 0.25f, 3, 7.75f, 3, 1.75f, 7.5f]],
        [[1, 1, 7, 1, 7, 7, 1, 7], [2.5f, 2.5f, 5.5f, 2.5f, 5.5f, 5.5f, 2.5f, 5.5f]],
        [[1, 1, 7, 1, 7, 7, 1, 7], [2.5f, 2.5f, 2.5f, 5.5f, 5.5f, 5.5f, 5.5f, 2.5f]],
        [[1, 1, 7, 5, 1, 1]],
        [[3, 3]],
        [[2.7f, 1, 2.71f, 1, 2.71f, 7, 2.7f, 7]],
        [[1.5f, 1.5f, 4.5f, 1.5f, 4.5f, 4.5f, 1.5f, 4.5f]],
        [[-5, -5, 4.3f, -5, 4.3f, 4.3f, -5, 4.3f]],
        [[-1e9f, -1e9f, 1e9f, -1e9f, 0, 1e9f]],
        [[-1e9f, 1, 1e9f, 6, -1e9f, 6]],
        [[1.001953125f, 1, 2, 1, 2, 2, 1.001953125f, 2]],
    ];

    /// <summary><c>coverage.txt</c> and <c>coverage.sums</c>.</summary>
    public static KernelFixture Coverage()
    {
        var cases = new StringBuilder(16 * 1024);
        var sums = new StringBuilder(16 * 1024);
        using var rasterizer = new ReferenceRasterizer();
        for (int i = 0; i < s_smallPolygons.Length; i++)
        {
            float[][] polygon = s_smallPolygons[i];
            cases.Append(CultureInfo.InvariantCulture, $"polygon.{i} {string.Join(" / ", polygon.Select(Hex))}\n");
            foreach ((string name, FillRule rule, bool antialias) in s_modes)
            {
                byte[] coverage = rasterizer.Render(polygon, new HandlerGuards.PixelBox(0, 0, 8, 8), 8, rule, antialias);
                cases.Append(CultureInfo.InvariantCulture, $"{name}.{i} => {string.Join(' ', coverage.Chunk(8).Select(Convert.ToHexStringLower))}\n");
            }
        }

        var sequence = new Sequence(21);
        ulong inputs = FnvOffset;
        ulong[] outputs = [.. s_modes.Select(static _ => FnvOffset)];
        for (int i = 0; i < Polygons; i++)
        {
            (float[][] polygon, HandlerGuards.PixelBox clip) = RandomPolygon(sequence, i % 5);
            foreach (float[] contour in polygon)
            {
                inputs = Fnv(inputs, (ulong)contour.Length);
                foreach (float value in contour)
                {
                    inputs = Fnv(inputs, (ulong)BitConverter.SingleToUInt32Bits(value));
                }
            }

            foreach (int side in new[] { clip.Left, clip.Top, clip.Right, clip.Bottom })
            {
                inputs = Fnv(inputs, (ulong)side);
            }

            for (int mode = 0; mode < s_modes.Length; mode++)
            {
                foreach (byte value in rasterizer.Render(polygon, clip, 64, s_modes[mode].Rule, s_modes[mode].Antialias))
                {
                    outputs[mode] = (outputs[mode] ^ value) * 0x100000001B3;
                }
            }

            if ((i + 1) % PolygonsPerBlock == 0)
            {
                string results = string.Join(' ', outputs.Select(static sum => sum.ToString("x16", CultureInfo.InvariantCulture)));
                sums.Append(CultureInfo.InvariantCulture, $"coverage.{i / PolygonsPerBlock} {inputs:x16} => {results}\n");
                inputs = FnvOffset;
                Array.Fill(outputs, FnvOffset);
            }
        }

        return new KernelFixture(cases.ToString(), sums.ToString());
    }

    /// <summary>A triangle, a triangle with a dent, a self-intersecting polygon, a sliver or a polygon far beyond the surface.</summary>
    private static (float[][] Polygon, HandlerGuards.PixelBox Clip) RandomPolygon(Sequence r, int kind)
    {
        List<double[]> contours = [];
        switch (kind)
        {
            case 0:
                contours.Add(RandomPoints(r, 3, -8, 72));
                break;
            case 1:
                double[] t = RandomPoints(r, 3, 0, 64);
                double x = (0.25 * t[0]) + (0.25 * t[2]) + (0.5 * t[4]);
                double y = (0.25 * t[1]) + (0.25 * t[3]) + (0.5 * t[5]);
                contours.Add([t[0], t[1], x, y, t[2], t[3], t[4], t[5]]);
                break;
            case 2:
                contours.Add(RandomPoints(r, 5 + (int)r.Below(8), -8, 72));
                if (r.Below(2) == 0)
                {
                    contours.Add(RandomPoints(r, 3, 0, 64));
                }

                break;
            case 3:
                double[] line = RandomPoints(r, 2, 0, 64);
                double[] width = RandomPoints(r, 1, -0.2, 0.2);
                contours.Add([line[0], line[1], line[2], line[3], line[2] + width[0], line[3] + width[1], line[0] + width[0], line[1] + width[1]]);
                break;
            default:
                double extent = r.Below(2) == 0 ? 1e9 : 200;
                contours.Add(RandomPoints(r, 3 + (int)r.Below(3), -extent, extent));
                break;
        }

        // A quarter of the polygons lie on quarters of a pixel, where edges meet pixel sides and centres.
        bool snap = r.Below(4) == 0;
        float[][] polygon = [.. contours.Select(contour => contour.Select(value => (float)(snap ? System.Math.Floor(value * 4) / 4 : value)).ToArray())];
        var clip = new HandlerGuards.PixelBox(0, 0, 64, 64);
        if (r.Below(3) == 0)
        {
            int left = (int)r.Below(32);
            int top = (int)r.Below(32);
            int right = 32 + (int)r.Below(33);
            int bottom = 32 + (int)r.Below(33);
            clip = new HandlerGuards.PixelBox(left, top, right, bottom);
        }

        return (polygon, clip);
    }

    private static double[] RandomPoints(Sequence r, int count, double low, double high)
    {
        double[] points = new double[2 * count];
        for (int i = 0; i < points.Length; i++)
        {
            points[i] = r.Between(low, high);
        }

        return points;
    }

    /// <summary>The managed coverage steps from the path to the spans of each row.</summary>
    private sealed class ReferenceRasterizer : IDisposable
    {
        private readonly DeviceFlattener _flattener = new();
        private readonly EdgeList _edges;
        private readonly FixedEdgeList _fixedEdges;
        private readonly CellBuffer _cells;
        private readonly SpanList _spans;

        public ReferenceRasterizer()
        {
            var budget = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);
            _edges = new EdgeList(budget);
            _fixedEdges = new FixedEdgeList(budget);
            _cells = new CellBuffer(budget);
            _spans = new SpanList(budget);
        }

        public byte[] Render(float[][] polygon, HandlerGuards.PixelBox clip, int size, FillRule rule, bool antialias)
        {
            var path = new PathBuilder();
            foreach (float[] contour in polygon)
            {
                path = path.MoveTo(new Vector2(contour[0], contour[1]));
                for (int i = 2; i < contour.Length; i += 2)
                {
                    path = path.LineTo(new Vector2(contour[i], contour[i + 1]));
                }

                path = path.Close();
            }

            _edges.Clear();
            _flattener.Flatten(path.ToPath(), Matrix3x2.Identity, _edges);
            byte[] coverage = new byte[size * size];
            Assert.IsTrue(EdgeClipper.Clip(_edges, clip, _fixedEdges));
            if (antialias)
            {
                CellAccumulator.Accumulate(_fixedEdges.Edges, clip, _cells);
            }
            else
            {
                AliasedScanConverter.Accumulate(_fixedEdges.Edges, clip, _cells);
            }

            for (int row = _cells.Top; row < _cells.Bottom; row++)
            {
                if (antialias)
                {
                    RowSweeper.SweepRow(_cells, row, rule, _spans);
                }
                else
                {
                    AliasedScanConverter.SweepRow(_cells, row, rule, _spans);
                }

                foreach (CoverageSpan span in _spans.Spans)
                {
                    coverage.AsSpan((row * size) + span.X, span.Length).Fill(span.Coverage);
                }
            }

            return coverage;
        }

        public void Dispose()
        {
            _spans.Dispose();
            _cells.Dispose();
            _fixedEdges.Dispose();
            _edges.Dispose();
        }
    }
}
