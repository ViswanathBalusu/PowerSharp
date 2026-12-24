// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Equations;

namespace PowerSharp.RichText;

/// <summary>Changes the matches of a pattern (spec 11 section 6.8.3): all are found first, then they are applied from last to first.</summary>
internal static class TextReplacer
{
    internal static TextReplaceResult Replace(
        object? owner,
        IEnumerable<TextScopeParagraph> scope,
        string pattern,
        string replacement,
        TextSearchOptions options,
        ReplaceOptions? replaceOptions,
        RunFormatPatch? format = null)
    {
        ArgumentNullException.ThrowIfNull(replacement);
        _ = TextEditing.SplitParagraphs(replacement, nameof(replacement));
        bool preserveCase = replaceOptions?.PreserveCase == true && !options.UseRegex;
        return Change(owner, scope, pattern, options, Text, Write, checkRoom: true);

        void Write(TextRange range, string text)
        {
            TextBody body = range.Body;
            int start = range.Start;
            range.SetText(text);
            if (format is not null && text.Length > 0)
            {
                body.GetRange(start, text.Length).ApplyRunFormat(format);
            }
        }

        string Text(FoundText match, string value)
        {
            string text = match.Captures is { } captures ? captures.Result(replacement) : replacement;
            text = preserveCase ? CasePreserver.Apply(value, text) : text;
            return text.Replace("\r\n", "\n", StringComparison.Ordinal);
        }
    }

    /// <summary>Changes each match with <paramref name="apply"/>, given the text that <paramref name="newText"/> returns for it.</summary>
    internal static TextReplaceResult Change(
        object? owner,
        IEnumerable<TextScopeParagraph> scope,
        string pattern,
        TextSearchOptions options,
        Func<FoundText, string, string>? newText,
        Action<TextRange, string> apply,
        bool checkRoom)
    {
        var matcher = TextMatcher.Create(pattern, options);
        var places = new List<Place>();
        foreach (TextScopeParagraph entry in scope)
        {
            var text = SearchableText.Create(entry.Paragraph, options.IncludeFields);
            foreach (FoundText match in matcher.Match(entry.Paragraph, text))
            {
                if (places.Count == options.MaxMatches)
                {
                    return new TextReplaceResult(0, [], [new SkippedMatch(Report(places[^1], new TextSearch.BodyRefs(), 0), SkipReason.LimitReached)]);
                }

                (int from, int to) = TextSearch.AgentSpan(entry.Paragraph, text, match.Start, match.Length);
                string value = TextSearch.Value(text, match);
                SkipReason? skip = Barrier(entry.Paragraph, from, to);
                string written = skip is null && newText is not null ? newText(match, value) : value;
                places.Add(new Place(entry, from, to - from, value, written, skip, TextSearch.Context(text.Text, match.Start, match.Length)));
            }
        }

        if (checkRoom)
        {
            RequireRoom(places);
        }

        using (Batch(owner ?? (places.Count > 0 ? places[0].Entry.Body : null)))
        {
            // From last to first, so that the offsets of the matches not yet applied stay as they were found.
            for (int i = places.Count - 1; i >= 0; i--)
            {
                Place place = places[i];
                if (place.Skip is null && (place.Length > 0 || place.Written.Length > 0))
                {
                    apply(place.Entry.Paragraph.GetRange(place.Start, place.Length), place.Written);
                }
            }
        }

        // The refs are those of the text after the change: each replacement shifts what follows it in its paragraph.
        var refs = new TextSearch.BodyRefs();
        var changed = new List<TextMatch>();
        var skipped = new List<SkippedMatch>();
        Paragraph? current = null;
        int shift = 0;
        foreach (Place place in places)
        {
            if (!ReferenceEquals(current, place.Entry.Paragraph))
            {
                current = place.Entry.Paragraph;
                shift = 0;
            }

            TextMatch match = Report(place, refs, shift);
            if (place.Skip is { } reason)
            {
                skipped.Add(new SkippedMatch(match, reason));
            }
            else
            {
                changed.Add(match);
                shift += place.Written.Length - place.Length;
            }
        }

        return new TextReplaceResult(changed.Count, changed, skipped);
    }

    private static TextMatch Report(Place place, TextSearch.BodyRefs refs, int shift)
    {
        TextBody body = place.Entry.Body;
        int start = AgentText.GetParagraphStart(body, body.IndexOf(place.Entry.Paragraph)) + place.Start + shift;
        int length = place.Skip is null ? place.Written.Length : place.Length;
        _ = AgentText.TryGetParagraphOffset(body, Math.Min(start, AgentText.GetLength(body)), out int paragraph, out int offset);
        return TextSearch.Match(refs.Of(body), start, length, place.Value, place.Context, paragraph, offset);
    }

    // What a match would split or cover that is not text.
    private static SkipReason? Barrier(Paragraph paragraph, int from, int to)
    {
        int at = 0;
        foreach (InlineItem item in paragraph.Items)
        {
            int end = at + item.AgentLength;
            if (at < to && end > from)
            {
                switch (item)
                {
                    case Run or LineBreak:
                        break;
                    case TextField:
                        return SkipReason.SpansField;
                    case MathItem:
                        return SkipReason.SpansMath;
                    default:
                        return SkipReason.SpansPreserved;
                }
            }

            at = end;
        }

        return null;
    }

    // The limits are checked for the whole call before the first change, so that a refused call changes nothing (FR-TXT-301).
    private static void RequireRoom(List<Place> places)
    {
        var paragraphs = new Dictionary<Paragraph, (long Length, int Breaks, int Paragraphs)>(ReferenceEqualityComparer.Instance);
        var bodies = new Dictionary<TextBody, int>(ReferenceEqualityComparer.Instance);
        long growth = 0;
        foreach (Place place in places)
        {
            if (place.Skip is not null)
            {
                continue;
            }

            (long length, int breaks, int added) = paragraphs.TryGetValue(place.Entry.Paragraph, out (long Length, int Breaks, int Paragraphs) known)
                ? known
                : (AgentText.GetLength(place.Entry.Paragraph), 0, 0);
            length += place.Written.Length - place.Length;
            int lineBreaks = place.Written.AsSpan().Count('\v');
            int newParagraphs = place.Written.AsSpan().Count('\n');
            paragraphs[place.Entry.Paragraph] = (length, breaks + lineBreaks + newParagraphs, added + newParagraphs);
            bodies[place.Entry.Body] = bodies.GetValueOrDefault(place.Entry.Body, place.Entry.Body.Paragraphs.Count) + newParagraphs;
            growth += place.Written.Length - place.Length;
        }

        foreach ((Paragraph paragraph, (long length, int breaks, _)) in paragraphs)
        {
            // A run holds no more than its paragraph, so this bound keeps every run within its limit.
            TextLimits.RequireRunLength(paragraph, (int)Math.Min(length, int.MaxValue));
            TextLimits.RequireItemRoom(paragraph, (2 * breaks) + 1);
        }

        foreach ((TextBody body, int count) in bodies)
        {
            TextLimits.RequireParagraphRoom(body, count - body.Paragraphs.Count);
        }

        if (growth > 0 && PageOf(places[0].Entry.Body)?.Presentation is { } presentation)
        {
            long total = 0;
            foreach (Paragraph paragraph in TextParagraphs.All(presentation))
            {
                total += AgentText.GetLength(paragraph);
            }

            TextLimits.RequireTotalLength(places[0].Entry.Body, total, growth);
        }
    }

    private static SlideBase? PageOf(ModelNode node)
    {
        for (ModelNode? current = node; current is not null; current = current.Parent)
        {
            if (current is SlideBase page)
            {
                return page;
            }
        }

        return null;
    }

    private static ChangeScope Batch(object? owner)
    {
        return new ChangeScope(owner);
    }

    // One change for the whole call, whatever it was made on.
    private readonly ref struct ChangeScope
    {
        private readonly Presentation? _presentation;
        private readonly MutationScope _mutation;
        private readonly ChangeBatch _batch;

        public ChangeScope(object? owner)
        {
            if (owner is Presentation presentation)
            {
                _presentation = presentation;
                _mutation = MutationScope.Begin(presentation.VersionStamp);
                presentation.VersionStamp.BeginBatch();
            }
            else if (owner is ModelNode node)
            {
                _batch = ChangeBatch.Begin(node);
            }
        }

        public void Dispose()
        {
            if (_presentation is not null)
            {
                _presentation.VersionStamp.EndBatch(_presentation, changed: false);
                _mutation.Dispose();
                return;
            }

            _batch.Dispose();
        }
    }

    private readonly record struct Place(TextScopeParagraph Entry, int Start, int Length, string Value, string Written, SkipReason? Skip, string Context);
}
