// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Fuzz.Tests.Fixtures;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;

namespace PowerSharp.Fuzz.Tests;

/// <summary>Tests of the oracle of T36.06.01 (FR-TST-213): which runs are findings and which are accepted ways to fail.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class OracleTests
{
    private static readonly Oracle s_oracle = new();

    private static Exception Thrown(Exception exception)
    {
        try
        {
            throw exception;
        }
        catch (Exception caught)
        {
            return caught;
        }
    }

    private static OracleVerdict Judge(Exception? exception = null, TimeSpan? elapsed = null, long memory = 0, Oracle? oracle = null, Func<RunObservation, RunObservation>? more = null)
    {
        var observation = new RunObservation { Exception = exception, Elapsed = elapsed ?? TimeSpan.FromMilliseconds(5), MemoryBytes = memory };
        return (oracle ?? s_oracle).Evaluate(more is null ? observation : more(observation));
    }

    // ------------------------------------------------------------------ passing runs

    [TestMethod]
    public void Evaluate_RunWithoutProblems_IsClean()
    {
        OracleVerdict verdict = Judge();

        Assert.IsFalse(verdict.IsFailure);
        Assert.AreEqual(RunOutcome.Clean, verdict.Outcome);
        Assert.IsEmpty(verdict.Violations);
        Assert.IsNull(verdict.Primary);
        Assert.IsNull(verdict.AcceptedExceptionType);
    }

    [TestMethod]
    public void Evaluate_PowerSharpException_IsAnAcceptedFailure()
    {
        OracleVerdict verdict = Judge(Thrown(new ResourceLimitExceededException(LimitIds.MaxImagePixels, 1, 2)));

        Assert.IsFalse(verdict.IsFailure);
        Assert.AreEqual(RunOutcome.AcceptedFailure, verdict.Outcome);
        Assert.AreEqual("PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException", verdict.AcceptedExceptionType);
    }

    [TestMethod]
    public void Evaluate_Cancellation_IsAnAcceptedFailure()
    {
        Assert.AreEqual(RunOutcome.AcceptedFailure, Judge(Thrown(new OperationCanceledException())).Outcome);
        Assert.AreEqual(RunOutcome.AcceptedFailure, Judge(Thrown(new TaskCanceledException())).Outcome);
        Assert.AreEqual("System.Threading.Tasks.TaskCanceledException", Judge(Thrown(new TaskCanceledException())).AcceptedExceptionType);
    }

    [TestMethod]
    public void Evaluate_TimeAndMemoryAtTheBudget_Pass()
    {
        OracleVerdict verdict = Judge(elapsed: OracleOptions.DefaultTimeBudget, memory: OracleOptions.DefaultMemoryBudgetBytes);

        Assert.IsFalse(verdict.IsFailure);
    }

    // ------------------------------------------------------------------ exceptions

    [TestMethod]
    [DataRow(typeof(InvalidOperationException))]
    [DataRow(typeof(IndexOutOfRangeException))]
    [DataRow(typeof(NullReferenceException))]
    [DataRow(typeof(InvalidCastException))]
    [DataRow(typeof(InsufficientExecutionStackException))]
    [DataRow(typeof(FormatException))]
    [DataRow(typeof(InvalidDataException))]
    [DataRow(typeof(ArithmeticException))]
    [DataRow(typeof(NotSupportedException))]
    public void Evaluate_OtherExceptionType_IsAnUnexpectedException(Type type)
    {
        var exception = (Exception)Activator.CreateInstance(type)!;

        OracleVerdict verdict = Judge(Thrown(exception));

        Assert.IsTrue(verdict.IsFailure);
        Assert.AreEqual(RunOutcome.Failed, verdict.Outcome);
        Assert.AreEqual(FindingKind.UnexpectedException, verdict.Primary!.Kind);
        Assert.AreEqual(FindingKind.UnexpectedException, verdict.Primary.Signature.Kind);
        Assert.AreEqual(type.FullName, verdict.Primary.Signature.ExceptionType);
        StringAssert.Contains(verdict.Primary.Message, type.FullName!, StringComparison.Ordinal);
        Assert.IsNull(verdict.AcceptedExceptionType);
    }

    [TestMethod]
    public void Evaluate_ArgumentException_IsUnexpectedUnlessTheTargetDocumentsIt()
    {
        Exception argument = Thrown(new ArgumentException("bad", "options"));

        Assert.AreEqual(FindingKind.UnexpectedException, Judge(argument).Primary!.Kind);
        Assert.AreEqual(FindingKind.UnexpectedException, Judge(Thrown(new ArgumentNullException("data"))).Primary!.Kind);
    }

    [TestMethod]
    public void Evaluate_DocumentedArgumentException_IsAccepted()
    {
        Oracle oracle = new(new OracleOptions { IsDocumentedArgumentException = static exception => exception.ParamName == "options" });

        Assert.AreEqual(RunOutcome.AcceptedFailure, Judge(Thrown(new ArgumentException("bad", "options")), oracle: oracle).Outcome);
        Assert.AreEqual(RunOutcome.AcceptedFailure, Judge(Thrown(new ArgumentOutOfRangeException("options")), oracle: oracle).Outcome);
        Assert.AreEqual(FindingKind.UnexpectedException, Judge(Thrown(new ArgumentException("bad", "data")), oracle: oracle).Primary!.Kind);
        // The predicate only decides about argument exceptions.
        Assert.AreEqual(FindingKind.UnexpectedException, Judge(Thrown(new InvalidOperationException()), oracle: oracle).Primary!.Kind);
    }

    [TestMethod]
    public void Evaluate_ReflectionAndTaskWrappers_AreJudgedByTheInnerException()
    {
        Exception accepted = new System.Reflection.TargetInvocationException(new ResourceLimitExceededException(LimitIds.MaxSlides, 1, 2));
        Exception unexpected = new AggregateException(new IndexOutOfRangeException());
        Exception several = new AggregateException(new OperationCanceledException(), new OperationCanceledException());

        Assert.AreEqual(RunOutcome.AcceptedFailure, Judge(Thrown(accepted)).Outcome);
        Assert.AreEqual(FindingKind.UnexpectedException, Judge(Thrown(unexpected)).Primary!.Kind);
        Assert.AreEqual("System.IndexOutOfRangeException", Judge(Thrown(unexpected)).Primary!.Signature.ExceptionType);
        // An aggregate of several failures stays an aggregate, which is not an accepted type.
        Assert.AreEqual(FindingKind.UnexpectedException, Judge(Thrown(several)).Primary!.Kind);
    }

    [TestMethod]
    public void Evaluate_UnexpectedException_SignatureCarriesTheFramesAndNotTheMessage()
    {
        Oracle oracle = new(new OracleOptions { Signature = new StackSignatureOptions { IncludePrefixes = ["PowerSharp.Fuzz.Tests.Fixtures."], ExcludePrefixes = [] } });
        Exception exception = Catch(() => Throwers.Outer());

        OracleViolation violation = Judge(exception, oracle: oracle).Primary!;

        CollectionAssert.AreEqual(
            new[] { "PowerSharp.Fuzz.Tests.Fixtures.Throwers.Inner", "PowerSharp.Fuzz.Tests.Fixtures.Throwers.Outer" },
            violation.Signature.Frames.ToArray());
        Assert.DoesNotContain("12345", violation.Signature.Text, StringComparison.Ordinal);
    }

    [TestMethod]
    public void Evaluate_LongMultiLineMessage_IsShortenedToOneLine()
    {
        string message = "first line\r\nsecond line " + new string('x', 1000);

        OracleViolation violation = Judge(Thrown(new InvalidOperationException(message))).Primary!;

        Assert.DoesNotContain('\n', violation.Message);
        Assert.DoesNotContain('\r', violation.Message);
        Assert.IsLessThan(400, violation.Message.Length);
        Assert.EndsWith("...", violation.Message, StringComparison.Ordinal);
    }

    private static Exception Catch(Action action)
    {
        try
        {
            action();
        }
        catch (Exception exception)
        {
            return exception;
        }

        throw new AssertFailedException("The action did not throw.");
    }

    // ------------------------------------------------------------------ assertions

    [TestMethod]
    public void Evaluate_CapturedAssertionMessage_IsADebugAssertion()
    {
        OracleVerdict verdict = Judge(more: o => o with { AssertionMessage = "length >= 0\nat Reader.Read" });

        Assert.AreEqual(FindingKind.DebugAssertion, verdict.Primary!.Kind);
        Assert.DoesNotContain('\n', verdict.Primary.Message);
        StringAssert.Contains(verdict.Primary.Message, "length >= 0", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Evaluate_RuntimeAssertionException_IsADebugAssertion()
    {
        OracleVerdict verdict = Judge(Thrown(new DebugAssertException("Debug.Assert failed")));

        Assert.AreEqual(1, verdict.Violations.Count);
        Assert.AreEqual(FindingKind.DebugAssertion, verdict.Primary!.Kind);
    }

    [TestMethod]
    public void Evaluate_AssertionSeenAsMessageAndException_IsOneFinding()
    {
        OracleVerdict verdict = Judge(Thrown(new DebugAssertException("Debug.Assert failed")), more: o => o with { AssertionMessage = "Debug.Assert failed" });

        Assert.AreEqual(1, verdict.Violations.Count);
        Assert.AreEqual(FindingKind.DebugAssertion, verdict.Primary!.Kind);
    }

    [TestMethod]
    public void Evaluate_AssertionAndOtherException_BothAreReported()
    {
        OracleVerdict verdict = Judge(Thrown(new InvalidOperationException()), more: o => o with { AssertionMessage = "x > 0" });

        CollectionAssert.AreEqual(new[] { FindingKind.DebugAssertion, FindingKind.UnexpectedException }, verdict.Violations.Select(static v => v.Kind).ToArray());
    }

    // ------------------------------------------------------------------ budgets

    [TestMethod]
    public void Evaluate_RunLongerThanTheBudget_IsATimeBudgetFinding()
    {
        OracleVerdict verdict = Judge(elapsed: OracleOptions.DefaultTimeBudget + TimeSpan.FromTicks(1));

        Assert.AreEqual(FindingKind.TimeBudgetExceeded, verdict.Primary!.Kind);
        StringAssert.Contains(verdict.Primary.Message, "10.000 s", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Evaluate_AcceptedExceptionAfterTheBudget_IsStillATimeBudgetFinding()
    {
        // A run that is cancelled late did not stop at its limits in time.
        OracleVerdict verdict = Judge(Thrown(new OperationCanceledException()), elapsed: TimeSpan.FromSeconds(30));

        Assert.AreEqual(RunOutcome.Failed, verdict.Outcome);
        Assert.AreEqual(FindingKind.TimeBudgetExceeded, verdict.Primary!.Kind);
        Assert.IsNull(verdict.AcceptedExceptionType);
    }

    [TestMethod]
    public void Evaluate_TimeBudgetOfTheOptions_IsUsed()
    {
        Oracle oracle = new(new OracleOptions { TimeBudget = TimeSpan.FromMilliseconds(100) });

        Assert.IsFalse(Judge(elapsed: TimeSpan.FromMilliseconds(100), oracle: oracle).IsFailure);
        Assert.AreEqual(FindingKind.TimeBudgetExceeded, Judge(elapsed: TimeSpan.FromMilliseconds(101), oracle: oracle).Primary!.Kind);
    }

    [TestMethod]
    public void Evaluate_HangSampledByTheWatchdog_UsesTheSampledStack()
    {
        OracleVerdict verdict = Judge(
            elapsed: TimeSpan.FromSeconds(11),
            more: o => o with { StackTraceText = "   at PowerSharp.Packaging.Cfb.ChainWalker.Walk(Int32 sector) in C:\\a.cs:line 9\n   at PowerSharp.Fuzz.Targets.CfbTarget.Run()" });

        CollectionAssert.AreEqual(new[] { "PowerSharp.Packaging.Cfb.ChainWalker.Walk" }, verdict.Primary!.Signature.Frames.ToArray());
        Assert.IsNull(verdict.Primary.Signature.ExceptionType);
    }

    [TestMethod]
    public void Evaluate_MoreMemoryThanTheBudget_IsAMemoryBudgetFinding()
    {
        OracleVerdict verdict = Judge(memory: OracleOptions.DefaultMemoryBudgetBytes + 1);

        Assert.AreEqual(FindingKind.MemoryBudgetExceeded, verdict.Primary!.Kind);
        StringAssert.Contains(verdict.Primary.Message, "1073741825", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Evaluate_OutOfMemoryException_IsAMemoryBudgetFindingOnce()
    {
        OracleVerdict verdict = Judge(Thrown(new OutOfMemoryException()), memory: OracleOptions.DefaultMemoryBudgetBytes * 2);

        Assert.AreEqual(1, verdict.Violations.Count);
        Assert.AreEqual(FindingKind.MemoryBudgetExceeded, verdict.Primary!.Kind);
        Assert.AreEqual("System.OutOfMemoryException", verdict.Primary.Signature.ExceptionType);
    }

    // ------------------------------------------------------------------ determinism

    [TestMethod]
    public void Evaluate_EqualResultsOfTwoRuns_Pass()
    {
        Assert.IsFalse(Judge(more: o => o with { Determinism = new DeterminismCheck("abc", "abc") }).IsFailure);
        Assert.IsFalse(Judge(more: o => o with { Determinism = new DeterminismCheck(null, null) }).IsFailure);
    }

    [TestMethod]
    public void Evaluate_DifferentResultsOfTwoRuns_AreADeterminismFinding()
    {
        OracleVerdict different = Judge(more: o => o with { Determinism = new DeterminismCheck("abc", "abd") });
        OracleVerdict oneMissing = Judge(more: o => o with { Determinism = new DeterminismCheck("abc", null) });
        OracleVerdict caseOnly = Judge(more: o => o with { Determinism = new DeterminismCheck("abc", "ABC") });

        Assert.AreEqual(FindingKind.DeterminismDifference, different.Primary!.Kind);
        Assert.AreEqual(FindingKind.DeterminismDifference, oneMissing.Primary!.Kind);
        Assert.AreEqual(FindingKind.DeterminismDifference, caseOnly.Primary!.Kind);
    }

    [TestMethod]
    public void Evaluate_NoDeterminismCheckRequested_IgnoresDifferingDigests()
    {
        Assert.IsFalse(Judge().IsFailure);
    }

    // ------------------------------------------------------------------ worker faults

    [TestMethod]
    public void Evaluate_WorkerCrash_IsAWorkerCrashFindingWithTheSampledStack()
    {
        OracleVerdict verdict = Judge(
            more: o => o with { Fault = WorkerFault.Crash, StackTraceText = "   at PowerSharp.Text.Fonts.TableReader.Read(Int32 offset)" });

        Assert.AreEqual(FindingKind.WorkerCrash, verdict.Primary!.Kind);
        CollectionAssert.AreEqual(new[] { "PowerSharp.Text.Fonts.TableReader.Read" }, verdict.Primary.Signature.Frames.ToArray());
    }

    [TestMethod]
    public void Evaluate_StackOverflow_IsAStackOverflowFinding()
    {
        OracleVerdict verdict = Judge(more: o => o with { Fault = WorkerFault.StackOverflow });

        Assert.AreEqual(FindingKind.StackOverflow, verdict.Primary!.Kind);
    }

    // ------------------------------------------------------------------ several problems at once

    [TestMethod]
    public void Evaluate_SeveralViolations_AreOrderedBySeverity()
    {
        OracleVerdict verdict = Judge(
            Thrown(new InvalidOperationException()),
            elapsed: TimeSpan.FromMinutes(1),
            memory: OracleOptions.DefaultMemoryBudgetBytes + 1,
            more: o => o with { Determinism = new DeterminismCheck("a", "b"), Fault = WorkerFault.Crash, AssertionMessage = "x" });

        CollectionAssert.AreEqual(
            new[]
            {
                FindingKind.WorkerCrash,
                FindingKind.DebugAssertion,
                FindingKind.UnexpectedException,
                FindingKind.MemoryBudgetExceeded,
                FindingKind.TimeBudgetExceeded,
                FindingKind.DeterminismDifference,
            },
            verdict.Violations.Select(static v => v.Kind).ToArray());
        Assert.AreEqual(FindingKind.WorkerCrash, verdict.Primary!.Kind);
        Assert.AreEqual(6, verdict.Violations.Select(static v => v.Signature.Hash).Distinct(StringComparer.Ordinal).Count());
    }

    // ------------------------------------------------------------------ options and arguments

    [TestMethod]
    public void Options_Default_FollowTheSpecBudgets()
    {
        Assert.AreEqual(TimeSpan.FromSeconds(10), OracleOptions.Default.TimeBudget);
        Assert.AreEqual(1L << 30, OracleOptions.Default.MemoryBudgetBytes);
        Assert.IsNull(OracleOptions.Default.IsDocumentedArgumentException);
        Assert.AreSame(OracleOptions.Default, new Oracle().Options);
    }

    [TestMethod]
    public void Options_NonPositiveBudgets_Throw()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new OracleOptions { TimeBudget = TimeSpan.Zero });
        Assert.Throws<ArgumentOutOfRangeException>(() => new OracleOptions { TimeBudget = TimeSpan.FromSeconds(-1) });
        Assert.Throws<ArgumentOutOfRangeException>(() => new OracleOptions { MemoryBudgetBytes = 0 });
    }

    [TestMethod]
    public void Evaluate_NullObservation_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => s_oracle.Evaluate(null!));
        Assert.Throws<ArgumentNullException>(() => s_oracle.IsAccepted(null!));
    }

    [TestMethod]
    public void Evaluate_SameFailureTwice_GivesTheSameSignature()
    {
        OracleViolation first = Judge(Catch(() => Throwers.Outer())).Primary!;
        OracleViolation second = Judge(Catch(() => Throwers.Outer())).Primary!;

        Assert.AreEqual(first.Signature, second.Signature);
        Assert.AreEqual(first.Signature.Hash, second.Signature.Hash);
    }
}
