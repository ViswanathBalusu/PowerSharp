// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Formats;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Ppt;
using PowerSharp.Rendering;

namespace PowerSharp.CorpusGen.Tests;

/// <summary>corpus/compat/manifest.json and the fixtures of T35.15.01 (NFR-NFR-247) agree, and each fixture opens in its format without a repair.</summary>
[TestClass]
public sealed class CompatFixturesTests
{
    public static IEnumerable<(string Family, DocumentFormat Format)> Fixtures()
    {
        return CompatFixtures.Families.SelectMany(static family => CompatFixtures.Formats.Select(format => (family, format)));
    }

    [TestMethod]
    public void TheManifest_HasEveryFixtureWithTheBehaviorOfItsViewers()
    {
        using var manifest = JsonDocument.Parse(File.ReadAllBytes(ManifestPath()));
        JsonElement[] files = [.. manifest.RootElement.GetProperty("files").EnumerateArray()];
        string[] formats = [.. CompatFixtures.Formats.Select(static format => format.ToString().ToLowerInvariant())];

        CollectionAssert.AreEqual(CompatFixtures.Families.ToArray(), files.Select(static file => file.GetProperty("family").GetString()).ToArray());
        CollectionAssert.AreEqual(formats, manifest.RootElement.GetProperty("formats").EnumerateArray().Select(static format => format.GetString()).ToArray());
        foreach (JsonElement file in files)
        {
            string family = file.GetProperty("family").GetString()!;
            Assert.AreEqual("generated/compat-" + family, file.GetProperty("id").GetString());
            Assert.IsGreaterThan(10, file.GetProperty("content").GetString()!.Length, family);
            CollectionAssert.AreEqual(formats, file.GetProperty("expected").EnumerateObject().Select(static expected => expected.Name).ToArray(), family);
            Assert.IsTrue(file.GetProperty("expected").EnumerateObject().All(static expected => expected.Value.GetString()!.Length > 10), family);
        }
    }

    [TestMethod]
    [DynamicData(nameof(Fixtures))]
    public void AFixture_OpensWithoutRepairAndKeepsItsSlides(string family, DocumentFormat format)
    {
        using Presentation built = CompatFixtures.Create(family);
        byte[] file = CompatFixtures.Generate(family, format, RenderingLayoutServices.Default);

        using var loaded = Presentation.Load(file, new LoadOptions { Format = format });

        Assert.AreEqual(built.Slides.Count, loaded.Slides.Count);
        bool isMissing = Enumerable.Range(0, built.Slides.Count).Any(i => loaded.Slides[i].Shapes.Shapes.Count < built.Slides[i].Shapes.Shapes.Count);
        Assert.AreEqual(IsOmitted(family, format), isMissing, "Shapes that are left out, and what the manifest says.");
        Assert.AreEqual(string.Empty, string.Join(", ", loaded.LoadReport.Repairs.Select(static repair => repair.Code + " " + repair.Description)));
    }

    // The ink has no picture: the save draws one, and without a service that draws it leaves the ink out and says so.
    [TestMethod]
    [DataRow(DocumentFormat.Ppt, "PS2261", true)]
    [DataRow(DocumentFormat.Odp, "PS2359", true)]
    [DataRow(DocumentFormat.Ppt, "PS2261", false)]
    [DataRow(DocumentFormat.Odp, "PS2359", false)]
    public void TheInk_IsReportedAsAPictureOrAsLost(DocumentFormat format, string code, bool isDrawn)
    {
        var collector = new ConversionReportCollector();
        using Presentation built = CompatFixtures.Create("ink");
        using var output = new MemoryStream();

        var options = new SaveOptions
        {
            Layout = isDrawn ? RenderingLayoutServices.Default : LayoutServices.None,
            Ppt = new PptSaveOptions { ReportCollector = collector },
            Odp = new OdpSaveOptions { ReportCollector = collector },
        };
        built.Save(output, format, options);

        ConversionLoss loss = collector.Report!.Losses.Single(loss => loss.Code == code);
        Assert.AreEqual(isDrawn ? ConversionLossKind.Rasterized : ConversionLossKind.Dropped, loss.Kind);
        Assert.AreEqual(isDrawn ? LossSeverity.Major : LossSeverity.DataLoss, loss.Severity);
    }

    [TestMethod]
    [DynamicData(nameof(Fixtures))]
    public void Generate_Twice_GivesTheSameBytes(string family, DocumentFormat format)
    {
        CollectionAssert.AreEqual(CompatFixtures.Generate(family, format, RenderingLayoutServices.Default), CompatFixtures.Generate(family, format, RenderingLayoutServices.Default));
    }

    private static bool IsOmitted(string family, DocumentFormat format)
    {
        using var manifest = JsonDocument.Parse(File.ReadAllBytes(ManifestPath()));
        JsonElement file = manifest.RootElement.GetProperty("files").EnumerateArray().Single(file => file.GetProperty("family").GetString() == family);
        return file.TryGetProperty("omitted", out JsonElement omitted) && omitted.EnumerateArray().Any(name => string.Equals(name.GetString(), format.ToString(), StringComparison.OrdinalIgnoreCase));
    }

    private static string ManifestPath()
    {
        DirectoryInfo? folder = new(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "PowerSharp.slnx")))
        {
            folder = folder.Parent;
        }

        return Path.Combine(folder!.FullName, "corpus", "compat", "manifest.json");
    }
}
