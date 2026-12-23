// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;

namespace PowerSharp.Privacy.Detectors;

/// <summary>Finds payment card numbers (ISO/IEC 7812-1): 13 to 19 digits, bare or in groups with single spaces or hyphens between them, that start as the numbers of card schemes do (2 to 6) and pass the Luhn check.</summary>
internal sealed class PaymentCardDetector : IPiiDetector
{
    private const int MinDigits = 13;
    private const int MaxDigits = 19;

    public IReadOnlyList<PiiMatch> Detect(string text, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length < MinDigits)
        {
            return [];
        }

        List<PiiMatch>? found = null;
        List<DigitGroup> groups = DigitGroups.Read(text);
        for (int first = 0; first < groups.Count; first++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (text[groups[first].Start] is < '2' or > '6' || !DigitGroups.IsFreeBefore(text, groups[first].Start))
            {
                continue;
            }

            int last = FindLast(text, groups, first);
            if (last >= 0)
            {
                int start = groups[first].Start;
                (found ??= []).Add(new PiiMatch(PiiCategories.PaymentCardNumber, start, groups[last].End - start));
                first = last;
            }
        }

        return found ?? (IReadOnlyList<PiiMatch>)[];
    }

    // The last group of the longest number that starts with a group, or -1. A group has two digits or more, so there are at most nine of them.
    private static int FindLast(string text, List<DigitGroup> groups, int first)
    {
        int best = -1;
        int digits = 0;
        for (int i = first; i < groups.Count; i++)
        {
            DigitGroup group = groups[i];
            if (i > first && (group.Start != groups[i - 1].End + 1 || !(DigitGroups.IsSpace(text[group.Start - 1]) || DigitGroups.IsDash(text[group.Start - 1]))))
            {
                break;
            }

            digits += group.Length;
            if (digits > MaxDigits || group.Length < 2)
            {
                break;
            }

            if (digits >= MinDigits && DigitGroups.IsFreeAfter(text, group.End) && PassesLuhn(text.AsSpan(groups[first].Start, group.End - groups[first].Start)))
            {
                best = i;
            }
        }

        return best;
    }

    internal static bool PassesLuhn(ReadOnlySpan<char> text)
    {
        int sum = 0;
        bool twice = false;
        for (int i = text.Length - 1; i >= 0; i--)
        {
            if (!char.IsAsciiDigit(text[i]))
            {
                continue;
            }

            int digit = text[i] - '0';
            if (twice)
            {
                digit = digit > 4 ? (digit * 2) - 9 : digit * 2;
            }

            sum += digit;
            twice = !twice;
        }

        return sum % 10 == 0;
    }
}
