// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;

namespace PowerSharp.Primitives.Diagnostics;

/// <summary>
/// A message template with named placeholders, parsed once (SR-DIA-003): <c>{name}</c> stands for an argument, and a
/// literal brace is written twice (<c>{{</c> and <c>}}</c>). Placeholder names are camelCase: a lowercase ASCII letter
/// followed by ASCII letters and digits.
/// </summary>
/// <remarks>
/// <para>
/// The template is the text of a registry entry (<c>eng/diagnostics/registry.json</c>). It does not format numbers or
/// dates: raise sites pass arguments that are already invariant strings (<see cref="MessageText.Invariant{T}(T)"/>) and,
/// for document text, already sanitized (<see cref="MessageText.Sanitize(string?)"/>), so that formatting is culture-free
/// and never needs reflection. Instances are immutable and thread-safe.
/// </para>
/// </remarks>
public sealed class CompositeFormatTemplate
{
    private readonly Segment[] _segments;

    private CompositeFormatTemplate(string template, Segment[] segments, ImmutableArray<string> placeholderNames)
    {
        Template = template;
        _segments = segments;
        PlaceholderNames = placeholderNames;
    }

    /// <summary>Gets the template text as written, with doubled braces.</summary>
    public string Template { get; }

    /// <summary>Gets the distinct placeholder names in order of first use.</summary>
    public ImmutableArray<string> PlaceholderNames { get; }

    /// <summary>Parses a template.</summary>
    /// <param name="template">The template text.</param>
    /// <returns>The parsed template.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="template"/> is <see langword="null"/>.</exception>
    /// <exception cref="FormatException">A brace is not doubled and does not form a well-formed <c>{name}</c> placeholder.</exception>
    public static CompositeFormatTemplate Parse(string template)
    {
        ArgumentNullException.ThrowIfNull(template);
        if (!TryParseCore(template, out CompositeFormatTemplate? result, out string? error))
        {
            throw new FormatException(error);
        }

        return result;
    }

    /// <summary>Tries to parse a template.</summary>
    /// <param name="template">The template text, or <see langword="null"/>.</param>
    /// <param name="result">The parsed template, or <see langword="null"/> when the text is not a well-formed template.</param>
    /// <returns><see langword="true"/> when <paramref name="template"/> is a well-formed template.</returns>
    public static bool TryParse([NotNullWhen(true)] string? template, [NotNullWhen(true)] out CompositeFormatTemplate? result)
    {
        if (template is null)
        {
            result = null;
            return false;
        }

        return TryParseCore(template, out result, out _);
    }

    /// <summary>Builds the text by replacing each placeholder with the argument of the same name.</summary>
    /// <param name="arguments">The arguments, by name (ordinal, case-sensitive). The first argument with a name wins; extra arguments are ignored.</param>
    /// <returns>
    /// The text. A placeholder without an argument is written back as <c>{name}</c>, so a missing argument is visible and
    /// formatting never throws while a diagnostic is being reported.
    /// </returns>
    public string Format(ReadOnlySpan<KeyValuePair<string, string>> arguments)
    {
        if (_segments.Length == 1 && _segments[0].Name is null)
        {
            return _segments[0].Text;
        }

        var builder = new StringBuilder(Template.Length + 32);
        foreach (Segment segment in _segments)
        {
            if (segment.Name is null)
            {
                builder.Append(segment.Text);
                continue;
            }

            bool found = false;
            foreach (KeyValuePair<string, string> argument in arguments)
            {
                if (string.Equals(argument.Key, segment.Name, StringComparison.Ordinal))
                {
                    builder.Append(argument.Value);
                    found = true;
                    break;
                }
            }

            if (!found)
            {
                builder.Append('{').Append(segment.Name).Append('}');
            }
        }

        return builder.ToString();
    }

    /// <summary>Builds the text from the arguments of a diagnostic.</summary>
    /// <param name="arguments">The arguments, by name; a default array counts as empty.</param>
    /// <returns>The text; see <see cref="Format(ReadOnlySpan{KeyValuePair{string, string}})"/>.</returns>
    public string Format(ImmutableArray<KeyValuePair<string, string>> arguments)
    {
        return Format(arguments.IsDefault ? default : arguments.AsSpan());
    }

    /// <summary>Returns the template text.</summary>
    /// <returns><see cref="Template"/>.</returns>
    public override string ToString()
    {
        return Template;
    }

    private static bool TryParseCore(string template, [NotNullWhen(true)] out CompositeFormatTemplate? result, [NotNullWhen(false)] out string? error)
    {
        var segments = new List<Segment>();
        var names = new List<string>();
        var literal = new StringBuilder();
        int i = 0;
        while (i < template.Length)
        {
            char c = template[i];
            if (c == '{')
            {
                if (i + 1 < template.Length && template[i + 1] == '{')
                {
                    literal.Append('{');
                    i += 2;
                    continue;
                }

                int close = template.IndexOf('}', i + 1);
                if (close < 0 || !IsPlaceholderName(template.AsSpan(i + 1, close - i - 1)))
                {
                    result = null;
                    error = string.Create(CultureInfo.InvariantCulture, $"The template has a malformed placeholder at index {i}: a placeholder is {{name}} with a camelCase name, and a literal brace is doubled.");
                    return false;
                }

                if (literal.Length > 0)
                {
                    segments.Add(new Segment(literal.ToString(), null));
                    literal.Clear();
                }

                string name = template.Substring(i + 1, close - i - 1);
                segments.Add(new Segment(string.Empty, name));
                if (!names.Contains(name))
                {
                    names.Add(name);
                }

                i = close + 1;
                continue;
            }

            if (c == '}')
            {
                if (i + 1 < template.Length && template[i + 1] == '}')
                {
                    literal.Append('}');
                    i += 2;
                    continue;
                }

                result = null;
                error = string.Create(CultureInfo.InvariantCulture, $"The template has an unmatched closing brace at index {i}: a literal brace is doubled.");
                return false;
            }

            literal.Append(c);
            i++;
        }

        if (literal.Length > 0 || segments.Count == 0)
        {
            segments.Add(new Segment(literal.ToString(), null));
        }

        result = new CompositeFormatTemplate(template, segments.ToArray(), [.. names]);
        error = null;
        return true;
    }

    private static bool IsPlaceholderName(ReadOnlySpan<char> name)
    {
        if (name.IsEmpty || name[0] is < 'a' or > 'z')
        {
            return false;
        }

        foreach (char c in name)
        {
            if (!(c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9'))
            {
                return false;
            }
        }

        return true;
    }

    private readonly record struct Segment(string Text, string? Name);
}
