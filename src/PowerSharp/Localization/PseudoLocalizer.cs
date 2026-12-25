// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using PowerSharp.Formats;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;

namespace PowerSharp.Localization;

/// <summary>
/// Pseudo-localization (spec 40 EN-08, FR-ENH-142): text that still can be read, but looks foreign and is longer, so that the places where a translation will not fit show before anybody translates.
/// </summary>
/// <remarks>
/// <para>
/// ASCII letters become look-alikes with accents, each run with letters gets <c>~</c> until it has the expansion factor times its length, and each paragraph with such a run stands in <c>[</c> and <c>]</c>,
/// which show text that is cut off. The <c>~</c> are divided among the words, so that lines break as they do in a longer language.
/// </para>
/// <para>
/// Binding tokens (<c>{{…}}</c>), format placeholders (<c>{0}</c>, <c>{1:N2}</c>), fields, line breaks, mathematics and the formatting stay as they are; a token may lie across several runs. The same text
/// always gives the same result.
/// </para>
/// </remarks>
public static class PseudoLocalizer
{
    /// <summary>The factor when none is given: text gets 40 % longer.</summary>
    public const double DefaultFactor = 1.4;

    /// <summary>The smallest factor, which adds nothing but the brackets.</summary>
    public const double MinFactor = 1.0;

    /// <summary>The largest factor.</summary>
    public const double MaxFactor = 3.0;

    // One look-alike for each letter, in one UTF-16 code unit, from the Latin blocks that common fonts have.
    private const string Upper = "ÅƁÇÐÉƑĜĤÎĴĶĻṀÑÖÞǪŔŠŢÛṼŴẊÝŽ";
    private const string Lower = "åƀçðéƒĝĥîĵķļṁñöþǫŕšţûṽŵẋýž";

    /// <summary>Pseudo-localizes the text of one paragraph.</summary>
    /// <param name="text">The text.</param>
    /// <param name="factor">How long the text gets, as a multiple of its length: 1.0 to 3.0.</param>
    /// <returns>The text in brackets, or the text itself when it has no letter outside tokens.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="factor"/> is not from 1.0 to 3.0.</exception>
    public static string Transform(string text, double factor = DefaultFactor)
    {
        ArgumentNullException.ThrowIfNull(text);
        ThrowIfInvalid(factor);
        return Transform([text], factor)?[0] ?? text;
    }

    /// <summary>Makes a pseudo-localized copy of a deck, which stays as it is.</summary>
    /// <param name="presentation">The deck.</param>
    /// <param name="factor">How long the text gets, as a multiple of its length: 1.0 to 3.0.</param>
    /// <returns>The copy, which the caller disposes of. The IDs of its slides and shapes are those of the deck.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="factor"/> is not from 1.0 to 3.0.</exception>
    public static Presentation CreateCopy(Presentation presentation, double factor = DefaultFactor)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ThrowIfInvalid(factor);
        Presentation copy = Copy(presentation);
        try
        {
            _ = Apply(copy, factor);
            return copy;
        }
        catch
        {
            copy.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Pseudo-localizes the text of the slides of a deck in place: shapes, also those in groups, and table cells. The texts of masters and layouts, notes, comments, charts and diagrams stay.
    /// </summary>
    /// <param name="presentation">The deck.</param>
    /// <param name="factor">How long the text gets, as a multiple of its length: 1.0 to 3.0.</param>
    /// <returns>The number of paragraphs that changed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="factor"/> is not from 1.0 to 3.0.</exception>
    public static int Apply(Presentation presentation, double factor = DefaultFactor)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ThrowIfInvalid(factor);
        int changed = 0;
        foreach (Paragraph paragraph in presentation.Slides.SelectMany(static slide => slide.Shapes.Descendants()).SelectMany(Bodies).SelectMany(static body => body.Paragraphs))
        {
            changed += Apply(paragraph, factor) ? 1 : 0;
        }

        return changed;
    }

    /// <summary>Tells whether a factor is allowed.</summary>
    internal static bool IsValid(double factor)
    {
        return factor is >= MinFactor and <= MaxFactor;
    }

    /// <summary>Makes a copy of a deck by saving and loading it. The IDs of slides and shapes stay.</summary>
    internal static Presentation Copy(Presentation presentation)
    {
        return InMemoryCopy.Of(presentation);
    }

    /// <summary>Lists the text bodies of a shape: its own, or those of the cells of a table that are shown.</summary>
    internal static IEnumerable<TextBody> Bodies(Shape shape)
    {
        return shape switch
        {
            ITextBodyOwner { TextBody: { } body } => [body],
            Table table => TableText.CellsWithText(table, includeContinuations: false).Select(static cell => cell.TextBody!),
            _ => [],
        };
    }

    /// <summary>Pseudo-localizes the runs of a paragraph.</summary>
    /// <returns><see langword="true"/> when the paragraph changed.</returns>
    internal static bool Apply(Paragraph paragraph, double factor)
    {
        Run[] runs = [.. paragraph.Runs];
        if (Transform([.. runs.Select(static run => run.Text)], factor) is not { } texts)
        {
            return false;
        }

        for (int i = 0; i < runs.Length; i++)
        {
            runs[i].Text = texts[i];
        }

        return true;
    }

    // The texts of the runs of one paragraph, or null when there is nothing to translate in them. Tokens are found in the whole, since formatting can cut them.
    private static string[]? Transform(string[] runs, double factor)
    {
        string whole = string.Concat(runs);
        bool[] kept = FindTokens(whole);
        string[] result = new string[runs.Length];
        int start = 0;
        int first = -1;
        int last = -1;
        for (int i = 0; i < runs.Length; i++)
        {
            string run = runs[i];
            result[i] = run;
            if (HasText(run, kept.AsSpan(start, run.Length)))
            {
                first = first < 0 ? i : first;
                last = i;
                result[i] = Expand(run, kept.AsSpan(start, run.Length), factor);
            }

            start += run.Length;
        }

        if (first < 0)
        {
            return null;
        }

        result[first] = "[" + result[first];
        result[last] += "]";
        return result;
    }

    private static bool HasText(string text, ReadOnlySpan<bool> kept)
    {
        for (int i = 0; i < text.Length; i++)
        {
            if (!kept[i] && char.IsLetter(text, i))
            {
                return true;
            }
        }

        return false;
    }

    private static string Expand(string text, ReadOnlySpan<bool> kept, double factor)
    {
        // Only what a translator would change counts, in characters and not in halves of surrogate pairs.
        int length = 0;
        for (int i = 0; i < text.Length; i++)
        {
            length += Counts(text, kept, i) ? 1 : 0;
        }

        // The small amount taken off keeps the noise of the multiplication from adding one more: 1.1 * 10 is a little over 11.
        int padding = (int)Math.Ceiling((length * factor) - 1e-9) - length;
        var builder = new StringBuilder(text.Length + padding);
        int seen = 0;
        int added = 0;
        for (int i = 0; i < text.Length; i++)
        {
            char character = text[i];
            builder.Append(kept[i] ? character : character switch
            {
                >= 'A' and <= 'Z' => Upper[character - 'A'],
                >= 'a' and <= 'z' => Lower[character - 'a'],
                _ => character,
            });
            seen += Counts(text, kept, i) ? 1 : 0;

            // The end of a word: its share of the padding follows it.
            if (!kept[i] && char.IsLetterOrDigit(character) && (i + 1 == text.Length || kept[i + 1] || !(char.IsLetterOrDigit(text[i + 1]) || char.IsSurrogate(text[i + 1]))))
            {
                int due = (int)((long)padding * seen / length);
                builder.Append('~', due - added);
                added = due;
            }
        }

        // What the characters after the last word take, before the white space at the end.
        if (added < padding)
        {
            int end = builder.Length;
            while (end > 0 && char.IsWhiteSpace(builder[end - 1]))
            {
                end--;
            }

            builder.Insert(end, "~", padding - added);
        }

        return builder.ToString();
    }

    private static bool Counts(string text, ReadOnlySpan<bool> kept, int index)
    {
        return !kept[index] && !char.IsLowSurrogate(text[index]);
    }

    // Marks {{…}} and {0}, {0,8:N2}. A brace that is not closed is text.
    private static bool[] FindTokens(string text)
    {
        bool[] kept = new bool[text.Length];
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] != '{')
            {
                continue;
            }

            int end = EndOfToken(text, i);
            if (end > i)
            {
                kept.AsSpan(i, end - i).Fill(true);
                i = end - 1;
            }
        }

        return kept;
    }

    // The index after the token that starts at a brace, or -1.
    private static int EndOfToken(string text, int start)
    {
        if (start + 1 < text.Length && text[start + 1] == '{')
        {
            int close = text.IndexOf("}}", start + 2, StringComparison.Ordinal);
            return close < 0 ? -1 : close + 2;
        }

        int index = start + 1;
        while (index < text.Length && char.IsAsciiDigit(text[index]))
        {
            index++;
        }

        if (index == start + 1 || index == text.Length || text[index] is not ('}' or ',' or ':'))
        {
            return -1;
        }

        int end = text.AsSpan(index).IndexOfAny('{', '}');
        return end >= 0 && text[index + end] == '}' ? index + end + 1 : -1;
    }

    private static void ThrowIfInvalid(double factor)
    {
        if (!IsValid(factor))
        {
            throw new ArgumentOutOfRangeException(nameof(factor), factor, "The factor must be from 1.0 to 3.0.");
        }
    }
}
