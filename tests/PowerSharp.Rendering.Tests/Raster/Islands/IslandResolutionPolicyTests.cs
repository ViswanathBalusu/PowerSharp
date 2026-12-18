// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Islands;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Tests.Raster.Islands;

/// <summary>
/// The resolution of an island under <c>MaxRasterIslandPixels</c> (T25.06.04, FR-RAS-262, RR-DIA-002). The pixel counts that the
/// expectations rest on are worked out here from the grid arithmetic of the requirement (<c>x × dpi ÷ 72</c>, floored for the near
/// edges and ceiled for the far ones, in float64), and the highest resolution of the 30 × 30 inch island is the square root of the
/// limit divided by its size: 8192 pixels over 30 inches.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-262")]
[Requirement("RR-DIA-002")]
public sealed class IslandResolutionPolicyTests
{
    private const long ServerLimit = 67_108_864L;

    // The pixels of the grid-aligned island: floor of the near edges and ceil of the far ones of x * dpi / 72.
    private static long GridPixels(RectangleF bounds, double dpi)
    {
        double left = Math.Floor((double)bounds.Left * dpi / 72.0);
        double top = Math.Floor((double)bounds.Top * dpi / 72.0);
        double right = Math.Ceiling((double)bounds.Right * dpi / 72.0);
        double bottom = Math.Ceiling((double)bounds.Bottom * dpi / 72.0);
        return (long)((right - left) * (bottom - top));
    }

    private sealed class Rig : IDisposable
    {
        internal Rig()
        {
            Sink = new CollectingDiagnosticsSink();
            Budget = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(Sink), CancellationToken.None);
        }

        internal CollectingDiagnosticsSink Sink { get; }

        internal ResourceBudget Budget { get; }

        public void Dispose()
        {
            Budget.Dispose();
        }
    }

    private static string Argument(Diagnostic diagnostic, string name)
    {
        return diagnostic.Arguments.Single(argument => argument.Key == name).Value;
    }

    private static float ParseFloat(string text)
    {
        return float.Parse(text, CultureInfo.InvariantCulture);
    }

    // ------------------------------------------------------------------ the policy

    [TestMethod]
    public void ThirtyByThirtyInchIslandAt300Dpi_IsReducedToFitAndNamesBothResolutions()
    {
        using var rig = new Rig();
        var bounds = new RectangleF(0f, 0f, 2160f, 2160f);

        // 9000 x 9000 = 81,000,000 pixels at 300 dpi, above 67,108,864.
        Assert.AreEqual(81_000_000L, GridPixels(bounds, 300.0));

        IslandGrid grid = IslandResolutionPolicy.Resolve(bounds, 300f, ServerLimit, rig.Budget, new DiagnosticLocation(PageIndex: 3));

        // The island cannot be more than 8192 pixels wide at the limit, which is 8192 * 72 / 2160 dpi; the highest resolution that fits is
        // within one dpi of that.
        Assert.IsTrue(grid.Dpi < 8192f * 72f / 2160f, $"The used resolution {grid.Dpi} is above the ideal one.");
        Assert.IsTrue(grid.Dpi > 272f, $"The used resolution {grid.Dpi} is lower than necessary.");
        Assert.IsTrue(GridPixels(bounds, grid.Dpi) <= ServerLimit);
        Assert.AreEqual(GridPixels(bounds, grid.Dpi), grid.PixelCount);

        Diagnostic diagnostic = rig.Sink.Diagnostics.Single();
        Assert.AreEqual("PS0510", diagnostic.Code.Value);
        Assert.AreEqual(DiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.AreEqual(3, diagnostic.Location?.PageIndex);
        Assert.AreEqual("MaxRasterIslandPixels", Argument(diagnostic, "limit"));
        Assert.AreEqual("67108864", Argument(diagnostic, "configured"));
        Assert.AreEqual("81000000", Argument(diagnostic, "observed"));
        Assert.AreEqual("300", Argument(diagnostic, "requestedDpi"));
        Assert.AreEqual(grid.Dpi, ParseFloat(Argument(diagnostic, "dpi")));
        Assert.AreEqual("0, 0, 2160, 2160", Argument(diagnostic, "bounds"));
        Assert.AreEqual(grid.Width.ToString(CultureInfo.InvariantCulture), Argument(diagnostic, "pixelWidth"));
        Assert.AreEqual(grid.Height.ToString(CultureInfo.InvariantCulture), Argument(diagnostic, "pixelHeight"));
        StringAssert.Contains(diagnostic.Message, "300 dpi", StringComparison.Ordinal);
        StringAssert.Contains(diagnostic.Message, MessageText.Invariant(grid.Dpi) + " dpi", StringComparison.Ordinal);
        StringAssert.Contains(diagnostic.Message, "0, 0, 2160, 2160", StringComparison.Ordinal);
    }

    [TestMethod]
    public void FittingIsland_IsUnchangedAndReportsNothing()
    {
        using var rig = new Rig();
        var bounds = new RectangleF(10.5f, 20.25f, 400f, 300f);

        IslandGrid grid = IslandResolutionPolicy.Resolve(bounds, 300f, ServerLimit, rig.Budget);

        Assert.AreEqual(300f, grid.Dpi);
        Assert.AreEqual(IslandGrid.Snap(bounds, 300f), grid);
        Assert.AreEqual(GridPixels(bounds, 300.0), grid.PixelCount);
        Assert.AreEqual(0, rig.Sink.Count);
    }

    [TestMethod]
    public void IslandThatFitsExactlyAtTheLimit_IsNotReduced()
    {
        using var rig = new Rig();
        var bounds = new RectangleF(0f, 0f, 72f, 72f);

        // 72 pt at 72 dpi is a 72 x 72 island of 5184 pixels.
        IslandGrid grid = IslandResolutionPolicy.Resolve(bounds, 72f, 5184, rig.Budget);

        Assert.AreEqual(72f, grid.Dpi);
        Assert.AreEqual(5184L, grid.PixelCount);
        Assert.AreEqual(0, rig.Sink.Count);
    }

    [TestMethod]
    public void IslandOnePixelOverTheLimit_IsReducedByLessThanAWholeDpi()
    {
        using var rig = new Rig();
        var bounds = new RectangleF(0f, 0f, 72f, 72f);

        IslandGrid grid = IslandResolutionPolicy.Resolve(bounds, 72f, 5183, rig.Budget);

        Assert.IsTrue(grid.Dpi < 72f);
        Assert.IsTrue(grid.Dpi > 70f, $"The used resolution {grid.Dpi} is lower than necessary.");
        Assert.IsTrue(grid.PixelCount <= 5183);
        Assert.AreEqual(1, rig.Sink.Count);
    }

    [TestMethod]
    public void PixelCountAfterSnapping_NeverExceedsTheLimit()
    {
        RectangleF[] boundsList =
        [
            new(0f, 0f, 2160f, 2160f),
            new(0.3f, 0.7f, 1000.1f, 20.9f),
            new(13.37f, 99.99f, 5.5f, 4000.25f),
            new(-50.5f, -20.25f, 3000f, 3000f),
            new(1234.567f, 765.4321f, 0.5f, 0.5f),
            new(100f, 100f, 50000f, 30f),
        ];
        long[] limits = [16, 100, 1_000, 65_536, 1_000_000, ServerLimit];
        float[] dpis = [72f, 96f, 150f, 300f, 600f, 1200f];

        foreach (RectangleF bounds in boundsList)
        {
            foreach (long limit in limits)
            {
                foreach (float requested in dpis)
                {
                    using var rig = new Rig();
                    IslandGrid grid = IslandResolutionPolicy.Resolve(bounds, requested, limit, rig.Budget);

                    string context = $"{bounds} at {requested} dpi under {limit} pixels gave {grid.Dpi} dpi";
                    Assert.IsTrue(grid.PixelCount <= limit, context);
                    Assert.AreEqual(GridPixels(bounds, grid.Dpi), grid.PixelCount, context);
                    Assert.IsTrue(grid.Dpi <= requested, context);
                    bool fitted = GridPixels(bounds, requested) <= limit;
                    Assert.AreEqual(fitted ? 0 : 1, rig.Sink.Count, context);
                    if (fitted)
                    {
                        Assert.AreEqual(requested, grid.Dpi, context);
                    }
                    else
                    {
                        Assert.IsTrue(grid.Dpi < requested, context);
                        Assert.AreEqual("PS0510", rig.Sink.Diagnostics.Single().Code.Value, context);
                    }
                }
            }
        }
    }

    [TestMethod]
    public void UsedResolution_IsTheOneThatThePlannerChooses()
    {
        var bounds = new RectangleF(5.5f, 7.25f, 1800f, 1300f);
        using var rig = new Rig();

        IslandGrid grid = IslandResolutionPolicy.Resolve(bounds, 300f, 4_000_000, rig.Budget);

        // The planner of spec 03 section 5.1 sizes an island with IslandResolution; the renderer must agree with it.
        var planned = IslandResolution.Choose(bounds, 300f, 4_000_000);
        Assert.AreEqual(planned.Dpi, grid.Dpi);
        Assert.AreEqual(planned.PixelSize, new Size2I(grid.Width, grid.Height));
    }

    [TestMethod]
    public void IslandThatThePlannerAlreadyLowered_IsNotReducedAgainOrReported()
    {
        var bounds = new RectangleF(5.5f, 7.25f, 1800f, 1300f);
        var planned = IslandResolution.Choose(bounds, 300f, 4_000_000);
        Assert.IsTrue(planned.IsReduced);
        using var rig = new Rig();

        IslandGrid grid = IslandResolutionPolicy.Resolve(bounds, planned.Dpi, 4_000_000, rig.Budget);

        Assert.AreEqual(planned.Dpi, grid.Dpi);
        Assert.AreEqual(0, rig.Sink.Count);
    }

    [TestMethod]
    public void IslandThatThePlannerLoweredFurtherByTheRenderer_ReportsOnlyTheRendererReduction()
    {
        var bounds = new RectangleF(0f, 0f, 1800f, 1300f);
        var planned = IslandResolution.Choose(bounds, 300f, 4_000_000);
        using var rig = new Rig();

        // A tighter limit in the renderer than in the planner lowers the planned resolution again.
        IslandGrid grid = IslandResolutionPolicy.Resolve(bounds, planned.Dpi, 1_000_000, rig.Budget);

        Assert.IsTrue(grid.Dpi < planned.Dpi);
        Diagnostic diagnostic = rig.Sink.Diagnostics.Single();
        Assert.AreEqual("PS0510", diagnostic.Code.Value);
        Assert.AreEqual(planned.Dpi, ParseFloat(Argument(diagnostic, "requestedDpi")));
    }

    [TestMethod]
    public void LimitBelowSixteenPixels_RefusesAnIslandThatDoesNotFit()
    {
        using var rig = new Rig();

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => IslandResolutionPolicy.Resolve(new RectangleF(0f, 0f, 100f, 100f), 72f, 15, rig.Budget));

        Assert.AreEqual("MaxRasterIslandPixels", exception.LimitId.Name);
        Assert.AreEqual("PS0511", rig.Sink.Diagnostics.Single().Code.Value);
    }

    [TestMethod]
    public void EmptyOrNonFiniteBounds_Throw()
    {
        using var rig = new Rig();

        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => IslandResolutionPolicy.Resolve(new RectangleF(0f, 0f, 0f, 10f), 72f, ServerLimit, rig.Budget));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => IslandResolutionPolicy.Resolve(new RectangleF(0f, 0f, float.NaN, 10f), 72f, ServerLimit, rig.Budget));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => IslandResolutionPolicy.Resolve(new RectangleF(0f, 0f, 10f, 10f), 0f, ServerLimit, rig.Budget));
    }

    // ------------------------------------------------------------------ the renderer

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

    private static DisplayList BlueLayerPage()
    {
        var builder = new DisplayListBuilder(new SizeF(100f, 80f));
        builder.PushLayer(new LayerParams(1f, isolated: true, bounds: new RectangleF(30, 20, 40, 30)));
        builder.FillPath(builder.AddPath(Rectangle(30, 20, 70, 50)), builder.AddPaint(new SolidPaint(new ColorF(0f, 0f, 1f, 1f))));
        builder.PopLayer();
        return builder.Build();
    }

    private static (int First, int Count) LayerRange(DisplayList page)
    {
        return (0, page.CommandCount);
    }

    private static byte[] Pixel(RasterIsland island, int x, int y)
    {
        return island.Image.Pixels.Slice((y * island.Image.Stride) + (4 * x), 4).ToArray();
    }

    [TestMethod]
    public void RenderedIslandAboveTheLimit_UsesTheReducedResolutionAndItsPlacement()
    {
        DisplayList page = BlueLayerPage();
        (int first, int count) = LayerRange(page);
        var bounds = new RectangleF(20, 10, 60, 50);
        using var sink = new Rig();
        RasterBackendOptions options = new()
        {
            Budget = sink.Budget,
            Limits = RasterLimits.Default with { MaxRasterIslandPixels = 10_000 },
        };
        var backend = new ManagedRasterBackend(options);

        // 250 x 209 pixels at 300 dpi: far above 10,000.
        Assert.IsTrue(GridPixels(bounds, 300.0) > 10_000);
        using RasterIsland island = ((IRasterIslandRenderer)backend).Render(IslandRequest.ForCommandRange(page, first, count, bounds, 300f), CancellationToken.None);

        Assert.IsTrue(island.Dpi < 300f);
        Assert.IsTrue(island.Dpi > 85f, $"The used resolution {island.Dpi} is lower than necessary.");
        Assert.IsTrue(island.PixelSize.PixelCount <= 10_000);

        // The placement is that of the grid at the used resolution: its edges are whole pixels of it, and it holds the bounds.
        double scale = island.Dpi / 72.0;
        Assert.AreEqual(Math.Round(island.Placement.Width * scale), island.PixelSize.Width, 1e-3);
        Assert.AreEqual(Math.Round(island.Placement.Height * scale), island.PixelSize.Height, 1e-3);
        Assert.IsTrue(island.Placement.Left <= bounds.Left && island.Placement.Top <= bounds.Top);
        Assert.IsTrue(island.Placement.Right >= bounds.Right - 1e-3f && island.Placement.Bottom >= bounds.Bottom - 1e-3f);
        Assert.AreEqual(IslandGrid.Snap(bounds, island.Dpi).Placement, island.Placement);

        Diagnostic diagnostic = sink.Sink.Diagnostics.Single();
        Assert.AreEqual("PS0510", diagnostic.Code.Value);
        Assert.AreEqual("300", Argument(diagnostic, "requestedDpi"));
        Assert.AreEqual(island.Dpi, ParseFloat(Argument(diagnostic, "dpi")));

        // The layer (page 30..70 by 20..50) is blue where the island has it, and the island is transparent elsewhere.
        int left = (int)Math.Round(island.Placement.Left * scale);
        int top = (int)Math.Round(island.Placement.Top * scale);
        int insideX = (int)Math.Floor(50.0 * scale) - left;
        int insideY = (int)Math.Floor(35.0 * scale) - top;
        int outsideX = (int)Math.Floor(25.0 * scale) - left;
        int outsideY = (int)Math.Floor(15.0 * scale) - top;
        CollectionAssert.AreEqual(new byte[] { 0, 0, 255, 255 }, Pixel(island, insideX, insideY));
        CollectionAssert.AreEqual(new byte[] { 0, 0, 0, 0 }, Pixel(island, outsideX, outsideY));
    }

    [TestMethod]
    public void RenderedIslandThatFits_KeepsTheRequestedResolutionAndReportsNothing()
    {
        DisplayList page = BlueLayerPage();
        (int first, int count) = LayerRange(page);
        using var sink = new Rig();
        var backend = new ManagedRasterBackend(new RasterBackendOptions { Budget = sink.Budget });

        using RasterIsland island = ((IRasterIslandRenderer)backend).Render(IslandRequest.ForCommandRange(page, first, count, new RectangleF(20, 10, 60, 50), 150f), CancellationToken.None);

        Assert.AreEqual(150f, island.Dpi);
        Assert.AreEqual(new Size2I(126, 105), island.PixelSize);
        Assert.AreEqual(0, sink.Sink.Count);
    }
}
