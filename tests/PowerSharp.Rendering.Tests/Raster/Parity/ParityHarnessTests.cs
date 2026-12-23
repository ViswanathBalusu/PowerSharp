// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Testing;
using PowerSharp.Graphics.Testing.Parity;
using PowerSharp.Testing;
using PowerSharp.Testing.Imaging;
using PowerSharp.Testing.Reporting;

namespace PowerSharp.Rendering.Tests.Raster.Parity;

/// <summary>Tests of the parity harness with a second managed engine that has planted errors (T36.07.01; FR-TST-260, RR-TST-004).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TST-260")]
[Requirement("RR-TST-004")]
public sealed class ParityHarnessTests
{
    private const string Star = "fill-star-nonzero";

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    public void SameEngine_Passes(int scale)
    {
        ParityResult result = Compare(Star, scale, new ChangedEngine());

        Assert.IsTrue(result.Passed, result.ToString());
        Assert.AreEqual(1.0, result.Metrics!.Ssim);
        Assert.IsNull(result.ToFinding("win-x64"));
    }

    [TestMethod]
    [Requirement("TR-CHR-037")]
    public void Corpus_ListsEveryChartOfTheVisualCorpus()
    {
        string root = PowerSharp.Testing.Suites.ExternalSuites.FindRepositoryRoot(AppContext.BaseDirectory);
        using var manifest = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "corpus", "charts", "manifest.json")));
        ParityPage[] charts = [.. manifest.RootElement.GetProperty("slides").EnumerateArray().Select(static slide => new ParityPage("feature:" + slide.GetProperty("deck").GetString(), slide.GetProperty("slide").GetInt32()))];

        CollectionAssert.IsSubsetOf(charts, ParityCorpus.Pages(root).ToArray());
    }

    [TestMethod]
    public void Scales_AreOneAndTwo()
    {
        Assert.AreEqual("96 192", string.Join(' ', ParityScales.All.Select(ParityScales.Dpi)));
    }

    // One step in the last bits everywhere is within the tolerance; three steps are not.
    [TestMethod]
    [DataRow(2, null)]
    [DataRow(3, "PSH-PA-001")]
    public void EveryPixelSlightlyDarker_IsJudgedByTheTolerance(int step, string? rule)
    {
        ParityResult result = Compare(Star, 1, new ChangedEngine { Pixels = (x, _, value) => x % 4 == 3 ? value : (byte)(value >= step ? value - step : value) });

        Assert.AreEqual(rule, result.RuleId, result.ToString());
    }

    [TestMethod]
    [DataRow(16, null)]
    [DataRow(17, "PSH-PA-002")]
    public void OnePixel_MayDifferByTheMaximum(int step, string? rule)
    {
        ParityResult result = Compare(Star, 1, new ChangedEngine { Pixels = (x, y, value) => x == 0 && y == 0 ? (byte)(value - step) : value });

        Assert.AreEqual(rule, result.RuleId, result.ToString());
        Assert.AreEqual(step, result.Metrics!.Pixels.MaxChannelDifference);
    }

    // Differences of 2 in a pattern pass both pixel rules, but on a flat page they destroy the structure.
    [TestMethod]
    public void StructureThatOnlyTheSsimSees_Fails()
    {
        var flat = new RgbaImage(40, 40);
        flat.Pixels.AsSpan().Fill(255);
        RgbaImage pattern = flat.Clone();
        for (int i = 0; i < pattern.Pixels.Length; i++)
        {
            pattern.Pixels[i] = i % 4 != 3 && ((i / 4) + (i / 160)) % 2 == 0 ? (byte)253 : (byte)255;
        }

        Assert.AreEqual("PSH-PA-003", ParityHarness.CompareImages("flat", 1, flat, pattern).RuleId);
    }

    [TestMethod]
    public void OtherFillRule_FailsWithPictureCommandAndFinding()
    {
        using var folder = new TestTempDirectory();

        ParityResult result = Compare(Star, 1, new ChangedEngine { Page = ChangedEngine.SwapFillRules }, folder.Path);

        Assert.IsFalse(result.Passed);
        Assert.Contains("FillPath", result.Command!.Text);
        RgbaImage picture = TestPng.Read(File.ReadAllBytes(Path.Combine(folder.Path, Star + "-1x.png")));
        Assert.IsGreaterThan(picture.Height, picture.Width);
        HarnessFinding finding = result.ToFinding("linux-x64")!;
        SarifRunBuilder sarif = HarnessRules.Create(HarnessRules.ParityHarness).AddFinding(finding).WithInvocation(new HarnessInvocation("scenes", new Dictionary<string, string>()));
        string json = SarifLog.Create(sarif.Build()).ToJson();
        Assert.Contains("linux-x64", json);
        Assert.Contains(result.RuleId!, json);
    }

    [TestMethod]
    public void OtherSize_Fails()
    {
        ParityResult result = ParityHarness.CompareImages("x", 1, new RgbaImage(4, 4), new RgbaImage(4, 5));

        Assert.IsFalse(result.Passed);
        Assert.IsNull(result.Metrics);
        Assert.Contains("4 x 5", result.Message!);
    }

    [TestMethod]
    public void ImageSmallerThanTheWindow_IsCompared()
    {
        var image = new RgbaImage(3, 20);

        Assert.IsTrue(ParityHarness.CompareImages("x", 1, image, image.Clone()).Passed);
    }

    private static ParityResult Compare(string name, int scale, ChangedEngine engine, string? folder = null)
    {
        ConformanceScene scene = ConformanceScenes.Load(name);
        using var reference = new RasterParityBackend("managed", scene);
        using var candidate = new RasterParityBackend("changed", scene, engine);
        return ParityHarness.Compare(name, scene.List, scale, reference, candidate, folder);
    }
}
