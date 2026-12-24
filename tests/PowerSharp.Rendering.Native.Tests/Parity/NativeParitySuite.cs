// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Testing;
using PowerSharp.Graphics.Testing.Parity;
using PowerSharp.Rendering.Native.Interop;
using PowerSharp.Rendering.Native.Tests.Fakes;
using PowerSharp.Rendering.Tests.Raster.Parity;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;
using PowerSharp.Testing.Imaging;
using PowerSharp.Testing.Suites;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Rendering.Native.Tests.Parity;

/// <summary>
/// The native core as a backend of the parity harness (T26.13.01, RR-NAT-002, RR-NAT-003, RR-DLS-002, RR-DLS-003): the conformance scenes against the golden images of the managed
/// rasterizer, and every page of the parity corpus against the managed rasterizer. A page that falls back to the managed rasterizer fails.
/// </summary>
/// <remarks>Each test writes a <see cref="ParityReport"/> into a folder of its own below the folder that <c>POWERSHARP_PARITY_OUTPUT</c> names, or into that of the test run.</remarks>
[TestClass]
[TestCategory(TestCategories.Parity)]
[TestCategory(TestCategories.Slow)]
[Requirement("RR-NAT-002")]
[Requirement("RR-NAT-003")]
[Requirement("RR-DLS-002")]
[Requirement("RR-DLS-003")]
public sealed class NativeParitySuite
{
    private const string OutputVariable = "POWERSHARP_PARITY_OUTPUT";

    /// <summary>Gets or sets the test, which links the report.</summary>
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [DataRow(72)]
    [DataRow(96)]
    [DataRow(300)]
    public void Scenes_AgreeWithTheGoldenImages(int dpi)
    {
        INativeRenderApi api = NativeBuild.ApiOrInconclusive();
        var report = ParityReport.ForThisRun();
        List<string> failures = [];
        using JsonDocument goldens = ReadGoldens();
        JsonElement surfaces = goldens.RootElement.GetProperty("surfaces");
        foreach (ConformanceSceneInfo info in ConformanceScenes.All.Where(scene => scene.Dpis.Contains(dpi)))
        {
            ConformanceScene scene = ConformanceScenes.Load(info.Name);
            RgbaImage native = Render(info.Name, scene.List, scene, api, dpi);
            string golden = surfaces.GetProperty(string.Create(CultureInfo.InvariantCulture, $"{dpi}/{info.Name}")).GetString()!;
            if (Convert.ToHexStringLower(SHA256.HashData(native.Pixels)) == golden)
            {
                _ = report.Add("scene:" + info.Name, 0, dpi, native, native);
                continue;
            }

            // Only the picture tells how far it is, and only scenes that are not exact may differ.
            using var managed = new RasterParityBackend("managed", scene);
            ParityEntry entry = report.Add("scene:" + info.Name, 0, dpi, managed.Render(scene.List, dpi), native);
            if (!entry.Passed || info.Tolerance == ConformanceTolerance.IntegerExact)
            {
                failures.Add($"{info.Name}: {entry.Message ?? "not the bytes of the golden image"}, first at {entry.FirstDifference}");
            }
        }

        Finish(report, $"scenes-{dpi}", failures);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [DataRow("feature:charts-default")]
    [DataRow("feature:charts-labels")]
    [DataRow("feature:charts-axes")]
    [DataRow("feature:charts-title-legend")]
    [DataRow("feature:charts-view3d")]
    public void CorpusPages_AgreeWithTheManagedRasterizer(string tag)
    {
        INativeRenderApi api = NativeBuild.ApiOrInconclusive();
        CorpusFile? file = CorpusApi.Query(tag).FirstOrDefault(static file => file.IsCached);
        if (file is null)
        {
            Assert.Inconclusive($"The corpus cache has no file with the tag {tag}; fetch it from the corpus store.");
        }

        var report = ParityReport.ForThisRun();
        List<string> failures = [];
        using var deck = Presentation.Load(file!.ReadAllBytes());
        using var managed = new RasterParityBackend("managed");
        foreach (ParityPage page in ParityCorpus.Pages(RepositoryRoot).Where(page => page.Tag == tag))
        {
            DisplayList list = deck.Slides[page.Slide - 1].BuildDisplayList();
            int dpi = (int)ParityScales.BaseDpi;
            ParityEntry entry = report.Add(tag, page.Slide - 1, dpi, managed.Render(list, dpi), Render($"{tag} {page.Slide}", list, null, api, dpi));
            if (!entry.Passed)
            {
                failures.Add($"{tag} {page.Slide}: {entry.Message}, first at {entry.FirstDifference}");
            }
        }

        Finish(report, tag.Replace(':', '-'), failures);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void Corpus_EveryDeck_IsATest()
    {
        string[] tested = [.. typeof(NativeParitySuite).GetMethod(nameof(CorpusPages_AgreeWithTheManagedRasterizer))!.GetCustomAttributes(typeof(DataRowAttribute), false).Cast<DataRowAttribute>().Select(static row => (string)row.Data[0]!)];

        CollectionAssert.AreEquivalent(ParityCorpus.Pages(RepositoryRoot).Select(static page => page.Tag).Distinct().ToArray(), tested);
    }

    /// <summary>A library built with <c>--features parity-perturb --target-dir target/perturb</c> changes one pixel in a thousand by 3/255, which is just too much.</summary>
    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [DataRow("fill-star-nonzero")]
    [DataRow("paint-solid-alpha")]
    [DataRow("effects-stack")]
    public void PerturbedLibrary_IsRefused(string name)
    {
        INativeRenderApi api = NativeBuild.VariantApiOrInconclusive("perturb");
        ConformanceScene scene = ConformanceScenes.Load(name);
        using var managed = new RasterParityBackend("managed", scene);

        ParityEntry entry = ParityReport.ForThisRun().Add("scene:" + name, 0, 96, managed.Render(scene.List, 96), Render(name, scene.List, scene, api, 96));

        Assert.IsFalse(entry.Passed);
        Assert.AreEqual(3, entry.MaxDifference);
        Assert.IsTrue(entry.ShareWithin2 is < 0.999 and > 0.998, $"{entry.ShareWithin2}");
    }

    private static string RepositoryRoot => ExternalSuites.FindRepositoryRoot(AppContext.BaseDirectory);

    private static JsonDocument ReadGoldens()
    {
        return JsonDocument.Parse(File.ReadAllText(Path.Combine(RepositoryRoot, "tests", "scenes", "golden", "hashes.json")));
    }

    // The harness also draws the page with the managed rasterizer; what it gives back is the surface of the core.
    private static RgbaImage Render(string name, DisplayList page, ConformanceScene? scene, INativeRenderApi api, int dpi)
    {
        var recording = new RecordingNativeApi(api);
        using var native = new RasterParityBackend("native", scene, new RecordingFactory(recording));
        RgbaImage image = native.Render(page, dpi);
        Assert.IsNotEmpty(recording.Renders, $"{name}: the core was not asked");
        foreach ((PsStatus status, string? error) in recording.Renders)
        {
            Assert.AreEqual(PsStatus.Ok, status, $"{name}: not drawn by the core: {error}");
        }

        return image;
    }

    private void Finish(ParityReport report, string run, List<string> failures)
    {
        string? output = Environment.GetEnvironmentVariable(OutputVariable);
        string folder = string.IsNullOrEmpty(output) ? Path.Combine(TestContext.TestRunResultsDirectory ?? Path.GetTempPath(), "native-parity") : output;
        foreach (string file in report.Write(Path.Combine(folder, run)))
        {
            TestContext.AddResultFile(file);
        }

        Assert.IsEmpty(failures, $"{failures.Count} of {report.Pages.Count} differ:{Environment.NewLine}{string.Join(Environment.NewLine, failures)}");
    }
}
