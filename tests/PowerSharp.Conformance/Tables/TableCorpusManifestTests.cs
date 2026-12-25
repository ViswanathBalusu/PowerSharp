// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Conformance.Corpora;
using PowerSharp.Testing;

namespace PowerSharp.Conformance;

/// <summary>The table corpus has a file for every merge, style, cell property, identifier, extension and damaged grid (T13.15.01, TR-TBL-001, TR-TBL-006).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-TBL-001")]
[Requirement("TR-TBL-006")]
public sealed class TableCorpusManifestTests
{
    public static IEnumerable<string> Files()
    {
        return TableDecks.Corpus.Ids();
    }

    [TestMethod]
    public void EveryCase_HasAFile()
    {
        TableDecks.Corpus.AssertManifest();
    }

    [TestMethod]
    public void TheCases_AreThoseOfTheSchemas()
    {
        TableDecks.Corpus.AssertComplete();
    }

    [TestMethod]
    [DynamicData(nameof(Files))]
    public void AFile_HoldsItsCases(string id)
    {
        TableDecks.Corpus.AssertCases(id);
    }
}
