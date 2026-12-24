// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Diffing;

/// <summary>
/// Writes a <see cref="DeckDiff"/> as Markdown for people (spec 40 FR-ENH-009, T40.02.03): the counts, a heading for each slide with its changes as a list, and what is not
/// about a slide last. Text of the decks is escaped and shortened, so it cannot become a heading, a list, a table, a link or HTML.
/// </summary>
internal static class DiffSummaryWriter
{
    /// <summary>The most characters of a value or title that are shown.</summary>
    internal const int MaxTextLength = 80;

    /// <summary>Writes the summary; lines end with LF.</summary>
    internal static string Write(DeckDiff diff)
    {
        var text = new StringBuilder("# Changes\n\n");
        if (diff.IsEmpty)
        {
            return text.Append("No changes.\n").ToString();
        }

        _ = text.Append(string.Join(", ", Enum.GetValues<DiffChangeKind>().Select(kind => string.Create(
            CultureInfo.InvariantCulture,
            $"{diff.Changes.Count(change => change.Kind == kind)} {Name(kind.ToString())}")))).Append(".\n");

        // The slides in the order in which their first change stands, and the changes of the deck itself.
        var groups = new List<(DiffSlide? Slide, ElementRef Ref, List<DiffChange> Changes)>();
        var bySlide = new Dictionary<ElementRef, int>();
        var byBefore = new Dictionary<ElementRef, DiffSlide>();
        var byAfter = new Dictionary<ElementRef, DiffSlide>();
        foreach (DiffSlide slide in diff.Slides)
        {
            if (slide.BeforeRef is { } before)
            {
                _ = byBefore.TryAdd(before, slide);
            }

            if (slide.AfterRef is { } after)
            {
                _ = byAfter.TryAdd(after, slide);
            }
        }

        var deck = new List<DiffChange>();
        foreach (DiffChange change in diff.Changes)
        {
            ElementRef? slideRef = SlideOf(change.AfterRef) ?? SlideOf(change.BeforeRef);
            if (slideRef is null)
            {
                deck.Add(change);
                continue;
            }

            DiffSlide? slide = (change.AfterRef is null ? byBefore : byAfter).GetValueOrDefault(slideRef);

            // What was removed from a slide that is still there stands with the other changes of that slide. The two decks can use one ref for different slides.
            ElementRef key = slide?.AfterRef ?? slideRef;
            bool isRemovedSlide = change.AfterRef is null && slide?.AfterRef is null && slide is not null;
            if (isRemovedSlide || !bySlide.TryGetValue(key, out int index))
            {
                index = isRemovedSlide ? groups.FindIndex(group => ReferenceEquals(group.Slide, slide)) : -1;
                if (index < 0)
                {
                    index = groups.Count;
                    groups.Add((slide, slideRef, []));
                    if (!isRemovedSlide)
                    {
                        bySlide.Add(key, index);
                    }
                }
            }

            groups[index].Changes.Add(change);
        }

        foreach ((DiffSlide? slide, ElementRef reference, List<DiffChange> changes) in groups)
        {
            _ = text.Append("\n## ");
            if (slide is null)
            {
                _ = text.Append("Slide ").Append(Code(reference.ToString()));
            }
            else
            {
                _ = text.Append(slide.AfterRef is null ? "Removed slide " : "Slide ").Append(slide.Position.ToString(CultureInfo.InvariantCulture));
                if (slide.Title is { } title)
                {
                    _ = text.Append(": ").Append(Escape(title));
                }
            }

            _ = text.Append("\n\n");
            Append(text, changes);
        }

        if (deck.Count > 0)
        {
            _ = text.Append("\n## Deck\n\n");
            Append(text, deck);
        }

        return text.ToString();
    }

    /// <summary>Shortens a text of a deck and escapes it, so that it stays one piece of plain text within a line.</summary>
    internal static string Escape(string value)
    {
        string plain = string.Join(' ', value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (plain.Length > MaxTextLength)
        {
            int length = char.IsHighSurrogate(plain[MaxTextLength - 1]) ? MaxTextLength - 1 : MaxTextLength;
            plain = plain[..length] + "\u2026";
        }

        plain = MessageText.Escape(plain);
        var text = new StringBuilder(plain.Length + 8);
        for (int i = 0; i < plain.Length; i++)
        {
            char c = plain[i];

            // The colon, the at sign and the point after "www" would make GitHub write a link.
            if (c is '\\' or '`' or '*' or '_' or '[' or ']' or '(' or ')' or '<' or '>' or '#' or '|' or '~' or '&' or '!' or '$' or ':' or '@'
                || (c == '.' && i >= 3 && plain.AsSpan(i - 3, 3).Equals("www", StringComparison.OrdinalIgnoreCase)))
            {
                _ = text.Append('\\');
            }

            _ = text.Append(c);
        }

        return text.ToString();
    }

    private static void Append(StringBuilder text, List<DiffChange> changes)
    {
        foreach (DiffChange change in changes)
        {
            string kind = Name(change.Kind.ToString());
            _ = text.Append("- ")
                .Append(char.ToUpperInvariant(kind[0])).Append(kind, 1, kind.Length - 1)
                .Append(' ').Append(Name(change.ElementKind.ToString()))
                .Append(' ').Append(Code((change.AfterRef ?? change.BeforeRef)!.ToString()));
            if (change.PropertyPath is { } path)
            {
                _ = text.Append(", ").Append(Escape(path)).Append(": ").Append(Value(change.BeforeValue)).Append(" to ").Append(Value(change.AfterValue));
            }
            else if (change.Kind != DiffChangeKind.Moved && (change.AfterValue ?? change.BeforeValue) is { } value)
            {
                _ = text.Append(": ").Append(Value(value));
            }

            _ = text.Append('\n');
        }
    }

    private static string Value(JsonElement? value)
    {
        return value switch
        {
            null or { ValueKind: JsonValueKind.Null } => "not set",
            { ValueKind: JsonValueKind.String } text => "\"" + Escape(text.GetString()!) + "\"",
            _ => Escape(value.Value.GetRawText()),
        };
    }

    private static string Name(string member)
    {
        return member.ToLowerInvariant();
    }

    // A ref has no backtick, but a caller can make changes of any ref.
    private static string Code(string reference)
    {
        return reference.Contains('`', StringComparison.Ordinal) ? Escape(reference) : "`" + reference + "`";
    }

    private static ElementRef? SlideOf(ElementRef? reference)
    {
        while (reference?.Parent is { } parent)
        {
            reference = parent;
        }

        return reference is { Scope.Kind: RefScopeKind.Slide } ? reference : null;
    }
}
