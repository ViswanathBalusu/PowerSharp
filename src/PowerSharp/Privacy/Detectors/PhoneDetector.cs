// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace PowerSharp.Privacy.Detectors;

/// <summary>Finds phone numbers: international ones that start with <c>+</c> or <c>00</c> (ITU-T E.164, 8 to 15 digits), and the national formats of the regions it is given.</summary>
/// <remarks>
/// National numbers need the groups they are commonly written in, or the trunk prefix 0, so that plain numbers and dates are not taken for them: ten digits in a row are no number of the United States, Brazil or India without either.
/// </remarks>
internal sealed class PhoneDetector : IPiiDetector
{
    private const int MaxGroups = 7;
    private readonly HashSet<string> _regions;

    public PhoneDetector(IEnumerable<string> regions)
    {
        _regions = new HashSet<string>(regions, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Gets the regions whose national formats are known.</summary>
    public static IReadOnlyList<string> KnownRegions { get; } = Array.AsReadOnly(["US", "GB", "DE", "FR", "IN", "JP", "BR"]);

    public IReadOnlyList<PiiMatch> Detect(string text, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length < 8)
        {
            return [];
        }

        List<PiiMatch>? found = null;
        List<DigitGroup> groups = DigitGroups.Read(text);
        for (int first = 0; first < groups.Count; first++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int start = groups[first].Start;
            bool plus = start > 0 && text[start - 1] is '+' or '\uFF0B' && (start == 1 || !char.IsLetterOrDigit(text[start - 2]));
            bool open = !plus && start > 0 && text[start - 1] == '(';
            if (!plus && (!DigitGroups.IsFreeBefore(text, start) || (start > 1 && text[start - 1] is '/' && char.IsDigit(text[start - 2]))))
            {
                continue;
            }

            int last = FindLast(text, groups, first, plus, open);
            if (last >= 0)
            {
                int from = plus || open ? start - 1 : start;
                (found ??= []).Add(new PiiMatch(PiiCategories.PhoneNumber, from, groups[last].End - from));
                first = last;
            }
        }

        return found ?? (IReadOnlyList<PiiMatch>)[];
    }

    private int FindLast(string text, List<DigitGroup> groups, int first, bool plus, bool open)
    {
        int best = -1;
        Span<int> lengths = stackalloc int[MaxGroups];
        Span<char> digits = stackalloc char[17];
        int count = 0;
        bool closed = !open;
        for (int i = first; i < groups.Count && i - first < MaxGroups; i++)
        {
            DigitGroup group = groups[i];
            if ((i > first && !IsSeparator(text.AsSpan(groups[i - 1].End, group.Start - groups[i - 1].End), ref closed)) || count + group.Length > digits.Length || IsDate(text, groups, i))
            {
                break;
            }

            text.AsSpan(group.Start, group.Length).CopyTo(digits[count..]);
            count += group.Length;
            lengths[i - first] = group.Length;
            if (closed && DigitGroups.IsFreeAfter(text, group.End) && IsNumber(digits[..count], lengths[..(i - first + 1)], plus, open, text[Math.Min(groups[first].End, text.Length - 1)]))
            {
                best = i;
            }
        }

        return best;
    }

    // One separator, a parenthesis with a space, or a slash or hyphen between spaces.
    private static bool IsSeparator(ReadOnlySpan<char> between, ref bool closed)
    {
        if (between.Length is 0 or > 3)
        {
            return false;
        }

        int marks = 0;
        foreach (char c in between)
        {
            switch (c)
            {
                case '(' when closed:
                    closed = false;
                    break;
                case ')' when !closed:
                    closed = true;
                    break;
                case '.' or '/':
                    marks++;
                    break;
                default:
                    if (DigitGroups.IsDash(c))
                    {
                        marks++;
                    }
                    else if (!DigitGroups.IsSpace(c))
                    {
                        return false;
                    }

                    break;
            }
        }

        return marks <= 1;
    }

    // 31.12.2026, 12/31/2026 and 2026-12-31.
    private static bool IsDate(string text, List<DigitGroup> groups, int i)
    {
        if (i + 2 >= groups.Count)
        {
            return false;
        }

        DigitGroup first = groups[i];
        DigitGroup second = groups[i + 1];
        DigitGroup third = groups[i + 2];
        if (second.Start != first.End + 1 || third.Start != second.End + 1 || text[first.End] != text[second.End] || !(text[first.End] is '.' or '/' || DigitGroups.IsDash(text[first.End])))
        {
            return false;
        }

        return second.Length <= 2
            && ((first.Length <= 2 && third.Length == 4 && text[third.Start] is '1' or '2') || (first.Length == 4 && third.Length <= 2 && text[first.Start] is '1' or '2'));
    }

    private bool IsNumber(ReadOnlySpan<char> digits, ReadOnlySpan<int> lengths, bool plus, bool open, char afterFirst)
    {
        if (plus)
        {
            return digits[0] != '0' && digits.Length is >= 8 and <= 16;
        }

        // No national number is shorter. 0.25 0.50 are decimal numbers.
        if (digits.Length < 9)
        {
            return false;
        }

        if (lengths[0] == 1 && digits[0] == '0' && afterFirst is '.' or ',')
        {
            return false;
        }

        if (digits.Length >= 11 && digits.StartsWith("00", StringComparison.Ordinal) && digits[2] != '0' && !open)
        {
            return true;
        }

        return (Has("US") && IsUnitedStates(digits, lengths))
            || (Has("GB") && digits[0] == '0' && digits[1] is not ('0' or '4' or '6') && digits.Length is 10 or 11 && lengths.Length <= 4)
            || (Has("DE") && IsGerman(digits, lengths))
            || (Has("FR") && IsFrench(digits, lengths))
            || (Has("IN") && IsIndian(digits, lengths))
            || (Has("JP") && digits[0] == '0' && digits[1] != '0' && digits.Length is 10 or 11 && (lengths.Length == 1 || (lengths.Length == 3 && lengths[2] == 4)))
            || (Has("BR") && IsBrazilian(digits, lengths));
    }

    private bool Has(string region)
    {
        return _regions.Contains(region);
    }

    // The numbering plan of North America: 3-3-4, with or without the 1; neither the area nor the exchange starts with 0 or 1.
    private static bool IsUnitedStates(ReadOnlySpan<char> digits, ReadOnlySpan<int> lengths)
    {
        if (digits.Length == 11 && digits[0] == '1' && lengths[0] == 1)
        {
            digits = digits[1..];
            lengths = lengths[1..];
        }

        return digits.Length == 10 && digits[0] >= '2' && digits[3] >= '2' && lengths is [3, 3, 4] or [3, 7];
    }

    private static bool IsGerman(ReadOnlySpan<char> digits, ReadOnlySpan<int> lengths)
    {
        if (digits[0] != '0' || digits[1] == '0' || digits.Length is < 9 or > 13)
        {
            return false;
        }

        // The area code has three to five digits with its 0, those of mobile numbers four or five.
        return lengths.Length == 1 ? digits.Length >= 10 : lengths[0] is >= 3 and <= 6 && lengths.Length <= 5;
    }

    private static bool IsFrench(ReadOnlySpan<char> digits, ReadOnlySpan<int> lengths)
    {
        return digits.Length == 10 && digits[0] == '0' && digits[1] != '0' && lengths is [10] or [2, 2, 2, 2, 2];
    }

    private static bool IsIndian(ReadOnlySpan<char> digits, ReadOnlySpan<int> lengths)
    {
        if (digits.Length == 11 && digits[0] == '0' && digits[1] != '0')
        {
            return lengths.Length <= 3;
        }

        return digits.Length == 10 && digits[0] >= '6' && lengths is [5, 5] or [3, 3, 4] or [4, 3, 3];
    }

    // The area code of two digits, then eight digits, or nine for a mobile number, which starts with 9.
    private static bool IsBrazilian(ReadOnlySpan<char> digits, ReadOnlySpan<int> lengths)
    {
        if (digits[0] == '0' && lengths[0] == 3)
        {
            return digits.Length is 11 or 12 && lengths is [3, 4, 4] or [3, 5, 4];
        }

        return digits[0] != '0' && digits[1] != '0' && ((digits.Length == 10 && lengths is [2, 4, 4]) || (digits.Length == 11 && digits[2] == '9' && lengths is [2, 5, 4] or [2, 1, 4, 4]));
    }
}
