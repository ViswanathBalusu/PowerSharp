// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Primitives;

namespace PowerSharp.Privacy.Detectors;

/// <summary>A run of digits with what stands before it.</summary>
/// <param name="Start">The index of the first digit.</param>
/// <param name="Length">The number of digits.</param>
internal readonly record struct DigitGroup(int Start, int Length)
{
    public int End => Start + Length;
}

/// <summary>Cuts a text into the runs of digits that phone and card numbers are written in.</summary>
internal static class DigitGroups
{
    public static List<DigitGroup> Read(string text)
    {
        List<DigitGroup> groups = [];
        int i = 0;
        while (i < text.Length)
        {
            if (!char.IsAsciiDigit(text[i]))
            {
                i++;
                continue;
            }

            int start = i;
            while (i < text.Length && char.IsAsciiDigit(text[i]))
            {
                i++;
            }

            groups.Add(new DigitGroup(start, i - start));
        }

        return groups;
    }

    public static bool IsSpace(char c)
    {
        return c is ' ' or '\u00A0' or '\u2007' or '\u2009' or '\u202F';
    }

    public static bool IsDash(char c)
    {
        return c is '-' or '\u2010' or '\u2011' or '\u2012' or '\u2013';
    }

    /// <summary>Tells whether a number can start here: it is not the rest of a word, of a decimal number, of a time or of a longer code.</summary>
    public static bool IsFreeBefore(string text, int start)
    {
        if (start == 0)
        {
            return true;
        }

        char before = text[start - 1];
        if (char.IsLetterOrDigit(before) || before is '_' or '+')
        {
            return false;
        }

        if (start == 1 || !(before is '.' or ',' or ':' || IsDash(before)))
        {
            return true;
        }

        char earlier = text[start - 2];
        return before == ':' ? !char.IsDigit(earlier) : !char.IsLetterOrDigit(earlier);
    }

    /// <summary>Tells whether a number can end here.</summary>
    public static bool IsFreeAfter(string text, int end)
    {
        if (end >= text.Length)
        {
            return true;
        }

        char after = text[end];
        if (char.IsLetterOrDigit(after) || after == '_')
        {
            return false;
        }

        return end + 1 >= text.Length || !(after is '.' or ',' or ':' || IsDash(after)) || !(after is ',' or ':' ? char.IsDigit(text[end + 1]) : char.IsLetterOrDigit(text[end + 1]));
    }
}
