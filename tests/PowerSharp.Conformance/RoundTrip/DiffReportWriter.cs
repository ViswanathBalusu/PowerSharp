// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PowerSharp.Conformance.RoundTrip;

/// <summary>
/// The difference reports of a run (T36.03.06, FR-TST-098): for each file and part, each difference with its path, the expected and actual values and the start tag of the
/// element it is in, as HTML for people and JSON for tools. Absolute paths of the machine, which exception messages can hold, are replaced by <c>(path)</c>.
/// </summary>
public static partial class DiffReportWriter
{
    /// <summary>Gives the JSON form.</summary>
    /// <param name="format">The format of the subject, for example <c>pptx</c>.</param>
    /// <param name="results">The results of the files.</param>
    /// <returns>The text, with LF line ends.</returns>
    public static string ToJson(string format, IReadOnlyList<RoundTripFileResult> results)
    {
        ArgumentNullException.ThrowIfNull(format);
        ArgumentNullException.ThrowIfNull(results);
        using MemoryStream stream = new();
        using (Utf8JsonWriter writer = new(stream, new JsonWriterOptions { Indented = true, NewLine = "\n", Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            writer.WriteStartObject();
            writer.WriteString("format", format);
            writer.WriteStartArray("files");
            foreach (RoundTripFileResult result in results)
            {
                writer.WriteStartObject();
                writer.WriteString("id", result.Id);
                writer.WriteString("outcome", result.Outcome.ToString());
                writer.WriteString("reason", Clean(result.SkipReason));
                writer.WriteBoolean("truncated", result.IsTruncated);
                writer.WriteStartArray("parts");
                foreach (IGrouping<string, RoundTripFinding> part in Parts(result))
                {
                    writer.WriteStartObject();
                    writer.WriteString("part", part.Key);
                    writer.WriteStartArray("differences");
                    foreach (RoundTripFinding finding in part)
                    {
                        writer.WriteStartObject();
                        writer.WriteString("rule", finding.RuleId);
                        writer.WriteString("kind", finding.Kind);
                        writer.WriteString("path", finding.Path);
                        writer.WriteString("expected", Clean(finding.Expected));
                        writer.WriteString("actual", Clean(finding.Actual));
                        writer.WriteString("context", Clean(finding.Context));
                        writer.WriteEndObject();
                    }

                    writer.WriteEndArray();
                    writer.WriteEndObject();
                }

                writer.WriteEndArray();
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray()) + "\n";
    }

    /// <summary>Gives the HTML form, one self-contained page.</summary>
    /// <param name="format">The format of the subject.</param>
    /// <param name="results">The results of the files.</param>
    /// <returns>The text, with LF line ends.</returns>
    public static string ToHtml(string format, IReadOnlyList<RoundTripFileResult> results)
    {
        ArgumentNullException.ThrowIfNull(format);
        ArgumentNullException.ThrowIfNull(results);
        StringBuilder text = new();
        text.Append("<!DOCTYPE html>\n<html lang=\"en\">\n<head>\n<meta charset=\"utf-8\">\n<title>Round trip differences</title>\n")
            .Append("<style>body{font-family:sans-serif}table{border-collapse:collapse}td,th{border:1px solid #999;padding:2px 6px;vertical-align:top}td{font-family:monospace;white-space:pre-wrap}</style>\n")
            .Append("</head>\n<body>\n<h1>Round trip differences: ").Append(Html(format)).Append("</h1>\n");
        foreach (RoundTripFileResult result in results)
        {
            text.Append("<h2>").Append(Html(result.Id)).Append(": ").Append(result.Outcome.ToString()).Append("</h2>\n");
            if (result.SkipReason is not null)
            {
                text.Append("<p>").Append(Html(result.SkipReason)).Append("</p>\n");
            }

            foreach (IGrouping<string, RoundTripFinding> part in Parts(result))
            {
                text.Append("<h3>").Append(Html(part.Key)).Append("</h3>\n<table>\n<tr><th>Rule</th><th>Kind</th><th>Path</th><th>Expected</th><th>Actual</th><th>Context</th></tr>\n");
                foreach (RoundTripFinding finding in part)
                {
                    text.Append("<tr>");
                    foreach (string? cell in (string?[])[finding.RuleId, finding.Kind, finding.Path, finding.Expected, finding.Actual, finding.Context])
                    {
                        text.Append("<td>").Append(Html(cell)).Append("</td>");
                    }

                    text.Append("</tr>\n");
                }

                text.Append("</table>\n");
            }

            if (result.IsTruncated)
            {
                text.Append(CultureInfo.InvariantCulture, $"<p>There are more differences than the {result.Failures.Count} listed.</p>\n");
            }
        }

        return text.Append("</body>\n</html>\n").ToString();
    }

    /// <summary>Writes <c>differences.html</c> and <c>differences.json</c> into a folder.</summary>
    /// <param name="directory">The folder; it is created.</param>
    /// <param name="format">The format of the subject.</param>
    /// <param name="results">The results of the files.</param>
    public static void Write(string directory, string format, IReadOnlyList<RoundTripFileResult> results)
    {
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "differences.html"), ToHtml(format, results));
        File.WriteAllText(Path.Combine(directory, "differences.json"), ToJson(format, results));
    }

    /// <summary>Replaces absolute paths of the machine in a text.</summary>
    /// <param name="value">The text.</param>
    /// <returns>The text with <c>(path)</c> for each.</returns>
    internal static string WithoutPaths(string value)
    {
        return Clean(value)!;
    }

    private static IEnumerable<IGrouping<string, RoundTripFinding>> Parts(RoundTripFileResult result)
    {
        return result.Failures.GroupBy(static f => f.Part, StringComparer.Ordinal);
    }

    private static string Html(string? value)
    {
        return WebUtility.HtmlEncode(Clean(value) ?? string.Empty);
    }

    private static string? Clean(string? value)
    {
        return value is null ? null : AbsolutePath().Replace(value, "(path)");
    }

    // A drive or UNC path, or a path below a root folder of Unix that holds user or work files. Paths in XML begin with a prefixed name and are none of these.
    [GeneratedRegex("""((?<![A-Za-z])[A-Za-z]:[\\/]|\\\\[\w.$-]+\\|(?<![\w/.:])/(home|Users|root|tmp|var|private|mnt|__w)/)[^"'<>|\r\n]*""", RegexOptions.CultureInvariant)]
    private static partial Regex AbsolutePath();
}
