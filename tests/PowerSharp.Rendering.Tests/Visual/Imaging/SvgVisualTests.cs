// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using System.Text.Json;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Svg;
using PowerSharp.Rendering.Raster;
using PowerSharp.Testing;
using PowerSharp.Testing.Imaging;
using PowerSharp.Tests.Diagnostics;

namespace PowerSharp.Rendering.Tests.Visual.Imaging;

/// <summary>
/// The SVG files of <c>tests/fixtures/imaging/svg</c>, one subject of the static part of SVG 1.1 in each, and icons, against the pictures that a browser draws of them at
/// twice their size (T14.26.03, TR-IMG-012). <c>render.py</c> beside them makes the pictures. With <c>POWERSHARP_VISUAL_OUT</c> set to a folder the test writes its own there.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Visual)]
[Requirement("TR-IMG-012")]
public sealed class SvgVisualTests
{
    private const double LeastSsim = 0.98;

    private static readonly string[] s_folders = ["static", "icons"];

    private static readonly JsonSerializerOptions s_json = new(JsonSerializerDefaults.Web);

    private static readonly Lazy<Manifest> s_manifest = new(static () => JsonSerializer.Deserialize<Manifest>(File.ReadAllBytes(PathOf("manifest.json")), s_json)!);

    public static IEnumerable<object[]> Files => s_manifest.Value.Files.Select(static file => new object[] { file.Path });

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DynamicData(nameof(Files))]
    public void AFile_LooksAsInABrowser(string path)
    {
        FileEntry file = s_manifest.Value.Files.Single(entry => entry.Path == path);
        byte[] data = File.ReadAllBytes(PathOf(file.Path));
        Assert.AreEqual(file.Sha256, Convert.ToHexStringLower(SHA256.HashData(data)), "The file changed after its picture was made; run render.py.");
        RgbaImage expected = ExpectedPictures.Decode(File.ReadAllBytes(PathOf(file.Reference)));

        VectorImage picture = SvgDocument.Load(data, new SvgLoadOptions()).Interpret(new SvgInterpretOptions());
        using RasterImage raster = new ManagedRasterBackend().Rasterize(picture.Content, new PixelSize(expected.Width, expected.Height), CancellationToken.None);
        RgbaImage actual = Copy(raster);

        if (Environment.GetEnvironmentVariable("POWERSHARP_VISUAL_OUT") is { Length: > 0 } folder)
        {
            _ = Directory.CreateDirectory(folder);
            File.WriteAllBytes(Path.Combine(folder, Path.GetFileName(file.Reference)), ExpectedPictures.Encode(actual.Over(255)));
        }

        // Over white and over black, so that a wrong alpha shows as well.
        double white = Ssim.Compute(expected, actual);
        double black = Ssim.Compute(expected, actual, 0);
        TestContext.WriteLine(FormattableString.Invariant($"{path}: SSIM {white:F4} over white, {black:F4} over black"));
        double least = Math.Min(white, black);
        if (file.Open is not null)
        {
            Assert.IsLessThan(LeastSsim, least, $"{path} looks right now: take its reason out of render.py and the manifest.");
            Assert.Inconclusive($"{path}: {file.Open}");
        }

        Assert.IsGreaterThanOrEqualTo(LeastSsim, least, path);
    }

    [TestMethod]
    public void TheCorpus_ListsEveryFile()
    {
        string root = PathOf(string.Empty);
        string[] found = [.. s_folders.SelectMany(folder => Directory.EnumerateFiles(Path.Combine(root, folder), "*.svg").Select(path => $"{folder}/{Path.GetFileName(path)}"))];

        CollectionAssert.AreEquivalent(found, s_manifest.Value.Files.Select(static file => file.Path).ToArray());
        Assert.IsGreaterThanOrEqualTo(38, found.Length);
    }

    private static RgbaImage Copy(RasterImage source)
    {
        // Straight alpha, whatever the backend gives.
        using RasterImage? converted = source.PixelFormat == PixelFormat.Rgba32 ? null : PowerSharp.Imaging.Processing.PixelConverter.Convert(source, PixelFormat.Rgba32);
        return ManagedRasterVisualRenderer.Copy(converted ?? source);
    }

    private static string PathOf(string name)
    {
        return RepositoryFiles.Path("tests/fixtures/imaging/svg/" + name);
    }

    private sealed record Manifest(FileEntry[] Files);

    private sealed record FileEntry(string Path, string Sha256, string Reference, string? Open = null);
}
