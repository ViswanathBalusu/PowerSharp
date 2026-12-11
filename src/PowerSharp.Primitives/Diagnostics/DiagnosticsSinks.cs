// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.ExceptionServices;

namespace PowerSharp.Primitives.Diagnostics;

/// <summary>
/// The built-in sinks (FR-DIA-021, FR-DIA-023). Each factory returns a sink that is safe to share between threads as long as
/// the sinks and callbacks it wraps are; none of them allocates when it reports.
/// </summary>
public static class DiagnosticsSinks
{
    /// <summary>
    /// Gets the sink that discards everything. <see cref="IDiagnosticsSink.IsEnabled(DiagnosticSeverity)"/> is
    /// <see langword="false"/> for every severity, so a raise site builds no message for it (FR-DIA-021, FR-DIA-025).
    /// </summary>
    public static IDiagnosticsSink Null { get; } = new NullSink();

    /// <summary>Creates a sink that hands every diagnostic to a callback and returns the callback's answer.</summary>
    /// <param name="callback">The callback; it runs on the thread that raised the diagnostic.</param>
    /// <returns>The sink.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="callback"/> is <see langword="null"/>.</exception>
    public static IDiagnosticsSink Callback(Func<Diagnostic, DiagnosticAction> callback)
    {
        ArgumentNullException.ThrowIfNull(callback);
        return new CallbackSink(callback);
    }

    /// <summary>
    /// Creates a sink that passes on only the diagnostics at or above a severity and with a code that is not excluded. Filtered
    /// diagnostics answer <see cref="DiagnosticAction.Continue"/>.
    /// </summary>
    /// <param name="inner">The sink that receives what passes.</param>
    /// <param name="minimum">The lowest severity that passes.</param>
    /// <param name="exclude">Codes that never pass, or <see langword="null"/> for none. The sequence is copied.</param>
    /// <returns>The sink. <see cref="IDiagnosticsSink.IsEnabled(DiagnosticSeverity)"/> is <see langword="false"/> below <paramref name="minimum"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="inner"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="minimum"/> is not a defined severity.</exception>
    public static IDiagnosticsSink Filter(IDiagnosticsSink inner, DiagnosticSeverity minimum, IEnumerable<DiagnosticCode>? exclude = null)
    {
        ArgumentNullException.ThrowIfNull(inner);
        RequireDefined(minimum, nameof(minimum));
        HashSet<DiagnosticCode>? excluded = exclude is null ? null : [.. exclude];
        return new FilterSink(inner, minimum, excluded is { Count: > 0 } ? excluded : null);
    }

    /// <summary>
    /// Creates a sink that delivers every diagnostic to every inner sink, in the given order, and answers
    /// <see cref="DiagnosticAction.Abort"/> when any of them does. A sink that throws does not keep the others from receiving the
    /// diagnostic; the first exception is rethrown afterwards.
    /// </summary>
    /// <param name="sinks">The inner sinks. None may be <see langword="null"/>; the array is copied.</param>
    /// <returns>The sink. <see cref="IDiagnosticsSink.IsEnabled(DiagnosticSeverity)"/> is <see langword="true"/> when any inner sink wants the severity.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="sinks"/> or one of its elements is <see langword="null"/>.</exception>
    public static IDiagnosticsSink Composite(params IDiagnosticsSink[] sinks)
    {
        ArgumentNullException.ThrowIfNull(sinks);
        var copy = new IDiagnosticsSink[sinks.Length];
        for (int i = 0; i < sinks.Length; i++)
        {
            copy[i] = sinks[i] ?? throw new ArgumentNullException(nameof(sinks), "A composite sink cannot contain a null sink.");
        }

        return copy.Length switch
        {
            0 => Null,
            1 => copy[0],
            _ => new CompositeSink(copy),
        };
    }

    /// <summary>
    /// Creates a sink that delivers every diagnostic to an inner sink and answers <see cref="DiagnosticAction.Abort"/> when the
    /// diagnostic is at or above a severity, or when the inner sink does. The sink wants every severity at or above
    /// <paramref name="abortAt"/> even when the inner sink does not, so that a raise site does not skip a diagnostic that would abort.
    /// </summary>
    /// <param name="inner">The sink that receives every diagnostic.</param>
    /// <param name="abortAt">The lowest severity that aborts the operation.</param>
    /// <returns>The sink.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="inner"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="abortAt"/> is not a defined severity.</exception>
    public static IDiagnosticsSink Escalating(IDiagnosticsSink inner, DiagnosticSeverity abortAt)
    {
        ArgumentNullException.ThrowIfNull(inner);
        RequireDefined(abortAt, nameof(abortAt));
        return new EscalatingSink(inner, abortAt);
    }

    /// <summary>
    /// Creates a sink that writes one line per diagnostic as <c>severity code [part:line:column] message</c>, with a lowercase
    /// severity and the unknown parts of the location left out (FR-DIA-024, SR-DIA-006). Lines end with the writer's new-line
    /// string; the sink does not flush or close the writer.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <returns>The sink.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> is <see langword="null"/>.</exception>
    public static IDiagnosticsSink TextWriter(TextWriter writer)
    {
        return new TextWriterDiagnosticsSink(writer);
    }

    private static void RequireDefined(DiagnosticSeverity severity, string parameterName)
    {
        if (!Enum.IsDefined(severity))
        {
            throw new ArgumentOutOfRangeException(parameterName, severity, "The value is not a defined diagnostic severity.");
        }
    }

    private sealed class NullSink : IDiagnosticsSink
    {
        public DiagnosticAction Report(Diagnostic diagnostic)
        {
            return DiagnosticAction.Continue;
        }

        public bool IsEnabled(DiagnosticSeverity severity)
        {
            return false;
        }
    }

    private sealed class CallbackSink : IDiagnosticsSink
    {
        private readonly Func<Diagnostic, DiagnosticAction> _callback;

        public CallbackSink(Func<Diagnostic, DiagnosticAction> callback)
        {
            _callback = callback;
        }

        public DiagnosticAction Report(Diagnostic diagnostic)
        {
            ArgumentNullException.ThrowIfNull(diagnostic);
            return _callback(diagnostic);
        }
    }

    private sealed class FilterSink : IDiagnosticsSink
    {
        private readonly IDiagnosticsSink _inner;
        private readonly DiagnosticSeverity _minimum;
        private readonly HashSet<DiagnosticCode>? _excluded;

        public FilterSink(IDiagnosticsSink inner, DiagnosticSeverity minimum, HashSet<DiagnosticCode>? excluded)
        {
            _inner = inner;
            _minimum = minimum;
            _excluded = excluded;
        }

        public DiagnosticAction Report(Diagnostic diagnostic)
        {
            ArgumentNullException.ThrowIfNull(diagnostic);
            if (diagnostic.Severity < _minimum || (_excluded is not null && _excluded.Contains(diagnostic.Code)))
            {
                return DiagnosticAction.Continue;
            }

            return _inner.Report(diagnostic);
        }

        public bool IsEnabled(DiagnosticSeverity severity)
        {
            return severity >= _minimum && _inner.IsEnabled(severity);
        }
    }

    private sealed class CompositeSink : IDiagnosticsSink
    {
        private readonly IDiagnosticsSink[] _sinks;

        public CompositeSink(IDiagnosticsSink[] sinks)
        {
            _sinks = sinks;
        }

        public DiagnosticAction Report(Diagnostic diagnostic)
        {
            ArgumentNullException.ThrowIfNull(diagnostic);
            DiagnosticAction result = DiagnosticAction.Continue;
            ExceptionDispatchInfo? failure = null;
            foreach (IDiagnosticsSink sink in _sinks)
            {
                try
                {
                    if (sink.Report(diagnostic) == DiagnosticAction.Abort)
                    {
                        result = DiagnosticAction.Abort;
                    }
                }
                catch (Exception ex)
                {
                    failure ??= ExceptionDispatchInfo.Capture(ex);
                }
            }

            failure?.Throw();
            return result;
        }

        public bool IsEnabled(DiagnosticSeverity severity)
        {
            foreach (IDiagnosticsSink sink in _sinks)
            {
                if (sink.IsEnabled(severity))
                {
                    return true;
                }
            }

            return false;
        }
    }

    private sealed class EscalatingSink : IDiagnosticsSink
    {
        private readonly IDiagnosticsSink _inner;
        private readonly DiagnosticSeverity _abortAt;

        public EscalatingSink(IDiagnosticsSink inner, DiagnosticSeverity abortAt)
        {
            _inner = inner;
            _abortAt = abortAt;
        }

        public DiagnosticAction Report(Diagnostic diagnostic)
        {
            ArgumentNullException.ThrowIfNull(diagnostic);
            DiagnosticAction innerAction = _inner.Report(diagnostic);
            return innerAction == DiagnosticAction.Abort || diagnostic.Severity >= _abortAt ? DiagnosticAction.Abort : DiagnosticAction.Continue;
        }

        public bool IsEnabled(DiagnosticSeverity severity)
        {
            return severity >= _abortAt || _inner.IsEnabled(severity);
        }
    }
}
