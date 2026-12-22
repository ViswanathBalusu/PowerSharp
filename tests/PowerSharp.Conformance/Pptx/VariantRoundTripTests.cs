// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using PowerSharp.Conformance.RoundTrip;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;
using PowerSharp.Tests.Formats.Pptx.Repairs;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Conformance.Pptx;

/// <summary>
/// The round trip of the six content-type variants in their own variant (T21.05.04, FR-PPTX-163), run by the round-trip harness of chapter 36: the
/// loaded <see cref="Presentation.SourceFormat"/> is the variant of the file, and saving in that format changes nothing. The files saved by
/// PowerPoint are the corpus entries with the manual tag <c>variant-round-trip</c>; a generated deck that the library saves in each variant runs without
/// the corpus. The format given to the loader is PPTX for every variant: the main content type decides <see cref="Presentation.SourceFormat"/> (FR-PPTX-004).
/// </summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("FR-PPTX-163")]
public sealed class VariantRoundTripTests
{
    private const string Tag = "variant-round-trip";

    /// <summary>The six variants: the format name of the corpus, the format and the content type of the main part (ECMA-376 and MS-OFFMACRO2).</summary>
    public static IEnumerable<(string Name, DocumentFormat Format, string MainType)> Variants()
    {
        yield return ("pptx", DocumentFormat.Pptx, "application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml");
        yield return ("pptm", DocumentFormat.Pptm, "application/vnd.ms-powerpoint.presentation.macroEnabled.main+xml");
        yield return ("potx", DocumentFormat.Potx, "application/vnd.openxmlformats-officedocument.presentationml.template.main+xml");
        yield return ("potm", DocumentFormat.Potm, "application/vnd.ms-powerpoint.template.macroEnabled.main+xml");
        yield return ("ppsx", DocumentFormat.Ppsx, "application/vnd.openxmlformats-officedocument.presentationml.slideshow.main+xml");
        yield return ("ppsm", DocumentFormat.Ppsm, "application/vnd.ms-powerpoint.slideshow.macroEnabled.main+xml");
    }

    [TestMethod]
    [DynamicData(nameof(Variants))]
    [Timeout(60_000, CooperativeCancellation = true)]
    public void SaveInSourceFormat_DeckWrittenByTheLibrary_KeepsTheVariantAndChangesNothing(string name, DocumentFormat format, string mainType)
    {
        using var saved = new MemoryStream();
        using (var presentation = Presentation.Load(new MemoryStream(new RepairDeck().Build().Build(), writable: false), new LoadOptions { Format = DocumentFormat.Pptx }))
        {
            presentation.Save(saved, format);
        }

        byte[] input = saved.ToArray();
        Assert.AreEqual(mainType, MainContentType(input), name);

        RoundTripFileResult result = new RoundTripHarness(Subject(name, format, mainType)).RunFile(name, input);

        Assert.AreEqual(RoundTripOutcome.Passed, result.Outcome, Describe(result));
    }

    [TestMethod]
    [DynamicData(nameof(Variants))]
    [Timeout(60_000, CooperativeCancellation = true)]
    public void SaveInSourceFormat_FileOfTheVariantInTheCorpus_KeepsTheVariantAndChangesNothing(string name, DocumentFormat format, string mainType)
    {
        string[] ids = [.. CorpusApi.Query("format:" + name + " and not hostile and not malformed")
            .Where(static f => f.ManualTags.Contains(Tag) && f.IsCached)
            .Select(static f => f.Id)];
        if (ids.Length == 0)
        {
            Assert.Inconclusive("The cache has no file of the corpus of the variant " + name + " with the tag " + Tag + ".");
        }

        RoundTripReport report = new RoundTripHarness(Subject(name, format, mainType)).RunIds(ids);

        Assert.IsTrue(report.Results.All(static r => r.Outcome == RoundTripOutcome.Passed), string.Join(Environment.NewLine, report.Results.Select(Describe)));
    }

    private static IRoundTripSubject Subject(string name, DocumentFormat format, string mainType)
    {
        return RoundTripSubject.Create(
            name,
            input =>
            {
                var presentation = Presentation.Load(input, new LoadOptions { Format = DocumentFormat.Pptx });
                Assert.AreEqual(format, presentation.SourceFormat, name);
                return presentation;
            },
            (presentation, output) =>
            {
                using var saved = new MemoryStream();
                presentation.Save(saved, format);
                byte[] bytes = saved.ToArray();
                Assert.AreEqual(mainType, MainContentType(bytes), name);
                output.Write(bytes);
            });
    }

    private static string? MainContentType(byte[] package)
    {
        using var zip = new ZipArchive(new MemoryStream(package, writable: false), ZipArchiveMode.Read);
        Assert.IsNotNull(zip.GetEntry("ppt/presentation.xml"), "ppt/presentation.xml");
        return PackageSnapshot.Read(package).Parts.Values.Single(static p => p.Name.EndsWith("ppt/presentation.xml", StringComparison.Ordinal)).ContentType;
    }

    private static string Describe(RoundTripFileResult result)
    {
        return result.Id + " " + result.Outcome + " " + result.SkipReason + Environment.NewLine + string.Join(Environment.NewLine, result.Failures.Take(20));
    }
}
