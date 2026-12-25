// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Conformance.Corpora;
using PowerSharp.Testing;

namespace PowerSharp.Conformance.Media;

/// <summary>The media and object corpora have a file for every case of TR-MED-001 and a file of every container of spec 15 section 6.1 (T15.21.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-MED-001")]
[Requirement("TR-MED-002")]
[Requirement("TR-MED-008")]
public sealed class MediaCorpusManifestTests
{
    public static IEnumerable<string> MediaFiles()
    {
        return MediaDecks.Corpus.Ids();
    }

    public static IEnumerable<string> ObjectFiles()
    {
        return MediaObjectDecks.Corpus.Ids();
    }

    [TestMethod]
    public void EveryMediaCase_HasAFile()
    {
        MediaDecks.Corpus.AssertManifest();
    }

    [TestMethod]
    public void EveryObjectCase_HasAFile()
    {
        MediaObjectDecks.Corpus.AssertManifest();
    }

    [TestMethod]
    [DynamicData(nameof(MediaFiles))]
    public void AMediaFile_HoldsItsCases(string id)
    {
        MediaDecks.Corpus.AssertCases(id);
    }

    [TestMethod]
    [DynamicData(nameof(ObjectFiles))]
    public void AnObjectFile_HoldsItsCases(string id)
    {
        MediaObjectDecks.Corpus.AssertCases(id);
    }

    // The decks of the store run in MediaObjectRoundTripTests.
    [TestMethod]
    [DynamicData(nameof(MediaFiles))]
    [DynamicData(nameof(ObjectFiles))]
    [TestCategory(TestCategories.RoundTrip)]
    public void LoadAndSave_GeneratedDeck_HasNoSemanticDifference(string id)
    {
        if (id.StartsWith(FeatureCorpus.GeneratedPrefix, StringComparison.Ordinal))
        {
            (MediaDecks.Corpus.Ids().Contains(id) ? MediaDecks.Corpus : MediaObjectDecks.Corpus).AssertRoundTrip(id);
        }
    }
}
