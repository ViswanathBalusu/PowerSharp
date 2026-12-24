// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Schema;
using PowerSharp.AgentInterface;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Processing;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Contracts;
using PowerSharp.Rendering.Tests.Agent.Vision;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Rendering.Vision;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Raster.Contracts;

/// <summary>Images for vision models as other eyes and printers show them (T25.18.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-402")]
[Requirement("FR-RAS-304")]
public sealed class VisionSimulationTests
{
    private static TestSceneEnvironment NewScene(out AutoShape red)
    {
        var scene = new TestSceneEnvironment(slides: 1);
        red = VisionScene.AddBox(scene.Presentation.Slides[0], "red", 100, 100, 300, 200, 200, 60, 20);
        _ = VisionScene.AddBox(scene.Presentation.Slides[0], "green", 500, 100, 300, 200, 40, 160, 70);
        return scene;
    }

    private static void AssertSimulated(VisionImage plain, VisionImage simulated)
    {
        using RasterImage before = VisionScene.Decode(plain);
        using RasterImage after = VisionScene.Decode(simulated);
        Assert.AreEqual((before.Width, before.Height), (after.Width, after.Height));
        for (int y = 0; y < before.Height; y += 7)
        {
            for (int x = 0; x < before.Width; x += 7)
            {
                (byte r, byte g, byte b) = VisionScene.Pixel(before, x, y);
                Rgba32 expected = ColorVisionSimulator.SimulateColor(new Rgba32(r, g, b, 255), ColorVisionKind.Deuteranopia);
                Assert.AreEqual((expected.R, expected.G, expected.B), VisionScene.Pixel(after, x, y), $"({x}, {y})");
            }
        }
    }

    [TestMethod]
    public void ADeficiency_IsTheKernelOverThePlainImage()
    {
        using TestSceneEnvironment scene = NewScene(out AutoShape red);
        var options = new VisionRenderOptions { Simulation = VisionSimulation.Deuteranopia };

        AssertSimulated(scene.Render(), scene.Render(options));

        var crop = ElementRef.Of(red);
        AssertSimulated(scene.Render(new VisionRenderOptions { Crop = crop }), scene.Render(options with { Crop = crop }));
    }

    [TestMethod]
    public void PowerPointGrayscale_IsASceneInGrays()
    {
        using TestSceneEnvironment scene = NewScene(out _);

        VisionImage simulated = scene.Render(new VisionRenderOptions { Simulation = VisionSimulation.PowerPointGrayscale });
        VisionImage gray = scene.Render(new VisionRenderOptions { Render = new RenderOptions { ColorMode = OutputColorMode.Grayscale } });

        CollectionAssert.AreEqual(gray.Data.ToArray(), simulated.Data.ToArray());
        using RasterImage pixels = VisionScene.Decode(simulated);
        (byte r, byte g, byte b) = VisionScene.Pixel(pixels, 300, 300);
        Assert.AreEqual((r, r), (g, b));
        CollectionAssert.AreNotEqual(scene.Render().Data.ToArray(), simulated.Data.ToArray());
    }

    [TestMethod]
    public void WithoutASimulation_NothingChanges()
    {
        using TestSceneEnvironment scene = NewScene(out _);

        CollectionAssert.AreEqual(scene.Render().Data.ToArray(), scene.Render(new VisionRenderOptions { Simulation = VisionSimulation.None }).Data.ToArray());
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => scene.Render(new VisionRenderOptions { Simulation = (VisionSimulation)99 }));
    }

    [TestMethod]
    [DataRow(VisionSimulation.Luminance)]
    [DataRow(VisionSimulation.PowerPointGrayscale)]
    public void AContactSheet_HasNoColors(VisionSimulation simulation)
    {
        using TestSceneEnvironment scene = NewScene(out _);

        ContactSheet plain = scene.Presentation.RenderContactSheet(new ContactSheetOptions());
        ContactSheet sheet = scene.Presentation.RenderContactSheet(new ContactSheetOptions { Simulation = simulation });

        Assert.IsTrue(HasColor(plain.Image));
        Assert.IsFalse(HasColor(sheet.Image));
    }

    [TestMethod]
    [Requirement("FR-RAS-400")]
    public void TheOptions_HaveAContract()
    {
        var options = new VisionRenderOptions
        {
            MaxLongEdge = 800,
            Format = VisionImageFormat.Jpeg,
            Simulation = VisionSimulation.Tritanopia,
            Marks = true,
            Crop = ElementRef.Parse("slide:256"),
            Render = new RenderOptions { ColorMode = OutputColorMode.BlackAndWhite },
        };

        string json = options.ToJson();
        var read = VisionRenderOptions.FromJson(json);

        Assert.AreEqual("{}", new VisionRenderOptions().ToJson());
        Assert.AreEqual(json, read.ToJson());
        Assert.AreEqual((options.MaxLongEdge, options.Format, options.Simulation, options.Marks, options.Crop), (read.MaxLongEdge, read.Format, read.Simulation, read.Marks, read.Crop));
        Assert.AreEqual(OutputColorMode.BlackAndWhite, read.Render.ColorMode);
        Assert.ThrowsExactly<JsonException>(static () => VisionRenderOptions.FromJson("{\"jpegQuality\":0}"));
        Assert.ThrowsExactly<JsonException>(static () => VisionRenderOptions.FromJson("{\"crop\":\"nowhere\"}"));
    }

    [TestMethod]
    public void TheSchema_ListsTheKinds()
    {
        JsonNode schema = RasterJsonContext.Default.VisionOptionsContract.GetJsonSchemaAsNode();

        string[] listed = [.. schema["properties"]!["simulation"]!["enum"]!.AsArray().Where(static value => value is not null).Select(static value => value!.GetValue<string>())];
        CollectionAssert.AreEquivalent(Enum.GetNames<VisionSimulation>().Select(JsonNamingPolicy.CamelCase.ConvertName).ToArray(), listed);
    }

    private static bool HasColor(VisionImage image)
    {
        using RasterImage pixels = VisionScene.Decode(image);
        for (int y = 0; y < pixels.Height; y++)
        {
            for (int x = 0; x < pixels.Width; x++)
            {
                (byte r, byte g, byte b) = VisionScene.Pixel(pixels, x, y);
                if (r != g || g != b)
                {
                    return true;
                }
            }
        }

        return false;
    }
}
