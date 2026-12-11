// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections;
using System.Collections.Generic;
using Microsoft.Extensions.Logging;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Extensions.Logging;

/// <summary>
/// An <see cref="IDiagnosticsSink"/> that writes every diagnostic to an <see cref="ILogger"/> (FR-DIA-020, ADR-0011).
/// </summary>
/// <remarks>
/// <para>
/// Mapping: <see cref="DiagnosticSeverity.Info"/> becomes <see cref="LogLevel.Information"/>,
/// <see cref="DiagnosticSeverity.Warning"/> becomes <see cref="LogLevel.Warning"/> and <see cref="DiagnosticSeverity.Error"/>
/// becomes <see cref="LogLevel.Error"/>. The <see cref="EventId"/> carries the number of the code as its id (the block
/// <c>NN</c> and number <c>xx</c> of <c>PSNNxx</c>, so <c>PS0411</c> and <c>PSA0411</c> both give 411) and the full code as
/// its name; filter by code with the name or, for one kind of code, by id.
/// </para>
/// <para>
/// The log state is a read-only list of key/value pairs (<c>Code</c>, <c>Category</c>, <c>Message</c>, <c>Occurrences</c>,
/// and the location fields <c>PartName</c>, <c>ByteOffset</c>, <c>Line</c>, <c>Column</c>, <c>XmlPath</c>,
/// <c>RecordPath</c>, <c>SlideIndex</c>, <c>PageIndex</c>, <c>Location</c> (the <c>part:line:column</c> text) and
/// <c>ElementRef</c> when they are known), so structured
/// providers index them without parsing the text. The formatted text is the message of the diagnostic, preceded by the
/// location in brackets when it has a part name or a line. Nothing beyond the diagnostic itself is logged: its message
/// already carries only truncated and escaped document text (FR-DIA-007).
/// </para>
/// <para>
/// The sink never returns <see cref="DiagnosticAction.Abort"/>; stopping an operation is a decision of the options
/// (<c>AbortAt</c>) and of other sinks. It is safe to share between threads when the logger is.
/// </para>
/// </remarks>
public sealed class LoggerDiagnosticsSink : IDiagnosticsSink
{
    private static readonly Func<DiagnosticLogState, Exception?, string> s_format = static (state, _) => state.ToString();

    private readonly ILogger _logger;

    /// <summary>Initializes a sink that writes to a logger.</summary>
    /// <param name="logger">The logger; the sink does not dispose it.</param>
    /// <exception cref="ArgumentNullException"><paramref name="logger"/> is <see langword="null"/>.</exception>
    public LoggerDiagnosticsSink(ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(logger);
        _logger = logger;
    }

    /// <summary>Writes one diagnostic to the logger when the logger has the mapped level enabled.</summary>
    /// <param name="diagnostic">The diagnostic.</param>
    /// <returns>Always <see cref="DiagnosticAction.Continue"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="diagnostic"/> is <see langword="null"/>.</exception>
    public DiagnosticAction Report(Diagnostic diagnostic)
    {
        ArgumentNullException.ThrowIfNull(diagnostic);
        LogLevel level = MapLevel(diagnostic.Severity);
        if (!_logger.IsEnabled(level))
        {
            return DiagnosticAction.Continue;
        }

        DiagnosticCode code = diagnostic.Code;
        EventId eventId = code.IsDefault ? default : new EventId((code.Block * 100) + code.Number, code.Value);
        _logger.Log(level, eventId, new DiagnosticLogState(diagnostic), null, s_format);
        return DiagnosticAction.Continue;
    }

    /// <summary>Tells whether the logger has the level enabled that the severity maps to (FR-DIA-020).</summary>
    /// <param name="severity">The severity the raise site is about to report.</param>
    /// <returns>The result of <see cref="ILogger.IsEnabled(LogLevel)"/> for the mapped level.</returns>
    public bool IsEnabled(DiagnosticSeverity severity)
    {
        return _logger.IsEnabled(MapLevel(severity));
    }

    private static LogLevel MapLevel(DiagnosticSeverity severity)
    {
        return severity switch
        {
            DiagnosticSeverity.Warning => LogLevel.Warning,
            DiagnosticSeverity.Error => LogLevel.Error,
            _ => LogLevel.Information,
        };
    }

    /// <summary>The structured state of one log entry: the diagnostic fields as a read-only list of key/value pairs.</summary>
    private sealed class DiagnosticLogState : IReadOnlyList<KeyValuePair<string, object?>>
    {
        private const string OriginalFormatKey = "{OriginalFormat}";

        private readonly List<KeyValuePair<string, object?>> _pairs;
        private readonly string _text;

        public DiagnosticLogState(Diagnostic diagnostic)
        {
            var pairs = new List<KeyValuePair<string, object?>>(14)
            {
                new("Code", diagnostic.Code.Value),
                new("Category", diagnostic.Category.ToString()),
                new("Message", diagnostic.Message),
                new("Occurrences", diagnostic.Occurrences),
            };

            DiagnosticLocation? location = diagnostic.Location;
            if (location is not null)
            {
                AddIfPresent(pairs, "PartName", location.PartName);
                AddIfPresent(pairs, "ByteOffset", location.ByteOffset);
                AddIfPresent(pairs, "Line", location.Line);
                AddIfPresent(pairs, "Column", location.Column);
                AddIfPresent(pairs, "XmlPath", location.XmlPath);
                AddIfPresent(pairs, "RecordPath", location.RecordPath);
                AddIfPresent(pairs, "SlideIndex", location.SlideIndex);
                AddIfPresent(pairs, "PageIndex", location.PageIndex);
            }

            AddIfPresent(pairs, "ElementRef", diagnostic.ElementRef);

            string locationText = location is null || (string.IsNullOrEmpty(location.PartName) && !location.Line.HasValue && !location.Column.HasValue)
                ? string.Empty
                : location.ToString();
            if (locationText.Length > 0)
            {
                _text = "[" + locationText + "] " + diagnostic.Message;
                pairs.Add(new KeyValuePair<string, object?>("Location", locationText));
                pairs.Add(new KeyValuePair<string, object?>(OriginalFormatKey, "[{Location}] {Message}"));
            }
            else
            {
                _text = diagnostic.Message;
                pairs.Add(new KeyValuePair<string, object?>(OriginalFormatKey, "{Message}"));
            }

            _pairs = pairs;
        }

        public int Count => _pairs.Count;

        public KeyValuePair<string, object?> this[int index] => _pairs[index];

        public IEnumerator<KeyValuePair<string, object?>> GetEnumerator()
        {
            return _pairs.GetEnumerator();
        }

        IEnumerator IEnumerable.GetEnumerator()
        {
            return _pairs.GetEnumerator();
        }

        public override string ToString()
        {
            return _text;
        }

        private static void AddIfPresent(List<KeyValuePair<string, object?>> pairs, string key, string? value)
        {
            if (value is not null)
            {
                pairs.Add(new KeyValuePair<string, object?>(key, value));
            }
        }

        private static void AddIfPresent<T>(List<KeyValuePair<string, object?>> pairs, string key, T? value)
            where T : struct
        {
            if (value.HasValue)
            {
                pairs.Add(new KeyValuePair<string, object?>(key, value.Value));
            }
        }
    }
}
