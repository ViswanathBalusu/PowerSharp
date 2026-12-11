// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing.Diagnostics;

namespace PowerSharp.Testing.Tests.Diagnostics;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TST-022")]
public sealed class StrictDiagnosticsScopeTests
{
    [TestMethod]
    public void Dispose_NothingRecorded_Passes()
    {
        using var scope = new StrictDiagnosticsScope();

        Assert.IsEmpty(scope.Unexpected);
    }

    [TestMethod]
    public void Dispose_OnlyInformation_PassesAtTheDefaultThreshold()
    {
        using (var scope = new StrictDiagnosticsScope())
        {
            scope.Sink.Report(RecordingDiagnosticsSinkTests.Make("PS0403", DiagnosticSeverity.Info));
        }
    }

    [TestMethod]
    [DataRow(DiagnosticSeverity.Warning)]
    [DataRow(DiagnosticSeverity.Error)]
    public void Dispose_UnexpectedWarningOrError_FailsAndListsIt(DiagnosticSeverity severity)
    {
        var scope = new StrictDiagnosticsScope();
        scope.Sink.Report(RecordingDiagnosticsSinkTests.Make("PS0411", severity, new DiagnosticLocation("/ppt/slides/slide1.xml", Line: 4)));

        AssertFailedException failure = Assert.ThrowsExactly<AssertFailedException>(scope.Dispose);

        StringAssert.Contains(failure.Message, "Strict diagnostics: 1 unexpected diagnostic(s) of severity warning or higher.");
        StringAssert.Contains(failure.Message, "PS0411 " + (severity == DiagnosticSeverity.Warning ? "warning" : "error") + " at part=/ppt/slides/slide1.xml line=4");
        StringAssert.Contains(failure.Message, "Allow(\"PSnnnn\")");
    }

    [TestMethod]
    public void Dispose_AllowedCodes_AreNotUnexpected()
    {
        using (var scope = new StrictDiagnosticsScope(DiagnosticSeverity.Warning, "PS0411"))
        {
            scope.Allow("PSA3801").Sink.Report(RecordingDiagnosticsSinkTests.Make("PS0411"));
            scope.Sink.Report(RecordingDiagnosticsSinkTests.Make("PSA3801", DiagnosticSeverity.Error));
            scope.Sink.AssertCodes("PS0411", "PSA3801");
        }

        var other = new StrictDiagnosticsScope(DiagnosticSeverity.Warning, "PS0411");
        other.Sink.Report(RecordingDiagnosticsSinkTests.Make("PS0412"));
        Assert.ThrowsExactly<AssertFailedException>(other.Dispose);
    }

    [TestMethod]
    public void Threshold_Error_LetsWarningsPass()
    {
        using (var scope = new StrictDiagnosticsScope(DiagnosticSeverity.Error))
        {
            scope.Sink.Report(RecordingDiagnosticsSinkTests.Make("PS0411", DiagnosticSeverity.Warning));
        }

        var failing = new StrictDiagnosticsScope(DiagnosticSeverity.Error);
        failing.Sink.Report(RecordingDiagnosticsSinkTests.Make("PS0413", DiagnosticSeverity.Error));
        Assert.ThrowsExactly<AssertFailedException>(failing.Dispose);
    }

    [TestMethod]
    public void Threshold_Info_FailsOnInformation()
    {
        var scope = new StrictDiagnosticsScope(DiagnosticSeverity.Info);
        scope.Sink.Report(RecordingDiagnosticsSinkTests.Make("PS0403", DiagnosticSeverity.Info));

        Assert.ThrowsExactly<AssertFailedException>(scope.Dispose);
    }

    [TestMethod]
    public void Scope_OverAnExistingSink_IgnoresWhatWasRecordedBefore()
    {
        var sink = new RecordingDiagnosticsSink();
        sink.Report(RecordingDiagnosticsSinkTests.Make("PS0411"));

        using (StrictDiagnosticsScope scope = sink.Strict())
        {
            Assert.AreSame(sink, scope.Sink);
            sink.Report(RecordingDiagnosticsSinkTests.Make("PS0403", DiagnosticSeverity.Info));
        }

        StrictDiagnosticsScope failing = sink.Strict(DiagnosticSeverity.Warning, "PS0412");
        sink.Report(RecordingDiagnosticsSinkTests.Make("PS0412"));
        sink.Report(RecordingDiagnosticsSinkTests.Make("PS0413"));
        IReadOnlyList<Diagnostic> unexpected = failing.Unexpected;
        Assert.HasCount(1, unexpected);
        Assert.AreEqual("PS0413", unexpected[0].Code.Value);
        Assert.ThrowsExactly<AssertFailedException>(failing.Dispose);
    }

    [TestMethod]
    public void Verify_CanBeCalledInsideTheBodyAndDisposeStillChecksTheRest()
    {
        var scope = new StrictDiagnosticsScope();
        scope.Verify();
        scope.Sink.Report(RecordingDiagnosticsSinkTests.Make("PS0411"));

        Assert.ThrowsExactly<AssertFailedException>(scope.Verify);
        Assert.ThrowsExactly<AssertFailedException>(scope.Dispose);
    }

    [TestMethod]
    public void Dispose_CalledTwice_ChecksOnce()
    {
        var scope = new StrictDiagnosticsScope();
        scope.Sink.Report(RecordingDiagnosticsSinkTests.Make("PS0411"));

        Assert.ThrowsExactly<AssertFailedException>(scope.Dispose);
        scope.Dispose();
    }

    [TestMethod]
    public void Allow_TextThatIsNotACode_ThrowsArgumentException()
    {
        var scope = new StrictDiagnosticsScope();

        Assert.ThrowsExactly<ArgumentException>(() => scope.Allow("PS411"));
        Assert.ThrowsExactly<ArgumentException>(() => new StrictDiagnosticsScope(DiagnosticSeverity.Warning, "nope"));
        Assert.ThrowsExactly<ArgumentNullException>(() => new StrictDiagnosticsScope(null!));
    }

    [TestMethod]
    public void Run_BodyWithoutUnexpectedDiagnostics_Passes()
    {
        StrictDiagnosticsScope.Run(sink => sink.Report(RecordingDiagnosticsSinkTests.Make("PS0403", DiagnosticSeverity.Info)));
        StrictDiagnosticsScope.Run(sink => sink.Report(RecordingDiagnosticsSinkTests.Make("PS0411")), DiagnosticSeverity.Warning, "PS0411");
    }

    [TestMethod]
    public void Run_BodyWithAnUnexpectedWarning_Fails()
    {
        Assert.ThrowsExactly<AssertFailedException>(() => StrictDiagnosticsScope.Run(sink => sink.Report(RecordingDiagnosticsSinkTests.Make("PS0411"))));
    }

    [TestMethod]
    public void Run_BodyThatThrows_KeepsItsOwnException()
    {
        InvalidOperationException thrown = Assert.ThrowsExactly<InvalidOperationException>(() => StrictDiagnosticsScope.Run(sink =>
        {
            sink.Report(RecordingDiagnosticsSinkTests.Make("PS0411"));
            throw new InvalidOperationException("the body failed");
        }));

        Assert.AreEqual("the body failed", thrown.Message);
    }

    [TestMethod]
    public async Task RunAsync_VerifiesAfterTheBodyCompleted()
    {
        await StrictDiagnosticsScope.RunAsync(async sink =>
        {
            await Task.Yield();
            sink.Report(RecordingDiagnosticsSinkTests.Make("PS0403", DiagnosticSeverity.Info));
        });

        await Assert.ThrowsExactlyAsync<AssertFailedException>(() => StrictDiagnosticsScope.RunAsync(async sink =>
        {
            await Task.Yield();
            sink.Report(RecordingDiagnosticsSinkTests.Make("PS0411"));
        }));
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => StrictDiagnosticsScope.RunAsync(async sink =>
        {
            await Task.Yield();
            sink.Report(RecordingDiagnosticsSinkTests.Make("PS0411"));
            throw new InvalidOperationException("the body failed");
        }));
    }
}
