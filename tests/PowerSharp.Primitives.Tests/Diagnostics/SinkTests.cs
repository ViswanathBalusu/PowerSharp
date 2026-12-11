// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Text.RegularExpressions;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Diagnostics;

/// <summary>Tests of the built-in sinks of spec 05 section 3.1 (T05.01.02, FR-DIA-021 to FR-DIA-025, SR-DIA-006).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed partial class SinkTests
{
    private static readonly DiagnosticSeverity[] s_severities = [DiagnosticSeverity.Info, DiagnosticSeverity.Warning, DiagnosticSeverity.Error];

    private static Diagnostic Make(
        string code = "PS0411",
        DiagnosticSeverity severity = DiagnosticSeverity.Warning,
        string message = "A message.",
        DiagnosticLocation? location = null,
        int occurrences = 1)
    {
        return new Diagnostic
        {
            Code = DiagnosticCode.Parse(code),
            Severity = severity,
            Category = DiagnosticCategory.MinorFormattingLoss,
            Message = message,
            Location = location,
            Occurrences = occurrences,
        };
    }

    // ---------------------------------------------------------------- Null

    [TestMethod]
    [Requirement("FR-DIA-021")]
    public void Null_IsEnabled_IsFalseForEverySeverity()
    {
        foreach (DiagnosticSeverity severity in s_severities)
        {
            Assert.IsFalse(DiagnosticsSinks.Null.IsEnabled(severity), severity.ToString());
        }
    }

    [TestMethod]
    [Requirement("FR-DIA-021")]
    public void Null_Report_DiscardsAndContinues()
    {
        Assert.AreEqual(DiagnosticAction.Continue, DiagnosticsSinks.Null.Report(Make(severity: DiagnosticSeverity.Error)));
    }

    [TestMethod]
    [Requirement("FR-DIA-025")]
    public void Null_RaiseSitePath_AllocatesNothing()
    {
        IDiagnosticsSink sink = DiagnosticsSinks.Null;
        Diagnostic diagnostic = Make();
        int built = 0;

        // Warm up so that JIT and static initializers do not count.
        RaiseSite(sink, diagnostic, ref built);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 10_000; i++)
        {
            RaiseSite(sink, diagnostic, ref built);
        }

        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.AreEqual(0L, allocated);
        Assert.AreEqual(0, built, "A raise site must not build a message for the Null sink.");
    }

    private static void RaiseSite(IDiagnosticsSink sink, Diagnostic diagnostic, ref int built)
    {
        // What a raise site does (FR-DIA-049): ask first, build the message only when somebody wants it.
        if (sink.IsEnabled(DiagnosticSeverity.Warning))
        {
            built++;
            _ = new string('x', 10);
        }

        sink.Report(diagnostic);
    }

    // ---------------------------------------------------------------- Callback

    [TestMethod]
    [Requirement("FR-DIA-023")]
    public void Callback_PassesTheDiagnosticAndReturnsTheAnswer()
    {
        var seen = new List<Diagnostic>();
        IDiagnosticsSink sink = DiagnosticsSinks.Callback(d =>
        {
            seen.Add(d);
            return d.Severity == DiagnosticSeverity.Error ? DiagnosticAction.Abort : DiagnosticAction.Continue;
        });
        Diagnostic warning = Make(severity: DiagnosticSeverity.Warning);
        Diagnostic error = Make(severity: DiagnosticSeverity.Error);

        Assert.AreEqual(DiagnosticAction.Continue, sink.Report(warning));
        Assert.AreEqual(DiagnosticAction.Abort, sink.Report(error));

        Assert.HasCount(2, seen);
        Assert.AreSame(warning, seen[0]);
        Assert.AreSame(error, seen[1]);
        Assert.IsTrue(sink.IsEnabled(DiagnosticSeverity.Info));
    }

    [TestMethod]
    [Requirement("FR-DIA-023")]
    public void Callback_NullCallback_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => DiagnosticsSinks.Callback(null!));
    }

    // ---------------------------------------------------------------- Filter

    [TestMethod]
    [Requirement("FR-DIA-023")]
    public void Filter_PassesOnlyDiagnosticsAtOrAboveTheMinimum()
    {
        var inner = new CollectingDiagnosticsSink();
        IDiagnosticsSink sink = DiagnosticsSinks.Filter(inner, DiagnosticSeverity.Warning);

        Assert.AreEqual(DiagnosticAction.Continue, sink.Report(Make("PS0401", DiagnosticSeverity.Info)));
        sink.Report(Make("PS0402", DiagnosticSeverity.Warning));
        sink.Report(Make("PS0403", DiagnosticSeverity.Error));

        string[] expected = ["PS0402", "PS0403"];
        CollectionAssert.AreEqual(expected, inner.Diagnostics.Select(d => d.Code.Value).ToArray());
    }

    [TestMethod]
    [Requirement("FR-DIA-023")]
    public void Filter_ExcludedCodes_AreNotPassedOn()
    {
        var inner = new CollectingDiagnosticsSink();
        IDiagnosticsSink sink = DiagnosticsSinks.Filter(inner, DiagnosticSeverity.Info, [DiagnosticCode.Parse("PS0402")]);

        sink.Report(Make("PS0401"));
        sink.Report(Make("PS0402", DiagnosticSeverity.Error));
        sink.Report(Make("PS0403"));

        string[] expected = ["PS0401", "PS0403"];
        CollectionAssert.AreEqual(expected, inner.Diagnostics.Select(d => d.Code.Value).ToArray());
    }

    [TestMethod]
    [Requirement("FR-DIA-023")]
    public void Filter_ExcludeSequence_IsCopied()
    {
        var exclude = new List<DiagnosticCode> { DiagnosticCode.Parse("PS0402") };
        var inner = new CollectingDiagnosticsSink();
        IDiagnosticsSink sink = DiagnosticsSinks.Filter(inner, DiagnosticSeverity.Info, exclude);

        exclude.Clear();
        sink.Report(Make("PS0402"));

        Assert.AreEqual(0, inner.Count);
    }

    [TestMethod]
    [Requirement("FR-DIA-023")]
    public void Filter_ReturnsTheAnswerOfTheInnerSink()
    {
        IDiagnosticsSink sink = DiagnosticsSinks.Filter(DiagnosticsSinks.Callback(_ => DiagnosticAction.Abort), DiagnosticSeverity.Warning);

        Assert.AreEqual(DiagnosticAction.Continue, sink.Report(Make(severity: DiagnosticSeverity.Info)));
        Assert.AreEqual(DiagnosticAction.Abort, sink.Report(Make(severity: DiagnosticSeverity.Warning)));
    }

    [TestMethod]
    [Requirement("FR-DIA-020")]
    public void Filter_IsEnabled_FollowsTheMinimumAndTheInnerSink()
    {
        IDiagnosticsSink wanted = DiagnosticsSinks.Filter(new CollectingDiagnosticsSink(), DiagnosticSeverity.Warning);
        IDiagnosticsSink nobody = DiagnosticsSinks.Filter(DiagnosticsSinks.Null, DiagnosticSeverity.Info);

        Assert.IsFalse(wanted.IsEnabled(DiagnosticSeverity.Info));
        Assert.IsTrue(wanted.IsEnabled(DiagnosticSeverity.Warning));
        Assert.IsTrue(wanted.IsEnabled(DiagnosticSeverity.Error));
        Assert.IsFalse(nobody.IsEnabled(DiagnosticSeverity.Error));
    }

    [TestMethod]
    [Requirement("FR-DIA-023")]
    public void Filter_InvalidArguments_Throw()
    {
        Assert.Throws<ArgumentNullException>(() => DiagnosticsSinks.Filter(null!, DiagnosticSeverity.Info));
        Assert.Throws<ArgumentOutOfRangeException>(() => DiagnosticsSinks.Filter(DiagnosticsSinks.Null, (DiagnosticSeverity)0));
        Assert.Throws<ArgumentOutOfRangeException>(() => DiagnosticsSinks.Filter(DiagnosticsSinks.Null, (DiagnosticSeverity)4));
    }

    // ---------------------------------------------------------------- Composite

    [TestMethod]
    [Requirement("FR-DIA-023")]
    public void Composite_CallsEveryInnerSinkInOrder()
    {
        var order = new List<string>();
        IDiagnosticsSink sink = DiagnosticsSinks.Composite(
            DiagnosticsSinks.Callback(_ => Record(order, "a")),
            DiagnosticsSinks.Callback(_ => Record(order, "b")),
            DiagnosticsSinks.Callback(_ => Record(order, "c")));

        Assert.AreEqual(DiagnosticAction.Continue, sink.Report(Make()));

        string[] expected = ["a", "b", "c"];
        CollectionAssert.AreEqual(expected, order);
    }

    private static DiagnosticAction Record(List<string> order, string name)
    {
        order.Add(name);
        return DiagnosticAction.Continue;
    }

    [TestMethod]
    [Requirement("FR-DIA-023")]
    public void Composite_AbortOfAnyInnerSink_IsPropagatedAndTheRestStillRun()
    {
        var order = new List<string>();
        IDiagnosticsSink sink = DiagnosticsSinks.Composite(
            DiagnosticsSinks.Callback(_ => Record(order, "first")),
            DiagnosticsSinks.Callback(_ =>
            {
                order.Add("aborting");
                return DiagnosticAction.Abort;
            }),
            DiagnosticsSinks.Callback(_ => Record(order, "last")));

        Assert.AreEqual(DiagnosticAction.Abort, sink.Report(Make()));

        string[] expected = ["first", "aborting", "last"];
        CollectionAssert.AreEqual(expected, order);
    }

    [TestMethod]
    [Requirement("FR-DIA-023")]
    public void Composite_ThrowingInnerSink_DoesNotKeepTheOthersFromTheDiagnostic()
    {
        var after = new CollectingDiagnosticsSink();
        IDiagnosticsSink sink = DiagnosticsSinks.Composite(
            DiagnosticsSinks.Callback(_ => throw new InvalidOperationException("sink failure")),
            after);

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => sink.Report(Make()));

        Assert.AreEqual("sink failure", exception.Message);
        Assert.AreEqual(1, after.Count);
    }

    [TestMethod]
    [Requirement("FR-DIA-020")]
    public void Composite_IsEnabled_WhenAnyInnerSinkWantsTheSeverity()
    {
        IDiagnosticsSink sink = DiagnosticsSinks.Composite(
            DiagnosticsSinks.Null,
            DiagnosticsSinks.Filter(new CollectingDiagnosticsSink(), DiagnosticSeverity.Error));

        Assert.IsFalse(sink.IsEnabled(DiagnosticSeverity.Warning));
        Assert.IsTrue(sink.IsEnabled(DiagnosticSeverity.Error));
    }

    [TestMethod]
    [Requirement("FR-DIA-023")]
    public void Composite_NoSinkIsNull_OneSinkIsItself()
    {
        var one = new CollectingDiagnosticsSink();

        Assert.AreSame(DiagnosticsSinks.Null, DiagnosticsSinks.Composite());
        Assert.AreSame(one, DiagnosticsSinks.Composite(one));
    }

    [TestMethod]
    [Requirement("FR-DIA-023")]
    public void Composite_ArrayIsCopied_NullElementsAreRejected()
    {
        var first = new CollectingDiagnosticsSink();
        var second = new CollectingDiagnosticsSink();
        IDiagnosticsSink[] array = [first, second];
        IDiagnosticsSink sink = DiagnosticsSinks.Composite(array);

        array[1] = DiagnosticsSinks.Null;
        sink.Report(Make());

        Assert.AreEqual(1, second.Count);
        Assert.Throws<ArgumentNullException>(() => DiagnosticsSinks.Composite(null!));
        Assert.Throws<ArgumentNullException>(() => DiagnosticsSinks.Composite(first, null!));
    }

    // ---------------------------------------------------------------- Escalating

    [TestMethod]
    [Requirement("FR-DIA-023")]
    public void Escalating_AbortsAtOrAboveTheSeverity_AndAlwaysDeliversToTheInnerSink()
    {
        var inner = new CollectingDiagnosticsSink();
        IDiagnosticsSink sink = DiagnosticsSinks.Escalating(inner, DiagnosticSeverity.Warning);

        Assert.AreEqual(DiagnosticAction.Continue, sink.Report(Make(severity: DiagnosticSeverity.Info)));
        Assert.AreEqual(DiagnosticAction.Abort, sink.Report(Make(severity: DiagnosticSeverity.Warning)));
        Assert.AreEqual(DiagnosticAction.Abort, sink.Report(Make(severity: DiagnosticSeverity.Error)));

        Assert.AreEqual(3, inner.Count);
    }

    [TestMethod]
    [Requirement("FR-DIA-023")]
    public void Escalating_InnerAbort_IsKeptBelowTheSeverity()
    {
        IDiagnosticsSink sink = DiagnosticsSinks.Escalating(DiagnosticsSinks.Callback(_ => DiagnosticAction.Abort), DiagnosticSeverity.Error);

        Assert.AreEqual(DiagnosticAction.Abort, sink.Report(Make(severity: DiagnosticSeverity.Info)));
    }

    [TestMethod]
    [Requirement("FR-DIA-020")]
    public void Escalating_IsEnabled_CoversEverySeverityThatWouldAbort()
    {
        IDiagnosticsSink sink = DiagnosticsSinks.Escalating(DiagnosticsSinks.Null, DiagnosticSeverity.Warning);

        Assert.IsFalse(sink.IsEnabled(DiagnosticSeverity.Info));
        Assert.IsTrue(sink.IsEnabled(DiagnosticSeverity.Warning));
        Assert.IsTrue(sink.IsEnabled(DiagnosticSeverity.Error));
    }

    [TestMethod]
    [Requirement("FR-DIA-023")]
    public void Escalating_InvalidArguments_Throw()
    {
        Assert.Throws<ArgumentNullException>(() => DiagnosticsSinks.Escalating(null!, DiagnosticSeverity.Error));
        Assert.Throws<ArgumentOutOfRangeException>(() => DiagnosticsSinks.Escalating(DiagnosticsSinks.Null, (DiagnosticSeverity)0));
    }

    // ---------------------------------------------------------------- Allocation of the wrapping sinks

    [TestMethod]
    [Requirement("FR-DIA-025")]
    public void WrappingSinks_ReportWithoutAllocating()
    {
        Diagnostic diagnostic = Make();
        var kept = new CollectingDiagnosticsSink(1);
        kept.Report(diagnostic);
        IDiagnosticsSink[] sinks =
        [
            DiagnosticsSinks.Callback(static _ => DiagnosticAction.Continue),
            DiagnosticsSinks.Filter(DiagnosticsSinks.Null, DiagnosticSeverity.Warning, [DiagnosticCode.Parse("PS0999")]),
            DiagnosticsSinks.Composite(DiagnosticsSinks.Null, DiagnosticsSinks.Callback(static _ => DiagnosticAction.Continue)),
            DiagnosticsSinks.Escalating(DiagnosticsSinks.Null, DiagnosticSeverity.Error),
            kept,
        ];

        foreach (IDiagnosticsSink sink in sinks)
        {
            for (int i = 0; i < 300; i++)
            {
                sink.Report(diagnostic);
            }

            // The runtime may allocate a few bytes once while it promotes the code to the optimized tier; a report that
            // allocated would do so in every round, so the smallest of several rounds is the cost of a report.
            long smallest = long.MaxValue;
            for (int round = 0; round < 4; round++)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 5_000; i++)
                {
                    sink.Report(diagnostic);
                }

                smallest = Math.Min(smallest, GC.GetAllocatedBytesForCurrentThread() - before);
            }

            Assert.AreEqual(0L, smallest, sink.GetType().Name);
        }
    }

    // ---------------------------------------------------------------- TextWriter

    [TestMethod]
    [Requirement("FR-DIA-024")]
    [Requirement("SR-DIA-006")]
    public void TextWriter_LineWithFullLocation_IsSeverityCodeLocationMessage()
    {
        using var writer = new StringWriter { NewLine = "\n" };
        IDiagnosticsSink sink = DiagnosticsSinks.TextWriter(writer);

        sink.Report(Make("PS0411", DiagnosticSeverity.Warning, "The value was clamped.", new DiagnosticLocation(PartName: "ppt/slides/slide1.xml", Line: 12, Column: 5)));

        Assert.AreEqual("warning PS0411 [ppt/slides/slide1.xml:12:5] The value was clamped.\n", writer.ToString());
    }

    [TestMethod]
    [Requirement("FR-DIA-024")]
    [Requirement("SR-DIA-006")]
    public void TextWriter_UnknownLocationFields_AreOmitted()
    {
        using var writer = new StringWriter { NewLine = "\n" };
        IDiagnosticsSink sink = DiagnosticsSinks.TextWriter(writer);

        sink.Report(Make("PS0401", DiagnosticSeverity.Info, "one", new DiagnosticLocation(PartName: "docProps/app.xml")));
        sink.Report(Make("PS0402", DiagnosticSeverity.Error, "two", new DiagnosticLocation(PartName: "ppt/presentation.xml", Line: 3)));
        sink.Report(Make("PS0403", DiagnosticSeverity.Warning, "three", new DiagnosticLocation(Line: 7, Column: 2)));
        sink.Report(Make("PS0404", DiagnosticSeverity.Warning, "four", new DiagnosticLocation(Column: 9)));

        Assert.AreEqual(
            "info PS0401 [docProps/app.xml] one\n"
            + "error PS0402 [ppt/presentation.xml:3] two\n"
            + "warning PS0403 [7:2] three\n"
            + "warning PS0404 [9] four\n",
            writer.ToString());
    }

    [TestMethod]
    [Requirement("FR-DIA-024")]
    [Requirement("SR-DIA-006")]
    public void TextWriter_NoLocation_OmitsTheBrackets()
    {
        using var writer = new StringWriter { NewLine = "\n" };
        IDiagnosticsSink sink = DiagnosticsSinks.TextWriter(writer);

        sink.Report(Make("PS0411", DiagnosticSeverity.Info, "No location."));
        sink.Report(Make("PS0412", DiagnosticSeverity.Info, "Only offsets.", new DiagnosticLocation(ByteOffset: 4096, XmlPath: "/p:sld", SlideIndex: 2)));
        sink.Report(Make("PS0413", DiagnosticSeverity.Info, "Empty location.", new DiagnosticLocation()));

        Assert.AreEqual("info PS0411 No location.\ninfo PS0412 Only offsets.\ninfo PS0413 Empty location.\n", writer.ToString());
    }

    [TestMethod]
    [Requirement("SR-DIA-006")]
    public void TextWriter_LocationText_IsTheTextOfDiagnosticLocationToString()
    {
        DiagnosticLocation[] locations =
        [
            new(PartName: "a.xml", Line: 1, Column: 2),
            new(PartName: "a.xml", Line: 100000, Column: 2147483647),
            new(PartName: "a.xml", Column: 4),
            new(Line: 5),
        ];
        foreach (DiagnosticLocation location in locations)
        {
            using var writer = new StringWriter { NewLine = "\n" };
            DiagnosticsSinks.TextWriter(writer).Report(Make("PS0411", DiagnosticSeverity.Error, "m", location));

            Assert.AreEqual("error PS0411 [" + location + "] m\n", writer.ToString());
        }
    }

    [TestMethod]
    [Requirement("SR-DIA-006")]
    public void TextWriter_Severities_AreLowercase()
    {
        using var writer = new StringWriter { NewLine = "\n" };
        IDiagnosticsSink sink = DiagnosticsSinks.TextWriter(writer);

        foreach (DiagnosticSeverity severity in s_severities)
        {
            sink.Report(Make("PS0411", severity, "m"));
        }

        Assert.AreEqual("info PS0411 m\nwarning PS0411 m\nerror PS0411 m\n", writer.ToString());
    }

    [TestMethod]
    [Requirement("FR-DIA-024")]
    public void TextWriter_UsesTheNewLineOfTheWriter_AndNeverAborts()
    {
        using var writer = new StringWriter { NewLine = "\r\n" };
        IDiagnosticsSink sink = DiagnosticsSinks.TextWriter(writer);

        Assert.AreEqual(DiagnosticAction.Continue, sink.Report(Make(severity: DiagnosticSeverity.Error, message: "m")));

        Assert.AreEqual("error PS0411 m\r\n", writer.ToString());
        Assert.IsTrue(sink.IsEnabled(DiagnosticSeverity.Info));
        Assert.Throws<ArgumentNullException>(() => DiagnosticsSinks.TextWriter(null!));
    }

    [TestMethod]
    [Requirement("FR-DIA-024")]
    public async Task TextWriter_SharedBetweenThreads_WritesWholeLines()
    {
        using var writer = new StringWriter { NewLine = "\n" };
        IDiagnosticsSink sink = DiagnosticsSinks.TextWriter(writer);
        DiagnosticLocation location = new(PartName: "ppt/slides/slide1.xml", Line: 12, Column: 5);

        await Task.WhenAll(Enumerable.Range(0, 8).Select(thread => Task.Run(() =>
        {
            for (int i = 0; i < 500; i++)
            {
                sink.Report(Make("PS0411", DiagnosticSeverity.Warning, "thread " + thread + " item " + i, location));
            }
        })));

        string[] lines = writer.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.HasCount(4000, lines);
        Regex expected = LinePattern();
        foreach (string line in lines)
        {
            Assert.IsTrue(expected.IsMatch(line), line);
        }
    }

    [GeneratedRegex(@"^warning PS0411 \[ppt/slides/slide1\.xml:12:5\] thread \d item \d+$", RegexOptions.CultureInvariant)]
    private static partial Regex LinePattern();

    [TestMethod]
    [Requirement("FR-DIA-025")]
    public void TextWriter_Report_AllocatesNothingItself()
    {
        var writer = new DiscardingWriter();
        IDiagnosticsSink sink = DiagnosticsSinks.TextWriter(writer);
        Diagnostic diagnostic = Make("PS0411", DiagnosticSeverity.Warning, "A message.", new DiagnosticLocation(PartName: "ppt/slides/slide1.xml", Line: 12, Column: 5));

        sink.Report(diagnostic);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 5_000; i++)
        {
            sink.Report(diagnostic);
        }

        Assert.AreEqual(0L, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.IsGreaterThan(0, writer.Characters);
    }

    /// <summary>A writer that counts characters and keeps none, so that an allocation can only come from the sink.</summary>
    private sealed class DiscardingWriter : TextWriter
    {
        public override Encoding Encoding => Encoding.UTF8;

        public long Characters { get; private set; }

        public override void Write(char value)
        {
            Characters++;
        }

        public override void Write(string? value)
        {
            Characters += value?.Length ?? 0;
        }

        public override void Write(ReadOnlySpan<char> buffer)
        {
            Characters += buffer.Length;
        }

        public override void WriteLine()
        {
            Characters++;
        }
    }

    // ---------------------------------------------------------------- Collecting

    [TestMethod]
    [Requirement("FR-DIA-022")]
    public void Collecting_KeepsDiagnosticsInDeliveryOrder()
    {
        var sink = new CollectingDiagnosticsSink();
        Diagnostic[] sent = [Make("PS0403"), Make("PS0401"), Make("PS0402"), Make("PS0401")];

        foreach (Diagnostic diagnostic in sent)
        {
            Assert.AreEqual(DiagnosticAction.Continue, sink.Report(diagnostic));
        }

        Assert.AreEqual(4, sink.Count);
        Assert.AreEqual(0, sink.DroppedCount);
        for (int i = 0; i < sent.Length; i++)
        {
            Assert.AreSame(sent[i], sink.Diagnostics[i]);
        }

        Assert.IsTrue(((IDiagnosticsSink)sink).IsEnabled(DiagnosticSeverity.Info));
    }

    [TestMethod]
    [Requirement("FR-DIA-022")]
    public void Collecting_Diagnostics_IsASnapshot()
    {
        var sink = new CollectingDiagnosticsSink();
        sink.Report(Make("PS0401"));
        IReadOnlyList<Diagnostic> snapshot = sink.Diagnostics;

        sink.Report(Make("PS0402"));

        Assert.HasCount(1, snapshot);
        Assert.HasCount(2, sink.Diagnostics);
    }

    [TestMethod]
    [Requirement("FR-DIA-022")]
    public void Collecting_BeyondTheCapacity_CountsTheDroppedAndKeepsTheFirst()
    {
        var sink = new CollectingDiagnosticsSink(3);

        for (int i = 1; i <= 10; i++)
        {
            sink.Report(Make("PS04" + i.ToString("00", System.Globalization.CultureInfo.InvariantCulture)));
        }

        Assert.AreEqual(3, sink.Capacity);
        Assert.AreEqual(3, sink.Count);
        Assert.AreEqual(7, sink.DroppedCount);
        string[] expected = ["PS0401", "PS0402", "PS0403"];
        CollectionAssert.AreEqual(expected, sink.Diagnostics.Select(d => d.Code.Value).ToArray());
        DiagnosticSummary summary = sink.Summarize();
        Assert.AreEqual(7, summary.Dropped);
        Assert.HasCount(10, summary.Entries);
    }

    [TestMethod]
    [Requirement("FR-DIA-022")]
    public void Collecting_DroppedOccurrences_AreSummed()
    {
        var sink = new CollectingDiagnosticsSink(1);

        sink.Report(Make("PS0501"));
        sink.Report(Make("PS0501", occurrences: 40));
        sink.Report(Make("PS0502", occurrences: 2));

        Assert.AreEqual(42, sink.DroppedCount);
        DiagnosticSummary summary = sink.Summarize();
        Assert.AreEqual(42, summary.Dropped);
        Assert.AreEqual(41, summary.Entries.Single(e => e.Code.Value == "PS0501").Count);
    }

    [TestMethod]
    [Requirement("FR-DIA-022")]
    public void Collecting_ZeroCapacity_OnlyCounts()
    {
        var sink = new CollectingDiagnosticsSink(0);

        sink.Report(Make());
        sink.Report(Make());

        Assert.AreEqual(0, sink.Count);
        Assert.AreEqual(2, sink.DroppedCount);
        Assert.AreEqual(2, sink.Summarize().Entries.Single().Count);
    }

    [TestMethod]
    [Requirement("FR-DIA-022")]
    public void Collecting_Constructor_RejectsNegativeCapacity_AndDefaultsToTenThousand()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new CollectingDiagnosticsSink(-1));
        Assert.AreEqual(10_000, new CollectingDiagnosticsSink().Capacity);
        Assert.AreEqual(CollectingDiagnosticsSink.DefaultCapacity, new CollectingDiagnosticsSink().Capacity);
        Assert.Throws<ArgumentNullException>(() => new CollectingDiagnosticsSink().Report(null!));
    }

    [TestMethod]
    [Requirement("FR-DIA-022")]
    public void Collecting_Summarize_GroupsByCodeWithCountAndFirstOccurrence()
    {
        var sink = new CollectingDiagnosticsSink();
        Diagnostic firstB = Make("PS0402", DiagnosticSeverity.Info, "first of b");
        Diagnostic firstA = Make("PS0401", DiagnosticSeverity.Warning, "first of a");
        sink.Report(firstB);
        sink.Report(firstA);
        sink.Report(Make("PS0402", DiagnosticSeverity.Error, "second of b"));
        sink.Report(Make("PS0401", DiagnosticSeverity.Info, "second of a"));
        sink.Report(Make("PS0402", DiagnosticSeverity.Info, "third of b"));

        DiagnosticSummary summary = sink.Summarize();

        Assert.AreEqual(0, summary.Dropped);
        Assert.HasCount(2, summary.Entries);
        DiagnosticSummaryEntry a = summary.Entries[0];
        DiagnosticSummaryEntry b = summary.Entries[1];
        Assert.AreEqual("PS0401", a.Code.Value);
        Assert.AreEqual(2, a.Count);
        Assert.AreSame(firstA, a.First);
        Assert.AreEqual(DiagnosticSeverity.Warning, a.Severity);
        Assert.AreEqual("PS0402", b.Code.Value);
        Assert.AreEqual(3, b.Count);
        Assert.AreSame(firstB, b.First);
        Assert.AreEqual(DiagnosticSeverity.Error, b.Severity, "The entry shows the highest severity the code was reported with.");
    }

    [TestMethod]
    [Requirement("FR-DIA-022")]
    public void Collecting_Summarize_SumsOccurrencesAndOrdersByCode()
    {
        var sink = new CollectingDiagnosticsSink();
        sink.Report(Make("PSA0401", occurrences: 3));
        sink.Report(Make("PS1102", occurrences: 5));
        sink.Report(Make("PS0411", occurrences: 1));
        sink.Report(Make("PS0411", occurrences: 99));

        DiagnosticSummary summary = sink.Summarize();

        string[] expected = ["PS0411", "PS1102", "PSA0401"];
        CollectionAssert.AreEqual(expected, summary.Entries.Select(e => e.Code.Value).ToArray());
        int[] expectedCounts = [100, 5, 3];
        CollectionAssert.AreEqual(expectedCounts, summary.Entries.Select(e => e.Count).ToArray());
    }

    [TestMethod]
    [Requirement("FR-DIA-022")]
    public void Collecting_Summarize_CapsTheCountAtIntMaxValue()
    {
        var sink = new CollectingDiagnosticsSink(0);

        sink.Report(Make(occurrences: int.MaxValue));
        sink.Report(Make(occurrences: int.MaxValue));

        Assert.AreEqual(int.MaxValue, sink.Summarize().Entries.Single().Count);
        Assert.AreEqual(int.MaxValue, sink.DroppedCount);
    }

    [TestMethod]
    [Requirement("FR-DIA-022")]
    public void Collecting_EmptySink_SummarizesToNothing()
    {
        DiagnosticSummary summary = new CollectingDiagnosticsSink().Summarize();

        Assert.IsEmpty(summary.Entries);
        Assert.AreEqual(0, summary.Dropped);
        Assert.IsEmpty(DiagnosticSummary.Empty.Entries);
        Assert.AreEqual(0, DiagnosticSummary.Empty.Dropped);
    }

    [TestMethod]
    [Requirement("FR-DIA-022")]
    public async Task Collecting_ReportedFromManyThreads_LosesNothing()
    {
        var sink = new CollectingDiagnosticsSink(5_000);
        const int Threads = 8;
        const int PerThread = 1_000;

        await Task.WhenAll(Enumerable.Range(0, Threads).Select(thread => Task.Run(() =>
        {
            Diagnostic diagnostic = Make("PS04" + (11 + (thread % 4)).ToString(System.Globalization.CultureInfo.InvariantCulture));
            for (int i = 0; i < PerThread; i++)
            {
                sink.Report(diagnostic);
                _ = sink.Count;
            }
        })));

        Assert.AreEqual(5_000, sink.Count);
        Assert.AreEqual((Threads * PerThread) - 5_000, sink.DroppedCount);
        DiagnosticSummary summary = sink.Summarize();
        Assert.HasCount(4, summary.Entries);
        Assert.IsTrue(summary.Entries.All(e => e.Count == 2 * PerThread));
    }

    [TestMethod]
    [Requirement("FR-DIA-025")]
    public void Collecting_ReportOnceFull_AllocatesNothing()
    {
        var sink = new CollectingDiagnosticsSink(1);
        Diagnostic diagnostic = Make();
        sink.Report(diagnostic);
        sink.Report(diagnostic);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 10_000; i++)
        {
            sink.Report(diagnostic);
        }

        Assert.AreEqual(0L, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [TestMethod]
    [Requirement("FR-DIA-022")]
    public void Summary_Records_CompareByValueForTheScalarMembers()
    {
        Diagnostic diagnostic = Make();
        var entry = new DiagnosticSummaryEntry(diagnostic.Code, DiagnosticSeverity.Warning, 2, diagnostic);

        Assert.AreEqual(entry, new DiagnosticSummaryEntry(diagnostic.Code, DiagnosticSeverity.Warning, 2, diagnostic));
        Assert.AreNotEqual(entry, entry with { Count = 3 });
        Assert.AreEqual(4, new DiagnosticSummary([entry], 4).Dropped);
    }
}
