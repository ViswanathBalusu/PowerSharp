// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Xml;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Tests.Formats.Pptx.Text;

namespace PowerSharp.Tests.RichText;

/// <summary>
/// Tests of the text limits of spec 11 section 8.2 (T11.25.01, FR-TXT-340, FR-TXT-342): the six limits are registered with their names and defaults,
/// and every one that the model and the reader enforce fails with <see cref="ResourceLimitExceededException"/> and a PS1111 diagnostic that names the
/// limit before anything changes. The expected numbers are the ones of the table of section 8.2, written out here and not taken from the code.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-340")]
[Requirement("FR-TXT-342")]
public sealed class TextLimitTests
{
    private const int ParagraphLimit = 100_000;
    private const int ItemLimit = 100_000;
    private const int RunLimit = 1_048_576;
    private const long TotalLimit = 268_435_456;

    // ---- Fixtures ----------------------------------------------------------------------------------------------------------------------

    private static (Presentation Presentation, TextBody Body, RecordingDiagnosticsSink Sink) Attach(TextBody body)
    {
        var presentation = new Presentation();
        var sink = new RecordingDiagnosticsSink();
        presentation.EditDiagnostics = new DiagnosticsReporter(sink);
        var hosts = new TextHostCollection(presentation);
        TextHost host = hosts.Add(new TextHost());
        host.SetBody(body);
        body.MarkLayoutClean();
        return (presentation, body, sink);
    }

    private static TextBody BodyWithParagraphs(int count)
    {
        var body = new TextBody();
        for (int i = 1; i < count; i++)
        {
            _ = body.AddParagraph(new Paragraph());
        }

        return body;
    }

    private static Paragraph ParagraphWithBreaks(int count)
    {
        var paragraph = new Paragraph();
        for (int i = 0; i < count; i++)
        {
            _ = paragraph.AppendLineBreak();
        }

        return paragraph;
    }

    // The exception and the one PS1111 that the sink holds say the same thing about the limit.
    private static void AssertLimitFailure(ResourceLimitExceededException exception, RecordingDiagnosticsSink sink, string limit, long configured, long observed)
    {
        Assert.AreEqual(limit, exception.LimitId.Name);
        Assert.AreEqual(configured, exception.ConfiguredValue);
        Assert.AreEqual(observed, exception.ObservedValue);
        AssertLimitDiagnostic(sink.Only("PS1111"), limit, configured, observed);
    }

    private static void AssertLimitDiagnostic(Diagnostic diagnostic, string limit, long configured, long observed)
    {
        Assert.AreEqual(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.AreEqual(limit, Argument(diagnostic, "limit"));
        Assert.AreEqual(configured.ToString(CultureInfo.InvariantCulture), Argument(diagnostic, "configured"));
        Assert.AreEqual(observed.ToString(CultureInfo.InvariantCulture), Argument(diagnostic, "observed"));
        StringAssert.Contains(diagnostic.Message, limit, StringComparison.Ordinal);
    }

    private static string? Argument(Diagnostic diagnostic, string name)
    {
        return diagnostic.Arguments.Where(a => a.Key == name).Select(a => a.Value).FirstOrDefault();
    }

    // ---- Registration -------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void TheSixLimits_AreRegisteredWithTheNamesAndDefaultsOfTheSpecTable()
    {
        (string Name, long Default)[] expected =
        [
            ("Text.MaxParagraphsPerBody", 100_000),
            ("Text.MaxItemsPerParagraph", 100_000),
            ("Text.MaxRunLength", 1_048_576),
            ("Text.MaxTotalLength", 268_435_456),
            ("Text.RegexTimeoutCap", 10_000),
            ("Text.MaxMatches", 100_000),
        ];

        CollectionAssert.AreEqual(
            expected.Select(e => e.Name).ToArray(),
            TextLimits.All.Select(l => l.Id.Name).ToArray());
        CollectionAssert.AreEqual(
            expected.Select(e => e.Default).ToArray(),
            TextLimits.All.Select(l => l.Default).ToArray());
        Assert.AreEqual(TimeSpan.FromSeconds(10), TextLimits.RegexTimeoutCap);
        Assert.AreEqual(100_000, TextLimits.MaxMatches);
        Assert.IsTrue(TextLimits.All.All(l => l.Unit.Length > 0));
    }

    // ---- Text.MaxParagraphsPerBody ---------------------------------------------------------------------------------------------------

    [TestMethod]
    public void ParagraphsPerBody_TheLimitItselfIsAllowed_AndOneMoreFailsBeforeAnyChange()
    {
        (Presentation presentation, TextBody body, RecordingDiagnosticsSink sink) = Attach(BodyWithParagraphs(ParagraphLimit));
        Assert.AreEqual(ParagraphLimit, body.Paragraphs.Count);
        long version = presentation.Version;

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => body.AddParagraph());

        AssertLimitFailure(exception, sink, "Text.MaxParagraphsPerBody", ParagraphLimit, ParagraphLimit + 1L);
        Assert.AreEqual(ParagraphLimit, body.Paragraphs.Count);
        Assert.AreEqual(version, presentation.Version);
        Assert.IsFalse(body.IsLayoutDirty);
    }

    [TestMethod]
    public void ParagraphsPerBody_EveryInsertionPathIsChecked_AndTheParagraphStaysDetached()
    {
        (Presentation presentation, TextBody body, RecordingDiagnosticsSink sink) = Attach(BodyWithParagraphs(ParagraphLimit));
        long version = presentation.Version;
        var detached = new Paragraph();

        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() => body.AddParagraph("text"));
        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() => body.InsertParagraph(0, "text", FormatSource.None));
        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() => body.AddParagraph(detached));
        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() => body.InsertParagraph(5, detached));

        // The reporter delivers a diagnostic once per operation for the same message (FR-DIA-042), and all four failures say the same.
        sink.AssertCount("PS1111", 1);
        Assert.IsNull(detached.Parent);
        Assert.AreEqual(ParagraphLimit, body.Paragraphs.Count);
        Assert.AreEqual(version, presentation.Version);
    }

    [TestMethod]
    public void ParagraphsPerBody_ARemovedParagraphMakesRoomAgain()
    {
        (_, TextBody body, _) = Attach(BodyWithParagraphs(ParagraphLimit));

        body.RemoveParagraphAt(0);
        _ = body.AddParagraph();

        Assert.AreEqual(ParagraphLimit, body.Paragraphs.Count);
    }

    // ---- Text.MaxItemsPerParagraph ----------------------------------------------------------------------------------------------------

    [TestMethod]
    public void ItemsPerParagraph_EveryInsertionPathFailsPastTheLimit_AndChangesNothing()
    {
        (Presentation presentation, TextBody body, RecordingDiagnosticsSink sink) = Attach(new TextBody());
        Paragraph paragraph = body.Paragraphs[0];
        for (int i = 0; i < ItemLimit; i++)
        {
            _ = paragraph.AppendLineBreak();
        }

        long version = presentation.Version;
        var spare = new LineBreak();

        ResourceLimitExceededException first = Assert.ThrowsExactly<ResourceLimitExceededException>(() => paragraph.AppendRun("x"));
        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() => paragraph.AppendLineBreak());
        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() => paragraph.AppendField(FieldType.SlideNumber));
        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() => paragraph.InsertItem(0, spare));

        Assert.AreEqual("Text.MaxItemsPerParagraph", first.LimitId.Name);
        AssertLimitDiagnostic(sink.With("PS1111")[0], "Text.MaxItemsPerParagraph", ItemLimit, ItemLimit + 1L);
        // The reporter delivers a diagnostic once per operation for the same message (FR-DIA-042), and all four failures say the same.
        sink.AssertCount("PS1111", 1);
        Assert.AreEqual(ItemLimit, paragraph.Items.Count);
        Assert.IsNull(spare.Parent);
        Assert.AreEqual(version, presentation.Version);
    }

    [TestMethod]
    public void ItemsPerParagraph_TheTextOfAParagraphIsCountedAsRunsAndBreaksBeforeTheParagraphIsBuilt()
    {
        (Presentation presentation, TextBody body, RecordingDiagnosticsSink sink) = Attach(new TextBody());
        long version = presentation.Version;

        // 100,000 breaks are 100,000 items: allowed. 100,001 are not, and neither are 50,001 breaks that separate 50,001 runs (100,002 items).
        string atLimit = new('\u2028', ItemLimit);
        string over = new('\u000B', ItemLimit + 1);
        string overWithRuns = string.Concat(Enumerable.Repeat("a\u2028", 50_001)) + "b";

        _ = body.AddParagraph(atLimit);
        Assert.AreEqual(ItemLimit, body.Paragraphs[1].Items.Count);
        long afterFirst = presentation.Version;
        int paragraphs = body.Paragraphs.Count;

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => body.AddParagraph(over));
        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() => body.InsertParagraph(0, overWithRuns));

        Assert.AreEqual("Text.MaxItemsPerParagraph", exception.LimitId.Name);
        Assert.AreEqual(ItemLimit + 1L, exception.ObservedValue);
        sink.AssertCount("PS1111", 2);
        Assert.AreEqual(paragraphs, body.Paragraphs.Count);
        Assert.AreEqual(afterFirst, presentation.Version);
        Assert.IsGreaterThan(version, afterFirst);
    }

    // ---- Text.MaxRunLength -------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void RunLength_ARunOfTheLimitIsAllowed_AndOneUnitMoreFailsInTheConstructor()
    {
        var run = new Run(new string('a', RunLimit));
        Assert.AreEqual(RunLimit, run.Text.Length);

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => new Run(new string('a', RunLimit + 1)));

        Assert.AreEqual("Text.MaxRunLength", exception.LimitId.Name);
        Assert.AreEqual(RunLimit, exception.ConfiguredValue);
        Assert.AreEqual(RunLimit + 1L, exception.ObservedValue);
    }

    [TestMethod]
    public void RunLength_TheSettersOfRunAndFieldTextFailAndKeepTheOldText()
    {
        (Presentation presentation, TextBody body, RecordingDiagnosticsSink sink) = Attach(new TextBody());
        Run run = body.Paragraphs[0].AppendRun("kept");
        TextField field = body.Paragraphs[0].AppendField(FieldType.SlideNumber);
        field.CachedText = "7";
        long version = presentation.Version;
        string tooLong = new('b', RunLimit + 1);

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => run.Text = tooLong);
        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() => field.CachedText = tooLong);

        Assert.AreEqual("Text.MaxRunLength", exception.LimitId.Name);
        AssertLimitDiagnostic(sink.With("PS1111")[0], "Text.MaxRunLength", RunLimit, RunLimit + 1L);
        sink.AssertCount("PS1111", 1);
        Assert.AreEqual("kept", run.Text);
        Assert.AreEqual("7", field.CachedText);
        Assert.AreEqual(version, presentation.Version);

        run.Text = new string('c', RunLimit);
        Assert.AreEqual(RunLimit, run.Text.Length);
    }

    [TestMethod]
    public void RunLength_AParagraphTextWithARunOverTheLimitFailsBeforeTheParagraphExists()
    {
        (Presentation presentation, TextBody body, RecordingDiagnosticsSink sink) = Attach(new TextBody());
        long version = presentation.Version;

        // Two segments, the second one unit too long: the break between them splits the text, so only the longest segment counts.
        string text = new string('a', 10) + '\u2028' + new string('b', RunLimit + 1);
        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => body.AddParagraph(text));

        Assert.AreEqual("Text.MaxRunLength", exception.LimitId.Name);
        Assert.AreEqual(RunLimit + 1L, exception.ObservedValue);
        sink.AssertCount("PS1111", 1);
        Assert.AreEqual(1, body.Paragraphs.Count);
        Assert.AreEqual(version, presentation.Version);

        // The same total length split into two runs is fine.
        _ = body.AddParagraph(new string('a', RunLimit) + '\u2028' + new string('b', RunLimit));
        Assert.AreEqual(3, body.Paragraphs[1].Items.Count);
    }

    // ---- Text.MaxTotalLength -----------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void TotalLength_AResultAtTheLimitIsAllowed_AndOneUnitMoreFailsBeforeTheChange()
    {
        var sink = new RecordingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink);

        TextLimits.RequireTotalLength(reporter, TotalLimit - 10, 10);
        TextLimits.RequireTotalLength(reporter, TotalLimit, 0);
        TextLimits.RequireTotalLength(reporter, TotalLimit, -5);
        sink.AssertNone();

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => TextLimits.RequireTotalLength(reporter, TotalLimit - 10, 11));

        AssertLimitFailure(exception, sink, "Text.MaxTotalLength", TotalLimit, TotalLimit + 1);
    }

    [TestMethod]
    public void TotalLength_ASumThatWouldOverflowStillFailsAsOverTheLimit()
    {
        var sink = new RecordingDiagnosticsSink();

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => TextLimits.RequireTotalLength(new DiagnosticsReporter(sink), long.MaxValue - 1, long.MaxValue));

        Assert.AreEqual("Text.MaxTotalLength", exception.LimitId.Name);
        Assert.AreEqual(long.MaxValue, exception.ObservedValue);
    }

    // ---- Detached nodes ----------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void ADetachedNodeFailsWithTheExceptionAlone_ThereIsNoReporterToDeliverTo()
    {
        Paragraph paragraph = ParagraphWithBreaks(ItemLimit);

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => paragraph.AppendLineBreak());

        Assert.AreEqual("Text.MaxItemsPerParagraph", exception.LimitId.Name);
        Assert.AreEqual(ItemLimit, paragraph.Items.Count);
    }

    // ---- The reader --------------------------------------------------------------------------------------------------------------------

    private static RelationshipHyperlinkHost NewHost()
    {
        return new RelationshipHyperlinkHost(new RelationshipCollection(PartName.Parse(TextReadHarness.PartName)));
    }

    // Reads the body in the XML under the settings (null for the defaults), on a fresh load.
    private static TextBody Read(string body, TextReaderSettings? settings, out RecordingDiagnosticsSink sink)
    {
        using TextReadHarness harness = new(body);
        sink = harness.Sink;
        if (settings is not null)
        {
            TextReaderSettings.Use(harness.Context, settings);
        }

        return TextBodyReader.Read(harness.Context, harness.Reader, NewHost(), out _, harness.Recorder);
    }

    private static string Body(string paragraphs)
    {
        return "<a:txBody><a:bodyPr/>" + paragraphs + "</a:txBody>";
    }

    private static string Paragraphs(int count)
    {
        return string.Concat(Enumerable.Repeat("<a:p/>", count));
    }

    [TestMethod]
    public void Reader_Paragraphs_ABodyAtTheLimitIsRead_AndOneMoreFailsTheLoad()
    {
        var settings = new TextReaderSettings { MaxParagraphsPerBody = 3 };

        TextBody body = Read(Body(Paragraphs(3)), settings, out RecordingDiagnosticsSink ok);
        Assert.AreEqual(3, body.Paragraphs.Count);
        ok.AssertNone("PS1111");

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => Read(Body(Paragraphs(4)), new TextReaderSettings { MaxParagraphsPerBody = 3 }, out _));

        Assert.AreEqual("Text.MaxParagraphsPerBody", exception.LimitId.Name);
        Assert.AreEqual(3, exception.ConfiguredValue);
        Assert.AreEqual(4, exception.ObservedValue);
    }

    [TestMethod]
    public void Reader_Paragraphs_TheDefaultIsTheLimitOfTheSpec()
    {
        TextBody body = Read(Body(Paragraphs(ParagraphLimit)), null, out _);
        Assert.AreEqual(ParagraphLimit, body.Paragraphs.Count);

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => Read(Body(Paragraphs(ParagraphLimit + 1)), null, out _));

        Assert.AreEqual("Text.MaxParagraphsPerBody", exception.LimitId.Name);
        Assert.AreEqual(ParagraphLimit + 1L, exception.ObservedValue);
    }

    [TestMethod]
    public void Reader_Items_ParagraphsAtTheLimitAreReadAndOneMoreItemFailsTheLoad()
    {
        var settings = new TextReaderSettings { MaxItemsPerParagraph = 4 };

        TextBody body = Read(Body("<a:p><a:br/><a:r><a:t>a</a:t></a:r><a:br/><a:r><a:t>b</a:t></a:r></a:p>"), settings, out _);
        Assert.AreEqual(4, body.Paragraphs[0].Items.Count);

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => Read(Body("<a:p><a:br/><a:br/><a:br/><a:br/><a:br/></a:p>"), new TextReaderSettings { MaxItemsPerParagraph = 4 }, out _));

        Assert.AreEqual("Text.MaxItemsPerParagraph", exception.LimitId.Name);
        Assert.AreEqual(5, exception.ObservedValue);
    }

    [TestMethod]
    public void Reader_Items_TheLineBreaksOfOneTextCountAsItemsBeforeTheyAreAllBuilt()
    {
        // Six segments would be 6 runs and 5 breaks: the segments alone are over the limit of 5 items.
        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => Read(Body("<a:p><a:r><a:t>a&#10;b&#10;c&#10;d&#10;e&#10;f</a:t></a:r></a:p>"), new TextReaderSettings { MaxItemsPerParagraph = 5 }, out _));

        Assert.AreEqual("Text.MaxItemsPerParagraph", exception.LimitId.Name);
    }

    [TestMethod]
    public void Reader_Items_TheDefaultIsTheLimitOfTheSpec()
    {
        string atLimit = Body("<a:p>" + string.Concat(Enumerable.Repeat("<a:br/>", ItemLimit)) + "</a:p>");
        string over = Body("<a:p>" + string.Concat(Enumerable.Repeat("<a:br/>", ItemLimit + 1)) + "</a:p>");

        TextBody body = Read(atLimit, null, out _);
        Assert.AreEqual(ItemLimit, body.Paragraphs[0].Items.Count);

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => Read(over, null, out _));
        Assert.AreEqual("Text.MaxItemsPerParagraph", exception.LimitId.Name);
        Assert.AreEqual(ItemLimit + 1L, exception.ObservedValue);
    }

    [TestMethod]
    public void Reader_RunLength_AnElementAtTheLimitIsReadAndOneUnitMoreFailsTheLoad()
    {
        TextBody body = Read(Body("<a:p><a:r><a:t>abcde</a:t></a:r></a:p>"), new TextReaderSettings { MaxRunLength = 5 }, out _);
        Assert.AreEqual("abcde", body.Paragraphs[0].Runs.Single().Text);

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => Read(Body("<a:p><a:r><a:t>abcdef</a:t></a:r></a:p>"), new TextReaderSettings { MaxRunLength = 5 }, out _));

        Assert.AreEqual("Text.MaxRunLength", exception.LimitId.Name);
        Assert.AreEqual(5, exception.ConfiguredValue);
        Assert.AreEqual(6, exception.ObservedValue);
    }

    [TestMethod]
    public void Reader_RunLength_TheCachedTextOfAFieldIsCountedToo_AndTheLimitIsPerElement()
    {
        const string Field = "<a:fld id=\"{11111111-2222-3333-4444-555555555555}\" type=\"slidenum\"><a:t>abcdef</a:t></a:fld>";

        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => Read(Body("<a:p>" + Field + "</a:p>"), new TextReaderSettings { MaxRunLength = 5 }, out _));

        // Two elements of five units each are fine under a run limit of five.
        TextBody body = Read(Body("<a:p><a:r><a:t>abcde</a:t></a:r><a:r><a:t>fghij</a:t></a:r></a:p>"), new TextReaderSettings { MaxRunLength = 5 }, out _);
        Assert.AreEqual(2, body.Paragraphs[0].Items.Count);
    }

    [TestMethod]
    public void Reader_RunLength_TheDefaultIsTheLimitOfTheSpec()
    {
        string Wrap(int length)
        {
            return Body("<a:p><a:r><a:t>" + new string('a', length) + "</a:t></a:r></a:p>");
        }

        TextBody body = Read(Wrap(RunLimit), null, out _);
        Assert.AreEqual(RunLimit, body.Paragraphs[0].Runs.Single().Text.Length);

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => Read(Wrap(RunLimit + 1), null, out _));
        Assert.AreEqual("Text.MaxRunLength", exception.LimitId.Name);
        Assert.AreEqual(RunLimit + 1L, exception.ObservedValue);
    }

    [TestMethod]
    public void Reader_TotalLength_IsCountedAcrossTheBodiesOfOneLoad()
    {
        const string Bodies = "<a:txBody><a:bodyPr/><a:p><a:r><a:t>abcdef</a:t></a:r></a:p></a:txBody>"
            + "<a:txBody><a:bodyPr/><a:p><a:r><a:t>ghijkl</a:t></a:r></a:p></a:txBody>";
        using TextReadHarness harness = new(Bodies);
        TextReaderSettings.Use(harness.Context, new TextReaderSettings { MaxTotalLength = 10 });

        _ = TextBodyReader.Read(harness.Context, harness.Reader, NewHost(), out _);
        Assert.AreEqual(6, TextReaderSettings.For(harness.Context).TotalLength);
        do
        {
            _ = harness.Reader.Read();
        }
        while (harness.Reader.NodeType != XmlNodeType.Element && !harness.Reader.EOF);

        // The second body of the same load brings the total to 12 units, over the 10 of the presentation, although each body is small.
        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => TextBodyReader.Read(harness.Context, harness.Reader, NewHost(), out _));

        AssertLimitFailure(exception, harness.Sink, "Text.MaxTotalLength", 10, 12);
    }

    [TestMethod]
    public void Reader_TotalLength_AnotherLoadStartsAtZero()
    {
        using TextReadHarness first = new(Body("<a:p><a:r><a:t>abcdef</a:t></a:r></a:p>"));
        _ = TextBodyReader.Read(first.Context, first.Reader, NewHost(), out _);
        using TextReadHarness second = new(Body("<a:p/>"));

        Assert.AreEqual(6, TextReaderSettings.For(first.Context).TotalLength);
        Assert.AreEqual(0, TextReaderSettings.For(second.Context).TotalLength);
        Assert.AreSame(TextReaderSettings.For(first.Context), TextReaderSettings.For(first.Context));
        Assert.AreNotSame(TextReaderSettings.For(first.Context), TextReaderSettings.For(second.Context));
    }
    [TestMethod]
    public void Reader_AFailedLimitDeliversPs1111WithTheLimitAndThePart()
    {
        using TextReadHarness harness = new(Body(Paragraphs(2)));
        TextReaderSettings.Use(harness.Context, new TextReaderSettings { MaxParagraphsPerBody = 1 });

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => TextBodyReader.Read(harness.Context, harness.Reader, NewHost(), out _, harness.Recorder));

        AssertLimitFailure(exception, harness.Sink, "Text.MaxParagraphsPerBody", 1, 2);
        harness.Sink.AssertPart("PS1111", TextReadHarness.PartName);
    }

    [TestMethod]
    public void Reader_TheSettingsAreRefusedWhenALimitIsNotPositive()
    {
        using TextReadHarness harness = new(Body(Paragraphs(1)));

        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => TextReaderSettings.Use(harness.Context, new TextReaderSettings { MaxRunLength = 0 }));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => TextReaderSettings.Use(harness.Context, new TextReaderSettings { MaxTotalLength = -1 }));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => TextReaderSettings.Use(harness.Context, null!));
    }

    // ---- Test host ---------------------------------------------------------------------------------------------------------------------

    /// <summary>A node that holds one text body, standing in for the shapes and table cells that host it.</summary>
    private sealed class TextHost : ModelNode
    {
        private TextBody? _body;

        public void SetBody(TextBody body)
        {
            SetChild(ref _body, body);
        }
    }

    /// <summary>The hosts of a presentation, so that the bodies they hold are versioned.</summary>
    private sealed class TextHostCollection : ModelCollection<TextHost>
    {
        public TextHostCollection(Presentation owner)
            : base(owner)
        {
        }

        public TextHost Add(TextHost host)
        {
            AttachLast(host);
            return host;
        }
    }
}
