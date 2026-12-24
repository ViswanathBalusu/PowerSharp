// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Import.Markdown.FrontMatter;

/// <summary>Something in a front matter block that was rejected, or a warning, with the line of the document.</summary>
internal sealed record FrontMatterProblem(int Line, bool IsError, string Message);

/// <summary>
/// The front matter of a document: the values by key (a <see cref="string"/>, <see cref="bool"/> or <see cref="double"/>), the problems, and the rest of the
/// document. <see cref="BodyStartLine"/> is the line of the document on which the body starts.
/// </summary>
internal sealed record FrontMatterResult(IReadOnlyDictionary<string, object> Values, IReadOnlyList<FrontMatterProblem> Problems, string Body, int BodyStartLine);

/// <summary>
/// Reads the YAML-style block between <c>---</c> lines at the start of a document (spec 40 FR-ENH-062): <c>key: value</c> lines with plain, single-quoted
/// and double-quoted scalars, booleans and numbers. It is no YAML parser: everything else of YAML is rejected. A block without its closing line is no front matter.
/// </summary>
internal static class FrontMatterReader
{
    private static readonly string[] s_keys = ["title", "template", "theme", "size", "footer", "paginate"];

    public static FrontMatterResult Read(string markdown)
    {
        ArgumentNullException.ThrowIfNull(markdown);

        // A text over the input limit is left whole for the parser to reject, before anything is allocated for it.
        if (markdown.Length > MarkdownLimits.DefaultMaxInputLength || !markdown.TrimStart('\uFEFF').StartsWith("---", StringComparison.Ordinal))
        {
            return new FrontMatterResult(new Dictionary<string, object>(StringComparer.Ordinal), [], markdown, 1);
        }
        string[] lines = markdown.TrimStart('\uFEFF').Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
        int close = lines[0].TrimEnd() == "---" ? Array.FindIndex(lines, 1, static line => line.TrimEnd() is "---" or "...") : -1;
        var values = new Dictionary<string, object>(StringComparer.Ordinal);
        var problems = new List<FrontMatterProblem>();
        if (close < 0)
        {
            return new FrontMatterResult(values, problems, markdown, 1);
        }

        for (int i = 1; i < close; i++)
        {
            string line = lines[i].TrimEnd();
            if (line.Length == 0 || line.TrimStart().StartsWith('#'))
            {
                continue;
            }

            if (ReadLine(line, out string key, out object? value, out string? error))
            {
                if (!s_keys.Contains(key, StringComparer.Ordinal))
                {
                    problems.Add(new FrontMatterProblem(i + 1, false, "The key '" + MessageText.Sanitize(key) + "' is not known and is ignored."));
                }
                else if (!values.TryAdd(key, value!))
                {
                    problems.Add(new FrontMatterProblem(i + 1, true, "The key '" + key + "' is given twice."));
                }
            }
            else
            {
                problems.Add(new FrontMatterProblem(i + 1, true, error!));
            }
        }

        return new FrontMatterResult(values, problems, string.Join('\n', lines.Skip(close + 1)), close + 2);
    }

    private static bool ReadLine(string line, out string key, out object? value, out string? error)
    {
        key = string.Empty;
        value = null;
        if (line.StartsWith("---", StringComparison.Ordinal) || line[0] == '%')
        {
            error = "Only one document is supported: document markers and directives are rejected.";
            return false;
        }

        if (line[0] is ' ' or '\t' or '-')
        {
            error = "Nested values and lists are not supported.";
            return false;
        }

        int colon = line.IndexOf(':', StringComparison.Ordinal);
        if (colon <= 0 || (colon + 1 < line.Length && line[colon + 1] is not (' ' or '\t')))
        {
            error = "A line is 'key: value'.";
            return false;
        }

        key = line[..colon].TrimEnd();
        if (key[0] is '&' or '*' or '!' or '[' or '{' or '?')
        {
            error = "Anchors, aliases, tags, flow collections and complex keys are not supported.";
            return false;
        }

        return ReadScalar(line[(colon + 1)..].Trim(), out value, out error);
    }

    private static bool ReadScalar(string text, out object? value, out string? error)
    {
        value = text;
        error = null;
        if (text.Length == 0 || text[0] == '#')
        {
            value = string.Empty;
            return true;
        }

        if (text[0] is '&' or '*' or '!' or '[' or '{' or '|' or '>' or '@' or '`' or '%')
        {
            error = "Anchors, aliases, tags, flow collections and block scalars are not supported.";
            return false;
        }

        if (text[0] is '"' or '\'')
        {
            return ReadQuoted(text, out value, out error);
        }

        int comment = text.IndexOf(" #", StringComparison.Ordinal);
        string plain = comment < 0 ? text : text[..comment].TrimEnd();
        value = plain is "true" or "True" or "TRUE" ? true
            : plain is "false" or "False" or "FALSE" ? false
            : double.TryParse(plain, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent, CultureInfo.InvariantCulture, out double number) && double.IsFinite(number) ? number
            : plain;
        return true;
    }

    private static bool ReadQuoted(string text, out object? value, out string? error)
    {
        value = null;
        char quote = text[0];
        var result = new StringBuilder();
        for (int i = 1; i < text.Length; i++)
        {
            char c = text[i];
            if (c == quote)
            {
                // Two single quotes stand for one.
                if (quote == '\'' && i + 1 < text.Length && text[i + 1] == '\'')
                {
                    _ = result.Append('\'');
                    i++;
                    continue;
                }

                string rest = text[(i + 1)..].TrimStart();
                if (rest.Length > 0 && rest[0] != '#')
                {
                    break;
                }

                value = result.ToString();
                error = null;
                return true;
            }

            if (c == '\\' && quote == '"' && i + 1 < text.Length)
            {
                char escape = text[++i];
                char? meant = escape switch
                {
                    '"' or '\\' or '/' => escape,
                    'n' => '\n',
                    't' => '\t',
                    _ => null,
                };
                if (meant is not { } known)
                {
                    error = "The escape \\" + escape + " is not supported.";
                    return false;
                }

                _ = result.Append(known);
                continue;
            }

            _ = result.Append(c);
        }

        error = "A quoted value ends with its quote, followed by nothing but a comment.";
        return false;
    }
}
