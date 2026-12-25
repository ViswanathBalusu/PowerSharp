// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Conformance.Corpora;
using PowerSharp.Testing;

namespace PowerSharp.Conformance.Formatting;

/// <summary>Every file of the formatting corpus, loaded and written again part by part, has the formatting it had (T10.22.02, TR-FMT-001).</summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("TR-FMT-001")]
public sealed class FormattingRoundTripTests
{
    public static IEnumerable<string> Files()
    {
        return FormattingDecks.Corpus.UndamagedIds();
    }

    [TestMethod]
    [DynamicData(nameof(Files))]
    public void LoadAndSave_FileOfTheFormattingCorpus_HasNoSemanticDifference(string id)
    {
        FormattingDecks.Corpus.AssertRoundTrip(id);
    }
}
