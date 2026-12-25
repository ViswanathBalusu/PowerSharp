// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Conformance.Corpora;
using PowerSharp.Testing;

namespace PowerSharp.Conformance.Shapes;

/// <summary>The shape corpus has a file for every kind of shape, lock, transform, preset, extension and duplicate ID (T09.18.01, TR-SHP-004, TR-SHP-007).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-SHP-004")]
[Requirement("TR-SHP-007")]
public sealed class ShapeCorpusManifestTests
{
    public static IEnumerable<string> Files()
    {
        return ShapeDecks.Corpus.Ids();
    }

    [TestMethod]
    public void EveryCase_HasAFile()
    {
        ShapeDecks.Corpus.AssertManifest();
    }

    [TestMethod]
    public void TheCases_AreThoseOfTheSchemas()
    {
        ShapeDecks.Corpus.AssertComplete();
    }

    [TestMethod]
    [DynamicData(nameof(Files))]
    public void AFile_HoldsItsCases(string id)
    {
        ShapeDecks.Corpus.AssertCases(id);
    }
}
