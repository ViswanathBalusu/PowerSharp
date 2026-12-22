// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.Formatting;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Debug;
using PowerSharp.Graphics.Paints;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Backends;
using PowerSharp.Rendering.Tests.Raster.Output;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Scene.ColorModes;

/// <summary>What the options of images change on the page (T24.13.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ConversionPassThroughTests
{
    /// <summary>Only the grayscale of PowerPoint draws another page; the other simulations change the image.</summary>
    [TestMethod]
    [Requirement("FR-SCN-347")]
    [DataRow(VisionSimulation.None, false)]
    [DataRow(VisionSimulation.Protanopia, false)]
    [DataRow(VisionSimulation.Luminance, false)]
    [DataRow(VisionSimulation.PowerPointGrayscale, true)]
    public void ASimulation_GetsItsPage(VisionSimulation simulation, bool isGray)
    {
        (DisplayList page, _) = Render(new RasterOptions { Simulation = simulation });

        Command fill = page.Commands.ToArray().Single(static command => command.Opcode == Opcode.FillPath);
        var paint = (SolidPaint)page.Resources[fill.AsFillPath().Paint];
        Assert.AreEqual(isGray, paint.Color.R == paint.Color.B);
    }

    [TestMethod]
    [Requirement("FR-SCN-346")]
    public void TheConversion_ReachesTheImageAndNotThePage()
    {
        string? expected = null;
        foreach (BlackWhiteConversion conversion in Enum.GetValues<BlackWhiteConversion>())
        {
            (DisplayList page, RenderedImage image) = Render(new RasterOptions { PixelFormat = RasterPixelFormat.Indexed1, BlackWhite = conversion });
            using (image)
            {
                string text = DisplayListTextWriter.ToText(page);
                Assert.AreEqual(expected ??= text, text);
                if (conversion != BlackWhiteConversion.Auto)
                {
                    Assert.AreEqual(conversion, image.BlackWhite);
                }
            }
        }
    }

    private static (DisplayList Page, RenderedImage Image) Render(RasterOptions options)
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        TestSceneEnvironment.AddBox(scene.Presentation.Slides[0].Shapes.Shapes, "box").Format.Fill = Fill.Solid(ColorSpec.FromSrgb(0x33, 0x66, 0xCC));
        var backend = new RecordingBackend();
        RenderedImage image = scene.Presentation.Slides[0].RenderToImage(options with
        {
            Backend = RasterBackendKind.Native,
            BackendOptions = new RasterBackendOptions { Backends = RasterBackendRegistry.ManagedOnly.WithNative(backend) },
        });
        return (backend.Pages.Single(), image);
    }

    /// <summary>Keeps the pages that it is asked to draw.</summary>
    private sealed class RecordingBackend : IRasterBackendFactory, IRasterEngine
    {
        private readonly FakeEngine _engine = new();

        internal List<DisplayList> Pages { get; } = [];

        public RasterBackendKind Kind => RasterBackendKind.Native;

        public bool IsAvailable => true;

        public bool IsEnabledForCurrentPlatform => true;

        public string? UnavailableReason => null;

        public IRasterEngine CreateEngine(RasterBackendOptions options)
        {
            return this;
        }

        public IRasterSurface RentSurface(int width, int height, ResourceBudget budget)
        {
            return _engine.RentSurface(width, height, budget);
        }

        public void Draw(DisplayList page, IRasterSurface target, RasterDrawParameters parameters, CancellationToken ct)
        {
            Pages.Add(page);
        }

        public RasterIsland Render(IslandRequest request, CancellationToken ct)
        {
            return _engine.Render(request, ct);
        }

        public void Dispose()
        {
        }
    }
}
