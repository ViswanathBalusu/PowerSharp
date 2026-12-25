// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Reporting;

namespace PowerSharp.Rehearsal;

/// <summary>Measures how easy the notes of a slide are to say (spec 40 EN-15, FR-ENH-281): the lengths of their sentences and the number of their words.</summary>
/// <remarks>
/// Words are counted as <see cref="SpeakingTimeModel.CountWords"/> does. A sentence ends at the end of a paragraph or line, at a full stop, question mark or exclamation mark of Latin, Arabic, Devanagari or
/// East Asian text, and at an ellipsis, when white space without a small letter behind it follows; the marks of East Asian text need no space. An abbreviation before a capital letter, such as in "Dr. Lee", ends a
/// sentence too, so the average can be a little too short.
/// </remarks>
public static class NotesReadability
{
    /// <summary>The name of the check in <see cref="Finding.RuleId"/>: <c>notesReadability</c>. It has no code, because it is no problem of the deck.</summary>
    public const string RuleId = "notesReadability";

    /// <summary>The average number of words in a sentence above which the finding says that they are long: 25.</summary>
    public const double MaxAverageSentenceWords = 25;

    /// <summary>The number of words above which the finding says that they are many for one slide: 200.</summary>
    public const double MaxSlideWords = 200;

    /// <summary>Measures the notes of every slide.</summary>
    /// <param name="presentation">The presentation, which is not changed.</param>
    /// <param name="options">How CJK text is counted, or <see langword="null"/> for the defaults.</param>
    /// <returns>
    /// One finding of the level info for each slide whose notes have words, with the ref of the notes and the values <c>words</c>, <c>sentences</c>, <c>averageSentenceWords</c>,
    /// <c>longestSentenceWords</c>, <c>maxAverageSentenceWords</c> and <c>maxWords</c>.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="options"/> is invalid.</exception>
    public static IReadOnlyList<Finding> Check(Presentation presentation, RehearsalOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        RehearsalOptions effective = options ?? RehearsalOptions.Default;
        effective.Validate();
        var findings = new List<Finding>();
        foreach (Slide slide in presentation.Slides)
        {
            if (slide.Notes is { } notes && Measure(notes.Text, effective) is { } measured)
            {
                findings.Add(Report(ElementRef.Of(notes), measured));
            }
        }

        return findings.AsReadOnly();
    }

    private static Finding Report(ElementRef notes, (double Words, int Sentences, double Longest) measured)
    {
        double average = Math.Round(measured.Words / measured.Sentences, 1, MidpointRounding.AwayFromZero);
        StringBuilder message = new StringBuilder()
            .Append(CultureInfo.InvariantCulture, $"The notes have {measured.Words} words in {measured.Sentences} {(measured.Sentences == 1 ? "sentence" : "sentences")}, {average} on average and {measured.Longest} in the longest.");
        if (measured.Words / measured.Sentences > MaxAverageSentenceWords)
        {
            _ = message.Append(CultureInfo.InvariantCulture, $" Sentences of more than {MaxAverageSentenceWords} words are hard to say and to follow.");
        }

        if (measured.Words > MaxSlideWords)
        {
            _ = message.Append(CultureInfo.InvariantCulture, $" More than {MaxSlideWords} words are long for one slide.");
        }

        return new Finding(
            RuleId,
            DiagnosticSeverity.Info,
            message.ToString(),
            [notes],
            null,
            [
                new LintValue("words", measured.Words),
                new LintValue("sentences", measured.Sentences),
                new LintValue("averageSentenceWords", average),
                new LintValue("longestSentenceWords", measured.Longest),
                new LintValue("maxAverageSentenceWords", MaxAverageSentenceWords),
                new LintValue("maxWords", MaxSlideWords),
            ]);
    }

    private static (double Words, int Sentences, double Longest)? Measure(string text, RehearsalOptions options)
    {
        double total = 0;
        double longest = 0;
        int sentences = 0;
        int start = 0;
        for (int end = 1; end <= text.Length; end++)
        {
            if (end < text.Length && !EndsAt(text, end))
            {
                continue;
            }

            double words = SpeakingTimeModel.CountWords(text[start..end], options);
            start = end;
            if (words > 0)
            {
                total += words;
                longest = Math.Max(longest, words);
                sentences++;
            }
        }

        return sentences == 0 ? null : (total, sentences, longest);
    }

    // Whether a sentence ends before the character at an index.
    private static bool EndsAt(string text, int index)
    {
        if (text[index - 1] is '\n' or '\r' or '\v' or '\u2028' or '\u2029')
        {
            return true;
        }

        // Back over the quotation marks and brackets that close behind the mark.
        int mark = index - 1;
        while (mark > 0 && (Closes(text[mark]) || text[mark] is '"' or '\''))
        {
            mark--;
        }

        // What closes after this character belongs to the sentence.
        if (Closes(text[index]) || IsMark(text[index]))
        {
            return false;
        }

        if (text[mark] is '\u3002' or '\uFF01' or '\uFF1F' or '\uFF61')
        {
            return true;
        }

        if (!IsMark(text[mark]) || !char.IsWhiteSpace(text[index]))
        {
            return false;
        }

        int next = index;
        while (next < text.Length && char.IsWhiteSpace(text[next]))
        {
            next++;
        }

        return next == text.Length || !char.IsLower(text[next]);
    }

    private static bool Closes(char c)
    {
        return char.GetUnicodeCategory(c) is UnicodeCategory.ClosePunctuation or UnicodeCategory.FinalQuotePunctuation;
    }

    private static bool IsMark(char c)
    {
        return c is '.' or '!' or '?' or '\u2026' or '\u061F' or '\u06D4' or '\u0964' or '\u3002' or '\uFF01' or '\uFF1F' or '\uFF61';
    }
}
