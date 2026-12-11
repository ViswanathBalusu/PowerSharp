// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Testing.Diagnostics;

/// <summary>
/// Strict mode of the recording sink (FR-TST-022): a test opts in with <c>using var strict = new StrictDiagnosticsScope();</c>
/// (or <see cref="RecordingDiagnosticsSink.Strict"/>), passes <see cref="Sink"/> to the code under test, and the scope fails the
/// test when it is disposed if a warning or an error was recorded that the test did not allow.
/// </summary>
/// <remarks>
/// <para>
/// Only what the sink received while the scope was open counts. The threshold is <see cref="DiagnosticSeverity.Warning"/> unless
/// the test passes another one; information never fails a test at the default. A test that expects a diagnostic names its
/// code (<c>allowedCodes</c> or <see cref="Allow"/>) and asserts it on the sink as usual.
/// </para>
/// <para>
/// A scope that fails in <see cref="Dispose"/> would hide an exception that the test body threw, so tests that must keep that
/// exception use <see cref="Run"/> or <see cref="RunAsync"/>, which verify only after the body returned. <see cref="Verify"/>
/// checks at any point inside the body.
/// </para>
/// </remarks>
public sealed class StrictDiagnosticsScope : IDisposable
{
    private readonly int _start;
    private readonly HashSet<DiagnosticCode> _allowed = [];
    private bool _disposed;

    /// <summary>Initializes a scope over a new <see cref="RecordingDiagnosticsSink"/>.</summary>
    public StrictDiagnosticsScope()
        : this(new RecordingDiagnosticsSink(), DiagnosticSeverity.Warning, [])
    {
    }

    /// <summary>Initializes a scope over a new <see cref="RecordingDiagnosticsSink"/>.</summary>
    /// <param name="failAtOrAbove">The lowest severity that counts as unexpected.</param>
    /// <param name="allowedCodes">Codes that the test expects.</param>
    public StrictDiagnosticsScope(DiagnosticSeverity failAtOrAbove, params string[] allowedCodes)
        : this(new RecordingDiagnosticsSink(), failAtOrAbove, allowedCodes)
    {
    }

    /// <summary>Initializes a scope over an existing sink; only what the sink records from now on is checked.</summary>
    /// <param name="sink">The sink that the code under test reports to.</param>
    /// <param name="failAtOrAbove">The lowest severity that counts as unexpected.</param>
    /// <param name="allowedCodes">Codes that the test expects.</param>
    public StrictDiagnosticsScope(RecordingDiagnosticsSink sink, DiagnosticSeverity failAtOrAbove = DiagnosticSeverity.Warning, params string[] allowedCodes)
    {
        ArgumentNullException.ThrowIfNull(sink);
        ArgumentNullException.ThrowIfNull(allowedCodes);
        Sink = sink;
        FailAtOrAbove = failAtOrAbove;
        _start = sink.Count;
        Allow(allowedCodes);
    }

    /// <summary>Gets the sink to pass to the code under test.</summary>
    public RecordingDiagnosticsSink Sink { get; }

    /// <summary>Gets the lowest severity that counts as unexpected.</summary>
    public DiagnosticSeverity FailAtOrAbove { get; }

    /// <summary>Gets the diagnostics recorded since the scope began that are at or above the threshold and not allowed.</summary>
    public IReadOnlyList<Diagnostic> Unexpected
    {
        get
        {
            IReadOnlyList<Diagnostic> all = Sink.Diagnostics;
            return [.. all.Skip(_start).Where(d => d.Severity >= FailAtOrAbove && !_allowed.Contains(d.Code))];
        }
    }

    /// <summary>Runs a body and verifies the scope after it returned; an exception of the body propagates unchanged.</summary>
    /// <param name="body">The test code; it receives the sink to pass to the code under test.</param>
    /// <param name="failAtOrAbove">The lowest severity that counts as unexpected.</param>
    /// <param name="allowedCodes">Codes that the test expects.</param>
    public static void Run(Action<RecordingDiagnosticsSink> body, DiagnosticSeverity failAtOrAbove = DiagnosticSeverity.Warning, params string[] allowedCodes)
    {
        ArgumentNullException.ThrowIfNull(body);
        var scope = new StrictDiagnosticsScope(new RecordingDiagnosticsSink(), failAtOrAbove, allowedCodes);
        body(scope.Sink);
        scope.Verify();
    }

    /// <summary>Runs an asynchronous body and verifies the scope after it completed; an exception of the body propagates unchanged.</summary>
    /// <param name="body">The test code; it receives the sink to pass to the code under test.</param>
    /// <param name="failAtOrAbove">The lowest severity that counts as unexpected.</param>
    /// <param name="allowedCodes">Codes that the test expects.</param>
    /// <returns>A task that completes when the body and the verification are done.</returns>
    public static async Task RunAsync(Func<RecordingDiagnosticsSink, Task> body, DiagnosticSeverity failAtOrAbove = DiagnosticSeverity.Warning, params string[] allowedCodes)
    {
        ArgumentNullException.ThrowIfNull(body);
        var scope = new StrictDiagnosticsScope(new RecordingDiagnosticsSink(), failAtOrAbove, allowedCodes);
        await body(scope.Sink).ConfigureAwait(false);
        scope.Verify();
    }

    /// <summary>Allows codes that the test expects.</summary>
    /// <param name="codes">The codes, for example <c>"PS0411"</c>.</param>
    /// <returns>This scope.</returns>
    /// <exception cref="ArgumentException">A text is not a diagnostic code.</exception>
    public StrictDiagnosticsScope Allow(params string[] codes)
    {
        ArgumentNullException.ThrowIfNull(codes);
        foreach (string code in codes)
        {
            _allowed.Add(RecordingDiagnosticsSink.RequireCode(code));
        }

        return this;
    }

    /// <summary>Fails the test now when an unexpected diagnostic was recorded since the scope began.</summary>
    public void Verify()
    {
        IReadOnlyList<Diagnostic> unexpected = Unexpected;
        if (unexpected.Count > 0)
        {
            Assert.Fail(
                "Strict diagnostics: " + RecordingDiagnosticsSink.Number(unexpected.Count) + " unexpected diagnostic(s) of severity "
                + RecordingDiagnosticsSink.Name(FailAtOrAbove) + " or higher. Allow a code that the test expects with Allow(\"PSnnnn\").\n"
                + RecordingDiagnosticsSink.Describe(unexpected));
        }
    }

    /// <summary>Ends the scope and fails the test when an unexpected diagnostic was recorded. A second call does nothing.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Verify();
    }
}
