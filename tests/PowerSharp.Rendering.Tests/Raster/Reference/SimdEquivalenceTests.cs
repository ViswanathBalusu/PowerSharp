// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using PowerSharp.Graphics.Testing;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Compositing;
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
