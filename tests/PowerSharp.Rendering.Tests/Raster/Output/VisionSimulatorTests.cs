// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Processing;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Output.PostProcessing;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Raster.Output;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-304")]
public sealed class VisionSimulatorTests
{
    private static readonly byte[] s_pixels = [255, 0, 0, 255, 0, 255, 0, 255, 0, 0, 255, 255, 128, 0, 0, 128, 0, 0, 0, 0];

    private static byte[] Apply(VisionSimulation simulation, params byte[] pixels)
    {
        var surface = ArraySurface.Of(pixels.Length / 4, pixels);
        VisionSimulator.Apply(surface, simulation, CancellationToken.None);
        return surface.Bytes;
    }

    [TestMethod]
    [DataRow(VisionSimulation.None)]
    [DataRow(VisionSimulation.PowerPointGrayscale)]
    public void SceneKinds_LeaveThePixels(VisionSimulation simulation)
    {
        CollectionAssert.AreEqual(s_pixels, Apply(simulation, s_pixels));
    }

    [TestMethod]
    public void Luminance_IsTheBt709LumaOfTheEncodedValues()
    {
        // (54 x 255 + 128) >> 8 = 54, (183 x 255 + 128) >> 8 = 182, (19 x 255 + 128) >> 8 = 19; 54 at alpha 128 is 27.
        CollectionAssert.AreEqual(
            new byte[] { 54, 54, 54, 255, 182, 182, 182, 255, 19, 19, 19, 255, 27, 27, 27, 128, 0, 0, 0, 0 },
            Apply(VisionSimulation.Luminance, s_pixels));
    }

    [TestMethod]
    [DataRow(VisionSimulation.Protanopia, ColorVisionKind.Protanopia)]
    [DataRow(VisionSimulation.Deuteranopia, ColorVisionKind.Deuteranopia)]
    [DataRow(VisionSimulation.Tritanopia, ColorVisionKind.Tritanopia)]
    [DataRow(VisionSimulation.Achromatopsia, ColorVisionKind.Achromatopsia)]
    public void Deficiencies_UseTheirKernel_AndKeepAlpha(VisionSimulation simulation, ColorVisionKind kind)
    {
        Rgba32 expected = ColorVisionSimulator.SimulateColor(new Rgba32(200, 60, 20, 255), kind);
        byte[] result = Apply(simulation, 200, 60, 20, 255, 0, 0, 0, 0, 100, 0, 0, 100);
        CollectionAssert.AreEqual(new[] { expected.R, expected.G, expected.B, (byte)255, (byte)0, (byte)0, (byte)0, (byte)0 }, result[..8]);
        Assert.AreEqual(100, result[11]);
    }

    [TestMethod]
    public void TheSimulation_RunsBeforeTheGrayConversion()
    {
        var engine = new FakeEngine(static surface => new byte[] { 255, 0, 0, 255 }.CopyTo(surface.GetRow(0)));
        var options = new RasterOptions { Width = 1, PixelFormat = RasterPixelFormat.Gray8, Simulation = VisionSimulation.Luminance };
        using RenderedImage image = RasterPipeline.Render(OutputPages.Page(10, 10, null), options, engine, RasterBackendOptions.Default, 0, CancellationToken.None);

        // The luma 54 stays 54; without the simulation the grey of red is 77.
        Assert.AreEqual(54, image.Pixels.GetRowSpan(0)[0]);
    }

    [TestMethod]
    public void OnlyPowerPointGrayscale_NeedsAnotherScene()
    {
        foreach (VisionSimulation simulation in Enum.GetValues<VisionSimulation>())
        {
            Assert.AreEqual(simulation == VisionSimulation.PowerPointGrayscale, RasterSimulation.RequiresGrayscaleScene(new RasterOptions { Simulation = simulation }), simulation.ToString());
        }
    }
}
