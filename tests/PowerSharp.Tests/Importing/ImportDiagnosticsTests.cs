// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using PowerSharp.Diagnostics;
using PowerSharp.Formats;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Importing;

/// <summary>
/// Tests of the import diagnostic codes and of the per-page aggregation (T31.01.03, FR-IMP-004, FR-IMP-505): that the registry holds exactly the
/// codes of the table in spec 31 section 8.4 with severity and remediation text, that the generated descriptors agree, and that a repeated
/// code is reported once per page with its count.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-505")]
public sealed class ImportDiagnosticsTests
{
    // The table of spec 31 section 8.4: code and name, in the order of the spec.
    private static readonly (string Code, string Name)[] s_spec =
    [
        ("PS3101", "PdfXrefRepaired"),
        ("PS3102", "PdfStreamLengthCorrected"),
        ("PS3103", "PdfObjectMissing"),
        ("PS3104", "PdfSyntaxRecovered"),
        ("PS3105", "PdfFilterUnsupported"),
        ("PS3106", "PdfDecodeError"),
        ("PS3107", "PdfOperatorSkipped"),
        ("PS3108", "PdfFontSubstituted"),
        ("PS3109", "PdfUnmappedGlyphs"),
        ("PS3110", "PdfPaintApproximated"),
        ("PS3111", "PdfClipApproximated"),
        ("PS3112", "PdfTransparencyApproximated"),
        ("PS3113", "PdfImageUnsupported"),
        ("PS3114", "PdfPageFallback"),
        ("PS3115", "PdfLinkDropped"),
        ("PS3116", "PdfOptionalContentHidden"),
        ("PS3117", "PdfSecurityUnsupported"),
        ("PS3118", "PdfPermissionDenied"),
        ("PS3119", "PdfLimitReached"),
        ("PS3120", "PdfGeometryApproximated"),
        ("PS3121", "PdfActionIgnored"),
        ("PS3122", "PdfFillRuleApproximated"),
        ("PS3123", "PdfStructureUnclear"),
        ("PS3130", "HtmlElementIgnored"),
        ("PS3131", "HtmlCssIgnored"),
        ("PS3132", "HtmlCssValueInvalid"),
        ("PS3133", "HtmlEncodingFallback"),
        ("PS3134", "HtmlUrlRejected"),
        ("PS3135", "ImportResourceUnavailable"),
        ("PS3136", "HtmlImageDropped"),
        ("PS3137", "HtmlStructureLimited"),
        ("PS3150", "WorkbookValueMissing"),
        ("PS3151", "WorkbookNumberFormatApproximated"),
        ("PS3152", "WorkbookConditionalFormattingIgnored"),
        ("PS3153", "WorkbookChartUnsupported"),
        ("PS3154", "WorkbookExternalLink"),
        ("PS3155", "WorkbookRotationApproximated"),
        ("PS3156", "WorkbookBorderApproximated"),
        ("PS3157", "WorkbookRangeClipped"),
    ];

    private static readonly string[] s_codesOfThree = ["PS3101", "PS3109", "PS3122"];
    private static readonly int[] s_countsOfThree = [2, 1, 1];
    private static readonly string[] s_twoCodes = ["PS3108", "PS3109"];
    private static readonly int[] s_oneAndFour = [1, 4];
    private static readonly int[] s_oneAndTwo = [1, 2];

    private static readonly DiagnosticDescriptor s_withArgument = new(
        DiagnosticCode.Parse("PS3109"),
        "PdfUnmappedGlyphs",
        DiagnosticSeverity.Warning,
        DiagnosticCategory.MinorFormattingLoss,
        CompositeFormatTemplate.Parse("{count} glyphs on {page} have no Unicode mapping."),
        "ps3109");

    // ---- The registry ----

    [TestMethod]
    public void Codes_AreExactlyTheCodesOfSpecSection84InOrder()
    {
        CollectionAssert.AreEqual(
            s_spec.Select(static row => row.Code).ToArray(),
            ImportDiagnostics.Codes.Select(static info => info.Code.Value).ToArray());
        CollectionAssert.AreEqual(
            s_spec.Select(static row => row.Name).ToArray(),
            ImportDiagnostics.Codes.Select(static info => info.Name).ToArray());
    }

    [TestMethod]
    public void Codes_EachIsAnActiveDiagnosticOfChapter31WithSeverityCategoryAndRemediation()
    {
        foreach (CodeInfo info in ImportDiagnostics.Codes)
        {
            Assert.AreEqual(DiagnosticCodeKind.Diagnostic, info.Kind, info.Code.Value);
            Assert.AreEqual(31, info.Chapter, info.Code.Value);
            Assert.IsNotNull(info.Severity, info.Code.Value + " has no severity.");
            Assert.IsNotNull(info.Category, info.Code.Value + " has no category.");
            Assert.IsFalse(string.IsNullOrWhiteSpace(info.MessageTemplate), info.Code.Value + " has no message.");
            Assert.IsGreaterThanOrEqualTo(40, info.Remediation.Trim().Length, info.Code.Value + " has no remediation text.");
            Assert.IsFalse(info.IsRetired, info.Code.Value);
        }
    }

    [TestMethod]
    public void Codes_RemediationTextsAreDistinct()
    {
        Assert.HasCount(ImportDiagnostics.Codes.Count, ImportDiagnostics.Codes.Select(static info => info.Remediation).Distinct(StringComparer.Ordinal).ToArray());
    }

    [TestMethod]
    public void Codes_EveryCodeHasAGeneratedDescriptorThatAgreesWithTheCatalog()
    {
        var descriptors = typeof(DiagnosticDescriptors)
            .GetProperties(BindingFlags.Public | BindingFlags.Static)
            .Where(static property => property.PropertyType == typeof(DiagnosticDescriptor))
            .Select(static property => (DiagnosticDescriptor)property.GetValue(null)!)
            .ToDictionary(static descriptor => descriptor.Code.Value, StringComparer.Ordinal);

        foreach (CodeInfo info in ImportDiagnostics.Codes)
        {
            Assert.IsTrue(descriptors.TryGetValue(info.Code.Value, out DiagnosticDescriptor? descriptor), info.Code.Value + " has no descriptor.");
            Assert.AreEqual(info.Name, descriptor.Name);
            Assert.AreEqual(info.Severity, descriptor.DefaultSeverity);
            Assert.AreEqual(info.Category, descriptor.Category);
        }
    }

    [TestMethod]
    public void IsImportCode_AcceptsBlock31DiagnosticsOnly()
    {
        Assert.IsTrue(ImportDiagnostics.IsImportCode(DiagnosticCode.Parse("PS3109")));
        Assert.IsTrue(ImportDiagnostics.IsImportCode(DiagnosticCode.Parse("PS3157")));
        Assert.IsFalse(ImportDiagnostics.IsImportCode(DiagnosticCode.Parse("PS3201")));
        Assert.IsFalse(ImportDiagnostics.IsImportCode(DiagnosticCode.Parse("PS0311")));
        Assert.IsFalse(ImportDiagnostics.IsImportCode(DiagnosticCode.Parse("PSA3101")));
        Assert.IsFalse(ImportDiagnostics.IsImportCode(default));
    }

    [TestMethod]
    public void TryGet_ImportCode_ReturnsTheEntry()
    {
        Assert.IsTrue(ImportDiagnostics.TryGet(DiagnosticCode.Parse("PS3108"), out CodeInfo? info));
        Assert.AreEqual("PdfFontSubstituted", info.Name);
    }

    [TestMethod]
    public void TryGet_OtherCodeOrUnregisteredCode_ReturnsFalse()
    {
        Assert.IsFalse(ImportDiagnostics.TryGet(DiagnosticCode.Parse("PS0411"), out CodeInfo? other));
        Assert.IsNull(other);
        Assert.IsFalse(ImportDiagnostics.TryGet(DiagnosticCode.Parse("PS3199"), out CodeInfo? unregistered));
        Assert.IsNull(unregistered);
    }

    // ---- The aggregator ----

    private static (ImportDiagnosticAggregator Aggregator, CollectingDiagnosticsSink Sink, DiagnosticsReporter Reporter) NewAggregator(
        string unit = "page:1",
        DiagnosticsReporter? reporter = null,
        DiagnosticLocation? location = null)
    {
        var sink = new CollectingDiagnosticsSink();
        reporter ??= new DiagnosticsReporter(sink);
        return (new ImportDiagnosticAggregator(reporter, unit, location), sink, reporter);
    }

    [TestMethod]
    public void Complete_RepeatedCode_IsReportedOnceWithItsCount()
    {
        (ImportDiagnosticAggregator aggregator, CollectingDiagnosticsSink sink, _) = NewAggregator();

        aggregator.Report(DiagnosticDescriptors.PdfUnmappedGlyphs);
        aggregator.Report(DiagnosticDescriptors.PdfUnmappedGlyphs);
        aggregator.Report(DiagnosticDescriptors.PdfUnmappedGlyphs);
        aggregator.Complete();

        Diagnostic only = sink.Diagnostics.Single();
        Assert.AreEqual("PS3109", only.Code.Value);
        Assert.AreEqual(3, only.Occurrences);
        Assert.AreEqual(DiagnosticSeverity.Warning, only.Severity);
    }

    [TestMethod]
    public void Report_CountArgument_AddsThatManyOccurrences()
    {
        (ImportDiagnosticAggregator aggregator, CollectingDiagnosticsSink sink, _) = NewAggregator();

        aggregator.Report(DiagnosticDescriptors.PdfUnmappedGlyphs, count: 40);
        aggregator.Report(DiagnosticDescriptors.PdfUnmappedGlyphs, count: 2);
        aggregator.Complete();

        Assert.AreEqual(42, aggregator.GetCount(DiagnosticCode.Parse("PS3109")));
        Assert.AreEqual(42, sink.Diagnostics.Single().Occurrences);
    }

    [TestMethod]
    public void Complete_SeveralCodes_AreDeliveredInOrdinalOrderOfTheCode()
    {
        (ImportDiagnosticAggregator aggregator, CollectingDiagnosticsSink sink, _) = NewAggregator();

        aggregator.Report(DiagnosticDescriptors.PdfFillRuleApproximated);
        aggregator.Report(DiagnosticDescriptors.PdfXrefRepaired);
        aggregator.Report(DiagnosticDescriptors.PdfUnmappedGlyphs);
        aggregator.Report(DiagnosticDescriptors.PdfXrefRepaired);
        IReadOnlyDictionary<string, int> counts = aggregator.Complete();

        CollectionAssert.AreEqual(s_codesOfThree, sink.Diagnostics.Select(static d => d.Code.Value).ToArray());
        CollectionAssert.AreEqual(s_countsOfThree, sink.Diagnostics.Select(static d => d.Occurrences).ToArray());
        CollectionAssert.AreEqual(
            new[] { new KeyValuePair<string, int>("PS3101", 2), new KeyValuePair<string, int>("PS3109", 1), new KeyValuePair<string, int>("PS3122", 1) },
            counts.ToArray());
    }

    [TestMethod]
    public void Complete_MessageAndArguments_AreThoseOfTheFirstOccurrence()
    {
        (ImportDiagnosticAggregator aggregator, CollectingDiagnosticsSink sink, _) = NewAggregator();
        KeyValuePair<string, string>[] first = [new("count", "3"), new("page", "page 1")];
        KeyValuePair<string, string>[] second = [new("count", "9"), new("page", "page 1")];

        aggregator.Report(s_withArgument, first);
        aggregator.Report(s_withArgument, second);
        aggregator.Complete();

        Diagnostic only = sink.Diagnostics.Single();
        Assert.AreEqual("3 glyphs on page 1 have no Unicode mapping.", only.Message);
        Assert.AreEqual(2, only.Occurrences);
        CollectionAssert.AreEqual(first, only.Arguments.ToArray());
    }

    [TestMethod]
    public void Complete_SameCodeOnTwoPages_IsReportedOncePerPage()
    {
        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink);
        var page1 = new ImportDiagnosticAggregator(reporter, "page:1");
        var page2 = new ImportDiagnosticAggregator(reporter, "page:2");

        page1.Report(DiagnosticDescriptors.PdfUnmappedGlyphs);
        page2.Report(DiagnosticDescriptors.PdfUnmappedGlyphs, count: 2);
        page1.Complete();
        page2.Complete();

        CollectionAssert.AreEqual(s_oneAndTwo, sink.Diagnostics.Select(static d => d.Occurrences).ToArray());
        DiagnosticSummaryEntry entry = reporter.Complete().Entries.Single();
        Assert.AreEqual(3, entry.Count);
    }

    [TestMethod]
    public void Complete_Location_IsCopiedToTheDiagnostic()
    {
        var location = new DiagnosticLocation(PageIndex: 4);
        (ImportDiagnosticAggregator aggregator, CollectingDiagnosticsSink sink, _) = NewAggregator("page:5", location: location);

        aggregator.Report(DiagnosticDescriptors.PdfUnmappedGlyphs);
        aggregator.Complete();

        Assert.AreEqual(location, sink.Diagnostics.Single().Location);
    }

    [TestMethod]
    public void Report_NothingRaised_DeliversNothing()
    {
        (ImportDiagnosticAggregator aggregator, CollectingDiagnosticsSink sink, _) = NewAggregator();

        IReadOnlyDictionary<string, int> counts = aggregator.Complete();

        Assert.IsEmpty(counts);
        Assert.AreEqual(0, sink.Count);
    }

    [TestMethod]
    public void Counts_BeforeComplete_ShowTheTotalsSoFar()
    {
        (ImportDiagnosticAggregator aggregator, _, _) = NewAggregator();

        aggregator.Report(DiagnosticDescriptors.PdfUnmappedGlyphs, count: 5);

        Assert.AreEqual(5, aggregator.Counts["PS3109"]);
        Assert.AreEqual(0, aggregator.GetCount(DiagnosticCode.Parse("PS3101")));
        Assert.IsFalse(aggregator.IsCompleted);
    }

    [TestMethod]
    public void Complete_Twice_DeliversOnceAndReturnsTheSameCounts()
    {
        (ImportDiagnosticAggregator aggregator, CollectingDiagnosticsSink sink, _) = NewAggregator();
        aggregator.Report(DiagnosticDescriptors.PdfUnmappedGlyphs);

        IReadOnlyDictionary<string, int> first = aggregator.Complete();
        IReadOnlyDictionary<string, int> second = aggregator.Complete();

        Assert.AreSame(first, second);
        Assert.AreEqual(1, sink.Count);
        Assert.IsTrue(aggregator.IsCompleted);
    }

    [TestMethod]
    public void Report_AfterComplete_Throws()
    {
        (ImportDiagnosticAggregator aggregator, _, _) = NewAggregator();
        aggregator.Complete();

        Assert.ThrowsExactly<InvalidOperationException>(() => aggregator.Report(DiagnosticDescriptors.PdfUnmappedGlyphs));
    }

    [TestMethod]
    public void Complete_SuppressedCode_IsStillCounted()
    {
        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink, suppressed: [DiagnosticCode.Parse("PS3109")]);
        (ImportDiagnosticAggregator aggregator, _, _) = NewAggregator(reporter: reporter);

        aggregator.Report(DiagnosticDescriptors.PdfUnmappedGlyphs, count: 7);
        IReadOnlyDictionary<string, int> counts = aggregator.Complete();

        Assert.AreEqual(7, counts["PS3109"]);
        Assert.AreEqual(0, sink.Count);
    }

    [TestMethod]
    public void Report_CountNearTheLimit_Saturates()
    {
        (ImportDiagnosticAggregator aggregator, _, _) = NewAggregator();

        aggregator.Report(DiagnosticDescriptors.PdfUnmappedGlyphs, count: int.MaxValue - 1);
        aggregator.Report(DiagnosticDescriptors.PdfUnmappedGlyphs, count: 5);

        Assert.AreEqual(int.MaxValue, aggregator.GetCount(DiagnosticCode.Parse("PS3109")));
    }

    [TestMethod]
    public void Arguments_Invalid_Throw()
    {
        (ImportDiagnosticAggregator aggregator, _, DiagnosticsReporter reporter) = NewAggregator();

        Assert.ThrowsExactly<ArgumentNullException>(() => aggregator.Report(null!));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => aggregator.Report(DiagnosticDescriptors.PdfUnmappedGlyphs, count: 0));
        Assert.ThrowsExactly<ArgumentNullException>(() => new ImportDiagnosticAggregator(null!, "page:1"));
        Assert.ThrowsExactly<ArgumentNullException>(() => new ImportDiagnosticAggregator(reporter, null!));
        Assert.ThrowsExactly<ArgumentException>(() => new ImportDiagnosticAggregator(reporter, string.Empty));
    }

    [TestMethod]
    public void Counts_FeedAnImportReport()
    {
        (ImportDiagnosticAggregator aggregator, _, _) = NewAggregator();
        aggregator.Report(DiagnosticDescriptors.PdfUnmappedGlyphs, count: 4);
        aggregator.Report(DiagnosticDescriptors.PdfFontSubstituted);

        var report = new ImportReport(ImportSourceKind.Pdf, [], [], aggregator.Complete());

        CollectionAssert.AreEqual(s_twoCodes, report.DiagnosticCounts.Keys.ToArray());
        CollectionAssert.AreEqual(s_oneAndFour, report.DiagnosticCounts.Values.ToArray());
    }
}
