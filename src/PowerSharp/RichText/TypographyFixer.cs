// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using PowerSharp.RichText;

namespace PowerSharp.RichText
{
    /// <summary>Puts typographic signs in the place of typewriter ones (FR-TXT-249).</summary>
    internal static class TypographyFixer
    {
        private const char Narrow = '\u202F';
        private const char Apostrophe = '\u2019';

        public static TypographyOptions Check(TypographyOptions? options)
        {
            options ??= TypographyOptions.Default;
            options.Validate();
            return options;
        }

        public static TypographyResult Apply(IEnumerable<Paragraph> paragraphs, TypographyOptions options)
        {
            var changes = new List<TypographyChange>();
            if (options is { Quotes: false, Dashes: false, Ellipsis: false, FrenchSpacing: false })
            {
                return new TypographyResult(changes);
            }

            var texts = new List<(Run Run, string Text)>();
            foreach (Paragraph paragraph in paragraphs)
            {
                new Pass(paragraph, options).Run(changes, texts);
            }

            foreach ((Run run, string text) in texts)
            {
                run.Text = text;
            }

            return new TypographyResult(changes.AsReadOnly());
        }

        // One paragraph as one text, so that a quotation can begin in one run and end in another.
        private sealed class Pass
        {
            private readonly Paragraph _paragraph;
            private readonly TypographyOptions _options;
            private readonly string _text;
            private readonly List<Segment> _segments = [];
            private readonly List<Edit> _edits = [];

            public Pass(Paragraph paragraph, TypographyOptions options)
            {
                _paragraph = paragraph;
                _options = options;
                _text = AgentText.GetText(paragraph);
                int start = 0;
                foreach (InlineItem item in paragraph.Items)
                {
                    int length = item.AgentLength;
                    if (item is Run run && length > 0)
                    {
                        _segments.Add(new Segment(run, start, length));
                    }

                    start += length;
                }
            }

            public void Run(List<TypographyChange> changes, List<(Run Run, string Text)> texts)
            {
                if (_segments.Count == 0)
                {
                    return;
                }

                if (_options.Quotes)
                {
                    FindQuotes();
                }

                if (_options.Dashes)
                {
                    FindRows('-', 2, "\u2013", TypographyCategory.Dash);
                }

                if (_options.Ellipsis)
                {
                    FindRows('.', 3, "\u2026", TypographyCategory.Ellipsis);
                }

                if (_options.FrenchSpacing)
                {
                    FindFrenchSpaces();
                }

                // No two edits touch the same characters, and an insertion stands before the edit of the character that follows it.
                _edits.Sort(static (left, right) => left.Start != right.Start ? left.Start.CompareTo(right.Start) : left.Length.CompareTo(right.Length));
                int next = 0;
                int shift = 0;
                foreach (Segment segment in _segments)
                {
                    while (next < _edits.Count && _edits[next].Start < segment.Start)
                    {
                        next++;
                    }

                    int first = next;
                    int growth = 0;
                    while (next < _edits.Count && _edits[next].Start < segment.End)
                    {
                        growth += _edits[next].After.Length - _edits[next].Length;
                        next++;
                    }

                    // A run at the limit of its length keeps its text.
                    if (next == first || segment.Length + growth > TextLimits.MaxRunLength)
                    {
                        continue;
                    }

                    var builder = new StringBuilder(segment.Length + growth);
                    int at = segment.Start;
                    for (int i = first; i < next; i++)
                    {
                        Edit edit = _edits[i];
                        builder.Append(_text, at, edit.Start - at);
                        changes.Add(new TypographyChange(edit.Category, _paragraph, edit.Start + shift, _text.Substring(edit.Start, edit.Length), edit.After));
                        builder.Append(edit.After);
                        at = edit.Start + edit.Length;
                        shift += edit.After.Length - edit.Length;
                    }

                    builder.Append(_text, at, segment.End - at);
                    texts.Add((segment.Run, builder.ToString()));
                }
            }

            private void FindQuotes()
            {
                // A single mark opens a quotation only when a later one can close it: 'tis has none.
                int lastSingleEnd = -1;
                for (int i = _text.Length - 1; i > 0 && lastSingleEnd < 0; i--)
                {
                    lastSingleEnd = _text[i] == '\'' && !IsSpace(i - 1) && !(IsWord(i - 1) && IsWord(i + 1)) ? i : -1;
                }

                QuotationMarks? openDouble = null;
                QuotationMarks? openSingle = null;
                int lastOpened = -2;

                // The last mark after which a quotation can start: one that opens, or an apostrophe as in l'"ami".
                int lastJoined = -2;
                for (int i = 0; i < _text.Length; i++)
                {
                    char sign = _text[i];
                    if (sign is not ('"' or '\'') || SegmentAt(i) is not { } segment)
                    {
                        continue;
                    }

                    QuotationMarks marks = segment.Marks;
                    bool opens = !IsSpace(i + 1) && !IsDigit(i - 1) && !(lastOpened == i - 1 && _text[i - 1] == sign) && (StartsQuotation(i, lastJoined) || (segment.HasNoSpaces && openDouble is null && sign == '"' && !IsPunctuation(i + 1)));
                    if (sign == '"')
                    {
                        if (opens)
                        {
                            openDouble = marks;
                            lastOpened = lastJoined = i;
                            AddQuote(segment, i, marks.Start, isStart: true);
                        }
                        else if (openDouble is not null || (!IsSpace(i - 1) && !IsDigit(i - 1) && !IsWord(i + 1)))
                        {
                            AddQuote(segment, i, (openDouble ?? marks).End, isStart: false);
                            openDouble = null;
                        }

                        continue;
                    }

                    if (IsWord(i - 1) && IsWord(i + 1))
                    {
                        if (!(IsDigit(i - 1) && IsDigit(i + 1)))
                        {
                            Add(i, 1, Apostrophe.ToString(), TypographyCategory.Apostrophe);
                            lastJoined = i;
                        }
                    }
                    else if (opens)
                    {
                        if (lastSingleEnd > i && !IsShortYear(i))
                        {
                            openSingle = marks;
                            lastOpened = lastJoined = i;
                            AddQuote(segment, i, marks.InnerStart, isStart: true);
                        }
                        else if (IsWord(i + 1))
                        {
                            Add(i, 1, Apostrophe.ToString(), TypographyCategory.Apostrophe);
                            lastJoined = i;
                        }
                    }
                    else if (openSingle is not null && !IsSpace(i - 1))
                    {
                        AddQuote(segment, i, openSingle.InnerEnd, isStart: false);
                        openSingle = null;
                    }
                    else if (IsWord(i - 1) && !IsDigit(i - 1))
                    {
                        Add(i, 1, Apostrophe.ToString(), TypographyCategory.Apostrophe);
                        lastJoined = i;
                    }
                }
            }

            private void AddQuote(Segment segment, int at, char mark, bool isStart)
            {
                bool isSpaced = _options.FrenchSpacing && segment.IsFrench && mark is '\u00AB' or '\u00BB' or '\u2039' or '\u203A';
                Add(at, 1, !isSpaced ? mark.ToString() : isStart ? mark.ToString() + Narrow : Narrow.ToString() + mark, TypographyCategory.Quote);
            }

            // Rows of exactly so many signs inside one run.
            private void FindRows(char sign, int count, string after, TypographyCategory category)
            {
                for (int i = 0; i < _text.Length;)
                {
                    if (_text[i] != sign)
                    {
                        i++;
                        continue;
                    }

                    int end = i + 1;
                    while (end < _text.Length && _text[end] == sign)
                    {
                        end++;
                    }

                    if (end - i == count && SegmentAt(i) is { } segment && segment.End >= end && !(sign == '-' && IsCode(i, end)))
                    {
                        Add(i, count, after, category);
                    }

                    i = end;
                }
            }

            private bool IsCode(int start, int end)
            {
                return CharAt(end) == '>' || CharAt(start - 1) is '<' or '!' || (IsSpace(start - 1) && char.IsAsciiLetter(CharAt(end)));
            }

            private void FindFrenchSpaces()
            {
                for (int i = 1; i < _text.Length; i++)
                {
                    char sign = _text[i];
                    if (sign is not (':' or ';' or '!' or '?') || SegmentAt(i) is not { IsFrench: true })
                    {
                        continue;
                    }

                    // Only at the end of a word: not in 10:30, https://, a?b or :-).
                    char after = CharAt(i + 1);
                    if (!IsSpace(i + 1) && !(after is '"' or '\'' or '\u00BB' or '\u203A' or '\u201D' or '\u2019') && !(sign is '!' or '?' && after is '!' or '?' or ')' or ']' or '\u2026' or '.'))
                    {
                        continue;
                    }

                    char before = _text[i - 1];
                    if (before is ' ' or '\u00A0')
                    {
                        if (i > 1 && !IsSpace(i - 2) && SegmentAt(i - 1) is not null)
                        {
                            Add(i - 1, 1, Narrow.ToString(), TypographyCategory.FrenchSpacing);
                        }
                    }
                    else if (!IsSpace(i - 1) && before is not (':' or ';' or '!' or '?' or '(' or '[' or '\uFFFC'))
                    {
                        Add(i, 0, Narrow.ToString(), TypographyCategory.FrenchSpacing);
                    }
                }
            }

            private bool StartsQuotation(int at, int lastJoined)
            {
                char before = CharAt(at - 1);
                return IsSpace(at - 1)
                    || (before is '"' or '\'' ? lastJoined == at - 1 : before is '/' or '=' || CharUnicodeInfo.GetUnicodeCategory(before)
                        is UnicodeCategory.OpenPunctuation or UnicodeCategory.InitialQuotePunctuation or UnicodeCategory.DashPunctuation);
            }

            // '90s
            private bool IsShortYear(int at)
            {
                return IsDigit(at + 1) && IsDigit(at + 2) && !IsDigit(at + 3);
            }

            private char CharAt(int at)
            {
                return (uint)at < (uint)_text.Length ? _text[at] : ' ';
            }

            private bool IsSpace(int at)
            {
                return char.IsWhiteSpace(CharAt(at));
            }

            private bool IsDigit(int at)
            {
                return char.IsDigit(CharAt(at));
            }

            private bool IsPunctuation(int at)
            {
                return char.IsPunctuation(CharAt(at));
            }

            // Marks belong to their letter; letters outside the basic plane are pairs of surrogates.
            private bool IsWord(int at)
            {
                char value = CharAt(at);
                return char.IsLetterOrDigit(value) || char.IsSurrogate(value) || CharUnicodeInfo.GetUnicodeCategory(value) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark;
            }

            private Segment? SegmentAt(int at)
            {
                int low = 0;
                int high = _segments.Count - 1;
                while (low <= high)
                {
                    int middle = (low + high) >>> 1;
                    Segment segment = _segments[middle];
                    if (at < segment.Start)
                    {
                        high = middle - 1;
                    }
                    else if (at >= segment.End)
                    {
                        low = middle + 1;
                    }
                    else
                    {
                        return segment;
                    }
                }

                return null;
            }

            private void Add(int start, int length, string after, TypographyCategory category)
            {
                _edits.Add(new Edit(start, length, after, category));
            }
        }

        private readonly record struct Edit(int Start, int Length, string After, TypographyCategory Category);

        // A run in the text of its paragraph; its language is looked up when a sign needs it.
        private sealed class Segment(Run run, int start, int length)
        {
            private string? _language;
            private QuotationMarks? _marks;

            public Run Run => run;

            public int Start => start;

            public int Length => length;

            public int End => start + length;

            public QuotationMarks Marks => _marks ??= QuotationMarks.For(Language);

            public bool IsFrench => Is("fr");

            /// <summary>Gets whether the language does not put spaces between words, so that a quotation can open right after a letter.</summary>
            public bool HasNoSpaces => Is("ja") || Is("zh") || Is("th") || Is("lo") || Is("km") || Is("my");

            private string Language => _language ??= run.GetEffective().Language;

            private bool Is(string language)
            {
                return Language.StartsWith(language, StringComparison.OrdinalIgnoreCase) && (Language.Length == language.Length || Language[language.Length] == '-');
            }
        }
    }
}

namespace PowerSharp.RichText
{
    public sealed partial class Paragraph
    {
        /// <summary>Puts the typographic signs of the language of each run in the place of typewriter ones, for the categories that the options turn on (FR-TXT-249). Fields, math and formatting stay as they are. The call is one change.</summary>
        /// <param name="options">The options, or <see langword="null"/> for <see cref="TypographyOptions.Default"/>.</param>
        /// <returns>Every correction.</returns>
        /// <exception cref="System.ArgumentException">The options are invalid; nothing changes.</exception>
        public TypographyResult ApplyTypography(TypographyOptions? options = null)
        {
            options = TypographyFixer.Check(options);
            using var batch = ChangeBatch.Begin(this);
            return TypographyFixer.Apply([this], options);
        }
    }

    public sealed partial class TextBody
    {
        /// <summary>Does what <see cref="Paragraph.ApplyTypography"/> does for every paragraph of the body. The call is one change.</summary>
        /// <param name="options">The options, or <see langword="null"/> for <see cref="TypographyOptions.Default"/>.</param>
        /// <returns>Every correction.</returns>
        /// <exception cref="System.ArgumentException">The options are invalid; nothing changes.</exception>
        public TypographyResult ApplyTypography(TypographyOptions? options = null)
        {
            options = TypographyFixer.Check(options);
            using var batch = ChangeBatch.Begin(this);
            return TypographyFixer.Apply(Paragraphs, options);
        }
    }
}

namespace PowerSharp.Shapes
{
    public abstract partial class Shape
    {
        /// <summary>
        /// Does what <see cref="Paragraph.ApplyTypography"/> does for every text that the shape holds, those of grouped shapes, table cells and SmartArt nodes included. The call is one change.
        /// </summary>
        /// <param name="options">The options, or <see langword="null"/> for <see cref="TypographyOptions.Default"/>.</param>
        /// <returns>Every correction.</returns>
        /// <exception cref="System.ArgumentException">The options are invalid; nothing changes.</exception>
        public TypographyResult ApplyTypography(TypographyOptions? options = null)
        {
            options = TypographyFixer.Check(options);
            using var batch = ChangeBatch.Begin(this);
            return TypographyFixer.Apply(TextParagraphs.Of(TextScopeWalker.Bodies([this])), options);
        }
    }
}

namespace PowerSharp
{
    public abstract partial class SlideBase
    {
        /// <summary>Does what <see cref="Paragraph.ApplyTypography"/> does for every text of the page. The call is one change.</summary>
        /// <param name="options">The options, or <see langword="null"/> for <see cref="TypographyOptions.Default"/>.</param>
        /// <returns>Every correction.</returns>
        /// <exception cref="System.ArgumentException">The options are invalid; nothing changes.</exception>
        public TypographyResult ApplyTypography(TypographyOptions? options = null)
        {
            options = TypographyFixer.Check(options);
            using var batch = ChangeBatch.Begin(this);
            return TypographyFixer.Apply(TextParagraphs.Of(TextScopeWalker.Bodies(Shapes.Shapes)), options);
        }
    }

    public sealed partial class Presentation
    {
        /// <summary>Does what <see cref="Paragraph.ApplyTypography"/> does for every text of the slides, notes, layouts and masters. The call is one change.</summary>
        /// <param name="options">The options, or <see langword="null"/> for <see cref="TypographyOptions.Default"/>.</param>
        /// <returns>Every correction.</returns>
        /// <exception cref="System.ArgumentException">The options are invalid; nothing changes.</exception>
        public TypographyResult ApplyTypography(TypographyOptions? options = null)
        {
            options = TypographyFixer.Check(options);
            using var mutation = MutationScope.Begin(VersionStamp);
            VersionStamp.BeginBatch();
            try
            {
                return TypographyFixer.Apply(TextParagraphs.All(this), options);
            }
            finally
            {
                VersionStamp.EndBatch(this, changed: false);
            }
        }
    }
}
