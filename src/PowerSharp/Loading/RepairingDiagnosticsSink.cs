// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Threading;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp;

/// <summary>
/// The sink wrapper that carries out <see cref="RepairPolicy"/> (spec 07 FR-DOM-304, section 8.1): under <see cref="RepairPolicy.Strict"/> a
/// repair diagnostic fails the load with <see cref="CorruptDocumentException"/> instead of only being reported, and under
/// <see cref="RepairPolicy.Repair"/> it is a plain pass-through.
/// </summary>
/// <remarks>
/// <para>
/// <b>Which diagnostics fail.</b> <see cref="FailsUnderStrict"/> is the list of the codes that spec 07 section 8.1 names (every warning of
/// section 8.1 except PS0717, PS0718 and PS0721, which belong to imports and to saving, and PS0716, which is information), the codes of
/// the repair catalog of spec 21 section 6.10 that are marked "Strict fails" (PS2101 to PS2110 and PS2119 to PS2121), the theme repairs
/// of spec 08 section 8.1 (PS0801 to PS0807) and the data model repairs of spec 18 section 8.2 (PS1802 to PS1804). The decision is by code and does not depend on the severity that a
/// <see cref="DiagnosticsOptions.SeverityOverrides"/> entry gives the diagnostic.
/// </para>
/// <para>
/// <b>Why a sink cannot throw.</b> The reporter disables a sink that throws and carries on (FR-DIA-046), so this wrapper cannot throw
/// from <see cref="Report"/>. It remembers the first violation and answers <see cref="DiagnosticAction.Abort"/>; the reporter then stops
/// the operation at its next checkpoint with <see cref="DiagnosticAbortedException"/>. <see cref="Run{TResult}"/> runs the reader, turns that
/// abort into <see cref="CorruptDocumentException"/> (code and message of the repair), and also fails when the reader returned without a
/// checkpoint, so that a strict load never succeeds after a repair.
/// </para>
/// <para>
/// <b>What the user's diagnostics options still do.</b> <see cref="Create"/> keeps every strict diagnostic from being hidden: the reporter
/// is made with the minimum severity <see cref="DiagnosticSeverity.Info"/> and without suppression of the strict codes, and this wrapper
/// applies the minimum severity and the suppression of the caller to what it passes on to the caller's sink. The per-code and total
/// caps of the options still apply before the sink, as for any operation. Telemetry, de-duplication and the severity overrides are the
/// reporter's, unchanged.
/// </para>
/// <para>The wrapper is thread-safe: the reporter delivers one diagnostic at a time, and the violation is set once.</para>
/// </remarks>
internal sealed class RepairingDiagnosticsSink : IDiagnosticsSink
{
    private static readonly FrozenSet<DiagnosticCode> s_strictCodes = BuildStrictCodes();

    private readonly IDiagnosticsSink _inner;
    private readonly bool _strict;
    private readonly DiagnosticSeverity _innerMinimum;
    private readonly IReadOnlySet<DiagnosticCode> _innerSuppressed;
    private readonly Lock _gate = new();
    private Diagnostic? _violation;

    private RepairingDiagnosticsSink(IDiagnosticsSink inner, bool strict, DiagnosticSeverity innerMinimum, IReadOnlySet<DiagnosticCode> innerSuppressed)
    {
        _inner = inner;
        _strict = strict;
        _innerMinimum = innerMinimum;
        _innerSuppressed = innerSuppressed;
    }

    /// <summary>Gets the reporter of the load that this wrapper belongs to; the readers raise their diagnostics through it.</summary>
    internal DiagnosticsReporter Reporter { get; private set; } = null!;

    /// <summary>Gets the policy that this wrapper carries out.</summary>
    internal RepairPolicy Policy => _strict ? RepairPolicy.Strict : RepairPolicy.Repair;

    /// <summary>Gets the first diagnostic that violated <see cref="RepairPolicy.Strict"/>, or <see langword="null"/> when none did.</summary>
    internal Diagnostic? Violation
    {
        get
        {
            lock (_gate)
            {
                return _violation;
            }
        }
    }

    /// <summary>
    /// Tells whether a diagnostic of a code fails the load under <see cref="RepairPolicy.Strict"/>: it is a repair of spec 07 section 8.1
    /// (every warning except PS0717, PS0718 and PS0721), of spec 21 section 6.10 (the rows marked "Strict fails"), of spec 08 section 8.1
    /// (PS0801 to PS0807) or of spec 18 section 8.2 (PS1802 to PS1804).
    /// </summary>
    /// <param name="code">The code.</param>
    /// <returns><see langword="true"/> when a diagnostic of the code is a repair that the strict policy refuses.</returns>
    internal static bool FailsUnderStrict(DiagnosticCode code)
    {
        return !code.IsDefault && s_strictCodes.Contains(code);
    }

    /// <summary>
    /// Creates the wrapper and the reporter of a load from the diagnostics options and the repair policy of <paramref name="options"/>.
    /// </summary>
    /// <param name="options">The validated load options; <see cref="LoadOptions.Diagnostics"/> and <see cref="LoadOptions.Repair"/> are used.</param>
    /// <returns>The wrapper; its <see cref="Reporter"/> is the reporter of the load.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><see cref="LoadOptions.Diagnostics"/> is invalid.</exception>
    internal static RepairingDiagnosticsSink Create(LoadOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        DiagnosticsOptions diagnostics = options.Diagnostics;
        diagnostics.Validate();

        if (options.Repair != RepairPolicy.Strict)
        {
            var passThrough = new RepairingDiagnosticsSink(diagnostics.Sink, strict: false, diagnostics.MinimumSeverity, diagnostics.Suppressed);
            passThrough.Reporter = (diagnostics with { Sink = passThrough }).CreateReporter();
            return passThrough;
        }

        // A repair must reach the wrapper whatever the caller asked to see, so the reporter delivers every severity and does not suppress
        // the strict codes; the wrapper then shows the caller's sink what the caller's options would have shown it.
        HashSet<DiagnosticCode> suppressed = [.. diagnostics.Suppressed];
        suppressed.ExceptWith(s_strictCodes);
        var wrapper = new RepairingDiagnosticsSink(diagnostics.Sink, strict: true, diagnostics.MinimumSeverity, diagnostics.Suppressed);
        wrapper.Reporter = (diagnostics with { Sink = wrapper, MinimumSeverity = DiagnosticSeverity.Info, Suppressed = suppressed }).CreateReporter();
        return wrapper;
    }

    /// <inheritdoc/>
    public DiagnosticAction Report(Diagnostic diagnostic)
    {
        ArgumentNullException.ThrowIfNull(diagnostic);
        DiagnosticAction action = DiagnosticAction.Continue;
        if (PassesToInner(diagnostic))
        {
            action = _inner.Report(diagnostic);
        }

        if (_strict && FailsUnderStrict(diagnostic.Code))
        {
            lock (_gate)
            {
                _violation ??= diagnostic;
            }

            return DiagnosticAction.Abort;
        }

        return action;
    }

    /// <inheritdoc/>
    public bool IsEnabled(DiagnosticSeverity severity)
    {
        // Under the strict policy any severity can carry a repair (an override can lower it), so every one is wanted.
        return _strict || _inner.IsEnabled(severity);
    }

    /// <summary>
    /// Runs the reader of a load and applies the policy to the result: an abort that a repair caused, and a repair that the reader finished
    /// with, fail as <see cref="CorruptDocumentException"/>; every other outcome is the reader's own.
    /// </summary>
    /// <typeparam name="TResult">The type of the result of the reader.</typeparam>
    /// <param name="read">The reader; it raises its diagnostics through <see cref="Reporter"/>.</param>
    /// <returns>What the reader returned, when no repair violated the policy.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="read"/> is <see langword="null"/>.</exception>
    /// <exception cref="CorruptDocumentException">A repair of <see cref="FailsUnderStrict"/> was reported under <see cref="RepairPolicy.Strict"/>.</exception>
    internal TResult Run<TResult>(Func<TResult> read)
    {
        ArgumentNullException.ThrowIfNull(read);
        TResult result;
        try
        {
            result = read();
        }
        catch (DiagnosticAbortedException) when (Violation is not null)
        {
            ThrowViolation();
            throw;
        }

        ThrowIfViolated();
        return result;
    }

    /// <summary>Fails the load when a repair violated <see cref="RepairPolicy.Strict"/>; does nothing otherwise.</summary>
    /// <exception cref="CorruptDocumentException">A repair of <see cref="FailsUnderStrict"/> was reported.</exception>
    internal void ThrowIfViolated()
    {
        if (Violation is not null)
        {
            ThrowViolation();
        }
    }

    /// <summary>
    /// Reports the failure that matches the first violation and throws it (FR-DIA-112): the diagnostic has the code of the repair, the
    /// severity <see cref="DiagnosticSeverity.Error"/> and the message of the exception, so that collected diagnostics, telemetry and the
    /// exception say the same thing. The repair itself was delivered as a warning when it was raised.
    /// </summary>
    [DoesNotReturn]
    private void ThrowViolation()
    {
        Diagnostic violation = Violation!;
        string reason = FormattableString.Invariant($"RepairPolicy.Strict does not allow the repair {violation.Code.Value}: {violation.Message}");
        var exception = new CorruptDocumentException(violation.Code, reason, violation.Location?.PartName, violation.Location?.ByteOffset);
        Reporter.ReportAndThrow(violation with { Severity = DiagnosticSeverity.Error, Message = reason, Occurrences = 1 }, exception);
    }

    private bool PassesToInner(Diagnostic diagnostic)
    {
        return diagnostic.Severity >= _innerMinimum && !_innerSuppressed.Contains(diagnostic.Code);
    }

    private static FrozenSet<DiagnosticCode> BuildStrictCodes()
    {
        var codes = new List<DiagnosticCode>();

        // Spec 07 section 8.1: every warning except PS0717, PS0718 and PS0721 (PS0716, PS0710 and PS0713 are information).
        foreach (int number in (ReadOnlySpan<int>)[701, 702, 703, 704, 705, 706, 707, 708, 709, 711, 712, 714, 715, 719, 720, 722, 723])
        {
            codes.Add(Code(number));
        }

        // Spec 08 section 8.1: PS0801 to PS0807 become CorruptDocumentException.
        for (int number = 801; number <= 807; number++)
        {
            codes.Add(Code(number));
        }

        // Spec 18 section 8.2: the repairs of the data model of a diagram.
        for (int number = 1802; number <= 1804; number++)
        {
            codes.Add(Code(number));
        }

        // Spec 21 section 6.10: the repairs marked "Strict fails".
        for (int number = 2101; number <= 2110; number++)
        {
            codes.Add(Code(number));
        }

        for (int number = 2119; number <= 2121; number++)
        {
            codes.Add(Code(number));
        }

        return codes.ToFrozenSet();
    }

    private static DiagnosticCode Code(int number)
    {
        return DiagnosticCode.Parse(FormattableString.Invariant($"PS{number:D4}"), CultureInfo.InvariantCulture);
    }
}
