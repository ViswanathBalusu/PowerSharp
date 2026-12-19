// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Conversion.Tests.Traversal;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Conversion.Tests.Text;

/// <summary>
/// Tests of the fast path of <see cref="PresentationText"/> (T34.07.06, FR-LOW-127, TR-LOW-005): when it is tried, that it never answers
/// options that only the model can answer, and the fallback to the model path with PS3406, with suppliers of the tests' own; then the
/// scanner of chapter 21 itself (<see cref="FastTextExtractor.Connected"/>): packages of a text corpus are written with the independent
/// OPC builder and their text read with the fast path is compared with the text of the same deck built as a model and read with the model
/// path (<c>PresentationText.ExtractWith</c>), and with texts written out by hand.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LOW-127")]
[Requirement("TR-LOW-005")]
public sealed class FastPathParityTests
{
    // Options that the scanner can answer: no master, layout or comment text, no tables, no SmartArt, document order; hidden slides are kept.
    private static readonly TextExtractionOptions s_scannable = new(IncludeMasterText: false, IncludeLayoutText: false, IncludeTables: false, IncludeSmartArt: false, IncludeComments: false);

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
    public void TheDefaultOptions_NeedTheModel_BecauseOfTheMasterAndLayoutDrawingChecksSmartArtTablesAndCommentAuthors()
    {
        ModelNeeds expected = ModelNeeds.MasterText | ModelNeeds.LayoutText | ModelNeeds.SmartArt | ModelNeeds.Tables | ModelNeeds.CommentText;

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
        Assert.AreEqual(ModelNeeds.CommentText, FastTextExtractor.GetModelNeeds(s_scannable with { IncludeComments = true }));
    }

    [TestMethod]
    public void OptionsThatOnlyChooseWhatToWrite_DoNotNeedTheModel()
    {
        TextExtractionOptions options = s_scannable with { IncludeNotes = false, NormalizeToNfc = true };

        Assert.AreEqual(ModelNeeds.None, FastTextExtractor.GetModelNeeds(options));
    }

    [TestMethod]
    public void LeavingOutHiddenSlides_NeedsNothingFromTheModel_BecauseTheScannerReportsTheShowAttribute()
    {
        Assert.AreEqual(ModelNeeds.None, FastTextExtractor.GetModelNeeds(s_scannable with { IncludeHidden = false }));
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
    public void TheConnectedScanner_DeclinesAnInputThatIsNotAPptx_WithPs3406()
    {
        var sink = new CollectingDiagnosticsSink();

        PresentationText? result = FastTextExtractor.TryExtract(new MemoryStream([1]), s_scannable, Load(sink));

        Assert.IsNotNull(FastTextExtractor.Connected);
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

    // The input is no package, so a load fails with CorruptDocumentException (or FeatureNotSupportedException for a format without a reader): the tests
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

    // ---- The scanner against the model path on the text corpus ----

    private static void AssertSequence<T>(IEnumerable<T> actual, params T[] expected)
    {
        T[] values = [.. actual];
        Assert.IsTrue(expected.SequenceEqual(values), "Expected [" + string.Join(", ", expected) + "] but was [" + string.Join(", ", values) + "].");
    }

    private static ShapeSpec Group(params ShapeSpec[] children)
    {
        return new ShapeSpec(null, Children: children);
    }

    private static DeckSpec OneSlide(IReadOnlyList<ShapeSpec> shapes, IReadOnlyList<ShapeSpec>? notes = null)
    {
        return new DeckSpec([new SlideSpec(shapes, Notes: notes)]);
    }

    // Reads the deck with the fast path, checks that nothing took the fallback, and checks that the model path reads the same deck to the same text,
    // the same JSON (ids, numbers, hidden flags, hashes) and the same prompt text.
    private static PresentationText AssertParity(DeckSpec deck, TextExtractionOptions? options = null, IReadOnlyList<long>? slideIds = null)
    {
        options ??= s_scannable;
        var sink = new CollectingDiagnosticsSink();

        var fast = PresentationText.Extract(new MemoryStream(FastPathDeck.ToPackage(deck, slideIds)), options, Load(sink));

        Assert.AreEqual(0, CountFastPathDiagnostics(sink), "The fast path was not used.");
        (Presentation presentation, TraversalSources sources) = FastPathDeck.ToModel(deck);
        var model = PresentationText.ExtractWith(presentation, options, sources);
        Assert.AreEqual(model.ToJson(), fast.ToJson());
        Assert.AreEqual(model.ToPromptText(), fast.ToPromptText());
        return fast;
    }

    [TestMethod]
    public void ATitleAndABody_AreReadAsTheModelReadsThem()
    {
        DeckSpec deck = OneSlide([FastPathDeck.Text(PlaceholderType.Title, "Hello"), FastPathDeck.Text(PlaceholderType.Body, "first", "second")]);

        PresentationText text = AssertParity(deck);

        Assert.HasCount(1, text.Slides);
        SlideText slide = text.Slides[0];
        Assert.AreEqual("Hello\nfirst\nsecond", slide.Text);
        Assert.AreEqual(0, slide.Index);
        Assert.AreEqual(1, slide.Number);
        Assert.AreEqual(256u, slide.SlideId);
        Assert.IsFalse(slide.Hidden);
        Assert.AreEqual(string.Empty, slide.NotesText);
        Assert.AreEqual(string.Empty, slide.MasterText);
        Assert.AreEqual(string.Empty, slide.LayoutText);
        Assert.AreEqual(string.Empty, slide.CommentsText);
    }

    [TestMethod]
    public void EmptyParagraphs_AreKeptInsideAShapeAndBetweenShapes_AndShapesWithoutCharactersAreSkipped()
    {
        // Shape 1 starts with an empty paragraph and shape 2 ends with one; the shape of two empty paragraphs and the one without a text body add nothing.
        DeckSpec deck = OneSlide([
            FastPathDeck.Text(string.Empty, "lead"),
            FastPathDeck.Text("tail", string.Empty),
            FastPathDeck.Text(string.Empty, string.Empty),
            new ShapeSpec(null),
            FastPathDeck.Text("next"),
            FastPathDeck.Text("last", string.Empty, string.Empty)]);

        PresentationText text = AssertParity(deck);

        // The paragraphs of a shape are joined by LF whether or not they are empty; only the end of the slide text loses its LF.
        Assert.AreEqual("\nlead\ntail\n\nnext\nlast", text.Slides[0].Text);
    }

    [TestMethod]
    public void RunsLineBreaksAndFields_AreConcatenatedPerParagraph()
    {
        var first = ParaSpec.Of(new RunPiece("a"), new BreakPiece(), new RunPiece("b"), new FieldPiece("7"));
        var second = ParaSpec.Of("c", "d");
        DeckSpec deck = OneSlide([new ShapeSpec([first, second, ParaSpec.Of(new BreakPiece())])]);

        PresentationText text = AssertParity(deck);

        Assert.AreEqual("a\nb7\ncd", text.Slides[0].Text);
    }

    [TestMethod]
    public void MarkupCharactersInText_AreKeptAsTheyAre()
    {
        DeckSpec deck = OneSlide([FastPathDeck.Text("R&D <b> \"quoted\" it's")]);

        PresentationText text = AssertParity(deck);

        Assert.AreEqual("R&D <b> \"quoted\" it's", text.Slides[0].Text);
    }

    [TestMethod]
    public void ShapesInGroups_AreVisitedInZOrderAndDepthFirst()
    {
        DeckSpec deck = OneSlide([
            FastPathDeck.Text("A"),
            Group(FastPathDeck.Text("B"), Group(FastPathDeck.Text("C")), FastPathDeck.Text("D")),
            FastPathDeck.Text("E")]);

        PresentationText text = AssertParity(deck);

        Assert.AreEqual("A\nB\nC\nD\nE", text.Slides[0].Text);
    }

    [TestMethod]
    public void ATableOfOneCell_IsLeftOutLikeAnyOtherTable_AndShapesAroundItAreKept()
    {
        var table = new ShapeSpec([ParaSpec.Of("cell")], Table: true);
        DeckSpec deck = OneSlide([FastPathDeck.Text("before"), table, FastPathDeck.Text("after")]);

        PresentationText text = AssertParity(deck);

        Assert.AreEqual("before\nafter", text.Slides[0].Text);
    }

    [TestMethod]
    public void TwoAdjacentShapesWithTheSameId_AreTwoShapes()
    {
        DeckSpec deck = OneSlide([FastPathDeck.Text("x") with { Id = 5 }, FastPathDeck.Text("y") with { Id = 5 }, FastPathDeck.Text(string.Empty, "z") with { Id = 5 }]);

        PresentationText text = AssertParity(deck);

        Assert.AreEqual("x\ny\n\nz", text.Slides[0].Text);
    }

    [TestMethod]
    public void NotesText_IsTheTextOfTheBodyPlaceholders_AndOtherPlaceholdersOfTheNotesSlideAreNotPartOfIt()
    {
        var deck = new DeckSpec([
            new SlideSpec([FastPathDeck.Text("one")], Notes: [FastPathDeck.Text(PlaceholderType.SlideImage, "image"), FastPathDeck.Text(PlaceholderType.Body, "note one", "note two", string.Empty), FastPathDeck.Text(PlaceholderType.Footer, "footer")]),
            new SlideSpec([FastPathDeck.Text("two")]),
            new SlideSpec([FastPathDeck.Text("three")], Notes: [FastPathDeck.Text(PlaceholderType.Body, "a", string.Empty), FastPathDeck.Text(PlaceholderType.Body, "b")]),
        ]);

        PresentationText text = AssertParity(deck);

        Assert.AreEqual("note one\nnote two", text.Slides[0].NotesText);
        Assert.AreEqual(string.Empty, text.Slides[1].NotesText);
        Assert.AreEqual("a\n\nb", text.Slides[2].NotesText);
    }

    [TestMethod]
    public void WithoutNotes_TheNotesTextIsEmpty()
    {
        DeckSpec deck = OneSlide([FastPathDeck.Text("body")], [FastPathDeck.Text(PlaceholderType.Body, "note")]);

        PresentationText text = AssertParity(deck, s_scannable with { IncludeNotes = false });

        Assert.AreEqual(string.Empty, text.Slides[0].NotesText);
    }

    [TestMethod]
    public void HiddenSlides_AreKeptOrLeftOutWithTheirOriginalIndexNumberAndId()
    {
        var deck = new DeckSpec(
            [
                new SlideSpec([FastPathDeck.Text("a")]),
                new SlideSpec([FastPathDeck.Text("b")], Hidden: true),
                new SlideSpec([FastPathDeck.Text("c")]),
            ],
            FirstSlideNumber: 5);

        PresentationText kept = AssertParity(deck);
        PresentationText left = AssertParity(deck, s_scannable with { IncludeHidden = false });

        AssertSequence(kept.Slides.Select(static s => s.Number), 5, 6, 7);
        AssertSequence(kept.Slides.Select(static s => s.Hidden), false, true, false);
        AssertSequence(left.Slides.Select(static s => s.Index), 0, 2);
        AssertSequence(left.Slides.Select(static s => s.Number), 5, 7);
        AssertSequence(left.Slides.Select(static s => s.SlideId), 256u, 258u);
    }

    [TestMethod]
    public void TheDeckTitleAndNfcNormalization_AreAppliedAsTheModelPathAppliesThem()
    {
        // "cafe" with a combining acute accent and trailing spaces on two lines; NFC makes the first line "caf\u00e9".
        var deck = new DeckSpec([new SlideSpec([FastPathDeck.Text("cafe\u0301  ", "line two   ")])], Title: "Re\u0301sume\u0301");

        PresentationText text = AssertParity(deck, s_scannable with { NormalizeToNfc = true });

        Assert.AreEqual("caf\u00e9\nline two", text.Slides[0].Text);
        StringAssert.Contains(text.ToPromptText(), "R\u00e9sum\u00e9");
    }

    [TestMethod]
    public void ADeckWithoutSlides_HasNoSlides()
    {
        PresentationText text = AssertParity(new DeckSpec([], Title: "Empty"));

        Assert.HasCount(0, text.Slides);
    }

    [TestMethod]
    public void ASlideWithoutUsableIds_ReceivesTheIdsTheModelGivesRepairedSlides()
    {
        // 300 is kept, the slide without an id and the duplicate of 300 take the next ids after the largest one in list order, 256 is kept.
        var deck = new DeckSpec([new SlideSpec([FastPathDeck.Text("a")]), new SlideSpec([FastPathDeck.Text("b")]), new SlideSpec([FastPathDeck.Text("c")]), new SlideSpec([FastPathDeck.Text("d")])]);
        var sink = new CollectingDiagnosticsSink();

        var text = PresentationText.Extract(new MemoryStream(FastPathDeck.ToPackage(deck, [300, 0, 300, 256])), s_scannable, Load(sink));

        Assert.AreEqual(0, CountFastPathDiagnostics(sink));
        AssertSequence(text.Slides.Select(static s => s.SlideId), 300u, 301u, 302u, 256u);
    }

    [TestMethod]
    public void SlideIdsOutsideTheRange_AreRepairedInListOrder()
    {
        // 100 is below the smallest slide id and 2147483648 is above the largest: both are replaced after 256 is reserved.
        var deck = new DeckSpec([new SlideSpec([FastPathDeck.Text("a")]), new SlideSpec([FastPathDeck.Text("b")]), new SlideSpec([FastPathDeck.Text("c")])]);

        var text = PresentationText.Extract(new MemoryStream(FastPathDeck.ToPackage(deck, [100, 256, 2147483648])), s_scannable, Load(new CollectingDiagnosticsSink()));

        AssertSequence(text.Slides.Select(static s => s.SlideId), 257u, 256u, 258u);
    }

    [TestMethod]
    public void AFile_IsReadWithTheFastPathToo()
    {
        DeckSpec deck = OneSlide([FastPathDeck.Text("from a file")]);
        string path = Path.Combine(Path.GetTempPath(), "powersharp-fastpath-" + Guid.NewGuid().ToString("N") + ".pptx");
        File.WriteAllBytes(path, FastPathDeck.ToPackage(deck));
        try
        {
            var sink = new CollectingDiagnosticsSink();

            var text = PresentationText.Extract(path, s_scannable, Load(sink));

            Assert.AreEqual(0, CountFastPathDiagnostics(sink));
            Assert.AreEqual("from a file", text.Slides[0].Text);
        }
        finally
        {
            File.Delete(path);
        }
    }

    // ---- What the scanner declines ----

    [TestMethod]
    public void WhenCommentsAreAsked_TheModelAnswers_BecauseTheScannerKnowsNoAuthorNames()
    {
        var sink = new CollectingDiagnosticsSink();
        var stream = new TrackingStream(FastPathDeck.ToPackage(OneSlide([FastPathDeck.Text("x")])));

        PresentationText? result = FastTextExtractor.TryExtract(stream, s_scannable with { IncludeComments = true }, Load(sink));

        Assert.IsNull(result);
        Assert.AreEqual(1, CountFastPathDiagnostics(sink));
        Assert.AreEqual(0, stream.BytesRead);
    }

    [TestMethod]
    public void AStreamThatCannotSeek_IsDeclinedUnread_SoThatTheModelPathCanReadIt()
    {
        var sink = new CollectingDiagnosticsSink();
        var stream = new NonSeekableStream(FastPathDeck.ToPackage(OneSlide([FastPathDeck.Text("x")])));

        PresentationText? result = FastTextExtractor.TryExtract(stream, s_scannable, Load(sink));

        Assert.IsNull(result);
        Assert.AreEqual(1, CountFastPathDiagnostics(sink));
        Assert.AreEqual(0, stream.BytesRead);
    }

    [TestMethod]
    public void APackageThatIsNotAPresentation_IsDeclined_AndTheStreamIsLeftWhereItWas()
    {
        const string WordType = "application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml";
        byte[] word = new Testing.Builders.OpcBuilder()
            .AddPackageRelationship("http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument", "word/document.xml")
            .AddPart("/word/document.xml", WordType, "<w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"><w:body/></w:document>")
            .Build();
        byte[] bytes = [.. new byte[] { 9, 9, 9 }, .. word];
        var stream = new MemoryStream(bytes) { Position = 3 };
        var sink = new CollectingDiagnosticsSink();

        PresentationText? result = FastTextExtractor.TryExtract(stream, s_scannable, Load(sink));

        Assert.IsNull(result);
        Assert.AreEqual(1, CountFastPathDiagnostics(sink));
        Assert.AreEqual(3L, stream.Position);
    }

    [TestMethod]
    public void AShapeWithTwoTextBodies_IsNotJoinedByTheScanner_AndTheStreamIsLeftAtItsStart()
    {
        DeckSpec deck = OneSlide([FastPathDeck.Text("one") with { SecondBody = true }]);
        var stream = new MemoryStream(FastPathDeck.ToPackage(deck));

        PresentationText? result = ScannerTextSource.Read(stream, s_scannable, load: null);

        Assert.IsNull(result);
        Assert.AreEqual(0L, stream.Position);
    }

    // ---- Streams for the tests ----

    // A stream that counts what is read from it.
    private sealed class TrackingStream(byte[] content) : MemoryStream(content)
    {
        public int BytesRead { get; private set; }

        public override int Read(byte[] buffer, int offset, int count)
        {
            int read = base.Read(buffer, offset, count);
            BytesRead += read;
            return read;
        }

        public override int Read(Span<byte> buffer)
        {
            int read = base.Read(buffer);
            BytesRead += read;
            return read;
        }
    }

    // A stream that cannot seek and counts what is read from it.
    private sealed class NonSeekableStream(byte[] content) : MemoryStream(content)
    {
        public int BytesRead { get; private set; }

        public override bool CanSeek => false;

        public override int Read(byte[] buffer, int offset, int count)
        {
            int read = base.Read(buffer, offset, count);
            BytesRead += read;
            return read;
        }

        public override int Read(Span<byte> buffer)
        {
            int read = base.Read(buffer);
            BytesRead += read;
            return read;
        }
    }
}
