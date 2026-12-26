// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Imaging;
using PowerSharp.Imaging.Processing;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Native.Imaging;
using PowerSharp.Rendering.Native.Interop;
using PowerSharp.Rendering.Native.Rendering;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Common;
using PowerSharp.Rendering.Raster.Effects;
using PowerSharp.Rendering.Raster.Surfaces;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Native.Tests.Imaging;

/// <summary>The image functions of the core (T26.08.04, T26.08.05): their pixels are those of the managed code.</summary>
[TestClass]
public sealed class NativeImageKernelsTests
{
    private const byte Guard = 0xA5;

    [TestMethod]
    [Requirement("FR-NAT-070")]
    public void Resample_RandomImagesAndSizes_EqualsTheManagedResampler()
    {
        var api = (INativeKernelApi)NativeBuild.ApiOrInconclusive();
        using ContextPool contexts = Contexts(api);
        var kernels = new NativeImageKernels(api, contexts);
        var random = new Random(2604);
        foreach (ResampleFilter filter in Enum.GetValues<ResampleFilter>())
        {
            for (int i = 0; i < 25; i++)
            {
                (int width, int height, int toWidth, int toHeight) = (random.Next(1, 70), random.Next(1, 70), random.Next(1, 90), random.Next(1, 90));
                (byte[] pixels, PixelLayout from) = RandomImage(random, width, height, padding: random.Next(9));
                var to = new PixelLayout(toWidth, toHeight, (toWidth * 4) + random.Next(9));
                byte[] target = new byte[to.Stride * toHeight];
                target.AsSpan().Fill(Guard);

                Assert.IsTrue(kernels.TryResample(pixels, from, target, to, filter));

                using var source = RasterImage.Create(width, height, PixelFormat.Rgba32Premultiplied);
                for (int y = 0; y < height; y++)
                {
                    pixels.AsSpan(y * from.Stride, width * 4).CopyTo(source.GetRowSpan(y));
                }

                using RasterImage expected = Resampler.Resample(source, toWidth, toHeight, filter);
                for (int y = 0; y < toHeight; y++)
                {
                    Span<byte> row = target.AsSpan(y * to.Stride, to.Stride);
                    Assert.IsTrue(row[..(toWidth * 4)].SequenceEqual(expected.GetRowSpan(y)[..(toWidth * 4)]), $"{filter}, {width} x {height} to {toWidth} x {toHeight}, row {y}");
                    Assert.IsFalse(row[(toWidth * 4)..].ContainsAnyExcept(Guard), "the bytes between the rows");
                }
            }
        }
    }

    [TestMethod]
    [Requirement("FR-NAT-070")]
    public void Blur_RandomImages_EqualsTheManagedBlur()
    {
        var api = (INativeKernelApi)NativeBuild.ApiOrInconclusive();
        using ContextPool contexts = Contexts(api);
        var kernels = new NativeImageKernels(api, contexts);
        using var budget = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null), CancellationToken.None);
        using var pool = new SurfacePool(budget);
        using Surface page = pool.Rent(1, 1);
        var context = new RenderContext(pool, page, budget, RasterLimits.Default);
        var random = new Random(2605);
        for (int i = 0; i < 60; i++)
        {
            (int width, int height) = (random.Next(1, 60), random.Next(1, 60));
            // Both sides of the switch to reduced samples at 8 pixels, and as many levels as a large radius has.
            float sigma = i % 2 == 0 ? random.NextSingle() * 8f : 8f + (random.NextSingle() * (i % 3 == 0 ? 312f : 20f));
            (byte[] pixels, PixelLayout layout) = RandomImage(random, width, height, padding: random.Next(9));
            using Surface expected = pool.Rent(width, height);
            for (int y = 0; y < height; y++)
            {
                pixels.AsSpan(y * layout.Stride, width * 4).CopyTo(expected.GetRow(y));
            }

            var bounds = new LayerRect(0, 0, width, height);
            GaussianBlur.Blur(context, expected, bounds, expected, bounds, sigma);

            Assert.IsTrue(kernels.TryBlur(pixels, layout, sigma, sigma));

            for (int y = 0; y < height; y++)
            {
                Assert.IsTrue(pixels.AsSpan(y * layout.Stride, width * 4).SequenceEqual(expected.GetRow(y)[..(width * 4)]), $"{width} x {height}, {sigma}, row {y}");
            }
        }
    }

    [TestMethod]
    [Requirement("FR-NAT-070")]
    public void InvalidFilterAndDeviation_AreRejectedAndWriteNothing()
    {
        var api = (INativeKernelApi)NativeBuild.ApiOrInconclusive();
        using ContextPool contexts = Contexts(api);
        var kernels = new NativeImageKernels(api, contexts);
        var layout = new PixelLayout(4, 4, 16);
        byte[] target = new byte[64];
        target.AsSpan().Fill(Guard);

        foreach (int filter in new[] { 6, -1 })
        {
            Assert.IsFalse(kernels.TryResample(new byte[64], layout, target, layout, (ResampleFilter)filter));
        }

        foreach (float sigma in new[] { -1f, float.NaN, float.PositiveInfinity })
        {
            Assert.IsFalse(kernels.TryBlur(target, layout, sigma, 1f));
            Assert.IsFalse(kernels.TryBlur(target, layout, 1f, sigma));
        }

        Assert.IsFalse(target.AsSpan().ContainsAnyExcept(Guard));
    }

    [TestMethod]
    [Requirement("FR-NAT-070")]
    [DataRow(0, 4, 16)]
    [DataRow(4, 0, 16)]
    [DataRow(-4, 4, 16)]
    [DataRow(4, 4, 15)]
    [DataRow(4, 4, -16)]
    [DataRow(4, 5, 16)]
    [DataRow(5, 4, 20)]
    [DataRow(int.MaxValue, 2, int.MaxValue)]
    [DataRow(4, int.MaxValue, int.MaxValue)]
    public void SizeThatDoesNotFitThePixels_NeverReachesTheLibrary(int width, int height, int stride)
    {
        var api = new CountingApi(PsStatus.Ok);
        using ContextPool contexts = Contexts(api);
        var kernels = new NativeImageKernels(api, contexts);
        byte[] pixels = new byte[64];
        var good = new PixelLayout(4, 4, 16);
        var wrong = new PixelLayout(width, height, stride);

        Assert.ThrowsExactly<ArgumentException>(() => kernels.TryResample(pixels, wrong, new byte[64], good, ResampleFilter.Box));
        Assert.ThrowsExactly<ArgumentException>(() => kernels.TryResample(pixels, good, new byte[64], wrong, ResampleFilter.Box));
        Assert.ThrowsExactly<ArgumentException>(() => kernels.TryBlur(pixels, wrong, 1f, 1f));

        Assert.AreEqual(0, api.Calls);
        Assert.AreEqual(0, api.Created);
    }

    [TestMethod]
    [Requirement("FR-NAT-070")]
    public void Calls_ReturnTheirContext_AlsoWhenTheyFail()
    {
        foreach (PsStatus status in new[] { PsStatus.Ok, PsStatus.Limit })
        {
            var api = new CountingApi(status);
            using (ContextPool contexts = Contexts(api))
            {
                var kernels = new NativeImageKernels(api, contexts);
                var layout = new PixelLayout(4, 4, 16);
                for (int i = 0; i < 3; i++)
                {
                    Assert.AreEqual(status == PsStatus.Ok, kernels.TryResample(new byte[64], layout, new byte[64], layout, ResampleFilter.Box));
                    Assert.AreEqual(status == PsStatus.Ok, kernels.TryBlur(new byte[64], layout, 1f, 1f));
                }
            }

            Assert.AreEqual(6, api.Calls);
            Assert.AreEqual(1, api.Created);
            Assert.AreEqual(1, api.Destroyed);
        }
    }

    [TestMethod]
    [Requirement("FR-NAT-070")]
    public void ContextThatCannotBeMade_IsNoResult()
    {
        var api = new CountingApi(PsStatus.Ok) { CreateStatus = PsStatus.OutOfMemory };
        using ContextPool contexts = Contexts(api);
        var kernels = new NativeImageKernels(api, contexts);

        Assert.IsFalse(kernels.TryBlur(new byte[64], new PixelLayout(4, 4, 16), 1f, 1f));
        Assert.AreEqual(0, api.Calls);
    }

    private static ContextPool Contexts(INativeContextStore api)
    {
        return new ContextPool(api, static radius => ContextOptions.Create(ResourceLimits.Server, new NativeBackendOptions(), radius));
    }

    private static (byte[] Pixels, PixelLayout Layout) RandomImage(Random random, int width, int height, int padding)
    {
        var layout = new PixelLayout(width, height, (width * 4) + padding);
        byte[] pixels = new byte[layout.Stride * height];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                Span<byte> pixel = pixels.AsSpan((y * layout.Stride) + (x * 4), 4);
                int alpha = random.Next(4) == 0 ? 255 : random.Next(256);
                (pixel[0], pixel[1], pixel[2], pixel[3]) = ((byte)random.Next(alpha + 1), (byte)random.Next(alpha + 1), (byte)random.Next(alpha + 1), (byte)alpha);
            }
        }

        return (pixels, layout);
    }

    private sealed class CountingApi(PsStatus status) : INativeKernelApi
    {
        public int Calls { get; private set; }

        public int Created { get; private set; }

        public int Destroyed { get; private set; }

        public PsStatus CreateStatus { get; init; }

        public PsStatus CreateContext(PsContextOptions options, out nint context)
        {
            context = CreateStatus == PsStatus.Ok ? ++Created : 0;
            return CreateStatus;
        }

        public void DestroyContext(nint context)
        {
            Destroyed++;
        }

        public PsStatus Resample(nint context, PsImageDesc source, PsSurfaceDesc target, uint filter)
        {
            Calls++;
            return status;
        }

        public PsStatus Blur(nint context, PsSurfaceDesc image, float sigmaX, float sigmaY)
        {
            Calls++;
            return status;
        }
    }
}
