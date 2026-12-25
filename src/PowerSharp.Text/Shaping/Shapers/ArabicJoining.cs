// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text;
using PowerSharp.Text.Unicode;

namespace PowerSharp.Text.Shaping;

/// <summary>The joining form the joining analysis chose for a character (chapter 12 section 6.10.3, FR-LYT-170).</summary>
internal enum JoiningForm : byte
{
    /// <summary>No joining feature: a transparent, join-causing or non-joining character.</summary>
    None = 0,

    /// <summary><c>isol</c>: a joining character that joins neither side.</summary>
    Isolated,

    /// <summary><c>fina</c>: joined to the preceding character only; for Syriac Alaph, the final joining form (Unicode Afj).</summary>
    Final,

    /// <summary><c>fin2</c>: Syriac Alaph at the end of a word after a character that does not join it, other than Dalath and Rish (Unicode Afn).</summary>
    Final2,

    /// <summary><c>fin3</c>: Syriac Alaph at the end of a word after a Dalath_Rish character (Unicode Afx).</summary>
    Final3,

    /// <summary><c>medi</c>: joined on both sides.</summary>
    Medial,

    /// <summary><c>med2</c>: Syriac Alaph inside a word, joined to the preceding character.</summary>
    Medial2,

    /// <summary><c>init</c>: joined to the following character only.</summary>
    Initial,
}

/// <summary>
/// The joining analysis of the Arabic shaper (chapter 12 sections 6.10.1, step 4, and 6.10.3; FR-LYT-170): the cursive joining rules
/// R1 to R7 of the Unicode Standard (section 9.2) over the Joining_Type of each character, with the Syriac Alaph rules (section 9.3)
/// for <c>fin2</c>, <c>fin3</c> and <c>med2</c>.
/// </summary>
/// <remarks>
/// <para>
/// Characters of Joining_Type Transparent (nonspacing marks, most format characters, the Mongolian free variation selectors) are
/// skipped (R1): they take no form and do not separate the characters around them. A character joins its neighbour when it can
/// join on that side and the neighbour can join back: Dual_Joining and Right_Joining characters join the preceding character,
/// Dual_Joining and Left_Joining characters the following one, and Join_Causing characters (U+200D ZERO WIDTH JOINER, U+0640
/// ARABIC TATWEEL, U+07FA NKO LAJANYALAN, U+180A MONGOLIAN NIRUGU) both, without a form of their own. Non_Joining characters,
/// U+200C ZERO WIDTH NON-JOINER among them, join nothing. A Dual_Joining character joined on both sides is medial, on the preceding
/// side only final, on the following side only initial, else isolated (R2 to R7); a Right_Joining or Left_Joining character is final or
/// initial when it joins, else isolated.
/// </para>
/// <para>
/// Syriac Alaph (Joining_Group Alaph) is Right_Joining with forms of its own. At the end of a word, that is when the next
/// non-transparent character is Non_Joining or there is none, it is <c>fina</c> when the preceding character joins it (rule S1, the
/// final joining form), <c>fin3</c> after a character of Joining_Group Dalath_Rish (S3) and <c>fin2</c> after another letter
/// that does not join it (S2); without a letter before it in the word, as at the start of the text or after a space, it stands alone and is
/// <c>isol</c> (the Microsoft Syriac specification gives <c>fin2</c> by the preceding base character). Inside a word it is <c>med2</c> when the preceding character joins it (the joining forms of Alaph come from
/// <c>med2</c>, never <c>medi</c>, as the Microsoft Syriac specification says) and <c>isol</c> otherwise.
/// </para>
/// <para>
/// The text before and after the item takes part as context, so a word split into two items by a formatting change keeps its joins:
/// the nearest non-transparent character on each side, looked for at most <see cref="MaxContextScan"/> code points away.
/// </para>
/// </remarks>
internal static class ArabicJoining
{
    /// <summary>The most code points the analysis reads from the context on each side, in search of a non-transparent character.</summary>
    internal const int MaxContextScan = 1024;

    /// <summary>The joining behaviour of a character as the analysis sees it.</summary>
    private enum Kind : byte
    {
        /// <summary>Transparent: skipped.</summary>
        Transparent,

        /// <summary>Non_Joining.</summary>
        NonJoining,

        /// <summary>Dual_Joining.</summary>
        Dual,

        /// <summary>Right_Joining: joins the preceding character only.</summary>
        Right,

        /// <summary>Left_Joining: joins the following character only.</summary>
        Left,

        /// <summary>Join_Causing.</summary>
        Causing,

        /// <summary>Syriac Alaph: Right_Joining with its own final and medial forms.</summary>
        Alaph,

        /// <summary>A Right_Joining character of Joining_Group Dalath_Rish, which selects <c>fin3</c> for a following Alaph.</summary>
        DalathRish,
    }

    /// <summary>Gets the joining form of each character of a sequence.</summary>
    /// <param name="codePoints">The characters, in logical order.</param>
    /// <param name="before">The text before the characters, for the joining of the first ones; may be empty.</param>
    /// <param name="after">The text after the characters, for the joining of the last ones; may be empty.</param>
    /// <param name="forms">Receives one form per character.</param>
    /// <param name="joinedTo">
    /// Receives, per character, the index in the sequence of the character before it that it joins (the previous non-transparent one),
    /// or -1 when it joins none there.
    /// </param>
    /// <exception cref="ArgumentException"><paramref name="forms"/> or <paramref name="joinedTo"/> does not have one element per character.</exception>
    public static void Analyze(ReadOnlySpan<int> codePoints, ReadOnlySpan<char> before, ReadOnlySpan<char> after, Span<JoiningForm> forms, Span<int> joinedTo)
    {
        if (forms.Length != codePoints.Length || joinedTo.Length != codePoints.Length)
        {
            throw new ArgumentException("There must be one form and one index per character.", nameof(forms));
        }

        forms.Clear();
        joinedTo.Fill(-1);

        // The kind of the previous non-transparent character: from the context before the sequence at first.
        Kind previous = ContextBefore(before);
        int previousIndex = -1;
        for (int i = 0; i < codePoints.Length; i++)
        {
            Kind kind = KindOf(codePoints[i]);
            if (kind == Kind.Transparent)
            {
                continue;
            }

            Kind next = NextKind(codePoints, i + 1, after);
            bool joinsBefore = JoinsFollowing(previous) && JoinsPreceding(kind);
            bool joinsAfter = JoinsFollowing(kind) && JoinsPreceding(next);
            forms[i] = kind switch
            {
                Kind.Alaph => AlaphForm(previous, joinsBefore, next),
                Kind.Dual or Kind.Right or Kind.Left or Kind.DalathRish => (joinsBefore, joinsAfter) switch
                {
                    (true, true) => JoiningForm.Medial,
                    (true, false) => JoiningForm.Final,
                    (false, true) => JoiningForm.Initial,
                    _ => JoiningForm.Isolated,
                },
                _ => JoiningForm.None,
            };

            joinedTo[i] = joinsBefore ? previousIndex : -1;
            previous = kind;
            previousIndex = i;
        }
    }

    /// <summary>Gets the Alaph form (Unicode Standard section 9.3, rules S1 to S3; Microsoft Syriac specification, <c>med2</c>).</summary>
    private static JoiningForm AlaphForm(Kind previous, bool joined, Kind next)
    {
        bool endOfWord = next == Kind.NonJoining;
        if (!endOfWord)
        {
            return joined ? JoiningForm.Medial2 : JoiningForm.Isolated;
        }

        if (joined)
        {
            return JoiningForm.Final;
        }

        // Without a letter before it in the word the Alaph ends no word: it stands alone.
        return previous switch
        {
            Kind.NonJoining => JoiningForm.Isolated,
            Kind.DalathRish => JoiningForm.Final3,
            _ => JoiningForm.Final2,
        };
    }

    /// <summary>Tells whether a character of a kind joins the character after it, when that one joins back.</summary>
    private static bool JoinsFollowing(Kind kind)
    {
        return kind is Kind.Dual or Kind.Left or Kind.Causing;
    }

    /// <summary>Tells whether a character of a kind joins the character before it, when that one joins back.</summary>
    private static bool JoinsPreceding(Kind kind)
    {
        return kind is Kind.Dual or Kind.Right or Kind.Causing or Kind.Alaph or Kind.DalathRish;
    }

    /// <summary>Gets the kind of the next non-transparent character after <paramref name="start"/>, in the sequence or else the context after it; Non_Joining when there is none.</summary>
    private static Kind NextKind(ReadOnlySpan<int> codePoints, int start, ReadOnlySpan<char> after)
    {
        for (int i = start; i < codePoints.Length; i++)
        {
            Kind kind = KindOf(codePoints[i]);
            if (kind != Kind.Transparent)
            {
                return kind;
            }
        }

        int scanned = 0;
        for (int i = 0; i < after.Length && scanned < MaxContextScan; scanned++)
        {
            Rune.DecodeFromUtf16(after[i..], out Rune rune, out int length);
            Kind kind = KindOf(rune.Value);
            if (kind != Kind.Transparent)
            {
                return kind;
            }

            i += length;
        }

        return Kind.NonJoining;
    }

    /// <summary>Gets the kind of the last non-transparent character of the context before the sequence; Non_Joining when there is none.</summary>
    private static Kind ContextBefore(ReadOnlySpan<char> before)
    {
        int scanned = 0;
        for (int end = before.Length; end > 0 && scanned < MaxContextScan; scanned++)
        {
            Rune.DecodeLastFromUtf16(before[..end], out Rune rune, out int length);
            Kind kind = KindOf(rune.Value);
            if (kind != Kind.Transparent)
            {
                return kind;
            }

            end -= length;
        }

        return Kind.NonJoining;
    }

    private static Kind KindOf(int codePoint)
    {
        return UnicodeTables.GetJoiningType(codePoint) switch
        {
            UcdJoiningType.Transparent => Kind.Transparent,
            UcdJoiningType.DualJoining => Kind.Dual,
            UcdJoiningType.LeftJoining => Kind.Left,
            UcdJoiningType.JoinCausing => Kind.Causing,
            UcdJoiningType.RightJoining => UnicodeTables.GetJoiningGroup(codePoint) switch
            {
                UcdJoiningGroup.Alaph => Kind.Alaph,
                UcdJoiningGroup.DalathRish => Kind.DalathRish,
                _ => Kind.Right,
            },
            _ => Kind.NonJoining,
        };
    }
}
