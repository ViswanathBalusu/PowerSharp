// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using PowerSharp.Charts;
using PowerSharp.Testing;
using PowerSharp.Testing.Suites;

namespace PowerSharp.Conformance.Charts;

/// <summary>The list of the visual corpus of charts has every preset at least three times (T17.27.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-CHR-001")]
public sealed class ChartCorpusManifestTests
{
    private static JsonElement Read(string name)
    {
        return JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(Path.Combine(ExternalSuites.FindRepositoryRoot(AppContext.BaseDirectory), "corpus", "charts", name)));
    }

    [TestMethod]
    public void Manifest_HasEveryPresetThreeTimes_InDifferentVariants()
    {
        JsonElement manifest = Read("manifest.json");
        Assert.AreEqual("MIT", manifest.GetProperty("license").GetString());
        Assert.AreEqual("PowerSharp team", manifest.GetProperty("author").GetString());

        ILookup<string, string> variants = manifest.GetProperty("slides").EnumerateArray().ToLookup(static slide => slide.GetProperty("type").GetString()!, static slide => slide.GetProperty("variant").GetString()!);
        string[] types = [.. Enum.GetValues<ChartType>().Where(static type => type != ChartType.Unknown).Select(static type => type.ToString())];
        Assert.HasCount(82, types);
        Assert.IsEmpty(types.Where(type => variants[type].Distinct(StringComparer.Ordinal).Count() < 3));
    }

    // PowerPoint asks a map service for a region map, so there is no picture of one.
    [TestMethod]
    public void ReferenceBoxes_AreThereForEveryChart_ExceptRegionMaps()
    {
        JsonElement decks = Read("reference-boxes.json").GetProperty("decks");
        HashSet<(string, int)> measured = [.. decks.EnumerateObject().SelectMany(static deck => deck.Value.EnumerateArray().Select(item => (deck.Name, item.GetProperty("slide").GetInt32())))];

        string[] missing = [.. Read("manifest.json").GetProperty("slides").EnumerateArray().Where(slide => !measured.Contains((slide.GetProperty("deck").GetString()!, slide.GetProperty("slide").GetInt32())))
            .Select(static slide => slide.GetProperty("type").GetString()!)];

        Assert.IsEmpty(missing.Where(static type => type != nameof(ChartType.RegionMap)));
    }
}
