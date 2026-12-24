// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Diagnostics.Sarif;

/// <summary>Settings of the SARIF output of diagnostics.</summary>
public sealed record DiagnosticSarifOptions
{
    /// <summary>
    /// Gets the path of the file that was loaded or converted, as the caller names it; <see langword="null"/> when the source is a stream
    /// without a name. The artifact URI of a result is this path with the part name of the diagnostic as the fragment.
    /// </summary>
    /// <remarks>
    /// The path is written as given, as a URI reference: separators become <c>/</c>, characters that a URI does not allow are percent-encoded,
    /// and a Windows drive path or a UNC path becomes a <c>file</c> URI. The mapper never looks at the file system.
    /// </remarks>
    public string? SourcePath { get; init; }

    /// <summary>Gets the version written as <c>tool.driver.version</c>; the PowerSharp version of the code catalog when <see langword="null"/>.</summary>
    public string? ToolVersion { get; init; }

    /// <summary>Gets the address written as <c>tool.driver.informationUri</c>; the repository of the code catalog when <see langword="null"/>.</summary>
    public string? InformationUri { get; init; }
}

/// <summary>
/// Maps diagnostics to SARIF 2.1.0 (spec 05 SR-DIA-005, TR-DIA-013): one <c>run</c> whose <c>results</c> are the diagnostics and whose
/// <c>tool.driver.rules</c> are the registry entries of the codes that occur. The output is deterministic: results are sorted by code,
/// then by part name, line and column (equal ones keep their order), rules by code, and nothing depends on the clock, the machine or the culture.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item><description><c>ruleId</c> is the code, <c>level</c> is <c>note</c>, <c>warning</c> or <c>error</c> for the severity, and <c>message.text</c> is the message.</description></item>
/// <item><description>A diagnostic whose location names a part or a source path has a physical location: the artifact URI is the source path with the part name as the fragment, and the region holds the line and the column when the line is known.</description></item>
/// <item><description><c>properties</c> hold the category, the element reference and the number of occurrences, plus the members of the location that SARIF has no place for (XML path, record path, byte offset, slide and page index).</description></item>
/// <item><description>A rule has <c>id</c>, <c>name</c>, <c>shortDescription</c> (the message template), <c>help.markdown</c> (the remediation text, or a pointer to the catalog while none is written), <c>helpUri</c> and the default level. A code that the catalog does not know gets a rule with only its <c>id</c>.</description></item>
/// </list>
/// </remarks>
public static class DiagnosticSarifMapper
{
    /// <summary>The name written as <c>tool.driver.name</c>.</summary>
    public const string ToolName = "PowerSharp";

    private const string MissingRemediation = "No remediation text has been written for this code yet.";

    /// <summary>Maps diagnostics to a SARIF 2.1.0 log and writes it as indented JSON with LF line ends and a final line feed.</summary>
    /// <param name="diagnostics">The diagnostics, in any order.</param>
    /// <param name="options">The settings, or <see langword="null"/> for the defaults.</param>
    /// <returns>The log text.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="diagnostics"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="diagnostics"/> contains <see langword="null"/>.</exception>
    public static string ToJson(IEnumerable<Diagnostic> diagnostics, DiagnosticSarifOptions? options = null)
    {
        var buffer = new ArrayBufferWriter<byte>();
        WriteLog(buffer, diagnostics, options);
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    /// <summary>Maps diagnostics to a SARIF 2.1.0 log and writes it to a stream as UTF-8 without a byte order mark.</summary>
    /// <param name="diagnostics">The diagnostics, in any order.</param>
    /// <param name="output">The stream; it stays open.</param>
    /// <param name="options">The settings, or <see langword="null"/> for the defaults.</param>
    /// <exception cref="ArgumentNullException"><paramref name="diagnostics"/> or <paramref name="output"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="diagnostics"/> contains <see langword="null"/>.</exception>
    public static void Write(IEnumerable<Diagnostic> diagnostics, Stream output, DiagnosticSarifOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(output);
        var buffer = new ArrayBufferWriter<byte>();
        WriteLog(buffer, diagnostics, options);
        output.Write(buffer.WrittenSpan);
    }

    /// <summary>Maps diagnostics to one SARIF <c>run</c>; chapter 40 puts the run into a log of its own.</summary>
    /// <param name="diagnostics">The diagnostics.</param>
    /// <param name="options">The settings, or <see langword="null"/>.</param>
    /// <returns>The run.</returns>
    internal static SarifRun MapRun(IEnumerable<Diagnostic> diagnostics, DiagnosticSarifOptions? options)
    {
        ArgumentNullException.ThrowIfNull(diagnostics);
        Diagnostic[] sorted = [.. diagnostics.Select(d => d ?? throw new ArgumentException("The diagnostics must not contain null.", nameof(diagnostics)))
            .OrderBy(d => d.Code.Value, StringComparer.Ordinal)
            .ThenBy(d => d.Location?.PartName, StringComparer.Ordinal)
            .ThenBy(d => d.Location?.Line ?? 0)
            .ThenBy(d => d.Location?.Column ?? 0)];

        string[] codes = [.. sorted.Select(d => d.Code.Value).Distinct(StringComparer.Ordinal)];
        var ruleIndex = new Dictionary<string, int>(codes.Length, StringComparer.Ordinal);
        var rules = new List<SarifReportingDescriptor>(codes.Length);
        foreach (string code in codes)
        {
            ruleIndex[code] = rules.Count;
            rules.Add(MapRule(code));
        }

        var results = new List<SarifResult>(sorted.Length);
        foreach (Diagnostic diagnostic in sorted)
        {
            results.Add(MapResult(diagnostic, options?.SourcePath, ruleIndex[diagnostic.Code.Value]));
        }

        return new SarifRun
        {
            Tool = new SarifTool
            {
                Driver = new SarifToolComponent
                {
                    Name = ToolName,
                    Version = options?.ToolVersion ?? CodeCatalog.PowerSharpVersion,
                    InformationUri = options?.InformationUri ?? RepositoryUrl(),
                    Rules = rules,
                },
            },
            ColumnKind = "utf16CodeUnits",
            Results = results,
        };
    }

    /// <summary>Maps the severity of a diagnostic to the SARIF level; a value outside the enumeration is a warning.</summary>
    /// <param name="severity">The severity.</param>
    /// <returns><c>note</c>, <c>warning</c> or <c>error</c>.</returns>
    internal static string ToLevel(DiagnosticSeverity severity)
    {
        return severity switch
        {
            DiagnosticSeverity.Info => "note",
            DiagnosticSeverity.Error => "error",
            _ => "warning",
        };
    }

    /// <summary>Builds the artifact URI of a result: the source path with the part name as the fragment (SR-DIA-005).</summary>
    /// <param name="sourcePath">The path of the loaded file, or <see langword="null"/>.</param>
    /// <param name="partName">The part name of the diagnostic, or <see langword="null"/>.</param>
    /// <returns>The URI reference, or <see langword="null"/> when both are unknown or empty.</returns>
    internal static string? ArtifactUri(string? sourcePath, string? partName)
    {
        bool hasSource = !string.IsNullOrEmpty(sourcePath);
        bool hasPart = !string.IsNullOrEmpty(partName);
        if (!hasSource)
        {
            return hasPart ? EscapeUri(partName!.Replace('\\', '/'), allowQuestionMark: false) : null;
        }

        string path = PathUri(sourcePath!);
        return hasPart ? path + "#" + EscapeUri(partName!, allowQuestionMark: true) : path;
    }

    private static void WriteLog(ArrayBufferWriter<byte> buffer, IEnumerable<Diagnostic> diagnostics, DiagnosticSarifOptions? options)
    {
        WriteLog(buffer, new SarifLog { Runs = [MapRun(diagnostics, options)] });
    }

    internal static void WriteLog(ArrayBufferWriter<byte> buffer, SarifLog log)
    {
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true, NewLine = "\n", Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            JsonSerializer.Serialize(writer, log, SarifJsonContext.Default.SarifLog);
        }

        buffer.Write("\n"u8);
    }

    internal static SarifReportingDescriptor MapRule(string code)
    {
        if (!DiagnosticCode.TryParse(code, null, out DiagnosticCode parsed) || !CodeCatalog.TryGet(parsed, out CodeInfo? info))
        {
            return new SarifReportingDescriptor { Id = code };
        }

        string remediation = info.Remediation.Trim();
        return new SarifReportingDescriptor
        {
            Id = code,
            Name = info.Name,
            ShortDescription = new SarifMultiformatMessage { Text = info.MessageTemplate },
            Help = remediation.Length == 0
                ? new SarifMultiformatMessage
                {
                    Text = MissingRemediation + " See the code catalog: " + info.HelpUrl,
                    Markdown = MissingRemediation + " See the [code catalog](" + info.HelpUrl + ").",
                }
                : new SarifMultiformatMessage { Text = remediation.Replace("`", string.Empty, StringComparison.Ordinal), Markdown = remediation },
            HelpUri = info.HelpUrl,
            DefaultConfiguration = info.Severity is DiagnosticSeverity severity ? new SarifReportingConfiguration { Level = ToLevel(severity) } : null,
            Properties = new SarifRuleProperties
            {
                Kind = KindName(info.Kind),
                Chapter = info.Chapter,
                Category = info.Category?.ToString(),
                Retired = info.IsRetired ? true : null,
            },
        };
    }

    private static SarifResult MapResult(Diagnostic diagnostic, string? sourcePath, int ruleIndex)
    {
        DiagnosticLocation? location = diagnostic.Location;
        List<SarifLocation>? locations = null;
        string? uri = ArtifactUri(sourcePath, location?.PartName);
        if (uri is not null)
        {
            SarifRegion? region = location?.Line is int line && line >= 1
                ? new SarifRegion { StartLine = line, StartColumn = location.Column is int column && column >= 1 ? column : null }
                : null;
            locations = [new SarifLocation { PhysicalLocation = new SarifPhysicalLocation { ArtifactLocation = new SarifArtifactLocation { Uri = uri }, Region = region } }];
        }

        return new SarifResult
        {
            RuleId = diagnostic.Code.Value,
            RuleIndex = ruleIndex,
            Level = ToLevel(diagnostic.Severity),
            Message = new SarifMessage { Text = diagnostic.Message },
            Locations = locations,
            Properties = new SarifResultProperties
            {
                Category = diagnostic.Category.ToString(),
                ElementRef = diagnostic.ElementRef,
                Occurrences = diagnostic.Occurrences,
                XmlPath = location?.XmlPath,
                RecordPath = location?.RecordPath,
                ByteOffset = location?.ByteOffset,
                SlideIndex = location?.SlideIndex,
                PageIndex = location?.PageIndex,
            },
        };
    }

    private static string KindName(DiagnosticCodeKind kind)
    {
        return kind switch
        {
            DiagnosticCodeKind.OperationError => "operationError",
            DiagnosticCodeKind.LintRule => "lintRule",
            _ => "diagnostic",
        };
    }

    internal static string? RepositoryUrl()
    {
        IReadOnlyList<CodeInfo> all = CodeCatalog.All;
        if (all.Count == 0)
        {
            return null;
        }

        int blob = all[0].HelpUrl.IndexOf("/blob/", StringComparison.Ordinal);
        return blob > 0 ? all[0].HelpUrl[..blob] : null;
    }

    private static string PathUri(string path)
    {
        string text = path.Replace('\\', '/');
        if (text.Length >= 3 && char.IsAsciiLetter(text[0]) && text[1] == ':' && text[2] == '/')
        {
            return "file:///" + EscapeUri(text, allowQuestionMark: false);
        }

        if (text.StartsWith("//", StringComparison.Ordinal) && text.Length > 2 && text[2] != '/')
        {
            return "file:" + EscapeUri(text, allowQuestionMark: false);
        }

        return EscapeUri(text, allowQuestionMark: false);
    }

    /// <summary>Percent-encodes the UTF-8 bytes of every character that RFC 3986 does not allow in a path segment (or in a fragment, which also allows <c>?</c>); <c>/</c> and <c>:</c> stay.</summary>
    internal static string EscapeUri(string text, bool allowQuestionMark)
    {
        var builder = new StringBuilder(text.Length);
        Span<byte> bytes = stackalloc byte[4];
        foreach (Rune rune in text.EnumerateRunes())
        {
            if (rune.IsAscii && (char.IsAsciiLetterOrDigit((char)rune.Value) || "-._~!$&'()*+,;=:@/".Contains((char)rune.Value, StringComparison.Ordinal) || (allowQuestionMark && rune.Value == '?')))
            {
                builder.Append((char)rune.Value);
                continue;
            }

            int count = rune.EncodeToUtf8(bytes);
            for (int i = 0; i < count; i++)
            {
                builder.Append('%').Append(bytes[i].ToString("X2", CultureInfo.InvariantCulture));
            }
        }

        return builder.ToString();
    }
}
