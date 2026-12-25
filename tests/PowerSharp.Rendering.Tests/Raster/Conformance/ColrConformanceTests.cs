// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using PowerSharp.Graphics.Testing;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Backends;
using PowerSharp.Testing;
using PowerSharp.Testing.Imaging;

namespace PowerSharp.Rendering.Tests.Raster.Conformance;

/// <summary>
/// The scenes of sweep gradients and composite operators (T25.21.04, TR-DLS-008, RR-DLS-003): each gives its golden picture byte for byte, and, within one 8-bit step, the
/// colors of the reference evaluator of S03.14 (sweep gradients) or of its reference compositor over the fills as they are drawn (operators).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-DLS-008")]
[Requirement("RR-DLS-003")]
public sealed class ColrConformanceTests
{
    public static IEnumerable<object[]> Scenes =>
        from info in ConformanceScenes.All
        where info.Name.StartsWith("paint-sweep-", StringComparison.Ordinal) || info.Name.StartsWith("composite-operator-", StringComparison.Ordinal)
        from dpi in info.Dpis
        select new object[] { info.Name, dpi };

    [TestMethod]
    public void Scenes_AreThoseOfThreeResolutions()
    {
        // Six of sweep gradients and one for each of the 13 operators.
        Assert.HasCount((6 + 13) * 3, Scenes);
    }

    [TestMethod]
    [DynamicData(nameof(Scenes))]
    public void Scene_GivesItsGoldenPicture(string name, int dpi)
    {
        ConformanceScene scene = ConformanceScenes.Load(name);
        var raster = new RasterOptions { Dpi = dpi, Background = RasterBackground.Page, PixelFormat = RasterPixelFormat.Rgba32, Format = RasterFormat.Png };
        using RasterParityResult result = RasterParityRenderer.RenderBoth(scene.List, new RasterParityOptions { Raster = raster }, null);
        string golden = Path.Combine(ConformanceScenes.SceneDirectory, "golden");
        using var hashes = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(golden, "hashes.json")));

        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        for (int y = 0; y < result.ManagedSurface.Height; y++)
        {
            sha.AppendData(result.ManagedSurface.GetRowSpan(y));
        }

        Assert.AreEqual(hashes.RootElement.GetProperty("surfaces").GetProperty($"{dpi}/{name}").GetString(), Convert.ToHexStringLower(sha.GetHashAndReset()), "The surface.");
        byte[] expected = File.ReadAllBytes(Path.Combine(golden, $"{dpi}", $"{name}.png"));
        Assert.IsTrue(result.Managed.Encode(RasterFormat.Png).Span.SequenceEqual(expected), "The picture.");
    }

    [TestMethod]
    [DynamicData(nameof(Scenes))]
    public void Scene_IsWithinOneStepOfTheReference(string name, int dpi)
    {
        ConformanceScene scene = ConformanceScenes.Load(name);
        var reference = new SceneReference(scene.List, dpi, hasDrawnFills: name.StartsWith("composite-operator-", StringComparison.Ordinal));
        RgbaImage image = SceneReference.Render(scene.List, dpi, null);
        int compared = 0;
        (int Difference, int X, int Y) worst = default;
        for (int y = 0; y < image.Height; y++)
        {
            for (int x = 0; x < image.Width; x++)
            {
                if (reference.Difference(image, x, y) is { } difference)
                {
                    compared++;
                    worst = difference > worst.Difference ? (difference, x, y) : worst;
                }
            }
        }

        Assert.IsLessThanOrEqualTo(1, worst.Difference, $"at {worst.X}, {worst.Y}");
        Assert.IsGreaterThan(image.Width * image.Height * 9 / 10, compared, "Most pixels are compared.");
    }
}
