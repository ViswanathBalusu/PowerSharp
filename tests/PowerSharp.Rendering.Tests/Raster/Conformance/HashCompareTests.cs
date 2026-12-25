// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using PowerSharp.Graphics.Testing;
using PowerSharp.Rendering.Raster;
using PowerSharp.Testing;
using PowerSharp.Tests.Diagnostics;
using PowerSharp.Tools.RasterHashCompare;

namespace PowerSharp.Rendering.Tests.Raster.Conformance;

/// <summary>
/// The comparison of the surfaces between the Tier 1 platforms (T25.13.04, TR-RAS-015, RR-RAS-012): when <c>POWERSHARP_RASTER_HASHES</c> names a file, the hashes of all scenes and of the typical
/// slide go to it, and the job <c>determinism</c> of <c>ci.yml</c> compares the files of the platforms with <c>tools/RasterHashCompare</c>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Determinism)]
[Requirement("TR-RAS-015")]
[Requirement("RR-RAS-012")]
public sealed class HashCompareTests
{
    private const string FileVariable = "POWERSHARP_RASTER_HASHES";

    private static readonly string[] s_rids = ["win-x64", "linux-x64", "linux-arm64", "osx-arm64"];

    // The fixture of linux-arm64 has another hash of one surface.
    [TestMethod]
    public void OneDifferentSurface_IsNamedWithItsSceneResolutionAndRids()
    {
        List<string> failures = SurfaceHashes.CompareFolder(RepositoryFiles.Path("tests/fixtures/raster/hash-compare"), s_rids);

        string failure = Assert.ContainsSingle(failures);
        Assert.StartsWith("effects-blur at 96 dpi: linux-arm64 ", failure);
        Assert.Contains("; linux-x64, osx-arm64, win-x64 ", failure);
    }

    [TestMethod]
    public void MissingFile_MissingSurfaceAndForeignFile_Fail()
    {
        using var folder = new TestTempDirectory();
        SurfaceHashes.Write(Path.Combine(folder.Path, "win-x64.json"), [new("72/a", "1"), new("300/b", "2")]);
        SurfaceHashes.Write(Path.Combine(folder.Path, "linux-x64.json"), [new("72/a", "1")]);
        SurfaceHashes.Write(Path.Combine(folder.Path, "linux-arm64.json"), []);
        File.WriteAllText(Path.Combine(folder.Path, "osx-arm64.json"), "{ \"surfaces\": {} }");

        string[] expected =
        [
            "osx-arm64: the file is not one of powersharp-raster-hashes version 1",
            "osx-arm64: there are no hashes",
            "linux-arm64: the file has no surface",
            "b at 300 dpi: no hash of linux-arm64, linux-x64",
            "a at 72 dpi: no hash of linux-arm64",
        ];
        CollectionAssert.AreEqual(expected, SurfaceHashes.CompareFolder(folder.Path, s_rids));
    }

    [TestMethod]
    public void SameSurfaces_Pass()
    {
        using var folder = new TestTempDirectory();
        foreach (string rid in s_rids)
        {
            string leg = Directory.CreateDirectory(Path.Combine(folder.Path, "raster-hashes-" + rid)).FullName;
            Write(Path.Combine(leg, rid + ".json"), [(ConformanceScenes.All[0].Name, 72), (SceneRenders.TypicalSlide, 72)]);
        }

        Assert.IsEmpty(SurfaceHashes.CompareFolder(folder.Path, s_rids));
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void Hashes_OfAllSurfaces_AreWrittenWhenAsked()
    {
        if (Environment.GetEnvironmentVariable(FileVariable) is not { Length: > 0 } file)
        {
            return;
        }

        Write(
            file,
            [
                .. ConformanceScenes.All.SelectMany(static scene => scene.Dpis.Select(dpi => (scene.Name, dpi))),
                .. ConformanceScenes.Dpis.Select(static dpi => (SceneRenders.TypicalSlide, dpi)),
            ]);
    }

    // What the backend draws with the kernels that it chooses for the processor.
    private static void Write(string file, IEnumerable<(string Name, int Dpi)> pages)
    {
        var hashes = new ConcurrentDictionary<string, string>(StringComparer.Ordinal);
        _ = Parallel.ForEach(pages, new ParallelOptions { MaxDegreeOfParallelism = 4 }, page =>
        {
            using var scenes = new SceneRenders([page.Name]);
            using RenderedImage image = scenes.Draw(scenes.CreateBackend(), page.Name, page.Dpi);
            hashes[string.Create(CultureInfo.InvariantCulture, $"{page.Dpi}/{page.Name}")] = SceneRenders.Hash(image);
        });
        SurfaceHashes.Write(file, hashes);
    }
}
