// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace PowerSharp.Primitives.Diagnostics;

/// <summary>
/// The diagnostics settings of one operation (spec 05 section 3.1, FR-DIA-060 to FR-DIA-063): where diagnostics go, which ones are
/// delivered, how many, with which severity, and when they abort the operation. The options records that start an operation
/// (<c>LoadOptions</c>, <c>SaveOptions</c> and the export, import and render options) compose it as <c>Diagnostics</c>
/// (IR-DIA-002), and the operation creates its <see cref="DiagnosticsReporter"/> from it with <see cref="CreateReporter"/>.
/// </summary>
/// <remarks>
/// <para>
/// The record is immutable; change a copy with a <c>with</c> expression. The defaults deliver every severity to
/// <see cref="DiagnosticsSinks.Null"/>, so an operation that is not given a sink costs one branch per raise site (FR-DIA-049), while
/// telemetry stays on (<see cref="EmitTelemetry"/>) and costs nothing without a listener (FR-DIA-072).
/// </para>
/// <para>
/// The pipeline order of spec 05 section 6.1 decides how the members interact: suppression comes first, so a suppressed code is
/// never delivered even when <see cref="SeverityOverrides"/> names it (FR-DIA-062); the override applies next, in both
/// directions, and <see cref="MinimumSeverity"/> and <see cref="AbortAt"/> see the overridden severity.
/// </para>
/// </remarks>
public sealed record DiagnosticsOptions
{
    /// <summary>
    /// Gets the options with every member at its default: the <see cref="DiagnosticsSinks.Null"/> sink, minimum severity
    /// <see cref="DiagnosticSeverity.Info"/>, 100 diagnostics per code and 10000 in total, no suppression, no override, no abort and
    /// telemetry without messages.
    /// </summary>
    public static DiagnosticsOptions Default { get; } = new();

    /// <summary>
    /// Gets the preset for validation tools and tests that must fail on any repaired content (FR-DIA-063): everything from
    /// <see cref="DiagnosticSeverity.Info"/> up is delivered and a delivered diagnostic of <see cref="DiagnosticSeverity.Warning"/> or
    /// above aborts the operation. It has no sink; combine it with one: <c>DiagnosticsOptions.Strict with { Sink = sink }</c>.
    /// </summary>
    public static DiagnosticsOptions Strict { get; } = new() { MinimumSeverity = DiagnosticSeverity.Info, AbortAt = DiagnosticSeverity.Warning };

    /// <summary>Gets the sink that receives the delivered diagnostics. The default is <see cref="DiagnosticsSinks.Null"/>, which discards them.</summary>
    public IDiagnosticsSink Sink { get; init; } = DiagnosticsSinks.Null;

    /// <summary>Gets the lowest severity that is delivered, after <see cref="SeverityOverrides"/>. The default is <see cref="DiagnosticSeverity.Info"/>.</summary>
    public DiagnosticSeverity MinimumSeverity { get; init; } = DiagnosticSeverity.Info;

    /// <summary>
    /// Gets the number of deliveries of one code after which further ones are only counted, and summarized by one PS0501 when the
    /// operation ends. The default is 100; it must be at least 1.
    /// </summary>
    public int MaxPerCode { get; init; } = DiagnosticsReporter.DefaultMaxPerCode;

    /// <summary>
    /// Gets the number of deliveries of one operation after which PS0502 is delivered once and the rest is dropped. The default is
    /// 10000; it must be at least 1.
    /// </summary>
    public int MaxTotal { get; init; } = DiagnosticsReporter.DefaultMaxTotal;

    /// <summary>
    /// Gets the codes that are never delivered, only counted in the operation's summary. The default is empty. Suppression takes
    /// precedence over <see cref="SeverityOverrides"/> (FR-DIA-062).
    /// </summary>
    public IReadOnlySet<DiagnosticCode> Suppressed { get; init; } = FrozenSet<DiagnosticCode>.Empty;

    /// <summary>
    /// Gets the severities that replace the raised severity of a code, in both directions (FR-DIA-062). The default is empty. Only
    /// diagnostic codes (<c>PS</c>) can be overridden: operation-error (<c>PSA</c>) and lint (<c>PSL</c>) codes have a fixed severity
    /// (FR-DIA-061).
    /// </summary>
    public IReadOnlyDictionary<DiagnosticCode, DiagnosticSeverity> SeverityOverrides { get; init; } = FrozenDictionary<DiagnosticCode, DiagnosticSeverity>.Empty;

    /// <summary>
    /// Gets the severity at or above which a delivered diagnostic aborts the operation, or <see langword="null"/> (the default) to
    /// abort only when the sink answers <see cref="DiagnosticAction.Abort"/>.
    /// </summary>
    public DiagnosticSeverity? AbortAt { get; init; }

    /// <summary>
    /// Gets a value indicating whether delivered diagnostics become span events and metrics (<see cref="DiagnosticsTelemetry"/>,
    /// FR-DIA-070). The default is <see langword="true"/>; it costs nothing while no listener is attached.
    /// </summary>
    public bool EmitTelemetry { get; init; } = true;

    /// <summary>
    /// Gets a value indicating whether telemetry also carries the diagnostic message, which can quote document text (FR-DIA-072).
    /// The default is <see langword="false"/>: code, severity, category and part name only.
    /// </summary>
    public bool IncludeMessagesInTelemetry { get; init; }

    /// <summary>Checks the members.</summary>
    /// <exception cref="ArgumentException">
    /// A member is invalid; <see cref="ArgumentException.ParamName"/> is its name. Invalid are a null <see cref="Sink"/>,
    /// <see cref="Suppressed"/> or <see cref="SeverityOverrides"/>, a <see cref="MaxPerCode"/> or <see cref="MaxTotal"/> below 1, a
    /// severity that is not a defined <see cref="DiagnosticSeverity"/>, and an override for an operation-error or lint code
    /// (FR-DIA-061).
    /// </exception>
    public void Validate()
    {
        if (Sink is null)
        {
            Invalid(nameof(Sink), "The value must not be null.");
        }

        RequireDefined(MinimumSeverity, nameof(MinimumSeverity));
        RequireAtLeastOne(MaxPerCode, nameof(MaxPerCode));
        RequireAtLeastOne(MaxTotal, nameof(MaxTotal));

        if (Suppressed is null)
        {
            Invalid(nameof(Suppressed), "The value must not be null.");
        }

        if (SeverityOverrides is null)
        {
            Invalid(nameof(SeverityOverrides), "The value must not be null.");
        }

        foreach (KeyValuePair<DiagnosticCode, DiagnosticSeverity> pair in SeverityOverrides)
        {
            if (pair.Key.Kind != DiagnosticCodeKind.Diagnostic)
            {
                Invalid(
                    nameof(SeverityOverrides),
                    FormattableString.Invariant($"The code {pair.Key.Value} is an operation-error or lint code, whose severity cannot be overridden."));
            }

            RequireDefined(pair.Value, nameof(SeverityOverrides));
        }

        if (AbortAt is { } abortAt)
        {
            RequireDefined(abortAt, nameof(AbortAt));
        }
    }

    /// <summary>
    /// Creates the reporter of one operation from these options (spec 05 section 6.1): the sink, the minimum severity, the caps,
    /// suppression, overrides and <see cref="AbortAt"/> go to the pipeline, and <see cref="EmitTelemetry"/> and
    /// <see cref="IncludeMessagesInTelemetry"/> configure its telemetry step. Every operation calls this once, after validating the
    /// options it received.
    /// </summary>
    /// <returns>A new reporter that holds copies of the code sets and keeps no reference to these options.</returns>
    /// <exception cref="ArgumentException">A member is invalid (see <see cref="Validate"/>).</exception>
    public DiagnosticsReporter CreateReporter()
    {
        Validate();
        return new DiagnosticsReporter(Sink, MinimumSeverity, MaxPerCode, MaxTotal, Suppressed, SeverityOverrides, AbortAt)
        {
            EmitTelemetry = EmitTelemetry,
            IncludeMessagesInTelemetry = IncludeMessagesInTelemetry,
        };
    }

    private static void RequireAtLeastOne(int value, string propertyName)
    {
        if (value < 1)
        {
            Invalid(propertyName, FormattableString.Invariant($"The value must be at least 1, but is {value}."));
        }
    }

    private static void RequireDefined(DiagnosticSeverity severity, string propertyName)
    {
        if (!Enum.IsDefined(severity))
        {
            Invalid(propertyName, FormattableString.Invariant($"The value {(int)severity} is not a defined diagnostic severity."));
        }
    }

    [DoesNotReturn]
    private static void Invalid(string propertyName, string message)
    {
        throw new ArgumentException(message, propertyName);
    }
}
