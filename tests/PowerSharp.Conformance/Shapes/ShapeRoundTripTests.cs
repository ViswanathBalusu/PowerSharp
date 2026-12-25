// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Conformance.Corpora;
using PowerSharp.Testing;

namespace PowerSharp.Conformance.Shapes;

/// <summary>Every file of the shape corpus, loaded and written again part by part, has the shape trees it had; duplicate IDs are repaired once (T09.18.02, TR-SHP-004, TR-SHP-007).</summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("TR-SHP-004")]
[Requirement("TR-SHP-007")]
public sealed class ShapeRoundTripTests
{
    public static IEnumerable<string> Files()
    {
        return ShapeDecks.Corpus.UndamagedIds();
    }

    public static IEnumerable<string> DamagedFiles()
    {
        return ShapeDecks.Corpus.Ids().Except(ShapeDecks.Corpus.UndamagedIds());
    }

    [TestMethod]
    [DynamicData(nameof(Files))]
    public void LoadAndSave_FileOfTheCorpus_HasNoSemanticDifference(string id)
    {
        ShapeDecks.Corpus.AssertRoundTrip(id);
    }

    [TestMethod]
    [DynamicData(nameof(DamagedFiles))]
    public void LoadAndSave_DamagedFile_IsRepairedOnce(string id)
    {
        ShapeDecks.Corpus.AssertRepaired(id);
    }
}
