// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Numerics;
using System.Text;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster.Geometry;

namespace PowerSharp.Rendering.Tests.NativeFixtures;

/// <content>Matrices and flattened curves (T26.05.02); <c>native/crates/ps-geom/tests/flatten.rs</c> repeats the generator.</content>
internal static partial class KernelFixtureWriter
{
    private const int CurvesPerTransform = 1_000;

    private const int CurvesPerBlock = 100;

    private static readonly Matrix3x2[] s_transforms =
    [
        Matrix3x2.Identity,
        new(2, 0, 0, 2, 0, 0),
        new(0.1f, 0, 0, 0.1f, 3.3f, -4.7f),
        new(0.8660254f, 0.5f, -0.5f, 0.8660254f, 10.25f, 20.125f),
        new(4.1666665f, 0, 0, 4.1666665f, 0, 0),
        new(1, 0, 0.7f, 1, -0.3f, 0),
        new(-1.3333334f, 0, 0, 1.3333334f, 960, 0),
        new(0.3f, 1.7f, -2.9f, 0.01f, 1e4f, -1e4f),
        new(0, 0, 0, 1, 7.1f, 0),
        new(1000, 1, -1, 1000, 1e6f, 1e6f),
    ];

    /// <summary><c>flatten.txt</c> and <c>flatten.sums</c>.</summary>
    public static KernelFixture Flatten()
    {
        var cases = new StringBuilder(32 * 1024);
        var sums = new StringBuilder(16 * 1024);
        for (int i = 0; i < s_transforms.Length; i++)
        {
            cases.Append(CultureInfo.InvariantCulture, $"transform.{i} {Hex(s_transforms[i])}\n");
        }

        for (int a = 0; a < s_transforms.Length; a++)
        {
            for (int b = 0; b < s_transforms.Length; b++)
            {
                cases.Append(CultureInfo.InvariantCulture, $"product.{a}.{b} => {Hex(s_transforms[a] * s_transforms[b])}\n");
            }
        }

        var diagnostics = new DiagnosticsReporter(new CollectingDiagnosticsSink());
        using var edges = new EdgeList(new ResourceBudget(ResourceLimits.Server, diagnostics, CancellationToken.None));
        var flattener = new DeviceFlattener();
        foreach ((string name, ulong seed, int points) in new[] { ("quad", 11UL, 3), ("cubic", 12UL, 4) })
        {
            List<float[]> boundaries = BoundaryCurves(points);
            for (int i = 0; i < boundaries.Count; i++)
            {
                foreach (int transform in new[] { 0, 3 })
                {
                    Flatten(flattener, boundaries[i], transform, edges);
                    cases.Append(CultureInfo.InvariantCulture, $"{name}.{i}.{transform} {Hex(boundaries[i])} => {edges.Count} {EdgeSum(FnvOffset, edges):x16}{ShortPolyline(edges)}\n");
                }
            }

            for (int transform = 0; transform < s_transforms.Length; transform++)
            {
                var sequence = new Sequence(seed);
                ulong inputs = FnvOffset;
                ulong outputs = FnvOffset;
                for (int i = 0; i < CurvesPerTransform; i++)
                {
                    float[] curve = RandomCurve(sequence, points);
                    foreach (float value in curve)
                    {
                        inputs = Fnv(inputs, (ulong)BitConverter.SingleToUInt32Bits(value));
                    }

                    Flatten(flattener, curve, transform, edges);
                    outputs = EdgeSum(outputs, edges);
                    if ((i + 1) % CurvesPerBlock == 0)
                    {
                        sums.Append(CultureInfo.InvariantCulture, $"{name}.t{transform}.{i / CurvesPerBlock} {inputs:x16} => {outputs:x16}\n");
                        inputs = FnvOffset;
                        outputs = FnvOffset;
                    }
                }
            }
        }

        return new KernelFixture(cases.ToString(), sums.ToString());
    }

    private static void Flatten(DeviceFlattener flattener, float[] curve, int transform, EdgeList edges)
    {
        PathBuilder path = new PathBuilder().MoveTo(new Vector2(curve[0], curve[1]));
        path = curve.Length == 6
            ? path.QuadTo(new Vector2(curve[2], curve[3]), new Vector2(curve[4], curve[5]))
            : path.CubicTo(new Vector2(curve[2], curve[3]), new Vector2(curve[4], curve[5]), new Vector2(curve[6], curve[7]));
        edges.Clear();
        flattener.Flatten(path.ToPath(), s_transforms[transform], edges);
    }

    /// <summary>The number of edges, then the four coordinates of each.</summary>
    private static ulong EdgeSum(ulong hash, EdgeList edges)
    {
        hash = Fnv(hash, (ulong)edges.Count);
        foreach (DeviceEdge edge in edges.Edges)
        {
            foreach (float value in new[] { edge.X0, edge.Y0, edge.X1, edge.Y1 })
            {
                hash = Fnv(hash, (ulong)BitConverter.SingleToUInt32Bits(value));
            }
        }

        return hash;
    }

    /// <summary>The end points of the edges when there are at most eight.</summary>
    private static string ShortPolyline(EdgeList edges)
    {
        var text = new StringBuilder();
        if (edges.Count <= 8)
        {
            foreach (DeviceEdge edge in edges.Edges)
            {
                text.Append(' ').Append(Hex([edge.X1, edge.Y1]));
            }
        }

        return text.ToString();
    }

    private static float[] RandomCurve(Sequence r, int points)
    {
        double[] extents = [5, 50, 1000, 100_000];
        double extent = extents[r.Below(4)];
        float[] curve = new float[2 * points];
        for (int i = 0; i < curve.Length; i++)
        {
            curve[i] = (float)r.Between(-extent, extent);
        }

        return curve;
    }

    private static List<float[]> BoundaryCurves(int points)
    {
        // The last difference of a quadratic with the control point (x, 0) has the length 2x: n = ceil(sqrt(5x)) for a quadratic.
        List<float[]> curves = points == 3
            ?
            [
                [3, 4, 3, 4, 3, 4], [0, 0, 5, 5, 10, 10], [0, 0, 10, 10, 10, 10], [0, 0, 20, 0, 0, 0], [0, 0, 0.1f, 0, 0, 0],
                [0, 0, 0.2f, 0, 0, 0], [0, 0, 0.20000002f, 0, 0, 0], [0, 0, 209305.8f, 0, 0, 0], [0, 0, 209715.2f, 0, 0, 0],
                [0, 0, 209715.22f, 0, 0, 0], [0, 0, 4e6f, 1, 0, 0], [-1e9f, -1e9f, 0, 1e9f, 1e9f, -1e9f],
            ]
            :
            [
                [3, 4, 3, 4, 3, 4, 3, 4], [0, 0, 3, 3, 6, 6, 9, 9], [0, 0, 0, 0, 9, 9, 9, 9], [0, 0, 9, 0, 0, 9, 9, 9],
                [0, 0, 0.01f, 0, 0, 0.01f, 0, 0], [0, 0, 30, 0, -30, 0, 0, 0], [0, 0, 69767, 0, 69767, 0, 0, 0],
                [0, 0, 139810, 0, 139810, 0, 0, 0], [0, 0, 139811, 0, 139811, 0, 0, 0], [0, 0, 4e6f, 1, 1, 4e6f, 0, 0],
                [-1e9f, 0, 1e9f, 1e9f, -1e9f, 1e9f, 1e9f, 0],
            ];
        return curves;
    }

    private static string Hex(Matrix3x2 m)
    {
        return Hex([m.M11, m.M12, m.M21, m.M22, m.M31, m.M32]);
    }

    private static string Hex(float[] values)
    {
        return string.Join(' ', values.Select(static value => BitConverter.SingleToUInt32Bits(value).ToString("x8", CultureInfo.InvariantCulture)));
    }
}
