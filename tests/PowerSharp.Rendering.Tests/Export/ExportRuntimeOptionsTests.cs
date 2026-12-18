// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Export;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Export;

/// <summary>Tests of <see cref="ExportRuntimeOptions"/>, <see cref="ExportProgress"/> and <see cref="ExportSummary"/> (T27.02.02, IR-PDF-005, FR-PDF-432).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("IR-PDF-005")]
[Requirement("FR-PDF-432")]
public sealed class ExportRuntimeOptionsTests
{
    // ------------------------------------------------------------------ ExportRuntimeOptions

    [TestMethod]
    public void Defaults_MatchTheSpec()
    {
        var options = new ExportRuntimeOptions();

        Assert.IsNull(options.Diagnostics);
        Assert.IsNull(options.Progress);
        Assert.AreEqual(1, options.MaxDegreeOfParallelism);
        Assert.AreSame(TimeProvider.System, options.Time);
        Assert.IsNull(options.Limits);
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(64)]
    [DataRow(int.MaxValue)]
    public void MaxDegreeOfParallelism_AtLeastOne_IsAccepted(int value)
    {
        var options = new ExportRuntimeOptions { MaxDegreeOfParallelism = value };

        Assert.AreEqual(value, options.MaxDegreeOfParallelism);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    [DataRow(int.MinValue)]
    public void MaxDegreeOfParallelism_BelowOne_ThrowsNamingTheProperty(int value)
    {
        ArgumentOutOfRangeException exception = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new ExportRuntimeOptions { MaxDegreeOfParallelism = value });

        Assert.AreEqual("value", exception.ParamName);
        Assert.AreEqual(value, exception.ActualValue);
    }

    [TestMethod]
    public void MaxDegreeOfParallelism_BelowOneInAWithCopy_ThrowsAndLeavesTheOriginalAlone()
    {
        var original = new ExportRuntimeOptions { MaxDegreeOfParallelism = 4 };

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = original with { MaxDegreeOfParallelism = 0 });

        Assert.AreEqual(4, original.MaxDegreeOfParallelism);
    }

    [TestMethod]
    public void Time_Null_ThrowsArgumentNullException()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => _ = new ExportRuntimeOptions { Time = null! });
    }

    [TestMethod]
    public void Time_FixedProvider_IsKept()
    {
        var clock = new TestClock();

        var options = new ExportRuntimeOptions { Time = clock };

        Assert.AreSame(clock, options.Time);
    }

    [TestMethod]
    public void With_ChangesOnlyTheNamedMemberOfACopy()
    {
        var sink = new RecordingSink();
        var progress = new Progress<ExportProgress>();
        var clock = new TestClock();
        var limits = new ResourceLimits();
        var original = new ExportRuntimeOptions
        {
            Diagnostics = sink,
            Progress = progress,
            MaxDegreeOfParallelism = 3,
            Time = clock,
            Limits = limits,
        };

        ExportRuntimeOptions copy = original with { MaxDegreeOfParallelism = 8 };

        Assert.AreEqual(8, copy.MaxDegreeOfParallelism);
        Assert.AreEqual(3, original.MaxDegreeOfParallelism);
        Assert.AreSame(sink, copy.Diagnostics);
        Assert.AreSame(progress, copy.Progress);
        Assert.AreSame(clock, copy.Time);
        Assert.AreSame(limits, copy.Limits);
    }

    [TestMethod]
    public void Equality_FollowsTheValuesOfTheMembers()
    {
        var clock = new TestClock();

        Assert.AreEqual(new ExportRuntimeOptions(), new ExportRuntimeOptions());
        Assert.AreEqual(new ExportRuntimeOptions { MaxDegreeOfParallelism = 2, Time = clock }, new ExportRuntimeOptions { MaxDegreeOfParallelism = 2, Time = clock });
        Assert.AreNotEqual(new ExportRuntimeOptions(), new ExportRuntimeOptions { MaxDegreeOfParallelism = 2 });
        Assert.AreNotEqual(new ExportRuntimeOptions(), new ExportRuntimeOptions { Time = clock });
        Assert.AreEqual(new ExportRuntimeOptions().GetHashCode(), new ExportRuntimeOptions().GetHashCode());
    }

    [TestMethod]
    public void Progress_Receiver_GetsTheReportsItIsGiven()
    {
        var received = new List<ExportProgress>();
        var options = new ExportRuntimeOptions { Progress = new ImmediateProgress(received.Add) };

        options.Progress!.Report(new ExportProgress(1, 3, ExportProgress.ScenePhase));
        options.Progress.Report(new ExportProgress(3, 3, ExportProgress.FinishPhase));

        Assert.HasCount(2, received);
        Assert.AreEqual(new ExportProgress(1, 3, "scene"), received[0]);
        Assert.AreEqual(new ExportProgress(3, 3, "finish"), received[1]);
    }

    // ------------------------------------------------------------------ ExportProgress

    [TestMethod]
    public void ExportProgress_PhaseNames_AreTheOnesOfTheSpec()
    {
        Assert.AreEqual("scene", ExportProgress.ScenePhase);
        Assert.AreEqual("write", ExportProgress.WritePhase);
        Assert.AreEqual("fonts", ExportProgress.FontsPhase);
        Assert.AreEqual("finish", ExportProgress.FinishPhase);
    }

    [TestMethod]
    public void ExportProgress_Members_AreWhatTheConstructorGot()
    {
        var progress = new ExportProgress(2, 10, ExportProgress.WritePhase);

        Assert.AreEqual(2, progress.PagesDone);
        Assert.AreEqual(10, progress.PageCount);
        Assert.AreEqual("write", progress.Phase);
        (int done, int count, string phase) = progress;
        Assert.AreEqual((2, 10, "write"), (done, count, phase));
    }

    [TestMethod]
    public void ExportProgress_IsAValueTypeThatComparesByValue()
    {
        Assert.IsTrue(typeof(ExportProgress).IsValueType);
        Assert.AreEqual(new ExportProgress(1, 2, "scene"), new ExportProgress(1, 2, "scene"));
        Assert.AreNotEqual(new ExportProgress(1, 2, "scene"), new ExportProgress(1, 2, "write"));
        Assert.AreNotEqual(new ExportProgress(1, 2, "scene"), new ExportProgress(2, 2, "scene"));
        Assert.AreEqual(new ExportProgress(1, 2, "scene").GetHashCode(), new ExportProgress(1, 2, "scene").GetHashCode());
    }

    // ------------------------------------------------------------------ ExportSummary

    [TestMethod]
    public void ExportSummary_Members_AreWhatTheConstructorGot()
    {
        Diagnostic[] diagnostics = [];

        var summary = new ExportSummary("pdf", 12, 34567L, diagnostics);

        Assert.AreEqual("pdf", summary.Format);
        Assert.AreEqual(12, summary.PageCount);
        Assert.AreEqual(34567L, summary.BytesWritten);
        Assert.AreSame(diagnostics, summary.Diagnostics);
    }

    [TestMethod]
    public void ExportSummary_ZeroCounts_AreAllowed()
    {
        var summary = new ExportSummary("svg", 0, 0, []);

        Assert.AreEqual(0, summary.PageCount);
        Assert.AreEqual(0L, summary.BytesWritten);
        Assert.IsEmpty(summary.Diagnostics);
    }

    [TestMethod]
    public void ExportSummary_Deconstruct_ReturnsTheMembers()
    {
        var summary = new ExportSummary("xps", 3, 99, []);

        (string format, int pages, long bytes, IReadOnlyList<Diagnostic> diagnostics) = summary;

        Assert.AreEqual(("xps", 3, 99L), (format, pages, bytes));
        Assert.AreSame(summary.Diagnostics, diagnostics);
    }

    [TestMethod]
    public void ExportSummary_NullFormat_ThrowsArgumentNullException()
    {
        ArgumentNullException exception = Assert.ThrowsExactly<ArgumentNullException>(() => _ = new ExportSummary(null!, 1, 1, []));

        Assert.AreEqual("Format", exception.ParamName);
    }

    [TestMethod]
    public void ExportSummary_NullDiagnostics_ThrowsArgumentNullException()
    {
        ArgumentNullException exception = Assert.ThrowsExactly<ArgumentNullException>(() => _ = new ExportSummary("pdf", 1, 1, null!));

        Assert.AreEqual("Diagnostics", exception.ParamName);
    }

    [TestMethod]
    public void ExportSummary_NegativePageCount_ThrowsArgumentOutOfRange()
    {
        ArgumentOutOfRangeException exception = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new ExportSummary("pdf", -1, 1, []));

        Assert.AreEqual("PageCount", exception.ParamName);
    }

    [TestMethod]
    public void ExportSummary_NegativeBytesWritten_ThrowsArgumentOutOfRange()
    {
        ArgumentOutOfRangeException exception = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new ExportSummary("pdf", 1, -1L, []));

        Assert.AreEqual("BytesWritten", exception.ParamName);
    }

    [TestMethod]
    public void ExportSummary_WithCopy_ChangesOneMemberAndIsCheckedToo()
    {
        var original = new ExportSummary("pdf", 5, 1000, []);

        ExportSummary copy = original with { PageCount = 6 };

        Assert.AreEqual(6, copy.PageCount);
        Assert.AreEqual(5, original.PageCount);
        Assert.AreEqual("pdf", copy.Format);
        Assert.AreEqual(1000L, copy.BytesWritten);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = original with { PageCount = -2 });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = original with { BytesWritten = -2 });
        Assert.ThrowsExactly<ArgumentNullException>(() => _ = original with { Format = null! });
        Assert.ThrowsExactly<ArgumentNullException>(() => _ = original with { Diagnostics = null! });
    }

    [TestMethod]
    public void ExportSummary_Equality_UsesTheValuesAndTheListInstance()
    {
        IReadOnlyList<Diagnostic> shared = [];

        Assert.AreEqual(new ExportSummary("pdf", 1, 2, shared), new ExportSummary("pdf", 1, 2, shared));
        Assert.AreNotEqual(new ExportSummary("pdf", 1, 2, shared), new ExportSummary("svg", 1, 2, shared));
        Assert.AreNotEqual(new ExportSummary("pdf", 1, 2, shared), new ExportSummary("pdf", 2, 2, shared));
        Assert.AreNotEqual(new ExportSummary("pdf", 1, 2, shared), new ExportSummary("pdf", 1, 3, shared));
    }

    private sealed class ImmediateProgress(Action<ExportProgress> handler) : IProgress<ExportProgress>
    {
        public void Report(ExportProgress value)
        {
            handler(value);
        }
    }

    private sealed class RecordingSink : IDiagnosticsSink
    {
        public DiagnosticAction Report(Diagnostic diagnostic)
        {
            return DiagnosticAction.Continue;
        }
    }
}
