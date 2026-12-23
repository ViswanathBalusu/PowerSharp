// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.Conformance.Pptx;
using PowerSharp.Conformance.RoundTrip;
using PowerSharp.Testing;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Conformance;

/// <summary>Every corpus deck with a table loads and saves without a semantic difference (spec 13, TR-TBL-001).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-TBL-001")]
public sealed class TableRoundTripTests
{
    private static readonly IRoundTripSubject s_pptx = RoundTripSubject.Create(
        "pptx",
        static input => Presentation.Load(input, new LoadOptions { Format = DocumentFormat.Pptx }),
        static (presentation, output) => presentation.Save(output, DocumentFormat.Pptx));

    public static IEnumerable<string> Files()
    {
        return CorpusApi.Query("format:pptx and el:a:tbl and not hostile and not malformed").Select(static file => file.Id);
    }

    [TestMethod]
    [DynamicData(nameof(Files))]
    [Timeout(60_000, CooperativeCancellation = true)]
    public void LoadAndSave_DeckWithATable_ChangesNothing(string id)
    {
        if (!CorpusApi.Default.Get(id).IsCached)
        {
            Assert.Inconclusive("The file is not in the corpus cache.");
        }

        new RoundTripHarness(s_pptx, PptxNormalizations.Profile).RunIds([id]).AssertSucceeded();
    }
}
