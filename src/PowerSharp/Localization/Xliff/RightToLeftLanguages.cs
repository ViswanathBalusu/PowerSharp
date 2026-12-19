// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Localization;

/// <summary>
/// Tells which BCP 47 language tags name text that runs from right to left (spec 40 EN-08). A script subtag decides when the tag has one
/// (<c>az-Arab</c> is right to left, <c>sd-Deva</c> is not); otherwise the primary language decides by the script it is usually written in.
/// </summary>
/// <remarks>
/// The lists are the right-to-left scripts of ISO 15924 that have text in Unicode and the languages whose customary script is one of them.
/// A language that only some regions write from right to left (Punjabi in Pakistan, Uzbek in Afghanistan) needs its script subtag
/// (<c>pa-Arab-PK</c>). Nothing here reads the culture data of the system.
/// </remarks>
internal static class RightToLeftLanguages
{
    /// <summary>Tells whether a language tag names right-to-left text.</summary>
    /// <param name="languageTag">A well-formed BCP 47 tag, in any case.</param>
    /// <returns><see langword="true"/> for right to left.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="languageTag"/> is <see langword="null"/>.</exception>
    internal static bool Contains(string languageTag)
    {
        ArgumentNullException.ThrowIfNull(languageTag);
        string[] subtags = languageTag.ToLowerInvariant().Split('-');

        // The script follows the language and up to three extended language subtags of three letters.
        int index = 1;
        while (index < subtags.Length && index <= 3 && subtags[index].Length == 3 && char.IsAsciiLetter(subtags[index][0]))
        {
            index++;
        }

        if (index < subtags.Length && subtags[index].Length == 4 && char.IsAsciiLetter(subtags[index][0]))
        {
            return IsRightToLeftScript(subtags[index]);
        }

        return IsRightToLeftLanguage(subtags[0]);
    }

    private static bool IsRightToLeftScript(string script)
    {
        return script is "adlm" or "arab" or "aran" or "armi" or "avst" or "chrs" or "cprt" or "elym" or "hatr" or "hebr" or "hung" or "khar"
            or "lydi" or "mand" or "mani" or "mend" or "merc" or "mero" or "narb" or "nbat" or "nkoo" or "orkh" or "ougr" or "palm" or "phli"
            or "phlp" or "phnx" or "prti" or "rohg" or "samr" or "sarb" or "sogd" or "sogo" or "syrc" or "syre" or "syrj" or "syrn" or "thaa"
            or "yezi";
    }

    private static bool IsRightToLeftLanguage(string language)
    {
        return language is "ar" or "arb" or "ary" or "arz" or "arq" or "ars" or "acm" or "acq" or "aeb" or "afb" or "ajp" or "apc" or "apd" or "ayl"
            or "he" or "iw" or "yi" or "ji" or "ydd"
            or "fa" or "pes" or "prs" or "glk" or "mzn" or "lrc" or "luz" or "bqi" or "haz"
            or "ps" or "pbt" or "pbu" or "pst" or "ur" or "pnb" or "skr" or "sd" or "ks" or "khw" or "bal" or "bgn" or "brh"
            or "ckb" or "sdh" or "ug" or "dv" or "nqo" or "syr" or "aii" or "arc" or "sam" or "mid" or "rhg";
    }
}
