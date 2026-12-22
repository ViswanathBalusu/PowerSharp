// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>
/// Something an operation of a batch reported without failing for it (spec 05 FR-DIA-310, spec 38 section 6.3): a diagnostic of the model
/// (<c>PS</c> code), such as a value that was clamped, or a warning of the operation (<c>PSA</c> code), such as formatting that an ungroup
/// dropped. <see cref="OperationResult.Diagnostics"/> lists them in the order they were raised.
/// </summary>
/// <remarks>
/// <see cref="Message"/> quotes document and request text only sanitized and truncated (FR-DIA-007). <see cref="Expected"/> and
/// <see cref="Found"/> are data, as in <see cref="OpError"/>: a consumer that puts them in a prompt treats them as untrusted.
/// </remarks>
public sealed class OperationDiagnostic
{
    private OperationDiagnostic(
        string code,
        DiagnosticSeverity severity,
        string message,
        string? reference,
        string? jsonPointer,
        IReadOnlyList<string> expected,
        string? found,
        string? hint)
    {
        Code = code;
        Severity = severity;
        Message = message;
        Ref = reference;
        JsonPointer = jsonPointer;
        Expected = expected;
        Found = found;
        Hint = hint;
    }

    /// <summary>Gets the stable code: <c>PS</c> and four digits for a diagnostic, <c>PSA</c> and four digits for a warning of the operation.</summary>
    public string Code { get; }

    /// <summary>Gets the severity; always <see cref="DiagnosticSeverity.Warning"/> for a <c>PSA</c> code. A severity of error does not mean that the operation failed: <see cref="OperationResult.Status"/> says that.</summary>
    public DiagnosticSeverity Severity { get; }

    /// <summary>Gets the message, written for a model to act on.</summary>
    public string Message { get; }

    /// <summary>Gets the canonical ref of the element it is about, or <see langword="null"/> when the raiser named none.</summary>
    public string? Ref { get; }

    /// <summary>Gets the JSON Pointer of the member of the request that caused a warning, such as <c>/ops/3/name</c>; <see langword="null"/> for a diagnostic of the model.</summary>
    public string? JsonPointer { get; }

    /// <summary>Gets what was expected; empty when nothing more specific applies.</summary>
    public IReadOnlyList<string> Expected { get; }

    /// <summary>Gets what was found, or <see langword="null"/>.</summary>
    public string? Found { get; }

    /// <summary>Gets what to do about it: the hint of the warning, or else the remediation of the code in the registry; <see langword="null"/> when neither exists.</summary>
    public string? Hint { get; }

    // For a result that is read from JSON.
    internal static OperationDiagnostic Restore(
        string code,
        DiagnosticSeverity severity,
        string message,
        string? reference,
        string? jsonPointer,
        IReadOnlyList<string> expected,
        string? found,
        string? hint)
    {
        return new OperationDiagnostic(code, severity, message, reference, jsonPointer, expected, found, hint);
    }

    /// <summary>Returns the code, where it is and the message.</summary>
    /// <returns>The text, independent of the current culture.</returns>
    public override string ToString()
    {
        string? where = JsonPointer ?? Ref;
        return Code + (where is null ? string.Empty : " at " + where) + ": " + Message;
    }

    /// <summary>Makes the entry of a diagnostic of the model.</summary>
    /// <param name="diagnostic">The diagnostic.</param>
    /// <returns>The entry.</returns>
    internal static OperationDiagnostic From(Diagnostic diagnostic)
    {
        string? hint = CodeCatalog.TryGet(diagnostic.Code, out CodeInfo? info) && info.Remediation.Length > 0 ? info.Remediation : null;
        return new OperationDiagnostic(diagnostic.Code.ToString(), diagnostic.Severity, diagnostic.Message, diagnostic.ElementRef, null, [], null, hint);
    }

    /// <summary>Makes a warning of the operation.</summary>
    /// <param name="code">A registered <c>PSA</c> code.</param>
    /// <param name="jsonPointer">The JSON Pointer into the request.</param>
    /// <param name="message">The message.</param>
    /// <param name="target">The canonical ref text, or <see langword="null"/>.</param>
    /// <param name="expected">What was expected, or <see langword="null"/>.</param>
    /// <param name="found">What was found, or <see langword="null"/>.</param>
    /// <param name="hint">The hint, or <see langword="null"/> for the default hint of the code.</param>
    /// <returns>The warning.</returns>
    internal static OperationDiagnostic Warning(string code, string jsonPointer, string message, string? target, IReadOnlyList<string>? expected, string? found, string? hint)
    {
        return new OperationDiagnostic(
            code,
            DiagnosticSeverity.Warning,
            message,
            target,
            jsonPointer,
            expected is null ? [] : Array.AsReadOnly([.. expected]),
            found,
            hint ?? PsaCodes.DefaultHint(code));
    }
}

/// <summary>
/// What one operation of a batch runs in (FR-DIA-310): its <see cref="OperationScope"/>, whose reporter collects the diagnostics raised while
/// the operation is validated and applied, and the list that those diagnostics and the warnings of the operation land in. The validation
/// context and the apply context of the operation share one instance.
/// </summary>
/// <remarks>
/// The reporter takes every severity, drops repeats, and sums up what exceeds <see cref="MaxDiagnostics"/> (PS0501, PS0502), so that one
/// operation cannot flood a result. It emits no telemetry: the engine passes the diagnostics of a batch that stays on to the reporter of the
/// presentation, which does.
/// </remarks>
internal sealed class OperationDiagnostics : IDiagnosticsSink, IDisposable
{
    /// <summary>The most diagnostics of the model, and the most warnings, that one operation lists: 100 each.</summary>
    internal const int MaxDiagnostics = 100;

    // The summaries of the reporter, whose descriptors are internal to PowerSharp.Primitives.
    private static readonly DiagnosticCode s_suppressed = DiagnosticCode.Parse("PS0501", CultureInfo.InvariantCulture);
    private static readonly DiagnosticCode s_limitReached = DiagnosticCode.Parse("PS0502", CultureInfo.InvariantCulture);

    private readonly Lock _gate = new();
    private readonly List<OperationDiagnostic> _items = [];
    private readonly List<Diagnostic> _raised = [];
    private int _warnings;
    private bool _hasMore;

    /// <summary>Creates the diagnostics and the scope of one operation.</summary>
    /// <param name="progress">What receives the progress of the operation, or <see langword="null"/> when nobody listens.</param>
    /// <param name="timeProvider">The clock of the batch, or <see langword="null"/> for the system clock.</param>
    /// <param name="cancellation">The token of the caller.</param>
    internal OperationDiagnostics(IProgress<ProgressInfo>? progress = null, TimeProvider? timeProvider = null, CancellationToken cancellation = default)
    {
        var reporter = new DiagnosticsReporter(this, maxPerCode: MaxDiagnostics, maxTotal: MaxDiagnostics) { EmitTelemetry = false };
        Scope = new OperationScope(ResourceLimits.Server, reporter, progress, timeProvider, cancellation: cancellation);
    }

    /// <summary>Gets the scope of the operation.</summary>
    internal OperationScope Scope { get; }

    /// <summary>Gets the reporter that the model uses while the operation runs.</summary>
    internal DiagnosticsReporter Reporter => Scope.Diagnostics;

    /// <summary>Gets a value indicating whether something was left out of the list.</summary>
    internal bool HasMore
    {
        get
        {
            lock (_gate)
            {
                return _hasMore;
            }
        }
    }

    /// <inheritdoc/>
    public DiagnosticAction Report(Diagnostic diagnostic)
    {
        ArgumentNullException.ThrowIfNull(diagnostic);
        lock (_gate)
        {
            _raised.Add(diagnostic);
            _items.Add(OperationDiagnostic.From(diagnostic));
            _hasMore |= diagnostic.Code == s_suppressed || diagnostic.Code == s_limitReached;
        }

        return DiagnosticAction.Continue;
    }

    /// <inheritdoc/>
    public bool IsEnabled(DiagnosticSeverity severity)
    {
        return true;
    }

    /// <summary>Ends the scope if the operation did not succeed. After <see cref="Complete"/> it does nothing.</summary>
    public void Dispose()
    {
        Scope.Dispose();
    }

    /// <summary>Ends the scope of an operation that succeeded; does nothing when the operation ended the scope itself.</summary>
    internal void Complete()
    {
        if (!Scope.IsClosed)
        {
            Scope.Complete();
        }
    }

    /// <summary>Returns the entries so far, in the order they were raised.</summary>
    /// <returns>A read-only copy.</returns>
    internal IReadOnlyList<OperationDiagnostic> ToList()
    {
        lock (_gate)
        {
            return _items.Count == 0 ? [] : Array.AsReadOnly(_items.ToArray());
        }
    }

    /// <summary>Returns the diagnostics of the model as they were raised, without the warnings of the operation.</summary>
    /// <returns>A copy.</returns>
    internal Diagnostic[] ToRaised()
    {
        lock (_gate)
        {
            return [.. _raised];
        }
    }

    /// <summary>Adds a warning of the operation; a repeat of one already listed is dropped, so that a validator and an applier may both report it.</summary>
    /// <param name="operationIndex">The index of the operation.</param>
    /// <param name="code">The code.</param>
    /// <param name="relativePointer">The pointer relative to the operation.</param>
    /// <param name="message">The message.</param>
    /// <param name="target">The target ref, or <see langword="null"/>.</param>
    /// <param name="expected">What was expected, or <see langword="null"/>.</param>
    /// <param name="found">What was found, or <see langword="null"/>.</param>
    /// <param name="hint">The hint, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="code"/>, <paramref name="relativePointer"/> or <paramref name="message"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The code is not registered, the pointer is not relative or the message is empty.</exception>
    internal void Warn(
        int operationIndex,
        string code,
        string relativePointer,
        string message,
        string? target,
        IReadOnlyList<string>? expected,
        string? found,
        string? hint)
    {
        _ = PsaCodes.Get(code);
        string pointer = ValidationContext.PointerFor(operationIndex, relativePointer);
        ArgumentException.ThrowIfNullOrEmpty(message);
        lock (_gate)
        {
            foreach (OperationDiagnostic item in _items)
            {
                if (item.JsonPointer == pointer && item.Code == code && item.Message == message && item.Ref == target)
                {
                    return;
                }
            }

            if (_warnings == MaxDiagnostics)
            {
                _hasMore = true;
                return;
            }

            _warnings++;
            _items.Add(OperationDiagnostic.Warning(code, pointer, message, target, expected, found, hint));
        }
    }
}
