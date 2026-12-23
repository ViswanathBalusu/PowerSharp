// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Net;
using System.Threading;

namespace PowerSharp.Privacy.Detectors;

/// <summary>Finds IPv4 addresses of four parts and IPv6 addresses: candidates are cut out by their characters and checked with <see cref="IPAddress.TryParse(ReadOnlySpan{char}, out IPAddress?)"/>.</summary>
internal sealed class IpAddressDetector : IPiiDetector
{
    // The longest IPv6 address with an IPv4 tail.
    private const int MaxLength = 45;

    public IReadOnlyList<PiiMatch> Detect(string text, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(text);
        List<PiiMatch>? found = null;
        int i = 0;
        while (i < text.Length)
        {
            if (!IsPart(text[i]))
            {
                i++;
                continue;
            }

            int start = i;
            int colons = 0;
            int dots = 0;
            while (i < text.Length && IsPart(text[i]))
            {
                colons += text[i] == ':' ? 1 : 0;
                dots += text[i] == '.' ? 1 : 0;
                i++;
            }

            if (colons == 0 && dots < 3)
            {
                continue;
            }

            cancellationToken.ThrowIfCancellationRequested();
            if (Match(text, start, i, colons) is { } match)
            {
                (found ??= []).Add(match);
            }
        }

        return found ?? (IReadOnlyList<PiiMatch>)[];
    }

    private static PiiMatch? Match(string text, int start, int end, int colons)
    {
        // A sentence can end behind the address, and a label or a port can stand next to it.
        while (end > start && text[end - 1] == '.')
        {
            end--;
        }

        if (colons >= 2)
        {
            int last = end;
            if (text[last - 1] == ':' && (last - start < 2 || text[last - 2] != ':'))
            {
                last--;
            }

            int first = start;
            if (text[first] == ':' && last - first > 1 && text[first + 1] != ':')
            {
                first++;
            }

            if (last - first is >= 3 and <= MaxLength && IsFree(text, first, last)
                && text.AsSpan(first, last - first).Contains(':') && IPAddress.TryParse(text.AsSpan(first, last - first), out _))
            {
                return new PiiMatch(PiiCategories.IpAddress, first, last - first);
            }
        }

        // 192.0.2.1:8080, and "Host:192.0.2.1".
        foreach (Range range in text.AsSpan(start, end - start).Split(':'))
        {
            (int offset, int length) = range.GetOffsetAndLength(end - start);
            int first = start + offset;
            if (length is >= 7 and <= 15 && IsFour(text.AsSpan(first, length)) && IsFree(text, first, first + length) && IPAddress.TryParse(text.AsSpan(first, length), out _))
            {
                return new PiiMatch(PiiCategories.IpAddress, first, length);
            }
        }

        return null;
    }

    private static bool IsFour(ReadOnlySpan<char> text)
    {
        int parts = 0;
        int digits = 0;
        foreach (char c in text)
        {
            if (c == '.')
            {
                if (digits is 0 or > 3)
                {
                    return false;
                }

                parts++;
                digits = 0;
            }
            else if (char.IsAsciiDigit(c))
            {
                digits++;
            }
            else
            {
                return false;
            }
        }

        return parts == 3 && digits is >= 1 and <= 3;
    }

    // Not inside a word such as v1.2.3.4, package-1.2.3.4 or 1.2.3.4.zip.
    private static bool IsFree(string text, int start, int end)
    {
        if (start > 0)
        {
            char before = text[start - 1];
            if (char.IsLetterOrDigit(before) || before is '_' or '.' || (before == '-' && start > 1 && char.IsLetter(text[start - 2])))
            {
                return false;
            }
        }

        if (end >= text.Length)
        {
            return true;
        }

        char after = text[end];
        return !char.IsLetterOrDigit(after) && after != '_' && !(after is '.' or '-' && end + 1 < text.Length && char.IsLetter(text[end + 1]));
    }

    private static bool IsPart(char c)
    {
        return char.IsAsciiHexDigit(c) || c is ':' or '.';
    }
}
