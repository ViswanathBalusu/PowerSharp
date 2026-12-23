// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace PowerSharp.RichText;

/// <summary>A place in the searchable text of a paragraph; with a regular expression also what it captured.</summary>
internal readonly record struct FoundText(int Start, int Length, Match? Captures);

/// <summary>One pattern, ready to run over the searchable text of paragraphs (spec 11 section 6.8).</summary>
internal sealed class TextMatcher
{
    private readonly string _pattern;
    private readonly Regex? _regex;
    private readonly SearchValues<string>? _literal;
    private readonly TextSearchOptions _options;

    private TextMatcher(string pattern, Regex? regex, TextSearchOptions options)
    {
        _pattern = pattern;
        _regex = regex;
        _literal = regex is null ? SearchValues.Create([pattern], options.MatchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase) : null;
        _options = options;
    }

    internal static TextMatcher Create(string pattern, TextSearchOptions options)
    {
        ArgumentException.ThrowIfNullOrEmpty(pattern);
        options.Validate();
        if (options.UseRegex)
        {
            return new TextMatcher(pattern, RegexMatcher.Create(pattern, options.MatchCase, options.RegexTimeout), options);
        }

        if (pattern.Contains(TextValidation.ObjectReplacement, StringComparison.Ordinal))
        {
            throw new ArgumentException("A pattern cannot hold U+FFFC, which stands for items that are not text.", nameof(pattern));
        }

        return new TextMatcher(pattern.Replace('\v', '\n'), null, options);
    }

    /// <summary>Returns the matches in one paragraph from left to right, without overlaps and never cutting a surrogate pair.</summary>
    internal IReadOnlyList<FoundText> Match(Paragraph paragraph, SearchableText text)
    {
        // A line break is \v in agent text and \n for a pattern (FR-TXT-294).
        string searched = text.Text.Replace('\v', '\n');
        List<FoundText> found;
        if (_regex is null)
        {
            // Most paragraphs hold no match; the vectorized search passes over them without allocating.
            if (searched.AsSpan().IndexOfAny(_literal!) < 0)
            {
                return [];
            }

            found = [];
            foreach ((int start, int length) in LiteralMatcher.Find(searched, _pattern, _options.MatchCase))
            {
                Add(found, searched, start, length, null);
            }

            return found;
        }

        found = [];
        try
        {
            for (Match match = _regex.Match(searched); match.Success; match = match.NextMatch())
            {
                Add(found, searched, match.Index, match.Length, match);
                if (found.Count > _options.MaxMatches)
                {
                    break;
                }
            }
        }
        catch (RegexMatchTimeoutException)
        {
            TextLimits.RegexTimedOut(paragraph, _options.RegexTimeout);
        }

        return found;
    }

    private void Add(List<FoundText> found, string text, int start, int length, Match? captures)
    {
        if (SplitsPair(text, start) || SplitsPair(text, start + length) || (_options.WholeWords && !LiteralMatcher.IsWholeWord(text, start, length)))
        {
            return;
        }

        found.Add(new FoundText(start, length, captures));
    }

    private static bool SplitsPair(string text, int offset)
    {
        return offset > 0 && offset < text.Length && char.IsHighSurrogate(text[offset - 1]) && char.IsLowSurrogate(text[offset]);
    }
}
