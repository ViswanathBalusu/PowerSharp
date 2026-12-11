// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Fuzz;

/// <summary>What happened to the worker process that ran an input (FR-TST-217).</summary>
public enum WorkerFault
{
    /// <summary>The worker ran the input and is still alive.</summary>
    None,

    /// <summary>The worker ended abnormally (an unhandled exception, a failed assertion that ends the process, a native fault).</summary>
    Crash,

    /// <summary>The worker ended with a stack overflow, which no handler can catch.</summary>
    StackOverflow,
}

/// <summary>The result of two runs of the same input, for a target that asks for a determinism check (FR-TST-213).</summary>
/// <param name="First">A digest of everything observable about the first run: the result, or the code of the accepted failure. <see langword="null"/> when the run produced nothing to compare.</param>
/// <param name="Second">The same digest of the repeated run.</param>
public sealed record DeterminismCheck(string? First, string? Second);

/// <summary>What the engine observed while one input ran. The oracle judges only this record, so it works the same for a run in process and a run in a worker.</summary>
public sealed record RunObservation
{
    /// <summary>Gets the exception that ended the run, or <see langword="null"/> when it completed.</summary>
    public Exception? Exception { get; init; }

    /// <summary>
    /// Gets the full name of the exception type for failures seen from outside the process that threw it (a worker that reported an
    /// exception, or the <c>Unhandled exception.</c> line of a worker that crashed), or <see langword="null"/>. Ignored when
    /// <see cref="Exception"/> is set.
    /// </summary>
    public string? ExceptionTypeName { get; init; }

    /// <summary>Gets the message of a failed debug assertion that the engine captured, or <see langword="null"/>.</summary>
    public string? AssertionMessage { get; init; }

    /// <summary>Gets what happened to the worker process; <see cref="WorkerFault.None"/> for a run in process.</summary>
    public WorkerFault Fault { get; init; }

    /// <summary>Gets the time the run took, measured by the engine.</summary>
    public TimeSpan Elapsed { get; init; }

    /// <summary>Gets the memory the run used in bytes, as the engine measures it (bytes allocated, or the growth of the worker's private memory).</summary>
    public long MemoryBytes { get; init; }

    /// <summary>Gets the comparison of two runs, or <see langword="null"/> when the target does not ask for a determinism check.</summary>
    public DeterminismCheck? Determinism { get; init; }

    /// <summary>
    /// Gets the text of a stack trace for failures with no exception object: a crash seen by the parent of a worker, a hang that the
    /// watchdog sampled, a failed assertion. Ignored when <see cref="Exception"/> is set.
    /// </summary>
    public string? StackTraceText { get; init; }
}

/// <summary>The decision rules of the oracle: the budgets of FR-TST-213 and the exceptions that a target documents.</summary>
public sealed class OracleOptions
{
    /// <summary>The per-input time budget of FR-TST-213.</summary>
    public static readonly TimeSpan DefaultTimeBudget = TimeSpan.FromSeconds(10);

    /// <summary>
    /// The memory budget when a target states none: 1 GiB. Spec 36 names a memory budget without a value; this default is above the
    /// largest per-structure limit of <c>ResourceLimits.Untrusted</c> (256 MiB) and below what a worker may use before the operating system
    /// limit of FR-TST-501 kills it.
    /// </summary>
    public const long DefaultMemoryBudgetBytes = 1L << 30;

    private readonly TimeSpan _timeBudget = DefaultTimeBudget;
    private readonly long _memoryBudgetBytes = DefaultMemoryBudgetBytes;

    /// <summary>Gets the options of FR-TST-213: ten seconds, one gibibyte, no documented argument exceptions.</summary>
    public static OracleOptions Default { get; } = new();

    /// <summary>Gets the longest time one input may take; a longer run is a <see cref="FindingKind.TimeBudgetExceeded"/> finding even when it ended in an accepted exception.</summary>
    public TimeSpan TimeBudget
    {
        get => _timeBudget;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(value, TimeSpan.Zero);
            _timeBudget = value;
        }
    }

    /// <summary>Gets the most memory one input may use, in bytes.</summary>
    public long MemoryBudgetBytes
    {
        get => _memoryBudgetBytes;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(value, 0L);
            _memoryBudgetBytes = value;
        }
    }

    /// <summary>
    /// Gets the decision for an <see cref="ArgumentException"/>: true for the ones that the target's API documents (FR-TST-213), for example
    /// an invalid options value that the target passes on purpose. The default of <see langword="null"/> accepts none, because a parser
    /// that gets bytes from a file has no argument to blame.
    /// </summary>
    public Func<ArgumentException, bool>? IsDocumentedArgumentException { get; init; }

    /// <summary>Gets the rules that reduce stack traces to signatures.</summary>
    public StackSignatureOptions Signature { get; init; } = StackSignatureOptions.Default;
}

/// <summary>How a run ended, from the point of view of the oracle.</summary>
public enum RunOutcome
{
    /// <summary>The run completed without an exception and within the budgets.</summary>
    Clean,

    /// <summary>The run ended in an accepted exception (a <c>PowerSharpException</c>, a cancellation, a documented argument exception) and within the budgets.</summary>
    AcceptedFailure,

    /// <summary>The oracle found at least one violation.</summary>
    Failed,
}

/// <summary>One reason why the oracle fails a run.</summary>
/// <param name="Kind">The kind of failure.</param>
/// <param name="Message">A one-line description.</param>
/// <param name="Signature">The normalized stack signature that identifies the failure for de-duplication.</param>
public sealed record OracleViolation(FindingKind Kind, string Message, StackSignature Signature);

/// <summary>The oracle's judgement of one run.</summary>
public sealed class OracleVerdict
{
    internal OracleVerdict(IReadOnlyList<OracleViolation> violations, string? acceptedExceptionType)
    {
        Violations = violations;
        AcceptedExceptionType = acceptedExceptionType;
    }

    /// <summary>Gets every violation, most severe first (the order of <see cref="FindingKind"/>); empty when the run passes.</summary>
    public IReadOnlyList<OracleViolation> Violations { get; }

    /// <summary>Gets the normalized type of the accepted exception that ended the run, or <see langword="null"/> when there was none or the run failed. The engine uses it as part of the behaviour signature of spec 36 section 6.7.</summary>
    public string? AcceptedExceptionType { get; }

    /// <summary>Gets a value that says whether the run is a finding.</summary>
    public bool IsFailure => Violations.Count > 0;

    /// <summary>Gets the most severe violation, or <see langword="null"/> when the run passes.</summary>
    public OracleViolation? Primary => Violations.Count == 0 ? null : Violations[0];

    /// <summary>Gets how the run ended.</summary>
    public RunOutcome Outcome => IsFailure ? RunOutcome.Failed : AcceptedExceptionType is null ? RunOutcome.Clean : RunOutcome.AcceptedFailure;
}

/// <summary>
/// The oracle of FR-TST-213: decides whether an input is a finding. A run fails on an exception other than the accepted ones, a debug
/// assertion, a worker crash, exceeding the time or memory budget, or different results of a repeated run.
/// </summary>
/// <remarks>
/// The accepted exceptions are the subtypes of <c>PowerSharpException</c>, <see cref="OperationCanceledException"/> (so
/// <see cref="System.Threading.Tasks.TaskCanceledException"/> too) and the <see cref="ArgumentException"/>s that
/// <see cref="OracleOptions.IsDocumentedArgumentException"/> accepts. An <see cref="OutOfMemoryException"/> counts as exceeding the memory
/// budget: the library is meant to stop at its limits before the runtime runs out. A <see cref="TargetInvocationException"/> and an
/// <see cref="AggregateException"/> with one inner exception are judged by the inner exception.
/// </remarks>
public sealed class Oracle
{
    private const int MaxMessageLength = 256;

    /// <summary>Initializes a new instance.</summary>
    /// <param name="options">The decision rules, or <see langword="null"/> for <see cref="OracleOptions.Default"/>.</param>
    public Oracle(OracleOptions? options = null)
    {
        Options = options ?? OracleOptions.Default;
    }

    /// <summary>Gets the decision rules.</summary>
    public OracleOptions Options { get; }

    /// <summary>Decides whether an exception is an accepted way for an input to fail.</summary>
    /// <param name="exception">The exception that ended a run.</param>
    /// <returns><see langword="true"/> for a <c>PowerSharpException</c>, a cancellation and a documented argument exception.</returns>
    public bool IsAccepted(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        Exception root = StackSignature.Unwrap(exception);
        return root switch
        {
            PowerSharpException => true,
            OperationCanceledException => true,
            ArgumentException argument => Options.IsDocumentedArgumentException?.Invoke(argument) == true,
            _ => false,
        };
    }

    /// <summary>Judges one run.</summary>
    /// <param name="observation">What the engine observed.</param>
    /// <returns>The verdict.</returns>
    public OracleVerdict Evaluate(RunObservation observation)
    {
        ArgumentNullException.ThrowIfNull(observation);

        List<OracleViolation> violations = [];
        Exception? root = observation.Exception is { } thrown ? StackSignature.Unwrap(thrown) : null;
        string? acceptedType = null;

        if (observation.Fault != WorkerFault.None)
        {
            FindingKind kind = observation.Fault == WorkerFault.StackOverflow ? FindingKind.StackOverflow : FindingKind.WorkerCrash;
            string what = kind == FindingKind.StackOverflow ? "The worker ended with a stack overflow." : "The worker ended abnormally.";
            violations.Add(new OracleViolation(kind, what, SignatureOf(kind, root, observation)));
        }

        if (observation.AssertionMessage is { } assertion)
        {
            violations.Add(new OracleViolation(FindingKind.DebugAssertion, "Debug assertion failed: " + Shorten(assertion), SignatureOf(FindingKind.DebugAssertion, root, observation)));
        }

        if (root is not null)
        {
            if (IsDebugAssertionException(root))
            {
                // One assertion can be seen twice, as a captured message and as the exception that carried it; it is one finding.
                if (!Has(violations, FindingKind.DebugAssertion))
                {
                    violations.Add(new OracleViolation(FindingKind.DebugAssertion, "Debug assertion failed: " + Shorten(root.Message), SignatureOf(FindingKind.DebugAssertion, root, observation)));
                }
            }
            else if (root is OutOfMemoryException)
            {
                violations.Add(new OracleViolation(FindingKind.MemoryBudgetExceeded, "The run ran out of memory: " + Shorten(root.Message), SignatureOf(FindingKind.MemoryBudgetExceeded, root, observation)));
            }
            else if (IsAccepted(root))
            {
                acceptedType = StackSignature.NormalizeTypeName(root.GetType().FullName ?? root.GetType().Name);
            }
            else
            {
                violations.Add(new OracleViolation(
                    FindingKind.UnexpectedException,
                    string.Concat("Unexpected ", root.GetType().FullName, ": ", Shorten(root.Message)),
                    SignatureOf(FindingKind.UnexpectedException, root, observation)));
            }
        }

        if (observation.MemoryBytes > Options.MemoryBudgetBytes && !Has(violations, FindingKind.MemoryBudgetExceeded))
        {
            violations.Add(new OracleViolation(
                FindingKind.MemoryBudgetExceeded,
                string.Create(CultureInfo.InvariantCulture, $"The run used {observation.MemoryBytes} bytes; the budget is {Options.MemoryBudgetBytes} bytes."),
                SignatureOf(FindingKind.MemoryBudgetExceeded, root, observation)));
        }

        if (observation.Elapsed > Options.TimeBudget)
        {
            violations.Add(new OracleViolation(
                FindingKind.TimeBudgetExceeded,
                string.Create(CultureInfo.InvariantCulture, $"The run took {observation.Elapsed.TotalSeconds:F3} s; the budget is {Options.TimeBudget.TotalSeconds:F3} s."),
                SignatureOf(FindingKind.TimeBudgetExceeded, root, observation)));
        }

        if (observation.Determinism is { } determinism && !string.Equals(determinism.First, determinism.Second, StringComparison.Ordinal))
        {
            violations.Add(new OracleViolation(
                FindingKind.DeterminismDifference,
                "A repeated run of the same input gave a different result.",
                SignatureOf(FindingKind.DeterminismDifference, root, observation)));
        }

        violations.Sort(static (left, right) => left.Kind.CompareTo(right.Kind));
        return new OracleVerdict(violations, violations.Count == 0 ? acceptedType : null);
    }

    private static bool Has(List<OracleViolation> violations, FindingKind kind)
    {
        foreach (OracleViolation violation in violations)
        {
            if (violation.Kind == kind)
            {
                return true;
            }
        }

        return false;
    }

    private StackSignature SignatureOf(FindingKind kind, Exception? root, RunObservation observation)
    {
        return root is not null
            ? StackSignature.Create(kind, root, Options.Signature)
            : StackSignature.FromStackTraceText(kind, observation.ExceptionTypeName, observation.StackTraceText, Options.Signature);
    }

    /// <summary>The runtime's own assertion exception (<c>DebugProvider.DebugAssertException</c>, internal), recognized by name because it cannot be referenced.</summary>
    private static bool IsDebugAssertionException(Exception exception)
    {
        return string.Equals(exception.GetType().Name, "DebugAssertException", StringComparison.Ordinal);
    }

    /// <summary>One line, at most <see cref="MaxMessageLength"/> characters, so a message cannot break the text of a report.</summary>
    private static string Shorten(string message)
    {
        string line = message.ReplaceLineEndings(" ");
        return line.Length <= MaxMessageLength ? line : string.Concat(line.AsSpan(0, MaxMessageLength), "...");
    }
}
