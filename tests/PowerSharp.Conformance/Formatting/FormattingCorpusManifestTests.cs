// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Conformance.Corpora;
using PowerSharp.Testing;

namespace PowerSharp.Conformance.Formatting;

/// <summary>The formatting corpus has a file for every element, attribute and value of spec 10 section 5 and for the extensions of Microsoft 365 (T10.22.01, TR-FMT-001).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-FMT-001")]
public sealed class FormattingCorpusManifestTests
{
    public static IEnumerable<string> Files()
    {
        return FormattingDecks.Corpus.Ids();
    }

    [TestMethod]
    public void EveryCase_HasAFile()
    {
        FormattingDecks.Corpus.AssertManifest();
    }

    [TestMethod]
    public void TheCases_AreThoseOfTheSchemas()
    {
        FormattingDecks.Corpus.AssertComplete();
    }

    [TestMethod]
    [DynamicData(nameof(Files))]
    public void AFile_HoldsItsCases(string id)
    {
        FormattingDecks.Corpus.AssertCases(id);
    }
}
