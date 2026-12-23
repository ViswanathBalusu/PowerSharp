// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using PowerSharp.AgentInterface;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.RichText
{
    /// <summary>The search behind <c>FindText</c>, <c>ReplaceText</c> and <c>HighlightText</c> (spec 11 sections 4.13 and 6.8).</summary>
    internal static class TextSearch
    {
        private const int ContextLength = 40;

        // Runs the patterns over the paragraphs; a match stops the pass when it is one more than the limit, and every result then says so.
        internal static TextSearchResult[] Find(IEnumerable<TextScopeParagraph> scope, IReadOnlyList<string> patterns, TextSearchOptions options)
        {
            var matchers = new TextMatcher[patterns.Count];
            var found = new List<TextMatch>[patterns.Count];
            for (int i = 0; i < patterns.Count; i++)
            {
                matchers[i] = TextMatcher.Create(patterns[i], options);
                found[i] = [];
            }

            int count = 0;
            var refs = new BodyRefs();
            var starts = new ParagraphStarts();
            foreach (TextScopeParagraph entry in scope)
            {
                var text = SearchableText.Create(entry.Paragraph, options.IncludeFields);
                for (int i = 0; i < matchers.Length; i++)
                {
                    foreach (FoundText match in matchers[i].Match(entry.Paragraph, text))
                    {
                        (int from, int to) = AgentSpan(entry.Paragraph, text, match.Start, match.Length);
                        int bodyStart = starts.Of(entry.Body, entry.ParagraphIndex);
                        TextMatch place = Match(refs.Of(entry.Body), bodyStart + from, to - from, Value(text, match), Context(text.Text, match.Start, match.Length), entry.ParagraphIndex, from);
                        if (count == options.MaxMatches)
                        {
                            return Results(found, [new SkippedMatch(place, SkipReason.LimitReached)]);
                        }

                        found[i].Add(place);
                        count++;
                    }
                }
            }

            return Results(found, []);
        }

        private static TextSearchResult[] Results(List<TextMatch>[] found, IReadOnlyList<SkippedMatch> skipped)
        {
            return Array.ConvertAll(found, matches => new TextSearchResult(matches, skipped));
        }

        internal static TextMatch Match(ElementRef container, int bodyStart, int length, string value, string context, int paragraphIndex, int start)
        {
            return new TextMatch(container.WithRange(new RefRange(bodyStart, bodyStart + length)), container, value, context, paragraphIndex, start, length);
        }

        internal static string Value(SearchableText text, FoundText match)
        {
            return text.Text.Substring(match.Start, match.Length);
        }

        // The match with its surroundings, cut between code points.
        internal static string Context(string text, int start, int length)
        {
            int from = Math.Max(0, start - ContextLength);
            int to = Math.Min(text.Length, start + length + ContextLength);
            if (from > 0 && from < text.Length && char.IsLowSurrogate(text[from]))
            {
                from++;
            }

            if (to < text.Length && to > 0 && char.IsHighSurrogate(text[to - 1]))
            {
                to--;
            }

            return text[from..to];
        }

        // The agent-text offsets of a match; an end inside a field moves to the end of the field, because a range never splits one.
        internal static (int Start, int End) AgentSpan(Paragraph paragraph, SearchableText text, int start, int length)
        {
            int from = text.ToAgentOffset(start);
            int to = length == 0 ? from : text.ToAgentOffset(start + length);
            if (!AgentText.IsBoundary(paragraph, from) && AgentText.TryGetItemOffset(paragraph, from, out _, out int inside))
            {
                from -= inside;
            }

            if (!AgentText.IsBoundary(paragraph, to) && AgentText.TryGetItemOffset(paragraph, to, out int index, out int within))
            {
                to += paragraph.Items[index].AgentLength - within;
            }

            return (from, to);
        }

        internal static IEnumerable<TextScopeParagraph> Of(SlideBase page, TextSearchOptions options)
        {
            ArgumentNullException.ThrowIfNull(page);
            options.Validate();
            IEnumerable<TextScopeParagraph> paragraphs = Of(page, TextScopeWalker.Bodies(page.Shapes.Shapes, options.IncludeTables, options.IncludeSmartArt));
            if ((options.Scopes & TextSearchScopes.Notes) != 0 && page is Slide { Notes: { } notes })
            {
                var all = new List<TextScopeParagraph>(paragraphs);
                all.AddRange(Of(notes, TextScopeWalker.Bodies(notes.Shapes.Shapes, options.IncludeTables, options.IncludeSmartArt)));
                return all;
            }

            return paragraphs;
        }

        internal static IEnumerable<TextScopeParagraph> Of(Shape shape, TextSearchOptions options)
        {
            ArgumentNullException.ThrowIfNull(shape);
            options.Validate();
            return Of(null!, TextScopeWalker.Bodies([shape], options.IncludeTables, options.IncludeSmartArt));
        }

        internal static IEnumerable<TextScopeParagraph> Of(TextBody body, TextSearchOptions options)
        {
            ArgumentNullException.ThrowIfNull(body);
            options.Validate();
            return Of(null!, [body]);
        }

        internal static IEnumerable<TextScopeParagraph> Of(SlideBase page, IEnumerable<TextBody> bodies)
        {
            foreach (TextBody body in bodies)
            {
                IReadOnlyList<Paragraph> paragraphs = body.Paragraphs;
                for (int i = 0; i < paragraphs.Count; i++)
                {
                    yield return new TextScopeParagraph(page, body, paragraphs[i], i);
                }
            }
        }

        /// <summary>
        /// The offsets of paragraphs in the agent text of their body, for a search that goes through each body from front to back: each is counted from the one before, so that a body with
        /// many matches is not measured again for every match.
        /// </summary>
        private sealed class ParagraphStarts
        {
            private TextBody? _body;
            private int _index;
            private int _start;

            internal int Of(TextBody body, int index)
            {
                if (!ReferenceEquals(body, _body) || index < _index)
                {
                    (_body, _index, _start) = (body, 0, 0);
                }

                IReadOnlyList<Paragraph> paragraphs = body.Paragraphs;
                for (; _index < index; _index++)
                {
                    _start += AgentText.GetLength(paragraphs[_index]) + 1;
                }

                return _start;
            }
        }

        /// <summary>The refs of the bodies a search went through, made once per body.</summary>
        internal sealed class BodyRefs
        {
            private readonly Dictionary<TextBody, ElementRef> _refs = new(ReferenceEqualityComparer.Instance);

            internal ElementRef Of(TextBody body)
            {
                if (!_refs.TryGetValue(body, out ElementRef? reference))
                {
                    // A range of one paragraph has the ref of that paragraph; the ref of the body is what stands before it.
                    string range = body.GetRange(0, 0).ToRef().WithRange(null).ToString();
                    reference = ElementRef.Parse(range[..(range.LastIndexOf("/text", StringComparison.Ordinal) + "/text".Length)]);
                    _refs.Add(body, reference);
                }

                return reference;
            }
        }
    }
}

namespace PowerSharp.RichText
{
    public sealed partial class TextBody
    {
        /// <summary>Finds a pattern in a text body.</summary>
        /// <param name="pattern">The pattern.</param>
        /// <param name="options">The options.</param>
        /// <returns>The matches, and in <see cref="TextSearchResult.Skipped"/> whether the limit stopped the search.</returns>
        public TextSearchResult FindText(string pattern, TextSearchOptions? options = null)
        {
            options ??= TextSearchOptions.Default;
            return TextSearch.Find(TextSearch.Of(this, options), [pattern], options)[0];
        }

        /// <summary>Replaces a pattern in a text body.</summary>
        /// <param name="pattern">The pattern.</param>
        /// <param name="replacement">The replacement.</param>
        /// <param name="options">The search options.</param>
        /// <param name="replaceOptions">The replacement options.</param>
        /// <returns>What was replaced and what was left.</returns>
        public TextReplaceResult ReplaceText(string pattern, string replacement, TextSearchOptions? options = null, ReplaceOptions? replaceOptions = null)
        {
            options ??= TextSearchOptions.Default;
            return TextReplacer.Replace(this, TextSearch.Of(this, options), pattern, replacement, options, replaceOptions);
        }

        /// <summary>Highlights the matches of a pattern in a text body.</summary>
        /// <param name="pattern">The pattern.</param>
        /// <param name="color">The highlight color, or <see langword="null"/> to remove it.</param>
        /// <param name="options">The options.</param>
        /// <returns>The number of changed matches.</returns>
        public int HighlightText(string pattern, ColorSpec? color, TextSearchOptions? options = null)
        {
            options ??= TextSearchOptions.Default;
            return TextHighlighter.Highlight(this, TextSearch.Of(this, options), pattern, color, options).Replaced;
        }
    }
}

namespace PowerSharp.Shapes
{
    public abstract partial class Shape
    {
        /// <summary>Finds a pattern in every text of a shape.</summary>
        /// <param name="pattern">The pattern.</param>
        /// <param name="options">The options.</param>
        /// <returns>The matches, and in <see cref="TextSearchResult.Skipped"/> whether the limit stopped the search.</returns>
        public TextSearchResult FindText(string pattern, TextSearchOptions? options = null)
        {
            options ??= TextSearchOptions.Default;
            return TextSearch.Find(TextSearch.Of(this, options), [pattern], options)[0];
        }

        /// <summary>Replaces a pattern in every text of a shape.</summary>
        /// <param name="pattern">The pattern.</param>
        /// <param name="replacement">The replacement.</param>
        /// <param name="options">The search options.</param>
        /// <param name="replaceOptions">The replacement options.</param>
        /// <returns>What was replaced and what was left.</returns>
        public TextReplaceResult ReplaceText(string pattern, string replacement, TextSearchOptions? options = null, ReplaceOptions? replaceOptions = null)
        {
            options ??= TextSearchOptions.Default;
            return TextReplacer.Replace(this, TextSearch.Of(this, options), pattern, replacement, options, replaceOptions);
        }

        /// <summary>Highlights the matches of a pattern in every text of a shape.</summary>
        /// <param name="pattern">The pattern.</param>
        /// <param name="color">The highlight color, or <see langword="null"/> to remove it.</param>
        /// <param name="options">The options.</param>
        /// <returns>The number of changed matches.</returns>
        public int HighlightText(string pattern, ColorSpec? color, TextSearchOptions? options = null)
        {
            options ??= TextSearchOptions.Default;
            return TextHighlighter.Highlight(this, TextSearch.Of(this, options), pattern, color, options).Replaced;
        }
    }
}

namespace PowerSharp
{
    public abstract partial class SlideBase
    {
        /// <summary>Finds a pattern in the text of a page; its notes too with <see cref="TextSearchScopes.Notes"/>.</summary>
        /// <param name="pattern">The pattern.</param>
        /// <param name="options">The options.</param>
        /// <returns>The matches, and in <see cref="TextSearchResult.Skipped"/> whether the limit stopped the search.</returns>
        public TextSearchResult FindText(string pattern, TextSearchOptions? options = null)
        {
            options ??= TextSearchOptions.Default;
            return TextSearch.Find(TextSearch.Of(this, options), [pattern], options)[0];
        }

        /// <summary>Replaces a pattern in the text of a page.</summary>
        /// <param name="pattern">The pattern.</param>
        /// <param name="replacement">The replacement.</param>
        /// <param name="options">The search options.</param>
        /// <param name="replaceOptions">The replacement options.</param>
        /// <returns>What was replaced and what was left.</returns>
        public TextReplaceResult ReplaceText(string pattern, string replacement, TextSearchOptions? options = null, ReplaceOptions? replaceOptions = null)
        {
            options ??= TextSearchOptions.Default;
            IEnumerable<TextScopeParagraph> scope = TextSearch.Of(this, options);
            return TextReplacer.Replace(Presentation, scope, pattern, replacement, options, replaceOptions);
        }

        /// <summary>Highlights the matches of a pattern in a page.</summary>
        /// <param name="pattern">The pattern.</param>
        /// <param name="color">The highlight color, or <see langword="null"/> to remove it.</param>
        /// <param name="options">The options.</param>
        /// <returns>The number of changed matches.</returns>
        public int HighlightText(string pattern, ColorSpec? color, TextSearchOptions? options = null)
        {
            options ??= TextSearchOptions.Default;
            IEnumerable<TextScopeParagraph> scope = TextSearch.Of(this, options);
            return TextHighlighter.Highlight(Presentation, scope, pattern, color, options).Replaced;
        }
    }

    public sealed partial class Presentation
    {
        /// <summary>Finds a text in the slides, without regard to case (FR-TXT-290).</summary>
        /// <param name="pattern">The text.</param>
        /// <returns>The matches in document order, and in <see cref="TextSearchResult.Skipped"/> whether the limit stopped the search.</returns>
        public TextSearchResult FindText(string pattern)
        {
            return FindText(pattern, TextSearchOptions.Default);
        }

        /// <summary>Finds a pattern in the text of a presentation, in document order (FR-TXT-290).</summary>
        /// <param name="pattern">The text, or with <see cref="TextSearchOptions.UseRegex"/> the regular expression.</param>
        /// <param name="options">The options, or <see langword="null"/> for <see cref="TextSearchOptions.Default"/>.</param>
        /// <returns>
        /// The matches, at most <see cref="TextSearchOptions.MaxMatches"/>; <see cref="TextSearchResult.Skipped"/> says whether there are more.
        /// </returns>
        public TextSearchResult FindText(string pattern, TextSearchOptions? options)
        {
            options ??= TextSearchOptions.Default;
            return TextSearch.Find(TextScopeWalker.Walk(this, options), [pattern], options)[0];
        }

        /// <summary>Finds several patterns in one pass (FR-TXT-304), for glossary checks and redaction.</summary>
        /// <param name="patterns">The patterns.</param>
        /// <param name="options">The options; <see cref="TextSearchOptions.MaxMatches"/> bounds the matches of all patterns together.</param>
        /// <returns>The matches of each pattern, in the order of <paramref name="patterns"/>.</returns>
        public IReadOnlyList<TextSearchResult> FindText(IReadOnlyList<string> patterns, TextSearchOptions options)
        {
            ArgumentNullException.ThrowIfNull(patterns);
            ArgumentNullException.ThrowIfNull(options);
            return TextSearch.Find(TextScopeWalker.Walk(this, options), patterns, options);
        }

        /// <summary>
        /// Replaces a pattern in the text of a presentation (FR-TXT-297 to FR-TXT-299). Each replacement takes the formatting of the run where its
        /// match starts, <c>\n</c> starts a paragraph and <c>\v</c> is a line break; a regular expression replacement can use <c>$1</c>,
        /// <c>${name}</c>, <c>$0</c> and <c>$$</c>. All matches are found before the first change, and the call is one change.
        /// </summary>
        /// <param name="pattern">The pattern.</param>
        /// <param name="replacement">The replacement.</param>
        /// <param name="options">The search options.</param>
        /// <param name="replaceOptions">The replacement options.</param>
        /// <returns>What was replaced and what was left.</returns>
        /// <exception cref="ArgumentException">The replacement has a character that text cannot hold, or the pattern is not valid.</exception>
        public TextReplaceResult ReplaceText(string pattern, string replacement, TextSearchOptions? options = null, ReplaceOptions? replaceOptions = null)
        {
            options ??= TextSearchOptions.Default;
            return TextReplacer.Replace(this, TextScopeWalker.Walk(this, options), pattern, replacement, options, replaceOptions);
        }

        /// <summary>
        /// Highlights the matches of a pattern in a presentation, or with a <see langword="null"/> color removes their highlight (FR-TXT-300).
        /// Matches that cover a field, math or preserved item are left; with more matches than <see cref="TextSearchOptions.MaxMatches"/> nothing
        /// changes. The call is one change.
        /// </summary>
        /// <param name="pattern">The pattern.</param>
        /// <param name="color">The highlight color, or <see langword="null"/> to remove it.</param>
        /// <param name="options">The options.</param>
        /// <returns>The number of changed matches.</returns>
        public int HighlightText(string pattern, ColorSpec? color, TextSearchOptions? options = null)
        {
            options ??= TextSearchOptions.Default;
            return TextHighlighter.Highlight(this, TextScopeWalker.Walk(this, options), pattern, color, options).Replaced;
        }
    }
}
