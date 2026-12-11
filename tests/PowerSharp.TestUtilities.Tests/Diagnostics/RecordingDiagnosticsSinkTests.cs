// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing.Diagnostics;

namespace PowerSharp.Testing.Tests.Diagnostics;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TST-022")]
public sealed class RecordingDiagnosticsSinkTests
{
    internal static Diagnostic Make(string code, DiagnosticSeverity severity = DiagnosticSeverity.Warning, DiagnosticLocation? location = null, int occurrences = 1, params (string Name, string Value)[] arguments)
    {
        return new Diagnostic
        {
            Code = DiagnosticCode.Parse(code),
            Severity = severity,
            Category = DiagnosticCategory.MinorFormattingLoss,
            Message = "Message of " + code + ".",
            Location = location,
            Occurrences = occurrences,
            Arguments = [.. arguments.Select(a => new KeyValuePair<string, string>(a.Name, a.Value))],
        };
    }

    [TestMethod]
    public void Report_RecordsInReportOrderAndAnswersContinue()
    {
        var sink = new RecordingDiagnosticsSink();

        DiagnosticAction first = sink.Report(Make("PS0411"));
        DiagnosticAction second = sink.Report(Make("PS0501", DiagnosticSeverity.Info));

        Assert.AreEqual(DiagnosticAction.Continue, first);
        Assert.AreEqual(DiagnosticAction.Continue, second);
        Assert.AreEqual(2, sink.Count);
        string[] expected = ["PS0411", "PS0501"];
        CollectionAssert.AreEqual(expected, sink.Codes.ToArray());
        Assert.AreEqual("PS0411", sink.Diagnostics[0].Code.Value);
    }

    [TestMethod]
    public void Report_SinkWithAbortResponse_AnswersAbortAndStillRecords()
    {
        var sink = new RecordingDiagnosticsSink(DiagnosticAction.Abort);

        DiagnosticAction action = sink.Report(Make("PS0504", DiagnosticSeverity.Error));

        Assert.AreEqual(DiagnosticAction.Abort, action);
        sink.AssertCodes("PS0504");
    }

    [TestMethod]
    public void Report_Null_Throws()
    {
        var sink = new RecordingDiagnosticsSink();

        Assert.ThrowsExactly<ArgumentNullException>(() => sink.Report(null!));
    }

    [TestMethod]
    public void IsEnabled_FollowsMinimumSeverity()
    {
        var sink = new RecordingDiagnosticsSink { MinimumSeverity = DiagnosticSeverity.Warning };

        Assert.IsFalse(sink.IsEnabled(DiagnosticSeverity.Info));
        Assert.IsTrue(sink.IsEnabled(DiagnosticSeverity.Warning));
        Assert.IsTrue(sink.IsEnabled(DiagnosticSeverity.Error));
        Assert.IsTrue(new RecordingDiagnosticsSink().IsEnabled(DiagnosticSeverity.Info));
    }

    [TestMethod]
    public void Diagnostics_IsASnapshotAndClearForgetsEverything()
    {
        var sink = new RecordingDiagnosticsSink();
        sink.Report(Make("PS0411"));
        IReadOnlyList<Diagnostic> snapshot = sink.Diagnostics;

        sink.Report(Make("PS0412"));
        Assert.HasCount(1, snapshot);
        sink.Clear();

        Assert.AreEqual(0, sink.Count);
        sink.AssertNone();
        Assert.HasCount(1, snapshot);
    }

    [TestMethod]
    public void Report_FromManyThreads_RecordsEveryDiagnosticOnce()
    {
        var sink = new RecordingDiagnosticsSink();

        Parallel.For(0, 8, _ =>
        {
            for (int i = 0; i < 250; i++)
            {
                sink.Report(Make("PS0411"));
            }
        });

        sink.AssertCount(2000);
        sink.AssertCount("PS0411", 2000);
    }

    [TestMethod]
    public void Sink_UsedThroughACompositeSink_RecordsWhatIsReported()
    {
        var sink = new RecordingDiagnosticsSink();
        IDiagnosticsSink composite = DiagnosticsSinks.Composite(sink, DiagnosticsSinks.Null);

        composite.Report(Make("PS0411"));

        sink.AssertCodes("PS0411");
    }

    [TestMethod]
    public void AssertCodes_ExactSequence_Passes()
    {
        var sink = new RecordingDiagnosticsSink();
        sink.Report(Make("PS0411"));
        sink.Report(Make("PSA3801", DiagnosticSeverity.Error));
        sink.Report(Make("PS0411"));

        sink.AssertCodes("PS0411", "PSA3801", "PS0411");
    }

    [TestMethod]
    public void AssertCodes_WrongOrderOrCount_FailsAndListsWhatWasRecorded()
    {
        var sink = new RecordingDiagnosticsSink();
        sink.Report(Make("PS0411", location: new DiagnosticLocation("/ppt/slides/slide1.xml", Line: 7, Column: 3)));
        sink.Report(Make("PS0412", DiagnosticSeverity.Error, occurrences: 5));

        AssertFailedException wrongOrder = Assert.ThrowsExactly<AssertFailedException>(() => sink.AssertCodes("PS0412", "PS0411"));
        AssertFailedException missing = Assert.ThrowsExactly<AssertFailedException>(() => sink.AssertCodes("PS0411"));
        AssertFailedException extra = Assert.ThrowsExactly<AssertFailedException>(() => sink.AssertCodes("PS0411", "PS0412", "PS0413"));

        StringAssert.Contains(wrongOrder.Message, "Expected the codes [PS0412, PS0411] in this order.");
        StringAssert.Contains(wrongOrder.Message, "Recorded diagnostics (2):");
        StringAssert.Contains(wrongOrder.Message, "PS0411 warning at part=/ppt/slides/slide1.xml line=7 column=3: Message of PS0411.");
        StringAssert.Contains(wrongOrder.Message, "PS0412 error (x5): Message of PS0412.");
        StringAssert.Contains(missing.Message, "Expected the codes [PS0411]");
        StringAssert.Contains(extra.Message, "[PS0411, PS0412, PS0413]");
    }

    [TestMethod]
    public void AssertCodes_WithoutArguments_AssertsNothingWasRecorded()
    {
        var sink = new RecordingDiagnosticsSink();
        sink.AssertCodes();
        sink.Report(Make("PS0411"));

        Assert.ThrowsExactly<AssertFailedException>(() => sink.AssertCodes());
    }

    [TestMethod]
    [DataRow("PS411")]
    [DataRow("pS0411")]
    [DataRow("")]
    [DataRow("0411")]
    public void AssertCodes_TextThatIsNotACode_ThrowsArgumentException(string text)
    {
        var sink = new RecordingDiagnosticsSink();

        Assert.ThrowsExactly<ArgumentException>(() => sink.AssertCodes(text));
        Assert.ThrowsExactly<ArgumentException>(() => sink.AssertCount(text, 0));
        Assert.ThrowsExactly<ArgumentException>(() => sink.AssertNone(text));
        Assert.ThrowsExactly<ArgumentException>(() => sink.With(text));
    }

    [TestMethod]
    public void AssertCodesInAnyOrder_SameMultiset_PassesAndDifferentMultisetFails()
    {
        var sink = new RecordingDiagnosticsSink();
        sink.Report(Make("PS0412"));
        sink.Report(Make("PS0411"));
        sink.Report(Make("PS0411"));

        sink.AssertCodesInAnyOrder("PS0411", "PS0412", "PS0411");

        Assert.ThrowsExactly<AssertFailedException>(() => sink.AssertCodesInAnyOrder("PS0411", "PS0412"));
        Assert.ThrowsExactly<AssertFailedException>(() => sink.AssertCodesInAnyOrder("PS0411", "PS0412", "PS0412"));
    }

    [TestMethod]
    public void AssertCount_Total_ByCodeAndBySeverity()
    {
        var sink = new RecordingDiagnosticsSink();
        sink.Report(Make("PS0411", DiagnosticSeverity.Info));
        sink.Report(Make("PS0411", DiagnosticSeverity.Warning));
        sink.Report(Make("PS0412", DiagnosticSeverity.Warning));
        sink.Report(Make("PS0413", DiagnosticSeverity.Error, occurrences: 40));

        sink.AssertCount(4);
        sink.AssertCount("PS0411", 2);
        sink.AssertCount("PS0499", 0);
        sink.AssertCount(DiagnosticSeverity.Warning, 2);
        sink.AssertCount(DiagnosticSeverity.Info, 1);
        sink.AssertCount(DiagnosticSeverity.Error, 1);
        AssertFailedException total = Assert.ThrowsExactly<AssertFailedException>(() => sink.AssertCount(3));
        AssertFailedException byCode = Assert.ThrowsExactly<AssertFailedException>(() => sink.AssertCount("PS0411", 1));
        AssertFailedException bySeverity = Assert.ThrowsExactly<AssertFailedException>(() => sink.AssertCount(DiagnosticSeverity.Error, 2));
        StringAssert.Contains(total.Message, "Expected 3 diagnostics.");
        StringAssert.Contains(byCode.Message, "Expected 1 of PS0411 but found 2.");
        StringAssert.Contains(bySeverity.Message, "Expected 2 diagnostics of severity error but found 1.");
    }

    [TestMethod]
    public void AssertNone_ByNothingSeverityOrCode()
    {
        var sink = new RecordingDiagnosticsSink();
        sink.AssertNone();
        sink.AssertNone(DiagnosticSeverity.Info);
        sink.Report(Make("PS0403", DiagnosticSeverity.Info));

        sink.AssertNone(DiagnosticSeverity.Warning);
        sink.AssertNone("PS0411");
        Assert.ThrowsExactly<AssertFailedException>(() => sink.AssertNone());
        Assert.ThrowsExactly<AssertFailedException>(() => sink.AssertNone(DiagnosticSeverity.Info));
        Assert.ThrowsExactly<AssertFailedException>(() => sink.AssertNone("PS0403"));
        sink.Report(Make("PS0411", DiagnosticSeverity.Warning));
        AssertFailedException warning = Assert.ThrowsExactly<AssertFailedException>(() => sink.AssertNone(DiagnosticSeverity.Warning));
        StringAssert.Contains(warning.Message, "Expected no diagnostics of severity warning or higher.");
        StringAssert.Contains(warning.Message, "PS0411 warning");
        sink.Clear();
        sink.Report(Make("PS0413", DiagnosticSeverity.Error));
        Assert.ThrowsExactly<AssertFailedException>(() => sink.AssertNone(DiagnosticSeverity.Warning));
    }

    [TestMethod]
    public void AssertSeverity_EveryDiagnosticOfTheCodeHasTheSeverity()
    {
        var sink = new RecordingDiagnosticsSink();
        sink.Report(Make("PS0411", DiagnosticSeverity.Warning));
        sink.Report(Make("PS0411", DiagnosticSeverity.Warning));
        sink.Report(Make("PS0412", DiagnosticSeverity.Info));
        sink.Report(Make("PS0412", DiagnosticSeverity.Error));

        sink.AssertSeverity("PS0411", DiagnosticSeverity.Warning);
        Assert.ThrowsExactly<AssertFailedException>(() => sink.AssertSeverity("PS0411", DiagnosticSeverity.Error));
        Assert.ThrowsExactly<AssertFailedException>(() => sink.AssertSeverity("PS0412", DiagnosticSeverity.Error));
        Assert.ThrowsExactly<AssertFailedException>(() => sink.AssertSeverity("PS0499", DiagnosticSeverity.Error));
    }

    [TestMethod]
    public void AssertLocation_ExactLocationOfTheOneDiagnostic()
    {
        var location = new DiagnosticLocation("/ppt/slides/slide2.xml", Line: 12, Column: 4, SlideIndex: 1);
        var sink = new RecordingDiagnosticsSink();
        sink.Report(Make("PS0411", location: location));
        sink.Report(Make("PS0412"));

        sink.AssertLocation("PS0411", location);
        sink.AssertLocation("PS0412", null);
        AssertFailedException other = Assert.ThrowsExactly<AssertFailedException>(() => sink.AssertLocation("PS0411", location with { Line = 13 }));
        Assert.ThrowsExactly<AssertFailedException>(() => sink.AssertLocation("PS0411", null));
        Assert.ThrowsExactly<AssertFailedException>(() => sink.AssertLocation("PS0412", location));
        Assert.ThrowsExactly<AssertFailedException>(() => sink.AssertLocation("PS0499", location));
        StringAssert.Contains(other.Message, "Expected PS0411 at part=/ppt/slides/slide2.xml line=13 column=4 slide=1 but it is at part=/ppt/slides/slide2.xml line=12 column=4 slide=1.");
    }

    [TestMethod]
    public void AssertLocation_SeveralDiagnosticsWithTheCode_Fails()
    {
        var sink = new RecordingDiagnosticsSink();
        sink.Report(Make("PS0411", location: new DiagnosticLocation(Line: 1)));
        sink.Report(Make("PS0411", location: new DiagnosticLocation(Line: 2)));

        AssertFailedException failure = Assert.ThrowsExactly<AssertFailedException>(() => sink.AssertLocation("PS0411", new DiagnosticLocation(Line: 1)));

        StringAssert.Contains(failure.Message, "Expected exactly one PS0411 but found 2.");
    }

    [TestMethod]
    public void AssertLocations_InReportOrder()
    {
        var first = new DiagnosticLocation("/a.xml", Line: 1);
        var second = new DiagnosticLocation("/b.xml", PageIndex: 3);
        var sink = new RecordingDiagnosticsSink();
        sink.Report(Make("PS0411", location: first));
        sink.Report(Make("PS0412"));
        sink.Report(Make("PS0411", location: second));
        sink.Report(Make("PS0411"));

        sink.AssertLocations("PS0411", first, second, null);
        sink.AssertLocations("PS0499");
        Assert.ThrowsExactly<AssertFailedException>(() => sink.AssertLocations("PS0411", second, first, null));
        Assert.ThrowsExactly<AssertFailedException>(() => sink.AssertLocations("PS0411", first, second));
    }

    [TestMethod]
    public void AssertPart_EveryDiagnosticOfTheCodeIsInThePart()
    {
        var sink = new RecordingDiagnosticsSink();
        sink.Report(Make("PS0411", location: new DiagnosticLocation("/ppt/slides/slide1.xml")));
        sink.Report(Make("PS0411", location: new DiagnosticLocation("/ppt/slides/slide1.xml", Line: 9)));
        sink.Report(Make("PS0412", location: new DiagnosticLocation("/ppt/slides/slide2.xml")));
        sink.Report(Make("PS0413"));

        sink.AssertPart("PS0411", "/ppt/slides/slide1.xml");
        Assert.ThrowsExactly<AssertFailedException>(() => sink.AssertPart("PS0411", "/ppt/slides/slide2.xml"));
        Assert.ThrowsExactly<AssertFailedException>(() => sink.AssertPart("PS0413", "/ppt/slides/slide1.xml"));
        Assert.ThrowsExactly<AssertFailedException>(() => sink.AssertPart("PS0499", "/ppt/slides/slide1.xml"));
    }

    [TestMethod]
    public void AssertArgument_ValueOfATemplateArgument()
    {
        var sink = new RecordingDiagnosticsSink();
        sink.Report(Make("PS0411", arguments: [("value", "300"), ("attribute", "sz")]));

        sink.AssertArgument("PS0411", "value", "300");
        sink.AssertArgument("PS0411", "attribute", "sz");
        AssertFailedException wrong = Assert.ThrowsExactly<AssertFailedException>(() => sink.AssertArgument("PS0411", "value", "301"));
        AssertFailedException missing = Assert.ThrowsExactly<AssertFailedException>(() => sink.AssertArgument("PS0411", "type", "int"));
        StringAssert.Contains(wrong.Message, "Expected the argument value of PS0411 to be \"301\" but it is \"300\".");
        StringAssert.Contains(missing.Message, "but it is missing.");
    }

    [TestMethod]
    public void With_AtOrAbove_AndOnly_FilterTheRecording()
    {
        var sink = new RecordingDiagnosticsSink();
        sink.Report(Make("PS0411", DiagnosticSeverity.Info));
        sink.Report(Make("PS0412", DiagnosticSeverity.Warning));
        sink.Report(Make("PS0412", DiagnosticSeverity.Error));

        Assert.HasCount(2, sink.With("PS0412"));
        Assert.IsEmpty(sink.With("PS0499"));
        Assert.HasCount(2, sink.AtOrAbove(DiagnosticSeverity.Warning));
        Assert.HasCount(3, sink.AtOrAbove(DiagnosticSeverity.Info));
        Assert.AreEqual(DiagnosticSeverity.Info, sink.Only("PS0411").Severity);
        Assert.ThrowsExactly<AssertFailedException>(() => sink.Only("PS0412"));
        Assert.ThrowsExactly<AssertFailedException>(() => sink.Only("PS0499"));
    }

    [TestMethod]
    public void FailureMessage_ListsAtMostFiftyDiagnostics()
    {
        var sink = new RecordingDiagnosticsSink();
        for (int i = 0; i < 60; i++)
        {
            sink.Report(Make("PS0411"));
        }

        AssertFailedException failure = Assert.ThrowsExactly<AssertFailedException>(() => sink.AssertNone());

        StringAssert.Contains(failure.Message, "Recorded diagnostics (60):");
        StringAssert.Contains(failure.Message, "... and 10 more");
    }

    [TestMethod]
    public void FailureMessage_DescribesEveryLocationField()
    {
        var sink = new RecordingDiagnosticsSink();
        sink.Report(Make("PS0411", location: new DiagnosticLocation("/p.xml", 4096, 3, 5, "/p:sld/p:cSld", "rec/1", 2, 7)));

        AssertFailedException failure = Assert.ThrowsExactly<AssertFailedException>(() => sink.AssertNone());

        StringAssert.Contains(failure.Message, "at part=/p.xml line=3 column=5 offset=4096 xpath=/p:sld/p:cSld record=rec/1 slide=2 page=7");
    }
}
