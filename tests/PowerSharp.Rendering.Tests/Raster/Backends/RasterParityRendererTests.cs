// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Testing;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Backends;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Raster.Backends;

/// <summary>The renderer of the parity harness (T25.12.04, FR-RAS-354, RR-RAS-013).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-354")]
[Requirement("RR-RAS-013")]
public sealed class RasterParityRendererTests
{
    [TestMethod]
    public void TwoEngines_ThatAreTheSame_GiveTheSameSurfacesAndImages()
    {
        DisplayList page = ConformanceScenes.Load("fill-star-nonzero").List;

        using RasterParityResult result = RasterParityRenderer.RenderBoth(page, new RasterParityOptions(), new SecondEngine(perturb: false));

        Assert.IsNull(result.FallbackReason);
        CollectionAssert.AreEqual(result.ManagedSurface.GetRowSpan(60).ToArray(), result.NativeSurface!.GetRowSpan(60).ToArray());
        Assert.IsTrue(result.Managed.Encode().Span.SequenceEqual(result.Native!.Encode().Span));
    }

    [TestMethod]
    [DataRow(false, "no native factory supplied")]
    [DataRow(true, "interface version")]
    public void AnUnavailableEngine_GivesTheManagedResultAndTheReason(bool supplied, string reason)
    {
        DisplayList page = ConformanceScenes.Load("fill-star-nonzero").List;

        using RasterParityResult result = RasterParityRenderer.RenderBoth(
            page, new RasterParityOptions(), supplied ? new FakeFactory(available: false, enabled: true) : null);

        Assert.IsNull(result.Native);
        Assert.IsNull(result.NativeSurface);
        Assert.IsGreaterThan(0, result.Managed.Width);
        Assert.Contains(reason, result.FallbackReason!);
    }

    [TestMethod]
    public void VerifyRepeatable_PassesForTheSameBytes_AndFailsForOneChangedByte()
    {
        DisplayList page = ConformanceScenes.Load("paint-linear-extend-modes").List;
        var options = new RasterParityOptions { VerifyRepeatable = true };

        for (int i = 0; i < 10; i++)
        {
            using RasterParityResult result = RasterParityRenderer.RenderBoth(page, options, new SecondEngine(perturb: false));
            Assert.IsNotNull(result.Native);
        }

        InvalidOperationException failure = Assert.ThrowsExactly<InvalidOperationException>(
            () => RasterParityRenderer.RenderBoth(page, options, new SecondEngine(perturb: true)));
        Assert.Contains("different bytes", failure.Message);
    }

    // A second managed engine in the place of a native one; it can change one byte of every second surface.
    private sealed class SecondEngine(bool perturb) : IRasterBackendFactory
    {
        public RasterBackendKind Kind => RasterBackendKind.Native;

        public bool IsAvailable => true;

        public bool IsEnabledForCurrentPlatform => true;

        public string? UnavailableReason => null;

        public IRasterEngine CreateEngine(RasterBackendOptions options)
        {
            return new Engine(new ManagedRasterEngine(options), perturb);
        }

        private sealed class Engine(ManagedRasterEngine inner, bool perturb) : IRasterEngine
        {
            private int _draws;

            public RasterBackendKind Kind => RasterBackendKind.Native;

            public IRasterSurface RentSurface(int width, int height, ResourceBudget budget)
            {
                return inner.RentSurface(width, height, budget);
            }

            public void Draw(DisplayList page, IRasterSurface target, RasterDrawParameters parameters, CancellationToken ct)
            {
                inner.Draw(page, target, parameters, ct);
                if (perturb && ++_draws % 2 == 0)
                {
                    target.GetRow(0)[0] ^= 1;
                }
            }

            public RasterIsland Render(IslandRequest request, CancellationToken ct)
            {
                return ((IRasterIslandRenderer)inner).Render(request, ct);
            }

            public void Dispose()
            {
                inner.Dispose();
            }
        }
    }
}
