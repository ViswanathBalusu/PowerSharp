// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using PowerSharp.Graphics.Testing;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Backends;
using PowerSharp.Testing;
using PowerSharp.Testing.Imaging;

namespace PowerSharp.Rendering.Tests.Raster.Conformance;

/// <summary>
/// Every conformance scene of S03.12 renders to its golden picture byte for byte, at every resolution of the manifest (T25.13.02, TR-RAS-009, RR-RAS-014). A render that differs leaves
/// three pictures with the results of the test: the render, the golden and the pixels that differ. The goldens come from <c>tools/RegenerateRasterGoldens</c>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-RAS-009")]
[Requirement("RR-RAS-014")]
public sealed class ConformanceSceneTests
{
    private const string Regenerate = "dotnet run tools/RegenerateRasterGoldens/RegenerateRasterGoldens.cs";

    /// <summary>Gets or sets the context.</summary>
    public TestContext TestContext { get; set; } = null!;

    /// <summary>Gets each scene of the manifest at each of its resolutions.</summary>
    public static IEnumerable<object[]> Scenes => ConformanceScenes.All.SelectMany(static info => info.Dpis.Select(dpi => new object[] { info.Name, dpi }));

    private string ResultsFolder => Path.Combine(TestContext.TestRunResultsDirectory ?? Path.GetTempPath(), "conformance-scenes");

    [TestMethod]
    [DynamicData(nameof(Scenes))]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    public void Scene_RendersExactlyToItsGolden(string name, int dpi)
    {
        string? failure = Check(name, dpi, Path.Combine(ConformanceScenes.SceneDirectory, "golden"), ResultsFolder, out IReadOnlyList<string> files);

        foreach (string file in files)
        {
            TestContext.AddResultFile(file);
        }

        Assert.IsNull(failure, failure);
    }

    [TestMethod]
    public void PerturbedGolden_FailsWithThreePictures()
    {
        const int Dpi = 72;
        ConformanceSceneInfo info = ConformanceScenes.All[0];
        using var temp = new TestTempDirectory();
        string golden = Path.Combine(temp.Path, "golden");
        _ = Directory.CreateDirectory(Path.Combine(golden, "72"));
        RgbaImage image = TestPng.Read(File.ReadAllBytes(Path.Combine(ConformanceScenes.SceneDirectory, "golden", "72", info.Name + ".png")));
        // One channel of two pixels: by 3 and by 40.
        int first = ((2 * image.Width) + 5) * 4;
        int second = first + (image.Width * 4) + 1;
        image.Pixels[first] = (byte)(image.Pixels[first] >= 128 ? image.Pixels[first] - 3 : image.Pixels[first] + 3);
        image.Pixels[second] = (byte)(image.Pixels[second] >= 128 ? image.Pixels[second] - 40 : image.Pixels[second] + 40);
        File.WriteAllBytes(Path.Combine(golden, "72", info.Name + ".png"), TestPng.Write(image));

        string? failure = Check(info.Name, Dpi, golden, Path.Combine(temp.Path, "results"), out IReadOnlyList<string> files);

        Assert.IsNotNull(failure);
        StringAssert.Contains(failure, $"2 of {image.Width * image.Height} pixels differ, by at most 40 in a channel, first at (5, 2)");
        CollectionAssert.AreEqual(
            new[] { info.Name + "-72-actual.png", info.Name + "-72-expected.png", info.Name + "-72-difference.png" }, files.Select(static file => Path.GetFileName(file)).ToArray());
        CollectionAssert.AreEqual(image.Pixels, TestPng.Read(File.ReadAllBytes(files[1])).Pixels, "The expected picture is the golden.");
        RgbaImage difference = TestPng.Read(File.ReadAllBytes(files[2]));
        List<(int X, int Y)> highlighted = [];
        for (int y = 0; y < difference.Height; y++)
        {
            for (int x = 0; x < difference.Width; x++)
            {
                if (difference[x, y] == (255, 0, 80, 255))
                {
                    highlighted.Add((x, y));
                }
            }
        }

        CollectionAssert.AreEqual(new[] { (5, 2), (5, 3) }, highlighted);
    }

    [TestMethod]
    public void GoldenOfAnotherSize_Fails()
    {
        ConformanceSceneInfo info = ConformanceScenes.All[0];
        using var temp = new TestTempDirectory();
        _ = Directory.CreateDirectory(Path.Combine(temp.Path, "72"));
        File.WriteAllBytes(Path.Combine(temp.Path, "72", info.Name + ".png"), TestPng.Write(new RgbaImage(3, 2)));

        string? failure = Check(info.Name, 72, temp.Path, Path.Combine(temp.Path, "results"), out IReadOnlyList<string> files);

        Assert.IsNotNull(failure);
        StringAssert.Contains(failure, "the golden has 3 x 2 pixels");
        Assert.HasCount(2, files);
    }

    [TestMethod]
    public void SceneWithoutGolden_FailsAndNamesTheCommand()
    {
        ConformanceSceneInfo info = ConformanceScenes.All[0];
        using var temp = new TestTempDirectory();

        string? failure = Check(info.Name, 72, temp.Path, Path.Combine(temp.Path, "results"), out IReadOnlyList<string> files);

        Assert.AreEqual($"{info.Name} at 72 dpi has no golden picture. Make it with: {Regenerate}", failure);
        Assert.IsEmpty(files);
    }

    // Renders a scene as the tool that makes the goldens does, and compares the surface with the decoded golden.
    private static string? Check(string name, int dpi, string golden, string results, out IReadOnlyList<string> files)
    {
        files = [];
        string label = string.Create(CultureInfo.InvariantCulture, $"{name} at {dpi} dpi");
        string path = Path.Combine(golden, dpi.ToString(CultureInfo.InvariantCulture), name + ".png");
        if (!File.Exists(path))
        {
            return label + " has no golden picture. Make it with: " + Regenerate;
        }

        ConformanceScene scene = ConformanceScenes.Load(name);
        using var blobs = new BlobStore();
        foreach (ReadOnlyMemory<byte> asset in scene.Assets.Values)
        {
            _ = blobs.Add(asset.Span);
        }

        var images = new RequiredImages(new ImageMaterializer(new ImageMaterializerOptions { Blobs = blobs, Rasterizer = new ManagedRasterBackend(), PlaceholderForUndecodable = false }));
        var raster = new RasterOptions
        {
            Dpi = dpi,
            Background = RasterBackground.Page,
            PixelFormat = RasterPixelFormat.Rgba32,
            Format = RasterFormat.Png,
            BackendOptions = new RasterBackendOptions { ImageMaterializer = images },
        };
        using RasterParityResult result = RasterParityRenderer.RenderBoth(scene.List, new RasterParityOptions { Raster = raster }, null);
        images.ThrowIfAnyFailed(label);

        // With the background of the page every pixel is opaque, so the premultiplied surface has the bytes of the picture.
        using var expected = RasterImage.Decode(File.ReadAllBytes(path));
        var diff = ImageDiff.Compare(expected, result.ManagedSurface);
        if (diff.IsEqual)
        {
            return null;
        }

        files = diff.Write(results, string.Create(CultureInfo.InvariantCulture, $"{name}-{dpi}"));
        return $"{label}: {diff}. See {string.Join(", ", files)}. When a reviewed change of the rules explains it: {Regenerate}";
    }
}
