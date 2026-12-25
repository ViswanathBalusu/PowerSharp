// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Lint.Writing;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Text;
using PowerSharp.RichText;

namespace PowerSharp.Localization;

/// <summary>
/// PSL4011 (spec 40 FR-ENH-911): a line break or a paragraph break in the middle of a sentence. Translation tools then see two texts, and in another language the line ends somewhere else. The suggestion
/// replaces the break with a space.
/// </summary>
/// <remarks>
/// A sentence goes on after a break when the text before it has no punctuation that ends a sentence and the text after it starts with a small letter, or when the text before it ends with a word that cannot be
/// the last one, such as an article or a preposition: German nouns and names start with a capital in the middle of a sentence. The entries of lists are not sentences that go on.
/// </remarks>
internal sealed class ManualBreakRule : ILintRule
{
    // English, German and French words after which a sentence or a title does not end.
    private static readonly FrozenSet<string> s_unfinished = FrozenSet.ToFrozenSet(
    [
        "a", "an", "and", "as", "at", "but", "by", "for", "from", "into", "nor", "of", "or", "our", "than", "the", "their", "to", "with", "your",
        "als", "am", "aus", "bei", "beim", "das", "dem", "den", "der", "des", "die", "durch", "ein", "eine", "einem", "einen", "einer", "eines", "für", "im", "ins", "oder", "sowie", "und", "unser", "unsere", "vom",
        "von", "zum", "zur",
        "au", "aux", "avec", "chez", "dans", "de", "du", "et", "la", "le", "les", "leur", "nos", "notre", "ou", "par", "pour", "sans", "sur", "un", "une", "vos", "votre",
    ],
    StringComparer.Ordinal);

    /// <inheritdoc/>
    public LintRuleDescriptor Descriptor { get; } = new("PSL4011", LintRuleTarget.Slide);

    /// <inheritdoc/>
    public void Check(LintContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        foreach ((_, TextBody body) in TextRules.Bodies(context))
        {
            int start = 0;
            for (int index = 0; index < body.Paragraphs.Count; index++)
            {
                Paragraph paragraph = body.Paragraphs[index];
                string text = AgentText.GetText(paragraph);
                CheckLines(context, paragraph, text);
                if (index + 1 < body.Paragraphs.Count)
                {
                    CheckParagraphEnd(context, body, index, start + text.Length, text);
                }

                start += text.Length + 1;
            }
        }
    }

    /// <summary>Tells whether a sentence goes on from one line to the next.</summary>
    /// <param name="before">The text before the break.</param>
    /// <param name="after">The text after the break.</param>
    /// <returns><see langword="true"/> when the break cuts a sentence.</returns>
    internal static bool IsInsideSentence(ReadOnlySpan<char> before, ReadOnlySpan<char> after)
    {
        while (before.Length > 0 && (char.IsWhiteSpace(before[^1]) || IsQuoteOr(before[^1], UnicodeCategory.ClosePunctuation)))
        {
            before = before[..^1];
        }

        while (after.Length > 0 && (char.IsWhiteSpace(after[0]) || IsQuoteOr(after[0], UnicodeCategory.OpenPunctuation)))
        {
            after = after[1..];
        }

        if (before.Length == 0 || after.Length == 0 || before[^1] is '.' or '!' or '?' or '…' or ':' or ';' or '。' or '！' or '？' or '：' or '；' or '؟' or '؛' || IsMarkerOrAddress(FirstWord(after)))
        {
            return false;
        }

        return char.IsLower(after[0]) || (char.IsLetterOrDigit(after[0]) && s_unfinished.Contains(LastWord(before).ToString().ToLowerInvariant()));
    }

    // Which quotation mark opens and which one closes depends on the language: “ closes in German, » opens in Danish.
    private static bool IsQuoteOr(char character, UnicodeCategory bracket)
    {
        UnicodeCategory category = CharUnicodeInfo.GetUnicodeCategory(character);
        return category == bracket || character == '"' || category is UnicodeCategory.InitialQuotePunctuation or UnicodeCategory.FinalQuotePunctuation;
    }

    // Line breaks in a paragraph. A bullet of three lines or more is a list that was typed with breaks (PSL1106).
    private static void CheckLines(LintContext context, Paragraph paragraph, string text)
    {
        List<int> breaks = [];
        for (int at = text.AsSpan().IndexOfAny('\n', '\v'); at >= 0;)
        {
            breaks.Add(at);
            int next = text.AsSpan(at + 1).IndexOfAny('\n', '\v');
            at = next < 0 ? -1 : at + 1 + next;
        }

        if (breaks.Count == 0 || (breaks.Count > 1 && TextRules.IsBulleted(paragraph)))
        {
            return;
        }

        for (int i = 0; i < breaks.Count; i++)
        {
            int at = breaks[i];
            int from = i == 0 ? 0 : breaks[i - 1] + 1;
            int to = i + 1 < breaks.Count ? breaks[i + 1] : text.Length;
            if (!IsInsideSentence(text.AsSpan(from, at - from), text.AsSpan(at + 1, to - at - 1)) || !ElementRef.TryOf(paragraph, out ElementRef? place))
            {
                continue;
            }

            var operations = new List<DeckOperation>();
            int remove = at;
            if (NeedsSpace(text, at, at + 1))
            {
                operations.Add(new InsertTextOperation { Target = place.WithRange(new RefRange(at, at)).ToString(), Text = " " });
                remove++;
            }

            operations.Add(new DeleteTextOperation { Target = place.WithRange(new RefRange(remove, remove + 1)).ToString() });
            Report(context, place.WithRange(new RefRange(at, at + 1)), "A line break", at, operations);
        }
    }

    // The end of a paragraph that the next one goes on with. The entries of a list have no punctuation and may start with a small letter.
    private static void CheckParagraphEnd(LintContext context, TextBody body, int index, int offset, string text)
    {
        Paragraph paragraph = body.Paragraphs[index];
        Paragraph next = body.Paragraphs[index + 1];
        string following = AgentText.GetText(next);
        int from = text.AsSpan().LastIndexOfAny('\n', '\v') + 1;
        int to = following.AsSpan().IndexOfAny('\n', '\v');
        if (paragraph.Level != next.Level || !IsInsideSentence(text.AsSpan(from), to < 0 ? following : following.AsSpan(0, to)) || TextRules.IsBulleted(paragraph) || TextRules.IsBulleted(next)
            || !ElementRef.TryOf(body, out ElementRef? whole) || !ElementRef.TryOf(paragraph, out ElementRef? place))
        {
            return;
        }

        var operations = new List<DeckOperation>();
        if (NeedsSpace(text + following, text.Length, text.Length))
        {
            operations.Add(new InsertTextOperation { Target = place.WithRange(new RefRange(text.Length, text.Length)).ToString(), Text = " " });
        }

        operations.Add(new MergeParagraphsOperation { Target = place.ToString() });
        Report(context, whole.WithRange(new RefRange(offset, offset + 1)), "A paragraph break", offset, operations);
    }

    private static void Report(LintContext context, ElementRef reference, string what, int offset, List<DeckOperation> operations)
    {
        context.Report(reference, what + " at offset {offset} cuts a sentence.", [new LintValue("offset", offset)], operations);
    }

    // A word that was divided by hand keeps its hyphen; a person has to look at it.
    private static bool NeedsSpace(string text, int end, int start)
    {
        return !char.IsWhiteSpace(text[end - 1]) && !char.IsWhiteSpace(text[start]) && text[end - 1] is not ('-' or '\u00AD');
    }

    private static ReadOnlySpan<char> FirstWord(ReadOnlySpan<char> text)
    {
        int end = 0;
        while (end < text.Length && !char.IsWhiteSpace(text[end]))
        {
            end++;
        }

        return text[..end];
    }

    private static ReadOnlySpan<char> LastWord(ReadOnlySpan<char> text)
    {
        int start = text.Length;
        while (start > 0 && char.IsLetter(text[start - 1]))
        {
            start--;
        }

        return text[start..];
    }

    // The marker of a typed list, "a)" or "b.", and an address: "www.example.com", "name@example.com".
    private static bool IsMarkerOrAddress(ReadOnlySpan<char> word)
    {
        return (word.Length == 2 && word[1] is ')' or '.') || word.Contains('@') || word.Contains("://", StringComparison.Ordinal) || word[..^1].Contains('.');
    }
}
