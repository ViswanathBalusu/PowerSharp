// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Numerics;
using System.Security.Cryptography;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paints.Evaluation;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Testing;
using PowerSharp.Graphics.Tests.Paths;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Graphics.Tests.Determinism;

/// <summary>
/// Content hashes of geometry and paint-evaluation scenes (FR-DLS-103, T03.03.09). Each scene is computed from seeded inputs, its
/// results are hashed bit for bit (SHA-256 over the little-endian bit patterns of every float), and the hash is compared with
/// the value committed below. The values were recorded on Windows x64; the same test runs on every Tier 1 leg of the CI matrix
/// (Windows, Linux and macOS, x64 and arm64), so a platform whose arithmetic or whose library functions differ in the last bit
/// fails here with the hash it computed.
/// </summary>
/// <remarks>
/// The scenes use every transcendental function that geometry and paint evaluation need: arcs (sin, cos, tan, atan2 through the
/// endpoint-to-center conversion), flattening and bounds of seeded random paths under rotated transforms, and gradient evaluation in
/// gamma-encoded and linear-light color (pow, exp, log). A change of the algorithms changes the hashes on purpose: re-record
/// them from the failure message after checking that the new output is correct.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-103")]
[Requirement("FR-DLS-024")]
[Requirement("FR-DLS-023")]
public sealed class GeometryHashTests
{
    private const string ArcsHash = "1af089150890def19608560bb777e4bbda40c170e83c2dccd0ce3f83b8d5e662";
    private const string FlattenHash = "b5098a8359619e2dc6aca1064e2d435542bd734cf477cbb28f5a5088de569125";
    private const string BoundsHash = "f795a5ec893c379675f3639b08de0386711750cff9a3b16982fe36d0eced3368";
    private const string GradientHash = "e101c6a54fccc2a5525e88e30ce46eaded6066cda8e4c9e31915bcf93485e951";

    [TestMethod]
    public void ArcScene_HashMatchesTheCommittedValue()
    {
        AssertHash(ArcsHash, ArcScene());
    }

    [TestMethod]
    public void FlattenScene_HashMatchesTheCommittedValue()
    {
        AssertHash(FlattenHash, FlattenScene());
    }

    [TestMethod]
    public void BoundsScene_HashMatchesTheCommittedValue()
    {
        AssertHash(BoundsHash, BoundsScene());
    }

    [TestMethod]
    public void GradientScene_HashMatchesTheCommittedValue()
    {
        AssertHash(GradientHash, GradientScene());
    }

    [TestMethod]
    public void Scenes_AreRepeatableWithinOneProcess()
    {
        Assert.AreEqual(ArcScene(), ArcScene());
        Assert.AreEqual(FlattenScene(), FlattenScene());
        Assert.AreEqual(BoundsScene(), BoundsScene());
        Assert.AreEqual(GradientScene(), GradientScene());
    }

    private static void AssertHash(string expected, string actual)
    {
        Assert.AreEqual(expected, actual, "The scene hash differs from the committed value; if the change is intended, commit " + actual);
    }

    // ---- Scenes -------------------------------------------------------------------------------------------------------------

    private static string ArcScene()
    {
        var sink = new HashSink();

        // Center form: rotated ellipses with sweeps from a short arc to more than a full turn (clamped to 360 degrees).
        for (int i = 0; i < 24; i++)
        {
            var builder = new PathBuilder();
            builder.MoveTo(new Vector2(0f, 0f));
            builder.ArcTo(new Vector2(10f * i, 7f * i), new Vector2(5f + i, 3f + (0.5f * i)), i * 0.3f, (i * 0.7f) - 3f, ((i % 5) - 2) * 1.9f);
            sink.Add(builder.ToPath());
        }

        // Endpoint form: every combination of the two flags for several radii, including radii that are scaled up.
        for (int r = 0; r < 4; r++)
        {
            for (int flags = 0; flags < 4; flags++)
            {
                var builder = new PathBuilder();
                builder.MoveTo(new Vector2(10f, 20f));
                builder.ArcTo(new Vector2(8f + (6f * r), 4f + (3f * r)), 0.35f * (r + 1), (flags & 1) != 0, (flags & 2) != 0, new Vector2(60f - (7f * r), 33f + (5f * r)));
                sink.Add(builder.ToPath());
            }
        }

        return sink.Finish();
    }

    private static string FlattenScene()
    {
        var sink = new HashSink();
        var random = new Random(1031);
        for (int i = 0; i < 40; i++)
        {
            Path path = PathSampling.RandomPath(random, 200.0);
            Matrix3x2 matrix = RandomTransform(random);
            var points = new ArrayBufferWriter<Vector2>();
            var subpaths = new ArrayBufferWriter<FlatSubpath>();
            Flattener.Flatten(path, matrix, 0.1f, points, subpaths);
            foreach (Vector2 point in points.WrittenSpan)
            {
                sink.Add(point.X);
                sink.Add(point.Y);
            }

            foreach (FlatSubpath subpath in subpaths.WrittenSpan)
            {
                sink.Add(subpath.Start);
                sink.Add(subpath.Count);
                sink.Add(subpath.IsClosed ? 1 : 0);
            }
        }

        return sink.Finish();
    }

    private static string BoundsScene()
    {
        var sink = new HashSink();
        var random = new Random(2053);
        for (int i = 0; i < 60; i++)
        {
            Path path = PathSampling.RandomPath(random, 300.0);
            Matrix3x2 matrix = RandomTransform(random);
            RectangleF plain = PathBounds.Compute(path);
            RectangleF transformed = PathBounds.Compute(path, matrix);
            Path moved = PathTransform.Transform(path, matrix);
            sink.Add(plain);
            sink.Add(transformed);
            sink.Add(moved);
        }

        return sink.Finish();
    }

    private static string GradientScene()
    {
        var sink = new HashSink();
        var stops = GradientStops.Create(
        [
            new GradientStop(0f, new ColorF(0.9f, 0.1f, 0.2f, 1f)),
            new GradientStop(0.35f, new ColorF(0.1f, 0.6f, 0.3f, 0.8f)),
            new GradientStop(1f, new ColorF(0.2f, 0.2f, 0.95f, 0.4f)),
        ]);
        Matrix3x2 tilt = RotationScale(0.6, 1.25, 0.8, 3.0, -2.0);
        Paint[] paints =
        [
            new LinearGradientPaint(new PointF(0f, 0f), new PointF(40f, 25f), stops, ExtendMode.Pad, GradientSpace.Srgb, AlphaInterpolation.Premultiplied, null),
            new LinearGradientPaint(new PointF(0f, 0f), new PointF(40f, 25f), stops, ExtendMode.Reflect, GradientSpace.LinearSrgb, AlphaInterpolation.Straight, tilt),
            new RadialGradientPaint(new PointF(20f, 15f), 0f, new PointF(20f, 15f), 18f, stops, ExtendMode.Repeat, GradientSpace.Srgb, AlphaInterpolation.Premultiplied, tilt),
            new RadialGradientPaint(new PointF(12f, 10f), 2f, new PointF(24f, 18f), 14f, stops, ExtendMode.Pad, GradientSpace.LinearSrgb, AlphaInterpolation.Premultiplied, null),
        ];
        foreach (Paint paint in paints)
        {
            for (int y = -8; y <= 40; y += 3)
            {
                for (int x = -8; x <= 56; x += 3)
                {
                    ColorF color = PaintEvaluator.Evaluate(paint, new PointF(x + 0.37f, y + 0.61f));
                    sink.Add(color.R);
                    sink.Add(color.G);
                    sink.Add(color.B);
                    sink.Add(color.A);
                }
            }
        }

        return sink.Finish();
    }

    // A random rotation, scale and translation built from DeterministicMath, so that the scene does not depend on MathF.
    private static Matrix3x2 RandomTransform(Random random)
    {
        double angle = (random.NextDouble() * 2.0 * Math.PI) - Math.PI;
        return RotationScale(angle, 0.3 + (random.NextDouble() * 2.7), 0.3 + (random.NextDouble() * 2.7), (random.NextDouble() * 200.0) - 100.0, (random.NextDouble() * 200.0) - 100.0);
    }

    private static Matrix3x2 RotationScale(double angle, double sx, double sy, double tx, double ty)
    {
        (double sin, double cos) = DeterministicMath.SinCos(angle);
        return new Matrix3x2((float)(sx * cos), (float)(sx * sin), (float)(-sy * sin), (float)(sy * cos), (float)tx, (float)ty);
    }

    /// <summary>Accumulates the bit patterns of floats and integers and returns the SHA-256 of them as lower-case hexadecimal.</summary>
    private sealed class HashSink
    {
        private readonly IncrementalHash _hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

        public void Add(float value)
        {
            Add(BitConverter.SingleToInt32Bits(value));
        }

        public void Add(int value)
        {
            Span<byte> buffer = stackalloc byte[4];
            BinaryPrimitives.WriteInt32LittleEndian(buffer, value);
            _hash.AppendData(buffer);
        }

        public void Add(RectangleF rectangle)
        {
            Add(rectangle.Left);
            Add(rectangle.Top);
            Add(rectangle.Right);
            Add(rectangle.Bottom);
        }

        public void Add(Path path)
        {
            foreach (PathVerb verb in path.Verbs)
            {
                Add((int)verb);
            }

            foreach (Vector2 point in path.Points)
            {
                Add(point.X);
                Add(point.Y);
            }

            Add(path.Bounds);
        }

        public string Finish()
        {
            return Convert.ToHexString(_hash.GetHashAndReset()).ToLowerInvariant();
        }
    }
}
