// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Conformance.Pptx;
using PowerSharp.Conformance.RoundTrip;
using PowerSharp.DeckAsCode;
using PowerSharp.Testing;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Conformance.DeckAsCode;

/// <summary>
/// A deck as code loses nothing (T40.05.05): every file of the PPTX family that a consumer opens is written as code, read again and saved, and compared with what saving the original gives. A file
/// that is not cached is inconclusive.
/// </summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("TR-ENH-002")]
[Requirement("FR-ENH-021")]
public sealed class DeckAsCodeRoundTripTests
{
    /// <summary>Gets or sets the context.</summary>
    public TestContext TestContext { get; set; } = null!;

    /// <summary>The files.</summary>
    public static IEnumerable<string> Files()
    {
        return CorpusRoundTripTests.Files();
    }

    [TestMethod]
    [DynamicData(nameof(Files))]
    [Timeout(120_000, CooperativeCancellation = true)]
    public void AFileOfTheCorpus_ComesBackWhole(string id)
    {
        PowerSharp.Testing.Corpus.CorpusFile file = CorpusApi.Default.Get(id);
        if (!file.IsCached)
        {
            Assert.Inconclusive(id + " is not in the cache; run: " + CorpusApi.FetchCommand);
        }

        using var original = Presentation.Load(file.ReadAllBytes(), new LoadOptions { Format = DocumentFormat.Pptx });
        DocumentFormat format = original.SourceFormat ?? DocumentFormat.Pptx;
        SingleFileDeck code = DeckAsCodeExporter.ToSingleFile(original);
        using Presentation again = DeckAsCodeImporter.FromSingleFile(code.Json);

        PackageComparison result = PackageComparer.Compare(Saved(original), Saved(again), PptxNormalizations.Profile);

        TestContext.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{id}: {code.Json.Length} characters, {result.Failures.Count} differences"));
        Assert.IsEmpty(result.Failures, id + Environment.NewLine + string.Join(Environment.NewLine, result.Failures.Take(20)));

        byte[] Saved(Presentation deck)
        {
            using var stream = new MemoryStream();
            deck.Save(stream, format);
            return stream.ToArray();
        }
    }
}
