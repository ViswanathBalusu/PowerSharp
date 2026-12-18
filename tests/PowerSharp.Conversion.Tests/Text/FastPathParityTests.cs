// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Conversion.Tests.Traversal;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Conversion.Tests.Text;

/// <summary>
/// Tests of the fast path of <see cref="PresentationText"/> (T34.07.06, FR-LOW-127, TR-LOW-005): when it is tried, that it never answers
/// options that only the model can answer, and the fallback to the model path with PS3406. The scanner of chapter 21 is internal to
/// <c>PowerSharp</c> and not reachable from this assembly, so <see cref="FastTextExtractor.Connected"/> is empty and no test compares the
/// text of the two paths: the tests stand in for the scanner with a supplier of their own, which proves the decision logic that will
/// surround the scanner. The comparison on the text corpus is the task that connects the scanner.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LOW-127")]
[Requirement("TR-LOW-005")]
public sealed class FastPathParityTests
{
    // Options that the scanner can answer: no master or layout text, no tables, no SmartArt, hidden slides kept, document order.
    private static readonly TextExtractionOptions s_scannable = new(IncludeMasterText: false, IncludeLayoutText: false, IncludeTables: false, IncludeSmartArt: false);

    private static PresentationText SupplierResult()
    {
        return PresentationText.Create([new SlideText(0, 1, 256, false, "from the scanner", string.Empty, string.Empty, string.Empty, string.Empty, "h")], "t", nfc: false);
    }

    private static LoadOptions Load(CollectingDiagnosticsSink sink)
    {
        return new LoadOptions { Diagnostics = new DiagnosticsOptions { Sink = sink } };
    }

    private static int CountFastPathDiagnostics(CollectingDiagnosticsSink sink)
    {
        return sink.Diagnostics.Count(d => d.Code.Value == "PS3406");
    }

    // ---- What needs the model ----

    [TestMethod]
    public void TheScannableOptions_NeedNothingFromTheModel()
    {
        Assert.AreEqual(ModelNeeds.None, FastTextExtractor.GetModelNeeds(s_scannable));
    }

    [TestMethod]
    public void TheDefaultOptions_NeedTheModel_BecauseOfTheMasterAndLayoutDrawingChecksSmartArtAndTables()
    {
        ModelNeeds expected = ModelNeeds.MasterText | ModelNeeds.LayoutText | ModelNeeds.SmartArt | ModelNeeds.Tables;

        Assert.AreEqual(expected, FastTextExtractor.GetModelNeeds(new TextExtractionOptions()));
    }

    [TestMethod]
    public void EachOptionThatNeedsTheModelIsNamedByItsOwnReason()
    {
        Assert.AreEqual(ModelNeeds.ReadingOrder, FastTextExtractor.GetModelNeeds(s_scannable with { Arrangement = TextArrangement.ReadingOrder }));
        Assert.AreEqual(ModelNeeds.ChartText, FastTextExtractor.GetModelNeeds(s_scannable with { IncludeChartText = true }));
        Assert.AreEqual(ModelNeeds.MasterText, FastTextExtractor.GetModelNeeds(s_scannable with { IncludeMasterText = true }));
        Assert.AreEqual(ModelNeeds.LayoutText, FastTextExtractor.GetModelNeeds(s_scannable with { IncludeLayoutText = true }));
        Assert.AreEqual(ModelNeeds.AltText, FastTextExtractor.GetModelNeeds(s_scannable with { IncludeAltText = true }));
        Assert.AreEqual(ModelNeeds.SmartArt, FastTextExtractor.GetModelNeeds(s_scannable with { IncludeSmartArt = true }));
        Assert.AreEqual(ModelNeeds.Tables, FastTextExtractor.GetModelNeeds(s_scannable with { IncludeTables = true }));
        Assert.AreEqual(ModelNeeds.HiddenSlideFilter, FastTextExtractor.GetModelNeeds(s_scannable with { IncludeHidden = false }));
    }

    [TestMethod]
    public void OptionsThatOnlyChooseWhatToWrite_DoNotNeedTheModel()
    {
        TextExtractionOptions options = s_scannable with { IncludeNotes = false, IncludeComments = false, NormalizeToNfc = true };

        Assert.AreEqual(ModelNeeds.None, FastTextExtractor.GetModelNeeds(options));
    }

    // ---- When the fast path is tried ----

    [TestMethod]
    public void WhenTheOptionsAllowIt_TheSupplierAnswers_AndNothingIsReported()
    {
        var sink = new CollectingDiagnosticsSink();
        int calls = 0;

        PresentationText? result = FastTextExtractor.TryExtract(new MemoryStream([1, 2, 3]), s_scannable, Load(sink), (_, _, _) =>
        {
            calls++;
            return SupplierResult();
        });

        Assert.IsNotNull(result);
        Assert.AreEqual("from the scanner", result.Slides[0].Text);
        Assert.AreEqual(1, calls);
        Assert.AreEqual(0, CountFastPathDiagnostics(sink));
    }

    [TestMethod]
    public void TheSupplierGetsTheStreamTheCallerGaveAndTheOptionsAndLoadOptions()
    {
        var sink = new CollectingDiagnosticsSink();
        var stream = new MemoryStream([1, 2, 3]);
        LoadOptions load = Load(sink);
        Stream? seenStream = null;
        TextExtractionOptions? seenOptions = null;
        LoadOptions? seenLoad = null;

        _ = FastTextExtractor.TryExtract(stream, s_scannable, load, (s, o, l) =>
        {
            seenStream = s;
            seenOptions = o;
            seenLoad = l;
            return SupplierResult();
        });

        Assert.AreSame(stream, seenStream);
        Assert.AreSame(s_scannable, seenOptions);
        Assert.AreSame(load, seenLoad);
    }

    [TestMethod]
    public void WhenAnOptionNeedsTheModel_TheSupplierIsNotCalled_AndPs3406IsReportedOnce()
    {
        var sink = new CollectingDiagnosticsSink();
        int calls = 0;

        PresentationText? result = FastTextExtractor.TryExtract(new MemoryStream([1]), s_scannable with { IncludeChartText = true }, Load(sink), (_, _, _) =>
        {
            calls++;
            return SupplierResult();
        });

        Assert.IsNull(result);
        Assert.AreEqual(0, calls);
        Assert.AreEqual(1, CountFastPathDiagnostics(sink));
        Diagnostic reported = sink.Diagnostics.Single(d => d.Code.Value == "PS3406");
        Assert.AreEqual(DiagnosticSeverity.Info, reported.Severity);
        Assert.AreEqual("Options required the model; the fast path was not used.", reported.Message);
    }

    [TestMethod]
    public void WhenTheCallerForbidsTheFastPath_TheSupplierIsNotCalled_AndNothingIsReported()
    {
        var sink = new CollectingDiagnosticsSink();
        int calls = 0;

        PresentationText? result = FastTextExtractor.TryExtract(new MemoryStream([1]), s_scannable with { AllowFastPath = false }, Load(sink), (_, _, _) =>
        {
            calls++;
            return SupplierResult();
        });

        Assert.IsNull(result);
        Assert.AreEqual(0, calls);
        Assert.AreEqual(0, CountFastPathDiagnostics(sink));
    }

    [TestMethod]
    public void WhenTheSupplierDeclinesTheInput_TheFallbackIsReported()
    {
        var sink = new CollectingDiagnosticsSink();

        PresentationText? result = FastTextExtractor.TryExtract(new MemoryStream([1]), s_scannable, Load(sink), (_, _, _) => null);

        Assert.IsNull(result);
        Assert.AreEqual(1, CountFastPathDiagnostics(sink));
    }

    [TestMethod]
    public void WithoutAConnectedScanner_EveryInputTakesTheFallbackWithPs3406()
    {
        var sink = new CollectingDiagnosticsSink();

        PresentationText? result = FastTextExtractor.TryExtract(new MemoryStream([1]), s_scannable, Load(sink));

        Assert.IsNull(FastTextExtractor.Connected);
        Assert.IsNull(result);
        Assert.AreEqual(1, CountFastPathDiagnostics(sink));
    }

    [TestMethod]
    public void WithoutLoadOptions_TheFallbackReportsToTheDefaultDiagnosticsAndDoesNotFail()
    {
        Assert.IsNull(FastTextExtractor.TryExtract(new MemoryStream([1]), s_scannable, load: null));
    }

    [TestMethod]
    public void ASinkThatAbortsOnInfo_StopsTheExtractionAtTheFallback()
    {
        var load = new LoadOptions { Diagnostics = new DiagnosticsOptions { Sink = new CollectingDiagnosticsSink(), AbortAt = DiagnosticSeverity.Info } };

        _ = Assert.Throws<DiagnosticAbortedException>(() => FastTextExtractor.TryExtract(new MemoryStream([1]), s_scannable, load));
    }

    // ---- Paths ----

    [TestMethod]
    public void ForAPath_TheSupplierGetsAnOpenReadableStreamOfTheFile()
    {
        string path = Path.Combine(Path.GetTempPath(), "powersharp-fastpath-" + Guid.NewGuid().ToString("N") + ".bin");
        File.WriteAllBytes(path, [7, 8, 9]);
        try
        {
            byte[]? seen = null;

            PresentationText? result = FastTextExtractor.TryExtract(path, s_scannable, load: null, (stream, _, _) =>
            {
                using var copy = new MemoryStream();
                stream.CopyTo(copy);
                seen = copy.ToArray();
                return SupplierResult();
            });

            Assert.IsNotNull(result);
            CollectionAssert.AreEqual(new byte[] { 7, 8, 9 }, seen);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [TestMethod]
    public void ForAPath_WhenAnOptionNeedsTheModel_TheFileIsNotOpened()
    {
        var sink = new CollectingDiagnosticsSink();
        string missing = Path.Combine(Path.GetTempPath(), "powersharp-fastpath-missing-" + Guid.NewGuid().ToString("N") + ".pptx");

        PresentationText? result = FastTextExtractor.TryExtract(missing, new TextExtractionOptions(), Load(sink), (_, _, _) => SupplierResult());

        Assert.IsNull(result);
        Assert.AreEqual(1, CountFastPathDiagnostics(sink));
    }

    // ---- Through the public entry points ----

    // No format reader is registered yet (E21), so a load fails with FeatureNotSupportedException or CorruptDocumentException: the tests
    // use that failure as the proof that the model path ran, and look at what was reported before it.
    private static readonly byte[] s_notADeck = [0x50, 0x4B, 0x03, 0x04, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];

    [TestMethod]
    public void ExtractFromAStream_FallsBackToTheModel_AndReportsPs3406BeforeTheLoad()
    {
        var sink = new CollectingDiagnosticsSink();

        _ = Assert.Throws<PowerSharpException>(() => PresentationText.Extract(new MemoryStream(s_notADeck), s_scannable, Load(sink)));

        Assert.AreEqual(1, CountFastPathDiagnostics(sink));
        Assert.AreEqual("PS3406", sink.Diagnostics[0].Code.Value);
    }

    [TestMethod]
    public void ExtractFromAStream_WithTheFastPathForbidden_ReportsNothingAndEntersTheModelPath()
    {
        var sink = new CollectingDiagnosticsSink();

        _ = Assert.Throws<PowerSharpException>(() => PresentationText.Extract(new MemoryStream(s_notADeck), s_scannable with { AllowFastPath = false }, Load(sink)));

        Assert.AreEqual(0, CountFastPathDiagnostics(sink));
    }

    [TestMethod]
    public void ExtractFromAPath_FallsBackToTheModel_AndReportsPs3406()
    {
        string path = Path.Combine(Path.GetTempPath(), "powersharp-fastpath-" + Guid.NewGuid().ToString("N") + ".pptx");
        File.WriteAllBytes(path, s_notADeck);
        try
        {
            var sink = new CollectingDiagnosticsSink();

            _ = Assert.Throws<PowerSharpException>(() => PresentationText.Extract(path, new TextExtractionOptions(), Load(sink)));

            Assert.AreEqual(1, CountFastPathDiagnostics(sink));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [TestMethod]
    public void ExtractFromALoadedPresentation_UsesTheModelPath()
    {
        Presentation presentation = TraversalDeck.NewPresentation();
        _ = TraversalDeck.AddSlide(presentation);

        var text = PresentationText.Extract(presentation, s_scannable);

        Assert.HasCount(1, text.Slides);
    }
}
