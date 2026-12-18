// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Compositing;
using PowerSharp.Rendering.Raster.Coverage;
using PowerSharp.Rendering.Raster.Execution;
using PowerSharp.Rendering.Raster.Surfaces;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Raster.Compositing;

/// <summary>
/// The span compositor (T25.01.06, FR-RAS-046, FR-RAS-006, RR-RAS-003, RR-RAS-012, spec 25 section 6.4): source-over on premultiplied
/// RGBA8 against an exact reference for every pair of source and destination alpha, the fill fast path and the skipped runs, equal bytes
/// from the scalar and the <c>Vector128</c> kernels, the clipping of damaged spans and cancellation within 64 rows. The expected values
/// come from a reference that rounds the exact rational products (floor of (2n + 255) ÷ 510 for round(n ÷ 255)), never from the
/// div255 formula or the kernels under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-046")]
[Requirement("FR-RAS-006")]
[Requirement("RR-RAS-003")]
[Requirement("RR-RAS-012")]
public sealed class SpanCompositorTests
{
    private sealed class Harness : IDisposable
    {
        internal Harness(CancellationToken cancellation = default)
        {
            Budget = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);
            Pool = new SurfacePool(Budget);
            Cancellation = cancellation;
        }

        internal ResourceBudget Budget { get; }

        internal SurfacePool Pool { get; }

        internal CancellationToken Cancellation { get; }

        internal RenderContext ContextFor(Surface target)
        {
            return new RenderContext(Pool, target, Budget, RasterLimits.Default, cancellation: Cancellation);
        }

        public void Dispose()
        {
            Pool.Dispose();
            Budget.Dispose();
        }
    }

    // A shader whose pixel is a pure function of its position; the test computes the same function for its reference.
    private sealed class PatternShader(bool opaque, uint seed, Action<int, int>? onShade = null) : ISpanShader
    {
        internal int Calls { get; private set; }

        internal int PixelsShaded { get; private set; }

        public bool IsOpaque => opaque;

        public void Shade(int x, int y, Span<byte> destination)
        {
            Calls++;
            PixelsShaded += destination.Length / 4;
            onShade?.Invoke(Calls, y);
            for (int i = 0; i < destination.Length / 4; i++)
            {
                (byte r, byte g, byte b, byte a) = Pixel(opaque, seed, x + i, y);
                destination[(4 * i)] = r;
                destination[(4 * i) + 1] = g;
                destination[(4 * i) + 2] = b;
                destination[(4 * i) + 3] = a;
            }
        }

        internal static (byte R, byte G, byte B, byte A) Pixel(bool opaque, uint seed, int x, int y)
        {
            uint h = unchecked((((uint)x * 73_856_093u) ^ ((uint)y * 19_349_663u) ^ seed) * 2_654_435_761u);
            h ^= h >> 15;
            h = unchecked(h * 2_246_822_519u);
            byte alpha = opaque ? (byte)255 : (byte)(h & 0xFF);
            byte r = (byte)(((h >> 8) & 0xFF) % (alpha + 1));
            byte g = (byte)(((h >> 16) & 0xFF) % (alpha + 1));
            byte b = (byte)(((h >> 24) & 0xFF) % (alpha + 1));
            return (r, g, b, alpha);
        }
    }

    // round(n / 255) for n >= 0 from the exact rational: floor((2n + 255) / 510).
    private static int RoundDiv255(int n)
    {
        return ((2 * n) + 255) / 510;
    }

    // The reference of one pixel: the source after coverage, then source-over, every channel saturated at 255.
    private static (byte R, byte G, byte B, byte A) Over((byte R, byte G, byte B, byte A) src, int coverage, (byte R, byte G, byte B, byte A) dst)
    {
        int sr = RoundDiv255(src.R * coverage);
        int sg = RoundDiv255(src.G * coverage);
        int sb = RoundDiv255(src.B * coverage);
        int sa = RoundDiv255(src.A * coverage);
        int inverse = 255 - sa;
        return (
            (byte)Math.Min(255, sr + RoundDiv255(dst.R * inverse)),
            (byte)Math.Min(255, sg + RoundDiv255(dst.G * inverse)),
            (byte)Math.Min(255, sb + RoundDiv255(dst.B * inverse)),
            (byte)Math.Min(255, sa + RoundDiv255(dst.A * inverse)));
    }

    private static (byte R, byte G, byte B, byte A) Read(Surface surface, int x, int y)
    {
        Span<byte> row = surface.GetRow(y);
        return (row[4 * x], row[(4 * x) + 1], row[(4 * x) + 2], row[(4 * x) + 3]);
    }

    private static void Write(Surface surface, int x, int y, (byte R, byte G, byte B, byte A) pixel)
    {
        Span<byte> row = surface.GetRow(y);
        row[4 * x] = pixel.R;
        row[(4 * x) + 1] = pixel.G;
        row[(4 * x) + 2] = pixel.B;
        row[(4 * x) + 3] = pixel.A;
    }

    // A valid premultiplied destination of alpha da with distinct channels.
    private static (byte R, byte G, byte B, byte A) Destination(int da)
    {
        return ((byte)da, (byte)(da / 3), (byte)((da * 2) / 3), (byte)da);
    }

    // A valid premultiplied source of alpha sa with distinct channels.
    private static (byte R, byte G, byte B, byte A) Source(int sa)
    {
        return ((byte)((sa * 3) / 4), (byte)sa, (byte)(sa / 2), (byte)sa);
    }

    private static SpanSource Solid((byte R, byte G, byte B, byte A) c)
    {
        return SpanSource.Solid(c.R, c.G, c.B, c.A);
    }

    // ------------------------------------------------------------------ source-over arithmetic

    [TestMethod]
    [DataRow(0)]
    [DataRow(128)]
    public void SourceOver_MatchesTheExactReference_ForEveryPairOfSourceAndDestinationAlpha(int width)
    {
        using var harness = new Harness();
        using Surface surface = harness.Pool.Rent(256, 1);
        var compositor = new SpanCompositor(RasterSimd.Select(width));
        for (int sa = 0; sa <= 255; sa++)
        {
            for (int da = 0; da <= 255; da++)
            {
                Write(surface, da, 0, Destination(da));
            }

            compositor.CompositeRun(surface, 0, 0, 256, 255, Solid(Source(sa)));

            for (int da = 0; da <= 255; da++)
            {
                Assert.AreEqual(Over(Source(sa), 255, Destination(da)), Read(surface, da, 0), $"sa {sa}, da {da}");
            }
        }
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(128)]
    public void SourceOver_AppliesTheCoverageToTheSourceFirst_ForEveryCoverage(int width)
    {
        using var harness = new Harness();
        using Surface surface = harness.Pool.Rent(256, 1);
        var compositor = new SpanCompositor(RasterSimd.Select(width));
        int[] sourceAlphas = [0, 1, 2, 17, 64, 127, 128, 200, 254, 255];
        for (int coverage = 0; coverage <= 255; coverage++)
        {
            foreach (int sa in sourceAlphas)
            {
                for (int da = 0; da <= 255; da++)
                {
                    Write(surface, da, 0, Destination(da));
                }

                compositor.CompositeRun(surface, 0, 0, 256, (byte)coverage, Solid(Source(sa)));

                for (int da = 0; da <= 255; da++)
                {
                    Assert.AreEqual(Over(Source(sa), coverage, Destination(da)), Read(surface, da, 0), $"coverage {coverage}, sa {sa}, da {da}");
                }
            }
        }
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(128)]
    public void ShaderSource_MatchesTheExactReference_ForEveryCoverageAndDestinationAlpha(int width)
    {
        using var harness = new Harness();
        using Surface surface = harness.Pool.Rent(256, 1);
        var compositor = new SpanCompositor(RasterSimd.Select(width));
        var shader = new PatternShader(opaque: false, seed: 5);
        for (int coverage = 0; coverage <= 255; coverage += 3)
        {
            for (int da = 0; da <= 255; da++)
            {
                Write(surface, da, 0, Destination(da));
            }

            compositor.CompositeRun(surface, 0, 0, 256, (byte)coverage, SpanSource.FromShader(shader));

            for (int x = 0; x < 256; x++)
            {
                Assert.AreEqual(Over(PatternShader.Pixel(false, 5, x, 0), coverage, Destination(x)), Read(surface, x, 0), $"coverage {coverage}, x {x}");
            }
        }
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(128)]
    public void SourceOver_OfAnOpaqueSourceUnderFullCoverage_IsTheSourceWhateverIsUnderneath(int width)
    {
        using var harness = new Harness();
        using Surface surface = harness.Pool.Rent(37, 1);
        var compositor = new SpanCompositor(RasterSimd.Select(width));
        for (int x = 0; x < 37; x++)
        {
            Write(surface, x, 0, Destination((x * 7) % 256));
        }

        compositor.CompositeRun(surface, 3, 0, 31, 255, SpanSource.Solid(200, 100, 50, 255));

        for (int x = 0; x < 37; x++)
        {
            Assert.AreEqual(x is >= 3 and < 34 ? ((byte)200, (byte)100, (byte)50, (byte)255) : Destination((x * 7) % 256), Read(surface, x, 0), $"x {x}");
        }
    }

    [TestMethod]
    public void SourceOver_HitsAHandCheckedValue()
    {
        // Source (50, 0, 0, 100) with coverage 128: s' = div255(50 x 128) = round(25.1) = 25 and alpha round(50.2) = 50;
        // destination (200, 100, 0, 255): d = s' + round(d x 205 / 255) = (25 + 161, 0 + 80, 0, 50 + 205) = (186, 80, 0, 255).
        using var harness = new Harness();
        using Surface surface = harness.Pool.Rent(1, 1);
        Write(surface, 0, 0, (200, 100, 0, 255));

        new SpanCompositor(RasterSimd.Select(0)).CompositeRun(surface, 0, 0, 1, 128, SpanSource.Solid(50, 0, 0, 100));

        Assert.AreEqual(((byte)186, (byte)80, (byte)0, (byte)255), Read(surface, 0, 0));
    }

    // ------------------------------------------------------------------ fast path and skips

    [TestMethod]
    [DataRow(0)]
    [DataRow(128)]
    public void FullCoverageOfAnOpaqueColour_TakesTheFillFastPath(int width)
    {
        using var harness = new Harness();
        using Surface surface = harness.Pool.Rent(40, 2);
        var compositor = new SpanCompositor(RasterSimd.Select(width));

        compositor.CompositeRun(surface, 5, 1, 20, 255, SpanSource.Solid(10, 20, 30, 255));

        Assert.AreEqual(1, compositor.FillRuns);
        Assert.AreEqual(0, compositor.BlendRuns);
        Assert.AreEqual(0, compositor.SkippedRuns);
        Assert.AreEqual(((byte)10, (byte)20, (byte)30, (byte)255), Read(surface, 5, 1));
        Assert.AreEqual(((byte)10, (byte)20, (byte)30, (byte)255), Read(surface, 24, 1));
        Assert.AreEqual(((byte)0, (byte)0, (byte)0, (byte)0), Read(surface, 4, 1));
        Assert.AreEqual(((byte)0, (byte)0, (byte)0, (byte)0), Read(surface, 25, 1));
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(128)]
    public void PartialCoverageOrATranslucentColour_IsBlendedAndNotFilled(int width)
    {
        using var harness = new Harness();
        using Surface surface = harness.Pool.Rent(16, 1);
        var compositor = new SpanCompositor(RasterSimd.Select(width));

        compositor.CompositeRun(surface, 0, 0, 8, 254, SpanSource.Solid(10, 20, 30, 255));
        compositor.CompositeRun(surface, 8, 0, 8, 255, SpanSource.Solid(5, 5, 5, 254));

        Assert.AreEqual(0, compositor.FillRuns);
        Assert.AreEqual(2, compositor.BlendRuns);
        Assert.AreEqual(0, compositor.SkippedRuns);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(128)]
    public void ZeroCoverageATransparentSourceAndASourceThatCoverageMakesTransparent_AreSkippedAndChangeNothing(int width)
    {
        using var harness = new Harness();
        using Surface surface = harness.Pool.Rent(8, 1);
        for (int x = 0; x < 8; x++)
        {
            Write(surface, x, 0, Destination(40 + x));
        }

        byte[] before = surface.Bytes.ToArray();
        var compositor = new SpanCompositor(RasterSimd.Select(width));

        compositor.CompositeRun(surface, 0, 0, 8, 0, SpanSource.Solid(255, 0, 0, 255));
        compositor.CompositeRun(surface, 0, 0, 8, 255, SpanSource.Solid(0, 0, 0, 0));
        compositor.CompositeRun(surface, 0, 0, 0, 255, SpanSource.Solid(255, 0, 0, 255));

        // Alpha 1 under coverage 100 is div255(100) = 0, so the run is transparent after the coverage and the formula leaves d alone.
        compositor.CompositeRun(surface, 0, 0, 8, 100, SpanSource.Solid(1, 0, 0, 1));

        Assert.AreEqual(4, compositor.SkippedRuns);
        Assert.AreEqual(0, compositor.FillRuns);
        Assert.AreEqual(0, compositor.BlendRuns);
        CollectionAssert.AreEqual(before, surface.Bytes.ToArray());
    }

    [TestMethod]
    public void ATransparentSource_ReadsNoSpansAndNeverCallsAShader()
    {
        using var harness = new Harness();
        using Surface surface = harness.Pool.Rent(8, 1);
        var compositor = new SpanCompositor(RasterSimd.Select(0));
        var shader = new PatternShader(opaque: false, seed: 1);

        compositor.CompositeRun(surface, 0, 0, 8, 0, SpanSource.FromShader(shader));

        Assert.AreEqual(0, shader.Calls);
        Assert.AreEqual(1, compositor.SkippedRuns);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(128)]
    public void AnOpaqueShaderUnderFullCoverage_ShadesStraightIntoTheSurface(int width)
    {
        using var harness = new Harness();
        using Surface surface = harness.Pool.Rent(3_000, 1);
        for (int x = 0; x < 3_000; x++)
        {
            Write(surface, x, 0, Destination(x % 256));
        }

        var compositor = new SpanCompositor(RasterSimd.Select(width));
        var shader = new PatternShader(opaque: true, seed: 9);

        compositor.CompositeRun(surface, 10, 0, 2_500, 255, SpanSource.FromShader(shader));

        // The segments are at most 1,024 pixels: 2,500 = 1,024 + 1,024 + 452.
        Assert.AreEqual(3, shader.Calls);
        Assert.AreEqual(2_500, shader.PixelsShaded);
        Assert.AreEqual(1, compositor.FillRuns);
        Assert.AreEqual(0, compositor.BlendRuns);
        for (int x = 0; x < 3_000; x++)
        {
            (byte R, byte G, byte B, byte A) expected = x is >= 10 and < 2_510 ? PatternShader.Pixel(true, 9, x, 0) : Destination(x % 256);
            Assert.AreEqual(expected, Read(surface, x, 0), $"x {x}");
        }
    }

    [TestMethod]
    public void ANonOpaqueShader_IsBlendedEvenUnderFullCoverage()
    {
        using var harness = new Harness();
        using Surface surface = harness.Pool.Rent(64, 1);
        var compositor = new SpanCompositor(RasterSimd.Select(128));

        compositor.CompositeRun(surface, 0, 0, 64, 255, SpanSource.FromShader(new PatternShader(opaque: false, seed: 2)));

        Assert.AreEqual(0, compositor.FillRuns);
        Assert.AreEqual(1, compositor.BlendRuns);
    }

    [TestMethod]
    public void ResetCounters_SetsAllThreeToZero()
    {
        using var harness = new Harness();
        using Surface surface = harness.Pool.Rent(4, 1);
        var compositor = new SpanCompositor(RasterSimd.Select(0));
        compositor.CompositeRun(surface, 0, 0, 4, 255, SpanSource.Solid(1, 1, 1, 255));
        compositor.CompositeRun(surface, 0, 0, 4, 100, SpanSource.Solid(1, 1, 1, 255));
        compositor.CompositeRun(surface, 0, 0, 4, 0, SpanSource.Solid(1, 1, 1, 255));

        compositor.ResetCounters();

        Assert.AreEqual(0, compositor.FillRuns);
        Assert.AreEqual(0, compositor.BlendRuns);
        Assert.AreEqual(0, compositor.SkippedRuns);
    }

    // ------------------------------------------------------------------ scalar and Vector128 equivalence

    [TestMethod]
    public void ScalarAndVector128_GiveByteIdenticalSurfaces_OnSeededSpanSetsAndMatchTheReference()
    {
        using var harness = new Harness();
        var scalar = new SpanCompositor(RasterSimd.Select(0));
        var vector = new SpanCompositor(RasterSimd.Select(128));
        int runs = 0;
        for (int seed = 0; seed < 1_000; seed++)
        {
            var random = new Random(seed);
            int width = random.Next(1, 90);
            int height = random.Next(1, 5);
            using Surface a = harness.Pool.Rent(width, height);
            using Surface b = harness.Pool.Rent(width, height);
            var expected = new (byte R, byte G, byte B, byte A)[width, height];
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    int alpha = random.Next(4) switch { 0 => 0, 1 => 255, _ => random.Next(256) };
                    var pixel = ((byte)random.Next(alpha + 1), (byte)random.Next(alpha + 1), (byte)random.Next(alpha + 1), (byte)alpha);
                    Write(a, x, y, pixel);
                    Write(b, x, y, pixel);
                    expected[x, y] = pixel;
                }
            }

            SpanSource source;
            Func<int, int, (byte R, byte G, byte B, byte A)> colorAt;
            int kind = random.Next(3);
            if (kind == 0)
            {
                int alpha = random.Next(4) switch { 0 => 0, 1 => 255, _ => random.Next(256) };
                var color = ((byte)random.Next(alpha + 1), (byte)random.Next(alpha + 1), (byte)random.Next(alpha + 1), (byte)alpha);
                source = Solid(color);
                colorAt = (_, _) => color;
            }
            else
            {
                bool opaque = kind == 1;
                uint shaderSeed = (uint)seed;
                var shader = new PatternShader(opaque, shaderSeed);
                source = SpanSource.FromShader(shader);
                colorAt = (x, y) => PatternShader.Pixel(opaque, shaderSeed, x, y);
            }

            for (int y = -1; y <= height; y++)
            {
                var spans = new List<CoverageSpan>();
                int x = random.Next(-3, 4);
                while (x < width + 3)
                {
                    int length = random.Next(1, 24);
                    byte coverage = random.Next(4) switch { 0 => (byte)255, 1 => (byte)0, _ => (byte)random.Next(256) };
                    spans.Add(new CoverageSpan(x, length, coverage));
                    x += length + random.Next(0, 6);
                }

                scalar.CompositeRow(a, y, spans.ToArray(), in source);
                vector.CompositeRow(b, y, spans.ToArray(), in source);
                foreach (CoverageSpan span in spans)
                {
                    runs++;
                    if (y < 0 || y >= height || span.Coverage == 0)
                    {
                        continue;
                    }

                    for (int px = Math.Max(span.X, 0); px < Math.Min(span.X + span.Length, width); px++)
                    {
                        expected[px, y] = Over(colorAt(px, y), span.Coverage, expected[px, y]);
                    }
                }
            }

            CollectionAssert.AreEqual(a.Bytes.ToArray(), b.Bytes.ToArray(), $"Seed {seed}: the scalar and Vector128 surfaces differ.");
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    Assert.AreEqual(expected[x, y], Read(a, x, y), $"Seed {seed}, pixel {x},{y}");
                }
            }
        }

        Assert.IsGreaterThan(10_000, runs);
        Assert.AreEqual(scalar.FillRuns, vector.FillRuns);
        Assert.AreEqual(scalar.BlendRuns, vector.BlendRuns);
        Assert.AreEqual(scalar.SkippedRuns, vector.SkippedRuns);
    }

    [TestMethod]
    public void TheKernels_AgreeOnEveryLengthAndAlignmentOfARun()
    {
        using var harness = new Harness();
        for (int length = 0; length <= 40; length++)
        {
            for (int offset = 0; offset <= 5; offset++)
            {
                using Surface a = harness.Pool.Rent(64, 1);
                using Surface b = harness.Pool.Rent(64, 1);
                for (int x = 0; x < 64; x++)
                {
                    Write(a, x, 0, Destination((x * 11) % 256));
                    Write(b, x, 0, Destination((x * 11) % 256));
                }

                var shader = new PatternShader(opaque: false, seed: (uint)length);
                new SpanCompositor(RasterSimd.Select(0)).CompositeRun(a, offset, 0, length, 201, SpanSource.FromShader(shader));
                new SpanCompositor(RasterSimd.Select(128)).CompositeRun(b, offset, 0, length, 201, SpanSource.FromShader(shader));
                new SpanCompositor(RasterSimd.Select(0)).CompositeRun(a, offset, 0, length, 99, SpanSource.Solid(40, 30, 20, 60));
                new SpanCompositor(RasterSimd.Select(128)).CompositeRun(b, offset, 0, length, 99, SpanSource.Solid(40, 30, 20, 60));

                CollectionAssert.AreEqual(a.Bytes.ToArray(), b.Bytes.ToArray(), $"length {length}, offset {offset}");
            }
        }
    }

    [TestMethod]
    public void AnInvalidPremultipliedShaderPixel_SaturatesAt255OnBothPaths()
    {
        // A shader that breaks the contract (colour above alpha) gets the same, saturated bytes from both kernel sets.
        using var harness = new Harness();
        using Surface a = harness.Pool.Rent(9, 1);
        using Surface b = harness.Pool.Rent(9, 1);
        for (int x = 0; x < 9; x++)
        {
            Write(a, x, 0, (200, 200, 200, 255));
            Write(b, x, 0, (200, 200, 200, 255));
        }

        var shader = new BrokenShader();
        new SpanCompositor(RasterSimd.Select(0)).CompositeRun(a, 0, 0, 9, 255, SpanSource.FromShader(shader));
        new SpanCompositor(RasterSimd.Select(128)).CompositeRun(b, 0, 0, 9, 255, SpanSource.FromShader(shader));

        CollectionAssert.AreEqual(a.Bytes.ToArray(), b.Bytes.ToArray());
        Assert.AreEqual(((byte)255, (byte)255, (byte)255, (byte)255), Read(a, 0, 0));
    }

    private sealed class BrokenShader : ISpanShader
    {
        public bool IsOpaque => false;

        public void Shade(int x, int y, Span<byte> destination)
        {
            for (int i = 0; i < destination.Length; i += 4)
            {
                destination[i] = 255;
                destination[i + 1] = 255;
                destination[i + 2] = 255;
                destination[i + 3] = 10;
            }
        }
    }

    // ------------------------------------------------------------------ damaged spans

    [TestMethod]
    [DataRow(0)]
    [DataRow(128)]
    public void SpansOutsideTheSurface_AreCutToItAndNeverTouchThePadding(int width)
    {
        using var harness = new Harness();
        using Surface surface = harness.Pool.Rent(5, 3);
        var compositor = new SpanCompositor(RasterSimd.Select(width));
        var source = SpanSource.Solid(9, 9, 9, 9);

        compositor.CompositeRow(surface, -1, [new CoverageSpan(0, 5, 255)], in source);
        compositor.CompositeRow(surface, 3, [new CoverageSpan(0, 5, 255)], in source);
        compositor.CompositeRow(surface, 1, [new CoverageSpan(int.MinValue, 5, 255), new CoverageSpan(int.MaxValue - 2, 100, 255), new CoverageSpan(-4, 7, 255), new CoverageSpan(3, int.MaxValue, 255)], in source);
        compositor.CompositeRun(surface, 0, 2, -3, 255, source);

        for (int y = 0; y < 3; y++)
        {
            for (int x = 0; x < 5; x++)
            {
                // Row 1 is covered edge to edge by the two spans that reach into it (x -4..2 and x 3..4); the other rows get nothing.
                bool drawn = y == 1;
                Assert.AreEqual(drawn ? ((byte)9, (byte)9, (byte)9, (byte)9) : default, Read(surface, x, y), $"{x},{y}");
            }

            // Everything after the pixels of the row, the padding included, stays zero.
            ReadOnlySpan<byte> padding = surface.Bytes.Slice((y * surface.StrideBytes) + (5 * 4), surface.StrideBytes - (5 * 4));
            Assert.IsTrue(padding.IndexOfAnyExcept((byte)0) < 0, $"The padding of row {y} was written.");
        }
    }

    [TestMethod]
    public void ARowOfTheCellBufferBeyondTheSurface_IsSkipped()
    {
        using var harness = new Harness();
        using Surface surface = harness.Pool.Rent(10, 4);
        using var cells = new CellBuffer(harness.Budget);
        using var spans = new SpanList(harness.Budget);

        // A rectangle of 8 x 10 pixels on a surface that is only 4 rows tall.
        Rectangle(cells, 0, 0, 8, 10, new HandlerGuards.PixelBox(0, 0, 10, 10));
        new SpanCompositor(RasterSimd.Select(128)).Composite(surface, cells, FillRule.NonZero, spans, SpanSource.Solid(1, 2, 3, 255));

        for (int y = 0; y < 4; y++)
        {
            Assert.AreEqual(((byte)1, (byte)2, (byte)3, (byte)255), Read(surface, 7, y));
            Assert.AreEqual(default, Read(surface, 8, y));
        }
    }

    // ------------------------------------------------------------------ cancellation

    // The cells of a rectangle of whole pixels, from the fixed-point vertical edges (horizontal edges have no coverage).
    private static void Rectangle(CellBuffer cells, int left, int top, int right, int bottom, HandlerGuards.PixelBox box)
    {
        FixedEdge[] edges =
        [
            new FixedEdge(right * 256, top * 256, right * 256, bottom * 256),
            new FixedEdge(left * 256, bottom * 256, left * 256, top * 256),
        ];
        CellAccumulator.Accumulate(edges, in box, cells);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(128)]
    public void Composite_ChecksCancellationWithin64Rows(int width)
    {
        using var cancellation = new CancellationTokenSource();
        using var harness = new Harness(cancellation.Token);
        using Surface surface = harness.Pool.Rent(100, 300);
        using var cells = new CellBuffer(harness.Budget);
        using var spans = new SpanList(harness.Budget);
        var box = new HandlerGuards.PixelBox(0, 0, 100, 300);
        Rectangle(cells, 0, 0, 50, 300, box);
        RenderContext context = harness.ContextFor(surface);
        var compositor = new SpanCompositor(RasterSimd.Select(width));

        // The token is cancelled while row 9 is composited (the tenth shader call, one call per row); the next check is before row 64.
        var shader = new PatternShader(opaque: true, seed: 3, onShade: (call, _) =>
        {
            if (call == 10)
            {
                cancellation.Cancel();
            }
        });

        _ = Assert.ThrowsExactly<OperationCanceledException>(
            () => compositor.Composite(surface, cells, FillRule.NonZero, spans, SpanSource.FromShader(shader), context));

        Assert.IsGreaterThanOrEqualTo(10, shader.Calls);
        Assert.IsLessThanOrEqualTo(10 + 64, shader.Calls, "Cancellation must be observed within 64 rows.");
        Assert.AreEqual(64, shader.Calls, "The checks come before rows 0, 64, 128 and so on.");
        Assert.AreEqual(default, Read(surface, 0, 64));
        Assert.AreEqual(default, Read(surface, 10, 299));
    }

    [TestMethod]
    public void Composite_WithACancelledToken_DrawsNothing()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        using var harness = new Harness(cancellation.Token);
        using Surface surface = harness.Pool.Rent(100, 100);
        using var cells = new CellBuffer(harness.Budget);
        using var spans = new SpanList(harness.Budget);
        Rectangle(cells, 0, 0, 50, 100, new HandlerGuards.PixelBox(0, 0, 100, 100));
        var compositor = new SpanCompositor(RasterSimd.Select(128));

        _ = Assert.ThrowsExactly<OperationCanceledException>(
            () => compositor.Composite(surface, cells, FillRule.NonZero, spans, SpanSource.Solid(255, 0, 0, 255), harness.ContextFor(surface)));

        Assert.AreEqual(default, Read(surface, 0, 0));
    }

    [TestMethod]
    public void Composite_WithoutAContext_DrawsEveryRowAndChecksNothing()
    {
        using var harness = new Harness();
        using Surface surface = harness.Pool.Rent(100, 150);
        using var cells = new CellBuffer(harness.Budget);
        using var spans = new SpanList(harness.Budget);
        Rectangle(cells, 10, 0, 60, 150, new HandlerGuards.PixelBox(0, 0, 100, 150));
        var compositor = new SpanCompositor(RasterSimd.Select(128));

        compositor.Composite(surface, cells, FillRule.NonZero, spans, SpanSource.Solid(255, 0, 0, 255));

        for (int y = 0; y < 150; y++)
        {
            Assert.AreEqual(default, Read(surface, 9, y));
            Assert.AreEqual(((byte)255, (byte)0, (byte)0, (byte)255), Read(surface, 10, y));
            Assert.AreEqual(((byte)255, (byte)0, (byte)0, (byte)255), Read(surface, 59, y));
            Assert.AreEqual(default, Read(surface, 60, y));
        }

        Assert.AreEqual(150, compositor.FillRuns);
    }

    // ------------------------------------------------------------------ arguments

    [TestMethod]
    public void SpanSource_RefusesAColourAboveItsAlphaAndANullShader()
    {
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SpanSource.Solid(11, 0, 0, 10));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SpanSource.Solid(0, 11, 0, 10));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SpanSource.Solid(0, 0, 11, 10));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => SpanSource.FromShader(null!));
        Assert.IsTrue(SpanSource.Solid(0, 0, 0, 0).IsTransparent);
        Assert.IsFalse(SpanSource.Solid(0, 0, 0, 1).IsTransparent);
    }

    [TestMethod]
    public void TheCompositor_RefusesNullArgumentsAndAReturnedSurface()
    {
        using var harness = new Harness();
        var compositor = new SpanCompositor(RasterSimd.Select(0));
        var source = SpanSource.Solid(1, 1, 1, 255);
        Surface returned = harness.Pool.Rent(2, 2);
        returned.Dispose();

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => compositor.CompositeRun(null!, 0, 0, 1, 255, source));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => compositor.CompositeRow(null!, 0, [], source));
        _ = Assert.ThrowsExactly<ObjectDisposedException>(() => compositor.CompositeRun(returned, 0, 0, 1, 255, source));
    }
}
