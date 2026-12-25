// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Conformance.Corpora;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;

namespace PowerSharp.Conformance.Pictures;

/// <summary>The picture corpus has a file for every crop, lock, link, extension, placeholder and form of image part that TR-IMG-014 names (T14.25.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-IMG-014")]
public sealed class PictureCorpusManifestTests
{
    public static IEnumerable<string> Files()
    {
        return PictureDecks.Corpus.Ids();
    }

    [TestMethod]
    public void EveryCase_HasAFile()
    {
        PictureDecks.Corpus.AssertManifest();
    }

    [TestMethod]
    public void TheCases_AreThoseOfTheSchemas()
    {
        PictureDecks.Corpus.AssertComplete();
    }

    [TestMethod]
    [DynamicData(nameof(Files))]
    public void AFile_HoldsItsCases(string id)
    {
        PictureDecks.Corpus.AssertCases(id);
    }

    // The deck of LibreOffice Impress is an ODP file, whose markup has other names, so its case stands here.
    [TestMethod]
    public void TheDeckOfLibreOffice_IsInTheCorpus()
    {
        CorpusFile deck = Corpus.Default.Get("team-authored/odp-pictures-objects");

        Assert.AreEqual("odp", deck.Format);
        Assert.IsTrue(deck.HasTag("feature:odp-objects"));
    }
}
