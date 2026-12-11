// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using System.Threading;

namespace PowerSharp.Primitives.Diagnostics;

/// <summary>
/// The per-operation object that turns raised diagnostics into sink calls (spec 05 sections 3.7 and 6.1, FR-DIA-040 to
/// FR-DIA-049). Every operation creates one reporter from its options and routes all of its diagnostics through it; code never
/// calls a sink directly.
/// </summary>
/// <remarks>
/// <para>
/// Each raised diagnostic goes through the pipeline of spec 05 section 6.1, in order: suppression, severity override, minimum
/// severity, de-duplication, per-code cap, total cap, then delivery to the sink. A diagnostic that stops at one of the steps is
/// still counted in the operation's <see cref="DiagnosticSummary"/>. After <c>MaxPerCode</c> deliveries of one code, further ones
/// are counted and summarized by one PS0501 per code when the operation ends (<see cref="Complete"/>); after <c>MaxTotal</c>
/// deliveries the reporter delivers PS0502 once and drops the rest. PS0501 and PS0502 pass suppression, override and minimum
/// severity like any diagnostic, but are not de-duplicated or capped, and are not counted again when those rules stop them.
/// </para>
/// <para>
/// Raise sites ask <see cref="IsEnabled(DiagnosticDescriptor)"/> first and build arguments only when it answers
/// <see langword="true"/> (FR-DIA-049). The check reads immutable configuration and one field, and allocates nothing; with the
/// <see cref="DiagnosticsSinks.Null"/> sink, no <c>abortAt</c> and no telemetry listener it is <see langword="false"/> for every
/// code, so such a raise site costs one branch. <see cref="Report(DiagnosticDescriptor, DiagnosticLocation?, ReadOnlySpan{KeyValuePair{string, string}}, string?, string?)"/>
/// formats the message only when it is needed: for delivery, as the default de-duplication key, or as the first diagnostic of a
/// code in the summary. Which severities the sink accepts is read once, when the reporter is created.
/// </para>
/// <para>
/// Step 7 of the pipeline is telemetry (<see cref="DiagnosticsTelemetry"/>, FR-DIA-070 to FR-DIA-072): a delivered diagnostic is
/// added as a span event to the current recorded activity and counted in <c>powersharp.diagnostics</c>, and a diagnostic that a cap
/// left out is counted too. While a listener is attached, <see cref="IsEnabled(DiagnosticCode, DiagnosticSeverity)"/> also answers
/// <see langword="true"/> for diagnostics that the sink declines, so that telemetry sees them; without a listener nothing changes.
/// </para>
/// <para>
/// A sink that throws is disabled for the rest of the operation, which continues (FR-DIA-046); the failure is kept as a PS0503
/// diagnostic for telemetry and is never delivered to the sink. When the sink answers <see cref="DiagnosticAction.Abort"/>, or a
/// delivered diagnostic is at or above <c>abortAt</c>, the reporter sets the operation's abort flag (<see cref="IsAborted"/>);
/// the operation's next checkpoint calls <see cref="ThrowIfAborted"/>, which throws <see cref="DiagnosticAbortedException"/>
/// (FR-DIA-045).
/// </para>
/// <para>
/// The reporter is thread-safe: diagnostics raised concurrently reach the sink one at a time, under the reporter's lock. The sink
/// is called on the thread that raised the diagnostic.
/// </para>
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed partial class DiagnosticsReporter
{
    /// <summary>The default number of deliveries of one code before further ones are only counted (spec 05 section 3.1).</summary>
    public const int DefaultMaxPerCode = 100;

    /// <summary>The default number of deliveries of an operation before PS0502 and silence (spec 05 section 3.1).</summary>
    public const int DefaultMaxTotal = 10_000;

    private readonly Lock _gate = new();
    private readonly IDiagnosticsSink _sink;
    private readonly DiagnosticSeverity _minimumSeverity;
    private readonly int _maxPerCode;
    private readonly int _maxTotal;
    private readonly DiagnosticSeverity? _abortAt;
    private readonly HashSet<int>? _suppressed;
    private readonly Dictionary<int, DiagnosticSeverity>? _overrides;
    private readonly bool _hasCodeRules;
    private readonly int _sinkSeverities;
    private readonly int _deliverableSeverities;

    private readonly HashSet<DeduplicationKey> _delivered = [];
    private readonly Dictionary<DiagnosticCode, int> _deliveriesPerCode = [];
    private readonly Dictionary<DiagnosticCode, long> _cappedPerCode = [];
    private readonly Dictionary<DiagnosticCode, Tally> _tallies = [];

    private volatile int _enabledSeverities;
    private volatile Diagnostic? _abortDiagnostic;
    private int _deliveredTotal;
    private long _dropped;
    private bool _limitReachedDelivered;
    private bool _sinkDisabled;
    private DiagnosticSummary? _summary;

    /// <summary>Initializes a reporter for one operation.</summary>
    /// <param name="sink">The sink that receives the delivered diagnostics.</param>
    /// <param name="minimumSeverity">The lowest severity delivered, after overrides.</param>
    /// <param name="maxPerCode">The deliveries of one code after which further ones are only counted for PS0501; at least 1.</param>
    /// <param name="maxTotal">The deliveries after which the reporter delivers PS0502 once and drops the rest; at least 1.</param>
    /// <param name="suppressed">Codes that are never delivered, only counted; <see langword="null"/> for none. The sequence is copied.</param>
    /// <param name="severityOverrides">
    /// Severities that replace the raised severity of a code, in both directions; <see langword="null"/> for none. Suppression takes
    /// precedence (FR-DIA-062). The sequence is copied; when a code appears twice, the last pair wins.
    /// </param>
    /// <param name="abortAt">
    /// The lowest severity whose delivery aborts the operation, or <see langword="null"/> to abort only when the sink answers
    /// <see cref="DiagnosticAction.Abort"/>.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="sink"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="maxPerCode"/> or <paramref name="maxTotal"/> is below 1, or a severity is not a defined
    /// <see cref="DiagnosticSeverity"/>.
    /// </exception>
    public DiagnosticsReporter(
        IDiagnosticsSink sink,
        DiagnosticSeverity minimumSeverity = DiagnosticSeverity.Info,
        int maxPerCode = DefaultMaxPerCode,
        int maxTotal = DefaultMaxTotal,
        IEnumerable<DiagnosticCode>? suppressed = null,
        IEnumerable<KeyValuePair<DiagnosticCode, DiagnosticSeverity>>? severityOverrides = null,
        DiagnosticSeverity? abortAt = null)
    {
        ArgumentNullException.ThrowIfNull(sink);
        RequireDefined(minimumSeverity, nameof(minimumSeverity));
        ArgumentOutOfRangeException.ThrowIfLessThan(maxPerCode, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxTotal, 1);
        if (abortAt is { } abortSeverity)
        {
            RequireDefined(abortSeverity, nameof(abortAt));
        }

        _sink = sink;
        _minimumSeverity = minimumSeverity;
        _maxPerCode = maxPerCode;
        _maxTotal = maxTotal;
        _abortAt = abortAt;

        if (suppressed is not null)
        {
            var set = new HashSet<int>();
            foreach (DiagnosticCode code in suppressed)
            {
                set.Add(Pack(code));
            }

            _suppressed = set.Count > 0 ? set : null;
        }

        if (severityOverrides is not null)
        {
            var map = new Dictionary<int, DiagnosticSeverity>();
            foreach (KeyValuePair<DiagnosticCode, DiagnosticSeverity> pair in severityOverrides)
            {
                RequireDefined(pair.Value, nameof(severityOverrides));
                map[Pack(pair.Key)] = pair.Value;
            }

            _overrides = map.Count > 0 ? map : null;
        }

        _hasCodeRules = _suppressed is not null || _overrides is not null;
        _sinkSeverities = ReadSinkSeverities(sink);
        _deliverableSeverities = ComputeDeliverableSeverities();
        _enabledSeverities = ComputeEnabledSeverities(_sinkSeverities);
    }

    /// <summary>
    /// Gets a value indicating whether the reporter emits diagnostics telemetry (FR-DIA-070, FR-DIA-071): a span event on the current
    /// recorded activity for each delivered diagnostic, and the <c>powersharp.diagnostics</c> counter for delivered and capped
    /// ones. The default is <see langword="true"/>; it costs nothing when no listener is attached (FR-DIA-072).
    /// </summary>
    public bool EmitTelemetry { get; init; } = true;

    /// <summary>
    /// Gets a value indicating whether the span events also carry the diagnostic message, which can quote document text
    /// (FR-DIA-070, FR-DIA-072). The default is <see langword="false"/>: code, severity, category and part name only.
    /// </summary>
    public bool IncludeMessagesInTelemetry { get; init; }

    /// <summary>
    /// Gets a value indicating whether the operation was asked to abort: the sink answered <see cref="DiagnosticAction.Abort"/>, or a
    /// diagnostic at or above <c>abortAt</c> was delivered (FR-DIA-045).
    /// </summary>
    public bool IsAborted => _abortDiagnostic is not null;

    /// <summary>Gets the first diagnostic that aborted the operation, or <see langword="null"/> when <see cref="IsAborted"/> is <see langword="false"/>.</summary>
    public Diagnostic? AbortDiagnostic => _abortDiagnostic;

    /// <summary>
    /// Gets the PS0503 diagnostic that records why the sink was disabled, or <see langword="null"/> while the sink works. It is never
    /// delivered to the sink; diagnostics telemetry records it (FR-DIA-046).
    /// </summary>
    internal Diagnostic? SinkFailure { get; private set; }

    /// <summary>
    /// Tells whether a diagnostic with a code and severity would be delivered, so that a raise site can skip formatting its
    /// arguments (FR-DIA-049). The answer applies suppression, the severity override, the minimum severity, the severities the
    /// sink accepts and <c>abortAt</c>, and counts a diagnostic as wanted while telemetry has a listener (<see cref="EmitTelemetry"/>);
    /// it does not consider de-duplication or caps. It allocates nothing.
    /// </summary>
    /// <param name="code">The code the raise site is about to report.</param>
    /// <param name="severity">The severity the raise site is about to report, before any override.</param>
    /// <returns><see langword="true"/> when the raise site should build and report the diagnostic.</returns>
    public bool IsEnabled(DiagnosticCode code, DiagnosticSeverity severity)
    {
        if (_hasCodeRules)
        {
            return IsEnabledWithCodeRules(code, severity);
        }

        return IsSeverityEnabled(severity);
    }

    /// <summary>Tells whether a diagnostic of a descriptor, at its default severity, would be delivered (FR-DIA-049).</summary>
    /// <param name="descriptor">The descriptor of the diagnostic the raise site is about to report.</param>
    /// <returns><see langword="true"/> when the raise site should build and report the diagnostic.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="descriptor"/> is <see langword="null"/>.</exception>
    public bool IsEnabled(DiagnosticDescriptor descriptor)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        return IsEnabled(descriptor.Code, descriptor.DefaultSeverity);
    }

    /// <summary>Reports a diagnostic, de-duplicated by its message text.</summary>
    /// <param name="diagnostic">The diagnostic.</param>
    /// <exception cref="ArgumentNullException"><paramref name="diagnostic"/> is <see langword="null"/>.</exception>
    public void Report(Diagnostic diagnostic)
    {
        Report(diagnostic, null);
    }

    /// <summary>Reports a diagnostic with a raise-site de-duplication key (FR-DIA-042).</summary>
    /// <param name="diagnostic">The diagnostic. A severity override replaces its severity in the delivered copy.</param>
    /// <param name="deduplicationKey">
    /// The key that, with the code and the part name, identifies repeats of the same problem (for example the attribute name), or
    /// <see langword="null"/> to use the message text.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="diagnostic"/> is <see langword="null"/>.</exception>
    public void Report(Diagnostic diagnostic, string? deduplicationKey)
    {
        ArgumentNullException.ThrowIfNull(diagnostic);
        var raised = new Raised(diagnostic, deduplicationKey);
        Process(ref raised);
    }

    /// <summary>
    /// Reports a diagnostic of a descriptor at its default severity, building the <see cref="Diagnostic"/> and formatting its message
    /// only when the pipeline needs them.
    /// </summary>
    /// <param name="descriptor">The descriptor of the code.</param>
    /// <param name="location">Where the problem is, or <see langword="null"/>.</param>
    /// <param name="arguments">
    /// The template arguments, by placeholder name, as invariant strings (<see cref="MessageText.Invariant{T}(T)"/>) and with document
    /// text sanitized (<see cref="MessageText.Sanitize(string?)"/>). They are copied only when the diagnostic is built.
    /// </param>
    /// <param name="deduplicationKey">The raise-site de-duplication key, or <see langword="null"/> to use the message text (FR-DIA-042).</param>
    /// <param name="elementRef">The canonical element reference (spec 38 section 4), or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="descriptor"/> is <see langword="null"/>.</exception>
    public void Report(
        DiagnosticDescriptor descriptor,
        DiagnosticLocation? location = null,
        ReadOnlySpan<KeyValuePair<string, string>> arguments = default,
        string? deduplicationKey = null,
        string? elementRef = null)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        var raised = new Raised(descriptor, location, arguments, deduplicationKey, elementRef, occurrences: 1);
        Process(ref raised);
    }

    /// <summary>
    /// Reports the diagnostic that matches a failure, then throws the exception (FR-DIA-112), so that collected diagnostics and
    /// telemetry show the failure. The diagnostic goes through the whole pipeline.
    /// </summary>
    /// <param name="diagnostic">The diagnostic that matches the failure.</param>
    /// <param name="exception">The exception to throw.</param>
    /// <exception cref="ArgumentNullException"><paramref name="diagnostic"/> or <paramref name="exception"/> is <see langword="null"/>.</exception>
    /// <exception cref="PowerSharpException"><paramref name="exception"/>, always.</exception>
    [DoesNotReturn]
    public void ReportAndThrow(Diagnostic diagnostic, PowerSharpException exception)
    {
        ArgumentNullException.ThrowIfNull(diagnostic);
        ArgumentNullException.ThrowIfNull(exception);
        Report(diagnostic, null);
        throw exception;
    }

    /// <summary>
    /// Reports the diagnostic of a descriptor that matches a failure, then throws the exception (FR-DIA-112). The diagnostic goes
    /// through the whole pipeline.
    /// </summary>
    /// <param name="descriptor">The descriptor of the code that matches the failure.</param>
    /// <param name="exception">The exception to throw.</param>
    /// <param name="location">Where the problem is, or <see langword="null"/>.</param>
    /// <param name="arguments">The template arguments, as for <see cref="Report(DiagnosticDescriptor, DiagnosticLocation?, ReadOnlySpan{KeyValuePair{string, string}}, string?, string?)"/>.</param>
    /// <param name="elementRef">The canonical element reference, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="descriptor"/> or <paramref name="exception"/> is <see langword="null"/>.</exception>
    /// <exception cref="PowerSharpException"><paramref name="exception"/>, always.</exception>
    [DoesNotReturn]
    public void ReportAndThrow(
        DiagnosticDescriptor descriptor,
        PowerSharpException exception,
        DiagnosticLocation? location = null,
        ReadOnlySpan<KeyValuePair<string, string>> arguments = default,
        string? elementRef = null)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        ArgumentNullException.ThrowIfNull(exception);
        Report(descriptor, location, arguments, null, elementRef);
        throw exception;
    }

    /// <summary>
    /// Throws <see cref="DiagnosticAbortedException"/> when the operation was asked to abort, after delivering PS0504
    /// (<c>OperationAborted</c>); otherwise does nothing. Checkpoints call it (spec 05 section 6.4).
    /// </summary>
    /// <exception cref="DiagnosticAbortedException">The operation was asked to abort; the exception carries <see cref="AbortDiagnostic"/>.</exception>
    public void ThrowIfAborted()
    {
        Diagnostic? aborting = _abortDiagnostic;
        if (aborting is null)
        {
            return;
        }

        ReportAndThrow(
            DiagnosticDescriptors.OperationAborted,
            new DiagnosticAbortedException(aborting),
            aborting.Location,
            [new KeyValuePair<string, string>("code", aborting.Code.Value)]);
    }

    /// <summary>
    /// Ends the operation: delivers one PS0501 per code that reached the per-code cap, in ordinal order of the code, then freezes
    /// and returns the operation's summary (FR-DIA-043, FR-DIA-048). Later calls return the same summary.
    /// </summary>
    /// <returns>
    /// The summary: one entry per code that was raised, delivered or not, with the highest delivered-or-counted severity, the number of
    /// occurrences and the first diagnostic; <see cref="DiagnosticSummary.Dropped"/> counts the occurrences that did not reach the
    /// sink because of suppression, minimum severity or a cap. Repeats removed by de-duplication are counted under their code but
    /// are not dropped. Diagnostics reported after this call still reach the sink but do not change the returned summary.
    /// </returns>
    public DiagnosticSummary Complete()
    {
        lock (_gate)
        {
            if (_summary is not null)
            {
                return _summary;
            }

            if (_cappedPerCode.Count > 0)
            {
                var capped = new KeyValuePair<DiagnosticCode, long>[_cappedPerCode.Count];
                int index = 0;
                foreach (KeyValuePair<DiagnosticCode, long> pair in _cappedPerCode)
                {
                    capped[index++] = pair;
                }

                Array.Sort(capped, static (a, b) => string.CompareOrdinal(a.Key.Value, b.Key.Value));
                string maxPerCode = MessageText.Invariant(_maxPerCode);
                foreach (KeyValuePair<DiagnosticCode, long> pair in capped)
                {
                    DeliverOwn(
                        DiagnosticDescriptors.DiagnosticsSuppressedSummary,
                        [
                            new KeyValuePair<string, string>("count", MessageText.Invariant(pair.Value)),
                            new KeyValuePair<string, string>("code", pair.Key.Value),
                            new KeyValuePair<string, string>("maxPerCode", maxPerCode),
                        ],
                        ClampToInt(pair.Value));
                }
            }

            _summary = BuildSummary();
            return _summary;
        }
    }

    private static void RequireDefined(DiagnosticSeverity severity, string parameterName)
    {
        if (!Enum.IsDefined(severity))
        {
            throw new ArgumentOutOfRangeException(parameterName, severity, "The value is not a defined diagnostic severity.");
        }
    }

    /// <summary>Maps a code to a small integer, unique per code, that hashes faster than the code's text.</summary>
    private static int Pack(DiagnosticCode code)
    {
        return ((int)code.Kind * 10_000) + (code.Block * 100) + code.Number;
    }

    private static int SeverityBit(DiagnosticSeverity severity)
    {
        return (uint)severity <= (uint)DiagnosticSeverity.Error ? 1 << (int)severity : 0;
    }

    private static int ClampToInt(long value)
    {
        return value > int.MaxValue ? int.MaxValue : (int)value;
    }

    private static long AddSaturating(long total, int amount)
    {
        return total > long.MaxValue / 2 ? total : total + amount;
    }

    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A failing sink must not stop the operation (FR-DIA-046).")]
    private static int ReadSinkSeverities(IDiagnosticsSink sink)
    {
        int bits = 0;
        try
        {
            for (DiagnosticSeverity severity = DiagnosticSeverity.Info; severity <= DiagnosticSeverity.Error; severity++)
            {
                if (sink.IsEnabled(severity))
                {
                    bits |= SeverityBit(severity);
                }
            }
        }
        catch (Exception)
        {
            // A sink whose IsEnabled throws accepts everything; a failing Report then disables it with PS0503.
            bits = SeverityBit(DiagnosticSeverity.Info) | SeverityBit(DiagnosticSeverity.Warning) | SeverityBit(DiagnosticSeverity.Error);
        }

        return bits;
    }

    private int ComputeEnabledSeverities(int sinkSeverities)
    {
        int bits = 0;
        for (DiagnosticSeverity severity = DiagnosticSeverity.Info; severity <= DiagnosticSeverity.Error; severity++)
        {
            if (severity < _minimumSeverity)
            {
                continue;
            }

            bool sinkWants = (sinkSeverities & SeverityBit(severity)) != 0;
            bool aborts = _abortAt is { } abortAt && severity >= abortAt;
            if (sinkWants || aborts)
            {
                bits |= SeverityBit(severity);
            }
        }

        return bits;
    }

    private int ComputeDeliverableSeverities()
    {
        int bits = 0;
        for (DiagnosticSeverity severity = DiagnosticSeverity.Info; severity <= DiagnosticSeverity.Error; severity++)
        {
            if (severity >= _minimumSeverity)
            {
                bits |= SeverityBit(severity);
            }
        }

        return bits;
    }

    private bool IsSeverityEnabled(DiagnosticSeverity severity)
    {
        int bit = SeverityBit(severity);
        if ((_enabledSeverities & bit) != 0)
        {
            return true;
        }

        // A diagnostic that nobody else wants is still wanted while telemetry listens (FR-DIA-070, FR-DIA-071).
        return (_deliverableSeverities & bit) != 0 && EmitTelemetry && DiagnosticsTelemetry.IsListening();
    }

    private bool IsEnabledWithCodeRules(DiagnosticCode code, DiagnosticSeverity severity)
    {
        if (_suppressed is not null && _suppressed.Contains(Pack(code)))
        {
            return false;
        }

        if (_overrides is not null && _overrides.TryGetValue(Pack(code), out DiagnosticSeverity overridden))
        {
            severity = overridden;
        }

        return IsSeverityEnabled(severity);
    }

    private void Process(ref Raised raised)
    {
        lock (_gate)
        {
            // Steps 1 to 3: suppression, override, minimum severity.
            if (!PassesCodeRules(ref raised))
            {
                return;
            }

            // Step 4: de-duplication against what this operation already delivered.
            var key = new DeduplicationKey(raised.Code, raised.Location?.PartName, raised.DeduplicationKey ?? raised.Message);
            if (_delivered.Contains(key))
            {
                Count(ref raised, dropped: false);
                return;
            }

            // Step 5: per-code cap; counted for the PS0501 summary at the end of the operation.
            ref int perCode = ref CollectionsMarshal.GetValueRefOrAddDefault(_deliveriesPerCode, raised.Code, out _);
            if (perCode >= _maxPerCode)
            {
                ref long capped = ref CollectionsMarshal.GetValueRefOrAddDefault(_cappedPerCode, raised.Code, out _);
                capped = AddSaturating(capped, raised.Occurrences);
                Count(ref raised, dropped: true);
                RecordCapped(ref raised);
                return;
            }

            // Step 6: total cap; PS0502 once, then silence.
            if (_deliveredTotal >= _maxTotal)
            {
                Count(ref raised, dropped: true);
                RecordCapped(ref raised);
                if (!_limitReachedDelivered)
                {
                    _limitReachedDelivered = true;
                    DeliverOwn(
                        DiagnosticDescriptors.DiagnosticsLimitReached,
                        [
                            new KeyValuePair<string, string>("maxTotal", MessageText.Invariant(_maxTotal)),
                            new KeyValuePair<string, string>("dropped", MessageText.Invariant(raised.Occurrences)),
                        ],
                        occurrences: 1);
                }

                return;
            }

            perCode++;
            _deliveredTotal++;
            _delivered.Add(key);
            Diagnostic diagnostic = raised.Build();
            Count(ref raised, dropped: false);

            // Steps 7 and 8: telemetry (FR-DIA-070, FR-DIA-071) and the sink.
            Deliver(diagnostic, raised.Occurrences);
        }
    }

    private bool PassesCodeRules(ref Raised raised)
    {
        if (_suppressed is not null && _suppressed.Contains(Pack(raised.Code)))
        {
            Count(ref raised, dropped: true);
            return false;
        }

        if (_overrides is not null && _overrides.TryGetValue(Pack(raised.Code), out DiagnosticSeverity overridden))
        {
            raised.Severity = overridden;
        }

        if (raised.Severity < _minimumSeverity)
        {
            Count(ref raised, dropped: true);
            return false;
        }

        return true;
    }

    private void DeliverOwn(DiagnosticDescriptor descriptor, ReadOnlySpan<KeyValuePair<string, string>> arguments, int occurrences)
    {
        // PS0501 and PS0502 stand for occurrences that are already counted, so when suppression or the minimum severity stops
        // them they are not counted again.
        if (_suppressed is not null && _suppressed.Contains(Pack(descriptor.Code)))
        {
            return;
        }

        var raised = new Raised(descriptor, null, arguments, null, null, occurrences);
        if (_overrides is not null && _overrides.TryGetValue(Pack(raised.Code), out DiagnosticSeverity overridden))
        {
            raised.Severity = overridden;
        }

        if (raised.Severity < _minimumSeverity)
        {
            return;
        }

        Diagnostic diagnostic = raised.Build();
        Count(ref raised, dropped: false);
        Deliver(diagnostic, 1);
    }

    private void Count(ref Raised raised, bool dropped)
    {
        ref Tally tally = ref CollectionsMarshal.GetValueRefOrAddDefault(_tallies, raised.Code, out bool exists);
        if (!exists)
        {
            tally = new Tally(raised.Build(), raised.Severity, 0);
        }

        tally.Count = AddSaturating(tally.Count, raised.Occurrences);
        if (raised.Severity > tally.Severity)
        {
            tally.Severity = raised.Severity;
        }

        if (dropped)
        {
            _dropped = AddSaturating(_dropped, raised.Occurrences);
        }
    }

    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A sink that throws is disabled and the operation continues (FR-DIA-046).")]
    private void Deliver(Diagnostic diagnostic, long telemetryCount)
    {
        if (EmitTelemetry)
        {
            DiagnosticsTelemetry.RecordDelivered(diagnostic, telemetryCount, IncludeMessagesInTelemetry);
        }

        DiagnosticAction action = DiagnosticAction.Continue;
        if (!_sinkDisabled && (_sinkSeverities & SeverityBit(diagnostic.Severity)) != 0)
        {
            try
            {
                action = _sink.Report(diagnostic);
            }
            catch (Exception ex)
            {
                DisableSink(ex);
            }
        }

        if (action == DiagnosticAction.Abort || (_abortAt is { } abortAt && diagnostic.Severity >= abortAt))
        {
            _abortDiagnostic ??= diagnostic;
        }
    }

    private void DisableSink(Exception exception)
    {
        _sinkDisabled = true;
        _enabledSeverities = ComputeEnabledSeverities(sinkSeverities: 0);
        DiagnosticDescriptor descriptor = DiagnosticDescriptors.DiagnosticsSinkFailed;
        ImmutableArray<KeyValuePair<string, string>> arguments =
        [
            new KeyValuePair<string, string>("sinkType", _sink.GetType().FullName ?? _sink.GetType().Name),
            new KeyValuePair<string, string>("exceptionType", exception.GetType().FullName ?? exception.GetType().Name),
        ];
        SinkFailure = new Diagnostic
        {
            Code = descriptor.Code,
            Severity = descriptor.DefaultSeverity,
            Category = descriptor.Category,
            Message = descriptor.MessageTemplate.Format(arguments),
            Arguments = arguments,
        };

        if (EmitTelemetry)
        {
            DiagnosticsTelemetry.RecordDelivered(SinkFailure, 1, IncludeMessagesInTelemetry);
        }
    }

    private void RecordCapped(ref Raised raised)
    {
        if (EmitTelemetry)
        {
            DiagnosticsTelemetry.RecordCapped(raised.Code, raised.Severity, raised.Occurrences);
        }
    }

    private DiagnosticSummary BuildSummary()
    {
        if (_tallies.Count == 0)
        {
            return _dropped == 0 ? DiagnosticSummary.Empty : new DiagnosticSummary([], ClampToInt(_dropped));
        }

        var entries = new DiagnosticSummaryEntry[_tallies.Count];
        int index = 0;
        foreach (KeyValuePair<DiagnosticCode, Tally> pair in _tallies)
        {
            entries[index++] = new DiagnosticSummaryEntry(pair.Key, pair.Value.Severity, ClampToInt(pair.Value.Count), pair.Value.First);
        }

        Array.Sort(entries, static (a, b) => string.CompareOrdinal(a.Code.Value, b.Code.Value));
        return new DiagnosticSummary(entries, ClampToInt(_dropped));
    }

    private struct Tally
    {
        public Tally(Diagnostic first, DiagnosticSeverity severity, long count)
        {
            First = first;
            Severity = severity;
            Count = count;
        }

        public Diagnostic First { get; }

        public DiagnosticSeverity Severity { get; set; }

        public long Count { get; set; }
    }

    /// <summary>A raised diagnostic on its way through the pipeline, built and formatted only on demand.</summary>
    private ref struct Raised
    {
        private readonly Diagnostic? _given;
        private readonly DiagnosticDescriptor? _descriptor;
        private readonly ReadOnlySpan<KeyValuePair<string, string>> _arguments;
        private readonly string? _elementRef;
        private Diagnostic? _built;
        private string? _message;

        public Raised(Diagnostic diagnostic, string? deduplicationKey)
        {
            _given = diagnostic;
            Code = diagnostic.Code;
            Severity = diagnostic.Severity;
            Location = diagnostic.Location;
            Occurrences = diagnostic.Occurrences;
            DeduplicationKey = deduplicationKey;
        }

        public Raised(
            DiagnosticDescriptor descriptor,
            DiagnosticLocation? location,
            ReadOnlySpan<KeyValuePair<string, string>> arguments,
            string? deduplicationKey,
            string? elementRef,
            int occurrences)
        {
            _descriptor = descriptor;
            _arguments = arguments;
            _elementRef = elementRef;
            Code = descriptor.Code;
            Severity = descriptor.DefaultSeverity;
            Location = location;
            Occurrences = occurrences;
            DeduplicationKey = deduplicationKey;
        }

        public DiagnosticCode Code { get; }

        public DiagnosticSeverity Severity { get; set; }

        public DiagnosticLocation? Location { get; }

        public int Occurrences { get; }

        public string? DeduplicationKey { get; }

        public string Message
        {
            get
            {
                _message ??= _given?.Message ?? _descriptor!.MessageTemplate.Format(_arguments);
                return _message;
            }
        }

        public Diagnostic Build()
        {
            if (_built is not null && _built.Severity == Severity)
            {
                return _built;
            }

            if (_given is not null)
            {
                _built = _given.Severity == Severity ? _given : _given with { Severity = Severity };
                return _built;
            }

            _built = new Diagnostic
            {
                Code = Code,
                Severity = Severity,
                Category = _descriptor!.Category,
                Message = Message,
                Location = Location,
                Arguments = _arguments.IsEmpty ? [] : ImmutableArray.Create(_arguments),
                ElementRef = _elementRef,
                Occurrences = Occurrences,
            };
            return _built;
        }
    }
}
