// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Compositing;
using PowerSharp.Rendering.Raster.Effects;
using PowerSharp.Rendering.Raster.Execution;
using PowerSharp.Rendering.Raster.Layers;
using PowerSharp.Rendering.Raster.Surfaces;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Tests.Raster.Effects;

/// <summary>
/// The Gaussian blur, its reduced samples and the radius limit (T25.05.06, T25.14.05, FR-RAS-231, FR-RAS-238, FR-RAS-239, RR-RAS-010).
/// Expected values come from a float64 Gaussian computed here with <see cref="Math.Exp"/> and from the definition of the passes, sample by
/// sample.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-231")]
[Requirement("FR-RAS-238")]
[Requirement("FR-RAS-239")]
[Requirement("RR-RAS-010")]
public sealed class GaussianBlurTests
{
    private static readonly int[] s_identity = [65_536];
    private static readonly int[] s_identityOfOne = [0, 65_536, 0];
    private static readonly int[] s_redAndAlpha = [0, 3];

    private sealed class Harness : IDisposable
    {
        internal Harness(int width = 100, int height = 100, RasterLimits? limits = null, int? simd = null, long? memory = null)
        {
            Sink = new CollectingDiagnosticsSink();
            Budget = new ResourceBudget(memory is { } bytes ? ResourceLimits.Server with { MemoryBudgetBytes = bytes } : ResourceLimits.Server, new DiagnosticsReporter(Sink), System.Threading.CancellationToken.None);
            Pool = new SurfacePool(Budget);
            Target = Pool.Rent(width, height);
            Context = new RenderContext(Pool, Target, Budget, limits ?? RasterLimits.Default, simd: RasterSimd.Select(simd));
        }

        internal CollectingDiagnosticsSink Sink { get; }

        internal ResourceBudget Budget { get; }

        internal SurfacePool Pool { get; }

        internal Surface Target { get; }

        internal RenderContext Context { get; }

        internal IEnumerable<Diagnostic> Ps2502 => Sink.Diagnostics.Where(static d => d.Code.Value == "PS2502");

        internal void Render(DisplayListBuilder builder)
        {
            new CommandExecutor().RenderToSurface(builder.Build(), Context);
        }

        public void Dispose()
        {
            Pool.Dispose();
            Budget.Dispose();
        }
    }

    /// <summary>The samples of a blur, each worked out from those that it is made of.</summary>
    private sealed class Definition(BlurPlan plan, Func<int, int, ushort> source)
    {
        private readonly Dictionary<(int Stage, int Level, int X, int Y), uint> _known = [];

        internal ushort Of(int x, int y)
        {
            return (ushort)Column(0, x, y);
        }

        private uint Known(int stage, int level, int x, int y, Func<uint> value)
        {
            if (!_known.TryGetValue((stage, level, x, y), out uint known))
            {
                known = value();
                _known.Add((stage, level, x, y), known);
            }

            return known;
        }

        private static uint Halved(Func<int, uint> sample, int i)
        {
            return (sample((2 * i) - 2) + (4 * sample((2 * i) - 1)) + (6 * sample(2 * i)) + (4 * sample((2 * i) + 1)) + sample((2 * i) + 2) + 8) / 16;
        }

        private static uint Doubled(Func<int, uint> sample, int i)
        {
            int half = (int)Math.Floor(i / 2.0);
            return i == 2 * half ? (sample(half - 1) + (6 * sample(half)) + sample(half + 1) + 4) / 8 : (sample(half) + sample(half + 1) + 1) / 2;
        }

        private uint Weighted(Func<int, uint> sample, int i)
        {
            ulong sum = 32_768;
            for (int t = 0; t < plan.Kernel.Length; t++)
            {
                sum += (ulong)plan.Kernel[t] * sample(i + t - plan.Reach);
            }

            return (uint)(sum / 65_536);
        }

        // The rows and the columns reduced, the kernel over both, and the columns and the rows enlarged.
        private uint ReducedRow(int level, int x, int y)
        {
            return level == 0 ? source(x, y) : Known(0, level, x, y, () => Halved(i => ReducedRow(level - 1, i, y), x));
        }

        private uint Reduced(int level, int x, int y)
        {
            return level == 0 ? ReducedRow(plan.Levels, x, y) : Known(1, level, x, y, () => Halved(i => Reduced(level - 1, x, i), y));
        }

        private uint Across(int x, int y)
        {
            return Known(2, 0, x, y, () => Weighted(i => Reduced(plan.Levels, i, y), x));
        }

        private uint Down(int x, int y)
        {
            return Known(3, 0, x, y, () => Weighted(i => Across(x, i), y));
        }

        private uint Row(int level, int x, int y)
        {
            return level == plan.Levels ? Down(x, y) : Known(4, level, x, y, () => Doubled(i => Row(level + 1, x, i), y));
        }

        private uint Column(int level, int x, int y)
        {
            return level == plan.Levels ? Row(0, x, y) : Known(5, level, x, y, () => Doubled(i => Column(level + 1, i, y), x));
        }
    }

    /// <summary>Gets or sets the context.</summary>
    public TestContext TestContext { get; set; } = null!;

    // ------------------------------------------------------------------ helpers

    // The float64 Gaussian of half-width ceil(3 sigma), normalized to sum 1.
    private static double[] ReferenceKernel(double sigma)
    {
        int n = (int)Math.Ceiling(3.0 * sigma);
        double[] w = new double[(2 * n) + 1];
        double sum = 0.0;
        for (int i = -n; i <= n; i++)
        {
            w[i + n] = Math.Exp(-(i * i) / (2.0 * sigma * sigma));
            sum += w[i + n];
        }

        for (int i = 0; i < w.Length; i++)
        {
            w[i] /= sum;
        }

        return w;
    }

    private static Surface Square(SurfacePool pool, int size, int left, int top, int right, int bottom, byte red = 255, byte alpha = 255)
    {
        Surface surface = pool.Rent(size, size);
        for (int y = top; y < bottom; y++)
        {
            Span<byte> row = surface.GetRow(y);
            for (int x = left; x < right; x++)
            {
                row[4 * x] = red;
                row[(4 * x) + 3] = alpha;
            }
        }

        return surface;
    }

    private static byte[] Bytes(Surface surface)
    {
        var bytes = new List<byte>();
        for (int y = 0; y < surface.Height; y++)
        {
            bytes.AddRange(surface.GetRow(y).ToArray());
        }

        return [.. bytes];
    }

    private static LayerRect Rect(Surface surface, int left = 0, int top = 0)
    {
        return new LayerRect(left, top, left + surface.Width, top + surface.Height);
    }

    private static Path Rectangle(float left, float top, float right, float bottom)
    {
        return new PathBuilder()
            .MoveTo(new Vector2(left, top))
            .LineTo(new Vector2(right, top))
            .LineTo(new Vector2(right, bottom))
            .LineTo(new Vector2(left, bottom))
            .Close()
            .ToPath();
    }

    private static void Fill(DisplayListBuilder builder, float left, float top, float right, float bottom)
    {
        builder.FillPath(builder.AddPath(Rectangle(left, top, right, bottom)), builder.AddPaint(new SolidPaint(new ColorF(1f, 0f, 0f, 1f))));
    }

    // ------------------------------------------------------------------ kernel

    [TestMethod]
    [DataRow(0.3)]
    [DataRow(0.5)]
    [DataRow(1.0)]
    [DataRow(1.5)]
    [DataRow(2.0)]
    [DataRow(2.5)]
    [DataRow(3.7)]
    [DataRow(5.0)]
    [DataRow(6.25)]
    [DataRow(7.9)]
    [DataRow(8.0)]
    public void KernelWeights_SumTo65536_AndMatchTheFloat64GaussianWithinOneUnitEach(double sigma)
    {
        int[] kernel = GaussianBlur.Kernel(sigma);
        double[] reference = ReferenceKernel(sigma);

        Assert.HasCount(reference.Length, kernel, "Half-width ceil(3 sigma).");
        Assert.AreEqual(65_536L, kernel.Sum(static w => (long)w));
        for (int i = 0; i < kernel.Length; i++)
        {
            Assert.IsGreaterThanOrEqualTo(0, kernel[i]);
            Assert.AreEqual(reference[i] * 65_536.0, kernel[i], 1.0 + 1e-9, $"Weight {i - (kernel.Length / 2)} of sigma {sigma}.");
            Assert.AreEqual(kernel[i], kernel[kernel.Length - 1 - i], "The kernel is symmetric.");
        }
    }

    [TestMethod]
    public void AVanishingSigma_GivesTheIdentityKernel()
    {
        CollectionAssert.AreEqual(s_identity, GaussianBlur.Kernel(0.0));
        CollectionAssert.AreEqual(s_identity, GaussianBlur.Kernel(double.NaN));
        int[] tiny = GaussianBlur.Kernel(0.05);
        CollectionAssert.AreEqual(s_identityOfOne, tiny, "e^(-200) rounds to 0.");
    }

    // ------------------------------------------------------------------ impulse response

    [TestMethod]
    public void TheImpulseResponse_IsTheProductOfTwoGaussians_AndSymmetric()
    {
        const int Size = 41;
        const int Centre = 20;
        const double Sigma = 3.0;
        using var harness = new Harness();
        using Surface surface = Square(harness.Pool, Size, Centre, Centre, Centre + 1, Centre + 1, red: 255, alpha: 255);

        GaussianBlur.BlurExact(harness.Context, surface, Rect(surface), surface, Rect(surface), Sigma);

        double[] g = ReferenceKernel(Sigma);
        int n = g.Length / 2;
        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                int ox = x - Centre;
                int oy = y - Centre;
                double expected = Math.Abs(ox) <= n && Math.Abs(oy) <= n ? 255.0 * g[ox + n] * g[oy + n] : 0.0;
                byte alpha = surface.GetRow(y)[(4 * x) + 3];
                Assert.AreEqual(expected, alpha, 1.0, $"Alpha at offset ({ox}, {oy}).");
                Assert.AreEqual(alpha, surface.GetRow(y)[4 * x], "Opaque red keeps red equal to alpha.");
                Assert.AreEqual(alpha, surface.GetRow(y)[(4 * (Size - 1 - x)) + 3], "Mirror symmetric left to right.");
                Assert.AreEqual(alpha, surface.GetRow(Size - 1 - y)[(4 * x) + 3], "Mirror symmetric top to bottom.");
            }
        }
    }

    // ------------------------------------------------------------------ reduced samples

    [TestMethod]
    [DataRow(0.5, 0)]
    [DataRow(8.0, 0)]
    [DataRow(8.01, 1)]
    [DataRow(16.0, 1)]
    [DataRow(16.01, 2)]
    [DataRow(32.0, 2)]
    [DataRow(312.5, 6)]
    [DataRow(65_536.0, 13)]
    public void ThePlan_KeepsTheVariance_AndTheKernelBelowEight(double sigma, int levels)
    {
        var plan = BlurPlan.Create(sigma);

        Assert.AreEqual(levels, plan.Levels);
        if (levels == 0)
        {
            CollectionAssert.AreEqual(GaussianBlur.Kernel(sigma), plan.Kernel);
            Assert.AreEqual(GaussianBlur.HalfWidth(sigma), plan.Support);
            return;
        }

        // The filter (1, 4, 6, 4, 1) / 16 has the variance 1, in samples of its level, once on the way down and once on the way up.
        double filters = 0.0;
        for (int level = 0; level < levels; level++)
        {
            filters += 2.0 * Math.Pow(4.0, level);
        }

        double reduced = Math.Sqrt(((sigma * sigma) - filters) / Math.Pow(4.0, levels));
        Assert.IsTrue(reduced is > 3.9 and <= 8.0, $"{reduced}");
        CollectionAssert.AreEqual(GaussianBlur.Kernel(reduced), plan.Kernel);
        Assert.IsGreaterThanOrEqualTo(GaussianBlur.HalfWidth(sigma), plan.Support);
        Assert.IsLessThanOrEqualTo((4.15 * sigma) + 1.0, plan.Support);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)] // It compares every kernel with its definition, seconds in software and on a busy machine.
    [DataRow(3.0, 0, 0)]
    [DataRow(8.01, 0, 0)]
    [DataRow(12.0, -7, 5)]
    [DataRow(17.0, 3, -9)]
    [DataRow(40.0, -1, -2)]
    [DataRow(140.0, 5, 6)]
    public void TheBlur_IsItsDefinition_WithEveryKernel(double sigma, int left, int top)
    {
        // Random samples in a rectangle that begins at any pixel, and a result that lies partly outside of it.
        var random = new Random(2514);
        var bounds = new LayerRect(left, top, left + 23, top + 14);
        var output = new LayerRect(left - 13, top + 3, left + 18, top + 25);
        foreach (ushort outside in new ushort[] { 0, 65_535, 1_234 })
        {
            using var harness = new Harness();
            using Surface16 source = harness.Pool.Rent16(bounds.Width, bounds.Height);
            for (int y = 0; y < bounds.Height; y++)
            {
                foreach (ref ushort sample in source.GetRow(y))
                {
                    sample = (ushort)random.Next(65_536);
                }
            }

            // Rows that repeat take a shorter way.
            source.GetRow(5).CopyTo(source.GetRow(6));
            source.GetRow(5).CopyTo(source.GetRow(7));
            Definition[] definitions = [.. s_redAndAlpha.Select(channel => new Definition(
                BlurPlan.Create(sigma),
                (x, y) => x < bounds.Left || x >= bounds.Right || y < bounds.Top || y >= bounds.Bottom
                    ? outside
                    : source.GetRow(y - bounds.Top)[((x - bounds.Left) * 4) + channel]))];
            foreach (int width in new[] { 0, 128, 256, 512 })
            {
                using var forced = new Harness(simd: width);
                using Surface16 result = forced.Pool.Rent16(output.Width, output.Height);
                GaussianBlur.Blur16(forced.Context, source, bounds, result, output, sigma, outside);
                for (int y = output.Top; y < output.Bottom; y++)
                {
                    for (int x = output.Left; x < output.Right; x++)
                    {
                        for (int i = 0; i < definitions.Length; i++)
                        {
                            Assert.AreEqual(definitions[i].Of(x, y), result.GetRow(y - output.Top)[((x - output.Left) * 4) + (3 * i)], $"({x}, {y}), channel {3 * i}, width {width}, outside {outside}.");
                        }
                    }
                }
            }
        }
    }

    [TestMethod]
    public void NarrowingAndWideningVectors_AreTheScalarOnes_ForEverySample()
    {
        ushort[] samples = [.. Enumerable.Range(0, 65_536).Select(static v => (ushort)v)];
        byte[] narrow = new byte[samples.Length];
        BlurKernels.Narrow(SimdKernelSet.Vector128, narrow, samples);
        CollectionAssert.AreEqual(Array.ConvertAll(samples, Surface16.Narrow), narrow);

        byte[] bytes = [.. Enumerable.Range(0, 256 + 7).Select(static v => (byte)v)];
        ushort[] wide = new ushort[bytes.Length];
        BlurKernels.Widen(SimdKernelSet.Vector128, wide, bytes);
        CollectionAssert.AreEqual(Array.ConvertAll(bytes, Surface16.Widen), wide);
    }

    [TestMethod]
    [Requirement("RR-DLS-002")]
    public void AWideBlur_IsTheKernelInDoublePrecision_AtEverySigma()
    {
        // Bars, single pixels and an edge on a line, blurred along it. Two roundings to 16 bits per level and the two ends of the kernels are all that differs.
        double largest = 0.0;
        for (double sigma = 8.01; sigma < 330.0; sigma *= 1.09)
        {
            int size = (int)(12.0 * sigma);
            using var harness = new Harness();
            using Surface16 source = harness.Pool.Rent16(size, 1);
            double[] line = new double[size];
            void Bar(double from, double to)
            {
                for (int x = (int)(from * size); x < (int)(to * size); x++)
                {
                    line[x] = 1.0;
                    source.GetRow(0)[4 * x] = 65_535;
                }
            }

            Bar(0.1, 0.12);
            Bar(0.3, 0.38);
            Bar(0.5, 0.501);
            Bar(0.7, 1.0);
            using Surface16 result = harness.Pool.Rent16(size, 1);
            var bounds = new LayerRect(3, 0, 3 + size, 1);

            // One row is blurred down the columns too, where it is a bar of one pixel: the share of its middle is taken out again.
            GaussianBlur.Blur16(harness.Context, Tall(harness, source, (int)(5.0 * sigma)), new LayerRect(3, -(int)(5.0 * sigma), 3 + size, (int)(5.0 * sigma) + 1), result, bounds, sigma);
            double[] kernel = ReferenceKernel(sigma);
            int n = kernel.Length / 2;
            for (int x = 0; x < size; x += 3)
            {
                double expected = 0.0;
                for (int i = Math.Max(-n, -x); i <= Math.Min(n, size - 1 - x); i++)
                {
                    expected += kernel[i + n] * line[x + i];
                }

                largest = Math.Max(largest, Math.Abs((expected * 255.0) - (result.GetRow(0)[4 * x] / 257.0)));
            }
        }

        TestContext.WriteLine($"The largest difference is {largest:F3} / 255.");
        Assert.IsLessThan(0.6, largest);

        static Surface16 Tall(Harness harness, Surface16 row, int reach)
        {
            Surface16 plane = harness.Pool.Rent16(row.Width, (2 * reach) + 1);
            for (int y = 0; y < plane.Height; y++)
            {
                row.GetRow(0).CopyTo(plane.GetRow(y));
            }

            return plane;
        }
    }

    [TestMethod]
    public void AnImageMovedByAPixel_HasTheSameBlurMovedByAPixel_WithinAStep()
    {
        using var harness = new Harness();
        foreach (double sigma in new[] { 8.5, 21.0, 70.0 })
        {
            using Surface source = Square(harness.Pool, 60, 20, 11, 41, 50);
            using Surface here = harness.Pool.Rent(160, 160);
            using Surface there = harness.Pool.Rent(160, 160);
            GaussianBlur.Blur(harness.Context, source, new LayerRect(50, 50, 110, 110), here, Rect(here), sigma);
            GaussianBlur.Blur(harness.Context, source, new LayerRect(51, 53, 111, 113), there, Rect(there, 1, 3), sigma);

            byte[] a = Bytes(here);
            byte[] b = Bytes(there);
            int moved = 0;
            for (int i = 0; i < a.Length; i++)
            {
                Assert.IsLessThanOrEqualTo(1, Math.Abs(a[i] - b[i]));
                moved += a[i] == b[i] ? 0 : 1;
            }

            Assert.IsLessThan(0.02, moved / (double)a.Length, $"Sigma {sigma}: {moved} of {a.Length} samples.");
        }
    }

    [TestMethod]
    public void ABlurOfAWideSigma_TakesAQuarterOfThePixelsAsIntermediates()
    {
        // The buffers of the pool have a power of two of bytes: 64 KiB for the page, 1 MiB for the surface. A plane of a quarter of the pixels at
        // 16 bits takes 512 KiB, and there are two at a time, beside some lines; one of all pixels would take 2 MiB.
        const int Size = 480;
        const long Surfaces = (64 << 10) + (1 << 20);
        using var harness = new Harness(memory: Surfaces + (2 * (512 << 10)) + (128 << 10));
        using Surface surface = Square(harness.Pool, Size, 100, 100, 400, 400);
        GaussianBlur.Blur(harness.Context, surface, Rect(surface), surface, Rect(surface), 8.5);

        Assert.AreEqual(2, harness.Pool.OutstandingCount);
        Assert.AreNotEqual(0, surface.GetRow(90)[(4 * 90) + 3]);
    }

    [TestMethod]
    public void SigmaEight_UsesTheExactKernel_AndAboveItReducedSamples()
    {
        // A blur effect of radius 16 pt at 1 px/pt is sigma 8 and gives the exact result; radius 16.02 is sigma 8.01 and is within a step of it.
        foreach ((float radius, int difference) in new[] { (16f, 0), (16.02f, 1) })
        {
            using var harness = new Harness();
            using Surface viaEffect = Square(harness.Pool, 80, 20, 20, 60, 60);
            using Surface direct = Square(harness.Pool, 80, 20, 20, 60, 60);
            LayerContent result = GaussianBlur.Apply(harness.Context, new BlurEffect(radius, growBounds: false), new LayerContent(viaEffect, Rect(viaEffect)), Rect(viaEffect));
            GaussianBlur.BlurExact(harness.Context, direct, Rect(direct), direct, Rect(direct), radius / 2.0);

            Assert.AreSame(viaEffect, result.Surface, "Without grow the content is blurred in place.");
            Assert.AreEqual(difference, Bytes(direct).Zip(Bytes(viaEffect), static (a, b) => Math.Abs(a - b)).Max(), $"Radius {radius}.");
        }
    }

    // ------------------------------------------------------------------ bounds

    [TestMethod]
    public void WithoutGrow_TheResultKeepsTheContentBounds_AndPixelsOutsideAreTransparent()
    {
        using var harness = new Harness();
        using Surface surface = Square(harness.Pool, 30, 0, 0, 30, 30);
        var bounds = new LayerRect(10, 10, 40, 40);

        LayerContent result = GaussianBlur.Apply(harness.Context, new BlurEffect(4f, growBounds: false), new LayerContent(surface, bounds), new LayerRect(0, 0, 100, 100));

        Assert.AreEqual(bounds, result.Bounds);
        Assert.AreSame(surface, result.Surface);

        // Sigma 2, a fully opaque surface: a corner keeps the share of the kernel that lies inside, (sum of the weights 0..6) squared.
        double[] g = ReferenceKernel(2.0);
        double inside = g.Skip(g.Length / 2).Sum();
        Assert.AreEqual(255.0 * inside * inside, surface.GetRow(0)[3], 1.0, "A corner sees transparent pixels outside the surface.");
        Assert.AreEqual(255.0 * inside, surface.GetRow(15)[3], 1.0, "An edge sees them on one side.");
        Assert.AreEqual(255, surface.GetRow(15)[(4 * 15) + 3], "The middle is still opaque.");
    }

    [TestMethod]
    public void WithGrow_TheBoundsGrowBy3Sigma_AndAreCutDownToTheVisibleArea()
    {
        using var harness = new Harness();
        using Surface surface = Square(harness.Pool, 20, 0, 0, 20, 20);
        var bounds = new LayerRect(50, 50, 70, 70);

        // Radius 6: sigma 3, the kernel reaches ceil(9) = 9 pixels = 1.5 x radius.
        LayerContent grown = GaussianBlur.Apply(harness.Context, new BlurEffect(6f, growBounds: true), new LayerContent(surface, bounds), new LayerRect(0, 0, 100, 100));
        try
        {
            Assert.AreEqual(new LayerRect(41, 41, 79, 79), grown.Bounds);
            Assert.AreNotSame(surface, grown.Surface);
            Assert.AreEqual(38, grown.Surface.Width);

            double[] g = ReferenceKernel(3.0);
            Assert.AreEqual(255.0 * g[0], grown.Surface.GetRow(19)[3], 1.0, "The outermost column holds the tail of the kernel, 9 pixels out.");
            Assert.AreEqual(255.0 * g[..4].Sum(), grown.Surface.GetRow(19)[(4 * 3) + 3], 1.0, "6 pixels out the column sees the square pixels 6 to 9 away.");
            Assert.AreNotEqual(0, grown.Surface.GetRow(19)[(4 * 3) + 3]);
            Assert.AreEqual(0, grown.Surface.GetRow(0)[3], "The corner of the grown area is only reached diagonally: g[0] squared x 255 rounds to 0.");

            // The blurred square is the same as a blur in place of the square padded with transparent pixels.
            using Surface padded = harness.Pool.Rent(38, 38);
            for (int y = 0; y < 20; y++)
            {
                surface.GetRow(y).CopyTo(padded.GetRow(y + 9).Slice(4 * 9));
            }

            GaussianBlur.BlurExact(harness.Context, padded, Rect(padded), padded, Rect(padded), 3.0);
            CollectionAssert.AreEqual(Bytes(padded), Bytes(grown.Surface));
        }
        finally
        {
            grown.Surface.Dispose();
        }

        LayerContent cut = GaussianBlur.Apply(harness.Context, new BlurEffect(6f, growBounds: true), new LayerContent(surface, bounds), new LayerRect(0, 0, 60, 100));
        try
        {
            Assert.AreEqual(new LayerRect(41, 41, 60, 79), cut.Bounds, "The visible area cuts the grown bounds.");
        }
        finally
        {
            cut.Surface.Dispose();
        }

        Assert.AreEqual(2, harness.Pool.OutstandingCount, "The page and the source; the grown surfaces came back.");
    }

    [TestMethod]
    public void ABlurredLayer_GrowsOnThePage_AndReturnsItsSurfaces()
    {
        using var harness = new Harness();
        var builder = new DisplayListBuilder(new SizeF(100, 100));
        builder.PushLayer(new LayerParams(1f, isolated: true, effects: EffectStack.Create(new BlurEffect(4f, growBounds: true)), bounds: new RectangleF(40, 40, 20, 20)));
        Fill(builder, 40, 40, 60, 60);
        builder.PopLayer();
        builder.PushLayer(new LayerParams(1f, isolated: true, effects: EffectStack.Create(new BlurEffect(4f, growBounds: false)), bounds: new RectangleF(5, 5, 20, 20)));
        Fill(builder, 5, 5, 25, 25);
        builder.PopLayer();

        harness.Render(builder);

        // Sigma 2: the grown layer reaches 6 pixels beyond its square, the clipped one stays inside its own.
        Assert.AreNotEqual(0, harness.Target.GetRow(50)[(4 * 35) + 3], "Grown: 5 pixels left of the square.");
        Assert.AreEqual(0, harness.Target.GetRow(50)[(4 * 33) + 3], "Grown: 7 pixels left of the square is beyond 3 sigma.");
        Assert.AreEqual(0, harness.Target.GetRow(15)[(4 * 4) + 3], "Not grown: nothing left of the square.");
        Assert.IsLessThan((byte)255, harness.Target.GetRow(15)[(4 * 5) + 3], "Not grown: the edge of the square is blurred.");
        Assert.AreEqual(1, harness.Pool.OutstandingCount, "Only the page is rented.");
        Assert.AreEqual(0L, harness.Context.Layers.LivePixels);
    }

    // ------------------------------------------------------------------ limits

    [TestMethod]
    public void ARadiusAboveTheLimit_IsClampedWithPS2502()
    {
        using var harness = new Harness();
        using Surface clamped = Square(harness.Pool, 16, 4, 4, 12, 12);
        using Surface atLimit = Square(harness.Pool, 16, 4, 4, 12, 12);

        GaussianBlur.Apply(harness.Context, new BlurEffect(501f, growBounds: false), new LayerContent(clamped, Rect(clamped)), Rect(clamped));
        Diagnostic diagnostic = harness.Ps2502.Single();
        var arguments = diagnostic.Arguments.ToDictionary(static p => p.Key, static p => p.Value);
        Assert.AreEqual(DiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.AreEqual("MaxEffectRadiusPoints", arguments["limit"]);
        Assert.AreEqual("500", arguments["configured"]);
        Assert.AreEqual("501", arguments["observed"]);
        Assert.AreEqual("radius clamped", arguments["action"]);

        GaussianBlur.Apply(harness.Context, new BlurEffect(500f, growBounds: false), new LayerContent(atLimit, Rect(atLimit)), Rect(atLimit));
        Assert.AreEqual(1, harness.Ps2502.Count(), "500 pt is at the limit, not above it.");
        CollectionAssert.AreEqual(Bytes(atLimit), Bytes(clamped), "501 pt renders as 500 pt.");
    }

    [TestMethod]
    public void TheLimitIsInPoints_AndTheRadiusIsConvertedWithTheDeviceScale()
    {
        using var harness = new Harness(limits: RasterLimits.Default with { MaxEffectRadiusPoints = 10f });
        harness.Context.State.PushTransform(Matrix3x2.CreateScale(3f));

        Assert.AreEqual(12.0, EffectRadius.ToDevicePixels(harness.Context, 4f, "blur"), 1e-12, "4 pt at 3 px/pt.");
        Assert.AreEqual(30.0, EffectRadius.ToDevicePixels(harness.Context, 11f, "blur"), 1e-12, "11 pt is clamped to 10 pt, then scaled.");
        Assert.AreEqual(1, harness.Ps2502.Count());
        Assert.AreEqual(0.0, EffectRadius.ToDevicePixels(harness.Context, 0f, "blur"));
        Assert.AreEqual(0.0, EffectRadius.ToDevicePixels(harness.Context, float.NaN, "blur"));
    }
}
