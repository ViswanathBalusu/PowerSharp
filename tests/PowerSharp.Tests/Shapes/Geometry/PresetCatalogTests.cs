// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Shapes.Geometry;

/// <summary>Tests of the preset catalog (T09.13.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-090")]
[Requirement("FR-SHP-411")]
[Requirement("FR-SHP-451")]
public sealed class PresetCatalogTests
{
    private static readonly string[] s_categories =
        ["lines", "rectangles", "basicShapes", "blockArrows", "equationShapes", "flowchart", "starsAndBanners", "callouts", "actionButtons", "connectors"];

    [TestMethod]
    public void Entries_CoverEveryPresetWithItsOwnName()
    {
        Assert.AreEqual(187, PresetCatalog.Entries.Count);
        foreach (PresetCatalogEntry entry in PresetCatalog.Entries)
        {
            Assert.AreEqual(PresetShapeTokens.ToToken(entry.Preset), entry.Token);
            Assert.IsTrue(entry.Name.Length > 0 && entry.Keywords.Count > 0, entry.Token);
            CollectionAssert.Contains(s_categories, entry.Category);
        }

        Assert.AreEqual(187, PresetCatalog.Entries.Select(static entry => entry.Name).Distinct(StringComparer.Ordinal).Count());
    }

    [TestMethod]
    [DataRow("rounded rectangle", "roundRect")]
    [DataRow("RoundRect", "roundRect")]
    [DataRow("elipse", "ellipse")]
    [DataRow("circle", "ellipse")]
    [DataRow("rightArow", "rightArrow")]
    public void Suggest_RanksTheWantedPresetFirst(string text, string expected)
    {
        IReadOnlyList<PresetCatalogEntry> suggestions = PresetCatalog.Suggest(text);

        Assert.AreEqual(expected, suggestions[0].Token);
        Assert.IsTrue(suggestions.Count <= 5);
    }

    [TestMethod]
    public void Suggest_NothingAlike_IsEmpty()
    {
        Assert.AreEqual(0, PresetCatalog.Suggest("qqqqqqqqqqqqqqqqqqqqqqqqqqqqqq").Count);
        Assert.AreEqual(0, PresetCatalog.Suggest(" ").Count);
    }

    [TestMethod]
    public void JsonResource_HoldsTheCatalog()
    {
        using var document = JsonDocument.Parse(PresetCatalog.ReadJson());
        Assert.AreEqual("1.0", document.RootElement.GetProperty("schemaVersion").GetString());
        JsonElement[] presets = [.. document.RootElement.GetProperty("presets").EnumerateArray()];

        Assert.AreEqual(PresetCatalog.Entries.Count, presets.Length);
        for (int i = 0; i < presets.Length; i++)
        {
            PresetCatalogEntry entry = PresetCatalog.Entries[i];
            Assert.AreEqual(4, presets[i].EnumerateObject().Count());
            Assert.AreEqual(entry.Token, presets[i].GetProperty("token").GetString());
            Assert.AreEqual(entry.Name, presets[i].GetProperty("name").GetString());
            Assert.AreEqual(entry.Category, presets[i].GetProperty("category").GetString());
            CollectionAssert.AreEqual(entry.Keywords.ToArray(), presets[i].GetProperty("keywords").EnumerateArray().Select(static item => item.GetString()!).ToArray());
        }
    }
}
