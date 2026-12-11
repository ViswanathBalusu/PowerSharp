// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.IO;

namespace PowerSharp.Primitives.Diagnostics;

/// <summary>
/// Writes one line per diagnostic to a <see cref="TextWriter"/>: <c>severity code [location] message</c> with a lowercase
/// severity and a location of <c>part:line:column</c>, <c>part</c>, or none at all, in which case the brackets are left out too
/// (FR-DIA-024, SR-DIA-006). The location is the text of <see cref="DiagnosticLocation.ToString"/>.
/// </summary>
/// <remarks>
/// A line is written with a few writes and without building a string, so a report allocates nothing of its own; writes are
/// serialized, so the sink can be shared between threads. The sink does not flush, close or own the writer.
/// </remarks>
internal sealed class TextWriterDiagnosticsSink : IDiagnosticsSink
{
    private readonly TextWriter _writer;
    private readonly object _gate = new();

    public TextWriterDiagnosticsSink(TextWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        _writer = writer;
    }

    public DiagnosticAction Report(Diagnostic diagnostic)
    {
        ArgumentNullException.ThrowIfNull(diagnostic);
        lock (_gate)
        {
            _writer.Write(SeverityText(diagnostic.Severity));
            _writer.Write(' ');
            _writer.Write(diagnostic.Code.Value);
            _writer.Write(' ');
            DiagnosticLocation? location = diagnostic.Location;
            if (location is not null && HasText(location))
            {
                _writer.Write('[');
                WriteLocation(location);
                _writer.Write("] ");
            }

            _writer.Write(diagnostic.Message);
            _writer.WriteLine();
        }

        return DiagnosticAction.Continue;
    }

    private static string SeverityText(DiagnosticSeverity severity)
    {
        return severity switch
        {
            DiagnosticSeverity.Info => "info",
            DiagnosticSeverity.Warning => "warning",
            DiagnosticSeverity.Error => "error",
            _ => "unknown",
        };
    }

    private static bool HasText(DiagnosticLocation location)
    {
        return !string.IsNullOrEmpty(location.PartName) || location.Line.HasValue || location.Column.HasValue;
    }

    private void WriteLocation(DiagnosticLocation location)
    {
        bool written = false;
        if (!string.IsNullOrEmpty(location.PartName))
        {
            _writer.Write(location.PartName);
            written = true;
        }

        if (location.Line is int line)
        {
            WriteSegment(line, written);
            written = true;
        }

        if (location.Column is int column)
        {
            WriteSegment(column, written);
        }
    }

    private void WriteSegment(int number, bool separator)
    {
        if (separator)
        {
            _writer.Write(':');
        }

        Span<char> buffer = stackalloc char[16];
        if (number.TryFormat(buffer, out int length, default, CultureInfo.InvariantCulture))
        {
            _writer.Write(buffer[..length]);
        }
    }
}
