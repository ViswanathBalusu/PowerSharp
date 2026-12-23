// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Threading;

namespace PowerSharp.Privacy.Detectors;

/// <summary>Finds e-mail addresses: the dot-atom addresses of RFC 5322 without the characters that delimit an address in text, with ASCII or internationalized domains (RFC 5890) of two labels or more, or an address literal.</summary>
/// <remarks>Each <c>@</c> is looked at once and the search to the left ends at the one before it, so the time is linear.</remarks>
internal sealed class EmailDetector : IPiiDetector
{
    private const string LocalSymbols = "._%+-'#$*!^`{|}~";

    public IReadOnlyList<PiiMatch> Detect(string text, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(text);
        List<PiiMatch>? found = null;
        int from = 0;
        for (int at = text.AsSpan().IndexOfAny('@', '\uFF20'); at >= 0;)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int start = FindStart(text, from, at);
            int end = start < at ? FindEnd(text, at + 1) : -1;
            if (end > 0)
            {
                (found ??= []).Add(new PiiMatch(PiiCategories.EmailAddress, start, end - start));
            }

            from = end > 0 ? end : at + 1;
            int next = text.AsSpan(from).IndexOfAny('@', '\uFF20');
            at = next < 0 ? -1 : from + next;
        }

        return found ?? (IReadOnlyList<PiiMatch>)[];
    }

    private static int FindStart(string text, int from, int at)
    {
        int start = at;
        while (start > from && (IsWordCharacter(text[start - 1]) || LocalSymbols.Contains(text[start - 1], StringComparison.Ordinal)))
        {
            if (text[start - 1] == '.' && (start == at || text[start] == '.'))
            {
                break;
            }

            start--;
        }

        while (start < at && !IsWordCharacter(text[start]) && text[start] is not ('_' or '+'))
        {
            start++;
        }

        return start;
    }

    private static int FindEnd(string text, int start)
    {
        if (start < text.Length && text[start] == '[')
        {
            int close = text.AsSpan(start, Math.Min(text.Length - start, 64)).IndexOf(']');
            if (close < 0)
            {
                return -1;
            }

            ReadOnlySpan<char> literal = text.AsSpan(start + 1, close - 1);
            literal = literal.StartsWith("IPv6:", StringComparison.OrdinalIgnoreCase) ? literal[5..] : literal;
            return IPAddress.TryParse(literal, out _) ? start + close + 1 : -1;
        }

        int position = start;
        int labels = 0;
        int end = -1;
        bool wasScaleSuffix = false;
        while (position < text.Length)
        {
            int label = position;
            while (position < text.Length && (IsWordCharacter(text[position]) || text[position] == '-'))
            {
                position++;
            }

            // Hyphens at the end belong to the text behind the address.
            int stop = position;
            while (stop > label && text[stop - 1] == '-')
            {
                stop--;
            }

            int length = stop - label;
            if (length is 0 or > 63 || text[label] == '-')
            {
                break;
            }

            labels++;
            if (labels == 1)
            {
                wasScaleSuffix = length <= 3 && text[stop - 1] is 'x' && char.IsAsciiDigit(text[label]);
            }
            else if (length >= 2 && !IsNumeric(text.AsSpan(label, length)))
            {
                end = stop;
            }

            if (stop != position || position >= text.Length || text[position] is not ('.' or '\u3002'))
            {
                break;
            }

            position++;
        }

        // icon@2x.png is the name of a picture for a dense screen.
        return wasScaleSuffix && labels == 2 ? -1 : end;
    }

    private static bool IsNumeric(ReadOnlySpan<char> label)
    {
        foreach (char c in label)
        {
            if (!char.IsDigit(c))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsWordCharacter(char c)
    {
        return char.IsLetterOrDigit(c) || char.IsSurrogate(c) || (c > 127 && CharUnicodeInfo.GetUnicodeCategory(c) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark);
    }
}
