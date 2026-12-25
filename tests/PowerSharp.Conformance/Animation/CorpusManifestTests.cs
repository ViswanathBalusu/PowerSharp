// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using PowerSharp.Animation;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;
using PowerSharp.Testing.Snapshots;

namespace PowerSharp.Conformance.Animation;

/// <summary>The manifest of the animation corpus says what its files exercise (T20.27.01, TR-ANI-001).</summary>
[TestClass]
[TestCategory(TestCategories.Parity)]
[Requirement("TR-ANI-001")]
public sealed class CorpusManifestTests
{
    private static readonly string[] s_tags = ["feature:fixture-animations", "feature:fixture-animation-presets", "feature:fixture-transitions"];

    public static IEnumerable<string> Files()
    {
        return AnimationCorpus.Decks().Select(static deck => deck.Id);
    }

    [TestMethod]
    public void EveryFileOfTheCorpus_IsListed_WithItsProvenance()
    {
        IReadOnlyList<AnimationDeck> decks = AnimationCorpus.Decks();
        string[] ids = [.. decks.Select(static deck => deck.Id)];
        Assert.AreSequenceEqual([.. ids.Distinct().Order(StringComparer.Ordinal)], ids);
        CorpusFile[] files = [.. Corpus.Default.Files.Where(static file => file.ManualTags.Any(static tag => s_tags.Contains(tag)))];
        Assert.IsEmpty(files.Select(static file => file.Id).Except(ids));
        foreach (CorpusFile file in files)
        {
            Assert.AreEqual(file.Sha256, decks.Single(deck => deck.Id == file.Id).Sha256, file.Id);
        }

        using JsonDocument document = AnimationCorpus.Read();
        foreach (JsonElement file in document.RootElement.GetProperty("files").EnumerateArray())
        {
            string id = file.GetProperty("id").GetString()!;
            Assert.AreEqual(("PowerSharp team", "MIT"), (file.GetProperty("author").GetString(), file.GetProperty("license").GetString()), id);
            Assert.StartsWith("PowerPoint 16.0 build ", file.GetProperty("application").GetString()!, id);
            Assert.IsTrue(DateOnly.TryParseExact(file.GetProperty("date").GetString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _), id);
            Assert.IsTrue(File.Exists(Path.Combine(Corpus.Default.RepositoryRoot, file.GetProperty("script").GetString()!)), id);
        }
    }

    [TestMethod]
    [DynamicData(nameof(Files))]
    public void TheListedFeatures_AreThoseOfTheFile(string id)
    {
        AnimationDeck deck = AnimationCorpus.Decks().Single(deck => deck.Id == id);
        string[] features = AnimationCorpus.Scan(deck.ReadAllBytes());
        if (SnapshotMode.IsUpdateMode())
        {
            Update(id, features);
            return;
        }

        Assert.AreSequenceEqual(features, deck.Features, id + ": update the list with POWERSHARP_UPDATE_SNAPSHOTS=1.");
    }

    [TestMethod]
    public void EveryPresetWithATemplate_IsInAFile()
    {
        var features = AnimationCorpus.Decks().SelectMany(static deck => deck.Features).ToHashSet(StringComparer.Ordinal);
        string[] missing =
        [
            .. EffectPresets.All.Where(static preset => preset.Template is not null && preset.Key is { Class: not EffectClass.OleVerb } and not { Class: EffectClass.MotionPath, PresetId: 0 })
                .SelectMany(static preset => preset.Subtypes.Where(static subtype => subtype.HasTemplate).Select(subtype => $"preset:{Token(preset.Key.Class)} {preset.Key.PresetId}/{subtype.Id}"))
                .Where(feature => !features.Contains(feature)),
        ];
        Assert.IsEmpty(missing);
    }

    [TestMethod]
    public void WhatIsMissing_IsSaid()
    {
        var features = AnimationCorpus.Decks().SelectMany(static deck => deck.Features).ToHashSet(StringComparer.Ordinal);
        using JsonDocument document = AnimationCorpus.Read();
        foreach (JsonElement missing in document.RootElement.GetProperty("missing").EnumerateArray())
        {
            Assert.IsGreaterThan(20, missing.GetProperty("reason").GetString()!.Length);
            foreach (JsonElement prefix in missing.GetProperty("features").EnumerateArray())
            {
                Assert.IsFalse(features.Any(feature => feature.StartsWith(prefix.GetString()!, StringComparison.Ordinal)), prefix + " is in a file now.");
            }
        }
    }

    private static string Token(EffectClass effectClass)
    {
        return effectClass switch
        {
            EffectClass.Entrance => "entr",
            EffectClass.Exit => "exit",
            EffectClass.Emphasis => "emph",
            EffectClass.MotionPath => "path",
            EffectClass.MediaCall => "mediacall",
            _ => "verb",
        };
    }

    private static void Update(string id, string[] features)
    {
        lock (s_tags)
        {
            Write(id, features);
        }
    }

    private static void Write(string id, string[] features)
    {
        JsonNode root = JsonNode.Parse(File.ReadAllBytes(AnimationCorpus.ManifestPath))!;
        JsonNode file = root["files"]!.AsArray().Single(file => (string?)file!["id"] == id)!;
        file["features"] = new JsonArray([.. features.Select(static feature => (JsonNode)feature)]);
        File.WriteAllText(AnimationCorpus.ManifestPath, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true, NewLine = "\n", Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }) + "\n");
    }
}
