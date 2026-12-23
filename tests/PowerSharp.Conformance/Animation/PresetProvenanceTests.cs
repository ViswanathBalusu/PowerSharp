// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Animation;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;

namespace PowerSharp.Conformance.Animation;

/// <summary>Where the presets come from (T20.10.03, FR-ANI-175, TR-ANI-001).</summary>
[TestClass]
[TestCategory(TestCategories.Parity)]
[Requirement("FR-ANI-175")]
[Requirement("TR-ANI-001")]
public sealed class PresetProvenanceTests
{
    [TestMethod]
    public void EveryPreset_NamesItsSource()
    {
        Dictionary<string, JsonElement> decks = Read();
        foreach (EffectPreset preset in EffectPresets.All)
        {
            Assert.AreEqual("PowerSharp team", preset.Provenance.Author);
            foreach (EffectSubtypeInfo subtype in preset.Subtypes)
            {
                string name = preset.Key + " " + subtype.Name + ": " + subtype.Source;

                // The source of a template is a slide of a deck.
                string source = subtype.Source.Split('/')[0];
                if (subtype.HasTemplate)
                {
                    Assert.IsTrue(decks.TryGetValue(source, out JsonElement deck), name);
                    Assert.AreEqual("PowerPoint " + deck.GetProperty("version").GetString() + " build " + deck.GetProperty("build").GetString(), preset.Provenance.Application, name);
                    Assert.AreEqual("PowerSharp team", deck.GetProperty("author").GetString(), name);
                }
                else
                {
                    Assert.IsTrue(decks.ContainsKey(source) || subtype.Source.StartsWith("[MS-PPT] ", StringComparison.Ordinal) || subtype.Source.StartsWith("object model", StringComparison.Ordinal), name);
                }
            }
        }
    }

    [TestMethod]
    public void EveryDeck_IsInTheCorpus()
    {
        foreach ((string name, JsonElement deck) in Read())
        {
            CorpusFile? file = PresetDecks.Find(name);
            if (file is null)
            {
                Assert.Inconclusive("The manifest has no deck team-authored/" + name + ".");
            }

            Assert.AreEqual(file.Sha256, deck.GetProperty("sha256").GetString(), name);
        }
    }

    private static Dictionary<string, JsonElement> Read()
    {
        using var document = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(Corpus.Default.RepositoryRoot, "corpus", "animation", "presets", "provenance.json")));
        return document.RootElement.GetProperty("decks").EnumerateArray().ToDictionary(static deck => deck.GetProperty("file").GetString()!, static deck => deck.Clone(), StringComparer.Ordinal);
    }
}
