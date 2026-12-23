// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.RichText;

/// <summary>Gives a replacement the case of the text it replaces (spec 11 FR-TXT-248), with the invariant case mapping.</summary>
internal static class CasePreserver
{
    /// <summary>
    /// Returns the replacement in upper case when every cased letter of the match is upper case, in lower case when every one is lower case, and
    /// with capitals at the start of its words, or of its first word, when the match has them so. Any other match leaves it as it is.
    /// </summary>
    internal static string Apply(string match, string replacement)
    {
        int upper = 0;
        int lower = 0;
        int capitals = 0;
        int words = 0;
        bool firstIsUpper = false;
        bool inWord = false;
        bool titled = true;
        foreach (char c in match)
        {
            bool isUpper = char.IsUpper(c);
            if (!isUpper && !char.IsLower(c))
            {
                inWord = inWord && (char.IsLetter(c) || c == '\'');
                continue;
            }

            upper += isUpper ? 1 : 0;
            lower += isUpper ? 0 : 1;
            if (!inWord)
            {
                firstIsUpper = words == 0 ? isUpper : firstIsUpper;
                words++;
                capitals += isUpper ? 1 : 0;
                inWord = true;
            }
            else
            {
                titled &= !isUpper;
            }
        }

        if (upper + lower == 0)
        {
            return replacement;
        }

        // A single capital letter is read as a capitalized word.
        if (lower == 0 && upper > 1)
        {
            return replacement.ToUpperInvariant();
        }

        if (upper == 0)
        {
            return replacement.ToLowerInvariant();
        }

        if (!titled || !firstIsUpper)
        {
            return replacement;
        }

        if (capitals == words && words > 1)
        {
            return Capitalize(replacement, everyWord: true);
        }

        return capitals == 1 ? Capitalize(replacement, everyWord: false) : replacement;
    }

    private static string Capitalize(string text, bool everyWord)
    {
        char[] result = text.ToCharArray();
        bool inWord = false;
        for (int i = 0; i < result.Length; i++)
        {
            bool letter = char.IsLetter(result[i]);
            if (letter && !inWord)
            {
                result[i] = char.ToUpperInvariant(result[i]);
                if (!everyWord)
                {
                    break;
                }
            }

            inWord = letter || (inWord && result[i] == '\'');
        }

        return new string(result);
    }
}
