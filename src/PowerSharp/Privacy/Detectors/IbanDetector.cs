// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;

namespace PowerSharp.Privacy.Detectors;

/// <summary>Finds IBANs (ISO 13616): a country of the registry, the length of that country and check digits that pass ISO/IEC 7064 MOD 97-10. Single spaces or hyphens between the characters are allowed.</summary>
internal sealed class IbanDetector : IPiiDetector
{
    public IReadOnlyList<PiiMatch> Detect(string text, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(text);
        List<PiiMatch>? found = null;
        for (int i = 0; i + 15 <= text.Length; i++)
        {
            if (!char.IsAsciiLetter(text[i]) || (i > 0 && (char.IsLetterOrDigit(text[i - 1]) || text[i - 1] == '_')) || !char.IsAsciiDigit(text[i + 2]))
            {
                continue;
            }

            int length = IbanCountryLengths.Get(text[i], text[i + 1]);
            if (length == 0)
            {
                continue;
            }

            cancellationToken.ThrowIfCancellationRequested();
            int end = FindEnd(text, i, length);
            if (end > 0)
            {
                (found ??= []).Add(new PiiMatch(PiiCategories.Iban, i, end - i));
                i = end - 1;
            }
        }

        return found ?? (IReadOnlyList<PiiMatch>)[];
    }

    private static int FindEnd(string text, int start, int length)
    {
        Span<char> compact = stackalloc char[length];
        int count = 0;
        int i = start;
        for (; i < text.Length && count < length; i++)
        {
            char c = text[i];
            if (char.IsAsciiLetterOrDigit(c))
            {
                compact[count++] = char.ToUpperInvariant(c);
            }
            else if (!(DigitGroups.IsSpace(c) || DigitGroups.IsDash(c)) || !char.IsAsciiLetterOrDigit(text[i - 1]))
            {
                return -1;
            }
        }

        return count == length && (i == text.Length || !(char.IsLetterOrDigit(text[i]) || text[i] == '_')) && PassesCheck(compact) ? i : -1;
    }

    // The first four characters go to the end, letters count from A = 10, and the number leaves the rest 1 when divided by 97.
    private static bool PassesCheck(ReadOnlySpan<char> iban)
    {
        int rest = 0;
        for (int i = 0; i < iban.Length; i++)
        {
            char c = iban[(i + 4) % iban.Length];
            rest = char.IsAsciiDigit(c) ? ((rest * 10) + (c - '0')) % 97 : ((rest * 100) + (c - 'A' + 10)) % 97;
        }

        return rest == 1 && char.IsAsciiDigit(iban[2]) && char.IsAsciiDigit(iban[3]);
    }
}
