// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Runtime.Intrinsics;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Testing;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Compositing;
using PowerSharp.Rendering.Raster.Images;
using PowerSharp.Rendering.Raster.Paints;
using PowerSharp.Rendering.Tests.Raster.Conformance;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Raster.Reference;

/// <summary>
/// The kernels on random spans (T25.17.01), and every conformance scene, at each of its resolutions, and the typical slide with the compositing kernels forced to each width (T25.14.08, TR-RAS-011, RR-RAS-012). The surfaces are compared
/// with those of the scalar kernels and with the committed hashes of <c>tests/scenes/golden/hashes.json</c>, so that the legs of the Tier 1 platforms compare with each other too.
/// </summary>
/// <remarks>
/// A width that the processor does not have is drawn and compared all the same, because its fallback has to be right. The test then ends as skipped and says why, so that a report shows
/// which widths a leg has really used.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[TestCategory(TestCategories.Slow)]
[Requirement("TR-RAS-011")]
[Requirement("RR-RAS-012")]
public sealed class SimdEquivalenceTests
{
    private const int LongestSpan = 1000;

    // The bytes around a span that no kernel may touch; a vector of 512 bits has 64.
    private const int Guard = 64;

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Timeout(TestTimeouts.Slow)] // It compares every kernel with its definition, seconds in software and on a busy machine.
    [DataRow(128)]
    [DataRow(256)]
    [DataRow(512)]
    public void EveryKernel_OnRandomSpansOfAnyLengthAndAlignment_GivesTheScalarBytes(int width)
    {
        SimdKernelSet kernels = RasterSimd.Select(width).Kernels;
        Assert.AreEqual(width, RasterSimd.Select(width).Width);
        var random = new Random(251_701 + width);
        byte[] before = new byte[Guard + (LongestSpan * 4) + Guard];
        byte[] source = new byte[before.Length];
        byte[] mask = new byte[Guard + LongestSpan];
        byte[] expected = new byte[before.Length];
        byte[] actual = new byte[before.Length];
        for (int length = 0; length <= LongestSpan; length++)
        {
            // Every length at every alignment up to several vectors, and the longer ones, whose tails are the same, at one after the other.
            int alignments = length <= 3 * Guard ? Guard : 1;
            for (int alignment = 0; alignment < alignments; alignment++)
            {
                Check(length, (length + alignment) % Guard);
            }
        }

        void Check(int length, int offset)
        {
            int maskOffset = (length * 7) % Guard;
            FillPixels(random, before, length % 3 != 0);
            FillPixels(random, source, length % 2 != 0);
            random.NextBytes(mask);
            mask.AsSpan(random.Next(LongestSpan), 32).Fill(random.Next(2) == 0 ? (byte)0 : (byte)255);
            byte coverage = (length % 5) switch { 0 => 0, 1 => 255, _ => (byte)random.Next(256) };
            byte alpha = (byte)random.Next(256);
            (byte red, byte green, byte blue) = ((byte)random.Next(alpha + 1), (byte)random.Next(alpha + 1), (byte)random.Next(alpha + 1));
            Compare("fill", (set, span) => SpanKernels.Fill(set, span, red, green, blue, alpha));
            Compare("source-over of a colour", (set, span) => SpanKernels.SourceOverSolid(set, span, red, green, blue, alpha));
            Compare("source-over of a row", (set, span) => SpanKernels.SourceOverRow(set, span, source.AsSpan(maskOffset, span.Length), coverage));
            Compare("coverage-multiply", (set, span) => SpanKernels.Multiply(set, span, coverage));
            Compare("mask-multiply", (set, span) => SpanKernels.MultiplyMask(set, span, mask.AsSpan(maskOffset, span.Length / 4)));

            void Compare(string kernel, KernelCall call)
            {
                before.CopyTo(expected, 0);
                before.CopyTo(actual, 0);
                call(SimdKernelSet.Scalar, expected.AsSpan(offset, length * 4));
                call(kernels, actual.AsSpan(offset, length * 4));
                int different = expected.AsSpan().CommonPrefixLength(actual);
                Assert.AreEqual(expected.Length, different, $"The {kernel} of {length} pixels from byte {offset} on, coverage {coverage}, colour {red}, {green}, {blue}, {alpha}: byte {different - offset}.");
            }
        }
    }

    [TestMethod]
    [DataRow(128)]
    [DataRow(256)]
    [DataRow(512)]
    public void TheProducts_OfAllPairsOfBytes_AreTheScalarOnes(int width)
    {
        SimdKernelSet kernels = RasterSimd.Select(width).Kernels;
        byte[] values = new byte[256 * 4];
        byte[] mask = new byte[256];
        for (int factor = 0; factor < 256; factor++)
        {
            for (int i = 0; i < values.Length; i++)
            {
                values[i] = (byte)(i / 4);
            }

            Array.Fill(mask, (byte)factor);
            byte[] masked = [.. values];
            SpanKernels.Multiply(kernels, values, (byte)factor);
            SpanKernels.MultiplyMask(kernels, masked, mask);
            for (int i = 0; i < values.Length; i++)
            {
                byte product = (byte)(((2 * (i / 4) * factor) + 255) / 510);
                Assert.AreEqual(product, values[i], $"{i / 4} × {factor}");
                Assert.AreEqual(product, masked[i], $"{i / 4} × {factor} of a mask");
            }
        }
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [DataRow(128)]
    [DataRow(256)]
    [DataRow(512)]
    public void EveryGradientKernel_InEachExtendMode_GivesTheScalarBytes(int width)
    {
        // T25.17.02: every kind that has kernels, at random transforms, positions and lengths, and the shapes that take a way of their own through the formulas.
        var random = new Random(251_702);
        var stops = GradientStops.Create(
        [
            new GradientStop(0.1f, new ColorF(1f, 0.2f, 0f, 1f)),
            new GradientStop(0.5f, new ColorF(0f, 0.7f, 0.3f, 0.4f)),
            new GradientStop(0.5f, new ColorF(0.1f, 0f, 1f, 0.9f)),
            new GradientStop(0.95f, new ColorF(1f, 1f, 0f, 1f)),
        ]);
        int visible = 0;
        foreach (ExtendMode extend in Enum.GetValues<ExtendMode>())
        {
            for (int round = 0; round < 150; round++)
            {
                PointF a = Point();
                PointF b = Point();
                float small = Next(0f, 20f);
                float large = small + Next(0.5f, 60f);
                var bounds = new RectangleF(Next(-60f, 0f), Next(-60f, 0f), Next(60f, 140f), Next(60f, 140f));
                (string Name, Paint Paint)[] paints =
                [
                    ("linear", new LinearGradientPaint(a, b, stops, extend)),
                    ("radial, circles apart or not", new RadialGradientPaint(a, small, b, large, stops, extend)),
                    ("radial, one circle in the other", new RadialGradientPaint(a, small, a, large, stops, extend)),
                    ("radial, a focus on the circle", new RadialGradientPaint(new PointF(0f, 0f), 0f, new PointF(30f, 40f), 50f, stops, extend)),
                    ("radial, circles of one radius", new RadialGradientPaint(a, large, b, large, stops, extend)),
                    ("radial, shrinking", new RadialGradientPaint(a, large, b, small, stops, extend)),
                    ("rectangle", new RectGradientPaint(new RectangleF(5f, 6f, 20f, 25f), bounds, stops)),
                    ("rectangle, a point", new RectGradientPaint(new RectangleF(10f, 10f, 0f, 0f), new RectangleF(10f, -20f, 50f, 70f), stops)),
                ];
                var transform = new Matrix3x2(Next(0.2f, 3f), Next(-1f, 1f), Next(-1f, 1f), Next(0.2f, 3f), Next(-80f, 80f), Next(-80f, 80f));
                transform = round % 5 == 0 ? Matrix3x2.Identity : transform;
                int count = round < 2 * 16 ? round : random.Next(1, 600);
                int x = random.Next(-300, 300);
                int y = random.Next(-300, 300);
                foreach ((string name, Paint paint) in paints)
                {
                    byte[] expected = Shade(0);
                    byte[] actual = Shade(width);
                    int same = expected.AsSpan().CommonPrefixLength(actual);
                    Assert.AreEqual(expected.Length, same, $"{name}, {extend}, {count} pixels from ({x}, {y}) under {transform}: pixel {same / 4}.");
                    visible += expected.AsSpan().Count((byte)0) == expected.Length ? 0 : 1;

                    byte[] Shade(int forced)
                    {
                        byte[] pixels = new byte[count * 4];
                        Assert.IsTrue(ShaderFactory.TryCreate(paint, transform, RasterSimd.Select(forced), out SpanSource source), name);
                        Assert.IsNotNull(source.Shader, name);
                        source.Shader.Shade(x, y, pixels);
                        return pixels;
                    }
                }
            }
        }

        Assert.IsGreaterThan(1000, visible, "Most spans have to show something.");

        PointF Point()
        {
            return new PointF(Next(-40f, 40f), Next(-40f, 40f));
        }

        float Next(float low, float high)
        {
            return low + ((high - low) * random.NextSingle());
        }
    }

    [TestMethod]
    [DataRow(ExtendMode.Pad)]
    [DataRow(ExtendMode.Repeat)]
    [DataRow(ExtendMode.Reflect)]
    public void TheWideExtendMapping_GivesTheScalarBitsInEveryLane(ExtendMode mode)
    {
        float[] special = [0f, -0f, 1f, -1f, 2f, 0.5f, 1.5f, 1.0000001f, 0.99999994f, -1e-8f, 1e9f, -1e9f, 1e30f, float.MaxValue, float.NaN, float.PositiveInfinity, float.NegativeInfinity, float.Epsilon];
        var random = new Random(251_703);
        float[] values = [.. special, .. Enumerable.Range(0, 5_006).Select(_ => (random.NextSingle() - 0.5f) * 20f)];
        for (int i = 0; i + 8 <= values.Length; i += 8)
        {
            Vector256<float> mapped = ExtendMapping.Map(Vector256.Create<float>(values.AsSpan(i, 8)), mode);
            for (int lane = 0; lane < 8; lane++)
            {
                Assert.AreEqual(BitConverter.SingleToInt32Bits(ExtendMapping.Map(values[i + lane], mode)), BitConverter.SingleToInt32Bits(mapped.GetElement(lane)), $"{values[i + lane]:R}, {mode}");
            }
        }
    }

    [TestMethod]
    public void TheBilinearKernel_AtRandomPhases_GivesTheScalarBytes()
    {
        // T25.17.02: every kind of addressing, coordinates in and far out of the texels, on their edges, and the ones that are no numbers.
        const int Width = 13;
        const int Height = 9;
        const int Stride = (Width * 4) + 12;
        var random = new Random(251_704);
        byte[] texels = new byte[Stride * Height];
        double[] special = [0.0, 0.5, 1.0, Width, Height, Width - 0.5, -0.5, 1e300, -1e300, double.NaN, double.PositiveInfinity, double.NegativeInfinity, 4194304.0, -4194304.5, 1.0 / 512, 0.5 - (1.0 / 512)];
        byte[] actual = new byte[16];
        byte[] expected = new byte[4];
        double[] x = new double[4];
        double[] y = new double[4];
        ulong[] visible = new ulong[4];
        foreach (TexelAddressMode columns in Enum.GetValues<TexelAddressMode>())
        {
            foreach (TexelAddressMode rows in Enum.GetValues<TexelAddressMode>())
            {
                for (int round = 0; round < 2_000; round++)
                {
                    random.NextBytes(texels);
                    var grid = new TexelGrid(texels, Stride, new TexelAddressing(round % 3, Width - 1, columns), new TexelAddressing(round % 2, Height - 1, rows));
                    for (int lane = 0; lane < 4; lane++)
                    {
                        x[lane] = Coordinate(Width);
                        y[lane] = Coordinate(Height);
                        visible[lane] = random.Next(5) == 0 ? 0ul : ulong.MaxValue;
                    }

                    SamplerKernels.BilinearVector256(in grid, Vector256.Create<double>(x), Vector256.Create<double>(y), Vector256.Create<ulong>(visible), actual);

                    for (int lane = 0; lane < 4; lane++)
                    {
                        expected.AsSpan().Clear();
                        if (visible[lane] != 0)
                        {
                            Samplers.Bilinear(in grid, x[lane], y[lane], expected);
                        }

                        Assert.IsTrue(expected.AsSpan().SequenceEqual(actual.AsSpan(lane * 4, 4)), $"({x[lane]:R}, {y[lane]:R}), {columns} and {rows}, lane {lane}");
                    }
                }
            }
        }

        double Coordinate(int size)
        {
            return random.Next(8) == 0 ? special[random.Next(special.Length)] : ((random.NextDouble() * 3) - 1) * size;
        }
    }

    [TestMethod]
    [DataRow(128)]
    [DataRow(256)]
    [DataRow(512)]
    public void PicturesAtRandomPhases_AreThoseOfTheScalarKernels(int width)
    {
        // T25.17.02: a drawn image with an opacity and the image paints of each tile mode, through the shaders that map the pixels to texels.
        var random = new Random(251_705);
        byte[] texels = new byte[7 * 5 * 4];
        random.NextBytes(texels);
        for (int i = 0; i < texels.Length; i++)
        {
            texels[i] = Math.Min(texels[i], texels[i | 3]);
        }

        for (int round = 0; round < 40; round++)
        {
            var builder = new DisplayListBuilder(new SizeF(120, 60));
            ImageId image = builder.AddImage(ImageResource.CreateRaster(BlobId.Compute("texels"u8), ImageFormat.Png, new Size2I(7, 5), 72f, 72f));
            var turn = new Matrix3x2(Next(3f, 9f), Next(-2f, 2f), Next(-2f, 2f), Next(3f, 9f), Next(-20f, 60f), Next(-20f, 30f));
            builder.DrawImage(image, Matrix3x2.CreateScale(7f, 5f) * turn, new RectangleF(0f, 0f, 1f, 1f), ImageInterpolation.Bilinear, round % 2 == 0 ? 1f : 0.6f);
            foreach (ImageTileMode mode in Enum.GetValues<ImageTileMode>())
            {
                float left = 20f * (int)mode;
                var area = new PathBuilder().MoveTo(new Vector2(left, 30f)).LineTo(new Vector2(left + 19.3f, 30f)).LineTo(new Vector2(left + 19.3f, 60f)).LineTo(new Vector2(left, 60f)).Close().ToPath();
                builder.FillPath(builder.AddPath(area), builder.AddPaint(new ImagePaint(image, mode, ImageAlignment.Center, Next(0.3f, 2f), Next(0.3f, 2f), Matrix3x2.CreateRotation(Next(-1f, 1f)))));
            }

            DisplayList page = builder.Build();
            byte[] scalar = Draw(page, 0);
            Assert.IsGreaterThan(1000, scalar.Length - scalar.AsSpan().Count((byte)0));
            CollectionAssert.AreEqual(scalar, Draw(page, width), $"round {round}");
        }

        byte[] Draw(DisplayList page, int forced)
        {
            var backend = new ManagedRasterBackend(new RasterBackendOptions { ImageMaterializer = new Texels(texels), ForcedSimdWidth = forced });
            using RasterIsland drawn = backend.Render(IslandRequest.ForPage(page, new RectangleF(0f, 0f, 120f, 60f), 96f), TestContext.CancellationToken);
            return drawn.Image.Pixels.ToArray();
        }

        float Next(float low, float high)
        {
            return low + ((high - low) * random.NextSingle());
        }
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(128)]
    [DataRow(256)]
    [DataRow(512)]
    [Timeout(TestTimeouts.Slow)]
    public void EverySurface_WithAForcedWidth_IsThatOfTheScalarKernels(int width)
    {
        (string Name, int Dpi)[] pages =
        [
            .. ConformanceScenes.All.SelectMany(static scene => scene.Dpis.Select(dpi => (scene.Name, dpi))),
            .. ConformanceScenes.Dpis.Select(static dpi => (SceneRenders.TypicalSlide, dpi)),
        ];
        var failures = new ConcurrentBag<string>();
        var kernels = new ConcurrentDictionary<string, bool>(StringComparer.Ordinal);
        _ = Parallel.ForEach(pages, new ParallelOptions { MaxDegreeOfParallelism = 4 }, page =>
        {
            using var forced = new SceneRenders([page.Name], width);
            ManagedRasterBackend backend = forced.CreateBackend();
            using RenderedImage actual = forced.Draw(backend, page.Name, page.Dpi);
            string label = string.Create(CultureInfo.InvariantCulture, $"{page.Dpi}/{page.Name}");
            _ = kernels.TryAdd(backend.Simd.Describe(), true);

            if (page.Name != SceneRenders.TypicalSlide && SceneRenders.Hash(actual) != SceneRenders.CommittedHashes[label])
            {
                failures.Add($"{label}, {backend.Simd.Describe()}: not the committed surface");
            }

            using var scalar = new SceneRenders([page.Name], 0);
            ManagedRasterBackend reference = scalar.CreateBackend();
            using RenderedImage expected = scalar.Draw(reference, page.Name, page.Dpi);
            if (SceneRenders.Difference(expected, reference, actual, backend) is { } difference)
            {
                failures.Add($"{label}: {difference}");
            }
        });

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Order(StringComparer.Ordinal)));
        string used = string.Join(", ", kernels.Keys);
        TestContext.WriteLine($"{pages.Length} surfaces, kernels: {used}");
        Assert.HasCount(1, kernels);
        if (SceneRenders.WhyUnsupported(width) is { } reason)
        {
            Assert.Inconclusive($"{pages.Length} surfaces are right with the kernels {used}, but {reason}.");
        }
    }

    // Gives every image the same 7 by 5 premultiplied texels.
    private sealed class Texels(byte[] pixels) : IImageMaterializer
    {
        private static readonly ResourceBudget s_budget = new(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);

        public MaterializedImage Materialize(ImageResource image, Size2I targetPixelSize, CancellationToken cancellationToken = default)
        {
            RentedBuffer<byte> buffer = s_budget.Buffers.Rent<byte>(pixels.Length);
            pixels.CopyTo(buffer.Span);
            return new MaterializedImage(buffer, new Size2I(7, 5), 7 * 4);
        }
    }

    private delegate void KernelCall(SimdKernelSet kernels, Span<byte> span);

    // Random bytes, or premultiplied pixels, whose channels are not above the alpha.
    private static void FillPixels(Random random, byte[] pixels, bool premultiplied)
    {
        random.NextBytes(pixels);
        if (premultiplied)
        {
            for (int i = 0; i < pixels.Length; i++)
            {
                pixels[i] = Math.Min(pixels[i], pixels[i | 3]);
            }
        }
    }
}
