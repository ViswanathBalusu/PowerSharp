// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading;
using PowerSharp.Conversion;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Cli.Output;

/// <summary>
/// Writes what the user sees (FR-LOW-143, FR-LOW-155): results to the standard output, as JSON or as text, and diagnostics, notes and errors to the standard error. The text is
/// UTF-8 with one line feed at the end of each line on every system, and control characters of a file never reach the terminal.
/// </summary>
internal sealed class ConsoleOutput : IDiagnosticsSink
{
    private static readonly UTF8Encoding s_utf8 = new(encoderShouldEmitUTF8Identifier: false);

    private readonly Lock _gate = new();
    private readonly CliHost _host;
    private readonly List<Diagnostic> _all = [];
    private string? _lastError;

    public ConsoleOutput(CliHost host)
    {
        _host = host;
    }

    /// <summary>Gets or sets the options, which are known only after the command line was read.</summary>
    public GlobalOptions Options { get; set; } = new();

    /// <summary>Writes a line of a result as text. Nothing is written when the result is JSON.</summary>
    public void Line(string text)
    {
        if (!Options.Json)
        {
            Write(_host.Output, Clean(text) + "\n");
        }
    }

    /// <summary>Writes the lines of a text of a file.</summary>
    public void Text(string text)
    {
        if (!Options.Json && text.Length > 0)
        {
            Write(_host.Output, Clean(text) + (text.EndsWith('\n') ? string.Empty : "\n"));
        }
    }

    /// <summary>Writes what a command did, which <c>--quiet</c> leaves out.</summary>
    public void Done(string text)
    {
        if (!Options.Quiet)
        {
            Line(text);
        }
    }

    /// <summary>Writes the result as JSON, if it is asked for.</summary>
    public void Json(string json)
    {
        if (Options.Json)
        {
            Write(_host.Output, json + "\n");
        }
    }

    /// <summary>Writes a result whose form the command chose itself, and which has no control characters.</summary>
    public void Result(string text)
    {
        Write(_host.Output, text.EndsWith('\n') ? text : text + "\n");
    }

    /// <summary>Writes bytes to the standard output.</summary>
    public void Bytes(ReadOnlySpan<byte> bytes)
    {
        _host.Output.Write(bytes);
        _host.Output.Flush();
    }

    /// <summary>Writes a remark to the standard error, which <c>--quiet</c> leaves out.</summary>
    public void Note(string text)
    {
        if (!Options.Quiet)
        {
            Write(_host.Error, "note: " + Clean(text) + "\n");
        }
    }

    /// <summary>Writes an error to the standard error, unless a diagnostic said the same.</summary>
    public void Error(Failure failure, string? input = null)
    {
        if (input is null && failure.Message == _lastError)
        {
            return;
        }

        Write(_host.Error, "error" + (failure.Code is null ? string.Empty : " " + failure.Code) + ": " + (input is null ? string.Empty : Clean(input) + ": ") + Clean(failure.Message) + "\n");
    }

    /// <inheritdoc/>
    public DiagnosticAction Report(Diagnostic diagnostic)
    {
        ArgumentNullException.ThrowIfNull(diagnostic);
        lock (_gate)
        {
            _all.Add(diagnostic);
            bool shown = Options.Verbose || diagnostic.Severity >= (Options.Quiet ? DiagnosticSeverity.Error : DiagnosticSeverity.Warning)

                // The user asked for the renderer that is not there.
                || (!Options.Quiet && diagnostic.Code.ToString() == "PS2601");
            if (shown)
            {
                string place = diagnostic.Location?.PartName is { } part ? " [" + part + "]" : string.Empty;
                _lastError = diagnostic.Severity == DiagnosticSeverity.Error ? diagnostic.Message : _lastError;
                Write(_host.Error, Clean(Name(diagnostic.Severity) + " " + diagnostic.Code + ": " + diagnostic.Message + place) + "\n");
            }
        }

        return DiagnosticAction.Continue;
    }

    /// <summary>Reports what was collected for one input.</summary>
    public void ReportAll(IEnumerable<Diagnostic> diagnostics)
    {
        foreach (Diagnostic diagnostic in diagnostics)
        {
            _ = Report(diagnostic);
        }
    }

    /// <summary>Keeps diagnostics for the file of <c>--diagnostics</c> without writing them to the standard error.</summary>
    public void Record(IEnumerable<Diagnostic> diagnostics)
    {
        lock (_gate)
        {
            _all.AddRange(diagnostics);
        }
    }

    /// <summary>Writes the file of <c>--diagnostics</c>, completely or not at all.</summary>
    /// <exception cref="IOException">The file exists or cannot be written.</exception>
    public void SaveDiagnostics()
    {
        if (Options.DiagnosticsFile is not { } path)
        {
            return;
        }

        string full = Path.GetFullPath(path);
        using var files = new AtomicOutputSet(Path.GetDirectoryName(full)!, Options.Overwrite);
        using (Stream stream = files.CreateFile(Path.GetFileName(full), "application/x-ndjson"))
        {
            foreach (Diagnostic diagnostic in _all)
            {
                JsonSerializer.Serialize(stream, diagnostic, DiagnosticsJson.Diagnostic);
                stream.WriteByte((byte)'\n');
            }
        }

        files.Commit();
    }

    /// <summary>Gets the word for a severity.</summary>
    public static string Name(DiagnosticSeverity severity)
    {
        return Camel(severity);
    }

    /// <summary>Gets the word for a value as JSON has it.</summary>
    public static string Camel<T>(T value)
        where T : struct, Enum
    {
        return JsonNamingPolicy.CamelCase.ConvertName(value.ToString());
    }

    /// <summary>Shows control and direction characters of a text as escapes, except line feeds and tabs, so that a file cannot steer the terminal.</summary>
    internal static string Clean(string text)
    {
        StringBuilder? clean = null;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            bool bad = (char.IsControl(c) && c is not ('\n' or '\t')) || c is '\u061C' or '\u200E' or '\u200F' or (>= '\u202A' and <= '\u202E') or (>= '\u2066' and <= '\u2069');
            if (bad)
            {
                clean ??= new StringBuilder(text, 0, i, text.Length + 16);
                _ = clean.Append("\\u").Append(((int)c).ToString("X4", null));
            }
            else
            {
                _ = clean?.Append(c);
            }
        }

        return clean?.ToString() ?? text;
    }

    private static void Write(Stream stream, string text)
    {
        lock (stream)
        {
            stream.Write(s_utf8.GetBytes(text));
            stream.Flush();
        }
    }
}
