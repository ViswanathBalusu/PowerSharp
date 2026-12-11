// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Diagnostics.Metrics;

namespace PowerSharp.Primitives.Diagnostics;

/// <summary>
/// Diagnostics as OpenTelemetry-compatible telemetry (spec 05 section 4.5, FR-DIA-070 to FR-DIA-073): each delivered diagnostic
/// becomes a <c>powersharp.diagnostic</c> event on the current recorded <see cref="Activity"/>, and the counter
/// <c>powersharp.diagnostics</c> of the shared <see cref="PowerSharpTelemetry.Meter"/> counts delivered and capped diagnostics.
/// </summary>
/// <remarks>
/// <para>
/// The <see cref="DiagnosticsReporter"/> calls this class at step 7 of its pipeline (spec 05 section 6.1) when its
/// <see cref="DiagnosticsReporter.EmitTelemetry"/> is <see langword="true"/>; host code needs it only for the names and for
/// <see cref="RecordException"/>. The library depends only on <c>System.Diagnostics</c>; hosts subscribe with
/// <c>AddSource("PowerSharp")</c> and <c>AddMeter("PowerSharp")</c>.
/// </para>
/// <para>
/// Telemetry costs nothing beyond a listener check when nobody listens (FR-DIA-072): without a listener on the counter and
/// without a recorded current activity no tag, event or text is built. The event carries the code, severity, category and part
/// name of the diagnostic. Its message, which can quote document text, is added only when messages are included explicitly;
/// element references and arguments are never added.
/// </para>
/// </remarks>
public static class DiagnosticsTelemetry
{
    /// <summary>The name of the span event that a delivered diagnostic adds to the current activity: <c>powersharp.diagnostic</c>.</summary>
    public const string EventName = "powersharp.diagnostic";

    /// <summary>The name of the counter of delivered and capped diagnostics on the shared meter: <c>powersharp.diagnostics</c>.</summary>
    public const string CounterName = "powersharp.diagnostics";

    /// <summary>The attribute and counter tag that holds the diagnostic code, such as <c>PS0411</c>: <c>powersharp.diagnostic.code</c>.</summary>
    public const string CodeAttribute = "powersharp.diagnostic.code";

    /// <summary>The attribute and counter tag that holds the severity as <c>info</c>, <c>warning</c> or <c>error</c>: <c>powersharp.diagnostic.severity</c>.</summary>
    public const string SeverityAttribute = "powersharp.diagnostic.severity";

    /// <summary>The attribute that holds the name of the diagnostic category, such as <c>DataLoss</c>: <c>powersharp.diagnostic.category</c>.</summary>
    public const string CategoryAttribute = "powersharp.diagnostic.category";

    /// <summary>The attribute that holds the part name of the location, when the diagnostic has one: <c>powersharp.diagnostic.part</c>.</summary>
    public const string PartAttribute = "powersharp.diagnostic.part";

    /// <summary>The attribute that holds the message, only when messages are included in telemetry: <c>powersharp.diagnostic.message</c>.</summary>
    public const string MessageAttribute = "powersharp.diagnostic.message";

    private const string ExceptionEventName = "exception";
    private const string ExceptionTypeAttribute = "exception.type";
    private const string ExceptionMessageAttribute = "exception.message";
    private const string ExceptionStackTraceAttribute = "exception.stacktrace";

    private static readonly Counter<long> s_counter = PowerSharpTelemetry.Meter.CreateCounter<long>(
        CounterName,
        unit: "{diagnostic}",
        description: "Diagnostics delivered by a reporter, and diagnostics that a reporter cap left out, tagged with the code and the severity.");

    /// <summary>
    /// Records an exception that ends an operation on the operation's activity, following the OpenTelemetry <c>exception</c> event
    /// conventions (FR-DIA-073): an event named <c>exception</c> with <c>exception.type</c>, the diagnostic code as
    /// <see cref="CodeAttribute"/> when it is known, and the Error status of the span.
    /// </summary>
    /// <param name="activity">The activity of the operation, or <see langword="null"/> or an unrecorded one (then nothing happens).</param>
    /// <param name="exception">The exception that ends the operation.</param>
    /// <param name="code">
    /// The code of the diagnostic that was delivered before the exception was thrown (FR-DIA-112), or <see langword="null"/>. For a
    /// <see cref="DiagnosticAbortedException"/> the code of its diagnostic is used when this is <see langword="null"/>.
    /// </param>
    /// <param name="includeMessages">
    /// <see langword="true"/> to add <c>exception.message</c> and <c>exception.stacktrace</c>, which can contain document text; by
    /// default only the type is recorded (FR-DIA-072).
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="exception"/> is <see langword="null"/>.</exception>
    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A listener that throws must not replace the exception that ends the operation.")]
    public static void RecordException(Activity? activity, Exception exception, DiagnosticCode? code = null, bool includeMessages = false)
    {
        ArgumentNullException.ThrowIfNull(exception);
        if (activity is null || !activity.IsAllDataRequested)
        {
            return;
        }

        try
        {
            DiagnosticCode? effective = code ?? (exception as DiagnosticAbortedException)?.Diagnostic.Code;
            PowerSharpTelemetry.RecordFailure(activity, exception);
            var tags = new ActivityTagsCollection
            {
                [ExceptionTypeAttribute] = exception.GetType().FullName,
            };
            if (effective is { } known)
            {
                tags[CodeAttribute] = known.Value;
            }

            if (includeMessages)
            {
                tags[ExceptionMessageAttribute] = exception.Message;
                tags[ExceptionStackTraceAttribute] = exception.ToString();
            }

            activity.AddEvent(new ActivityEvent(ExceptionEventName, tags: tags));
        }
        catch (Exception)
        {
            // Telemetry never replaces the failure that it describes.
        }
    }

    /// <summary>Tells whether anything listens: an observer of the counter, or a recorded current activity.</summary>
    /// <returns><see langword="true"/> when recording a delivered diagnostic would reach a listener.</returns>
    internal static bool IsListening()
    {
        return s_counter.Enabled || Activity.Current is { IsAllDataRequested: true };
    }

    /// <summary>Records a delivered diagnostic: the span event on the current recorded activity and the counter.</summary>
    /// <param name="diagnostic">The delivered diagnostic.</param>
    /// <param name="count">How many raised diagnostics it stands for.</param>
    /// <param name="includeMessage">Whether the message is added to the event.</param>
    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A listener that throws must not stop the operation (FR-DIA-072).")]
    internal static void RecordDelivered(Diagnostic diagnostic, long count, bool includeMessage)
    {
        try
        {
            if (s_counter.Enabled)
            {
                s_counter.Add(
                    count,
                    new KeyValuePair<string, object?>(CodeAttribute, diagnostic.Code.Value),
                    new KeyValuePair<string, object?>(SeverityAttribute, SeverityToken(diagnostic.Severity)));
            }

            if (Activity.Current is { IsAllDataRequested: true } activity)
            {
                var tags = new ActivityTagsCollection
                {
                    [CodeAttribute] = diagnostic.Code.Value,
                    [SeverityAttribute] = SeverityToken(diagnostic.Severity),
                    [CategoryAttribute] = diagnostic.Category.ToString(),
                };
                if (diagnostic.Location?.PartName is { } part)
                {
                    tags[PartAttribute] = part;
                }

                if (includeMessage)
                {
                    tags[MessageAttribute] = diagnostic.Message;
                }

                activity.AddEvent(new ActivityEvent(EventName, tags: tags));
            }
        }
        catch (Exception)
        {
            // Telemetry never stops the operation.
        }
    }

    /// <summary>Counts diagnostics that a cap of the reporter left out (FR-DIA-071). No span event: they were not delivered.</summary>
    /// <param name="code">The code.</param>
    /// <param name="severity">The severity after overrides.</param>
    /// <param name="count">The number of occurrences left out.</param>
    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A listener that throws must not stop the operation (FR-DIA-072).")]
    internal static void RecordCapped(DiagnosticCode code, DiagnosticSeverity severity, long count)
    {
        if (!s_counter.Enabled)
        {
            return;
        }

        try
        {
            s_counter.Add(
                count,
                new KeyValuePair<string, object?>(CodeAttribute, code.Value),
                new KeyValuePair<string, object?>(SeverityAttribute, SeverityToken(severity)));
        }
        catch (Exception)
        {
            // Telemetry never stops the operation.
        }
    }

    private static string SeverityToken(DiagnosticSeverity severity)
    {
        return severity switch
        {
            DiagnosticSeverity.Info => "info",
            DiagnosticSeverity.Warning => "warning",
            DiagnosticSeverity.Error => "error",
            _ => "unknown",
        };
    }
}
