// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace PowerSharp.Ai;

/// <summary>
/// Finds e-mail addresses, phone numbers, numbers of payment cards and, by patterns of the caller, numbers of identity documents (FR-AIS-203, T39.14.04). It finds what looks like one of these;
/// names, addresses and secrets in sentences stay.
/// </summary>
public sealed partial class PatternRedactor : IRedactor
{
    private readonly (string Kind, Regex Pattern)[] _own;

    /// <summary>Initializes a redactor.</summary>
    /// <param name="idPatterns">
    /// Regular expressions for numbers that a country or a company gives to people, by kind, for example <c>TAX_ID</c>. A kind has capital letters, digits and underscores. The expressions run
    /// without backtracking, so they cannot have back references or look around.
    /// </param>
    /// <exception cref="ArgumentException">A kind or an expression is invalid.</exception>
    public PatternRedactor(IReadOnlyDictionary<string, string>? idPatterns = null)
    {
        _own = idPatterns is null ? [] : [.. idPatterns.OrderBy(static item => item.Key, StringComparer.Ordinal).Select(static item => (item.Key, Create(item.Key, item.Value)))];
    }

    /// <inheritdoc/>
    public IReadOnlyList<RedactionMatch> Find(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var found = new List<RedactionMatch>();
        foreach ((string kind, Regex pattern) in _own)
        {
            Add(pattern, kind, static _ => true);
        }

        Add(Email(), "EMAIL", static _ => true);
        Add(Card(), "CARD", IsCard);
        Add(Phone(), "PHONE", static value => value.Count(char.IsAsciiDigit) is >= 7 and <= 15);
        return found;

        void Add(Regex pattern, string kind, Func<string, bool> check)
        {
            foreach (ValueMatch match in pattern.EnumerateMatches(text))
            {
                if (match.Length > 0 && check(text.Substring(match.Index, match.Length)))
                {
                    found.Add(new RedactionMatch(match.Index, match.Length, kind));
                }
            }
        }
    }

    // The check digit of ISO/IEC 7812-1, which nine of ten other numbers fail.
    private static bool IsCard(string value)
    {
        int sum = 0;
        int count = 0;
        for (int i = value.Length - 1; i >= 0; i--)
        {
            if (char.IsAsciiDigit(value[i]))
            {
                int digit = value[i] - '0';
                digit = count++ % 2 == 0 ? digit : digit * 2;
                sum += digit > 9 ? digit - 9 : digit;
            }
        }

        return count is >= 13 and <= 19 && sum > 0 && sum % 10 == 0;
    }

    private static Regex Create(string kind, string pattern)
    {
        RedactionMap.RequireKind(kind);
        ArgumentNullException.ThrowIfNull(pattern);
        try
        {
            return new Regex(pattern, RegexOptions.NonBacktracking | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
        }
        catch (NotSupportedException exception)
        {
            throw new ArgumentException("The expression for " + kind + " needs backtracking.", nameof(pattern), exception);
        }
    }

    [GeneratedRegex(@"[\p{L}\p{N}_%+-]+(?:\.[\p{L}\p{N}_%+-]+)*@[\p{L}\p{N}-]+(?:\.[\p{L}\p{N}-]+)+", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex Email();

    [GeneratedRegex(@"(?<![0-9])[0-9](?:[ \u00A0-]?[0-9]){12,18}(?![0-9])", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex Card();

    // With a country code, with an area code that begins with zero or stands in parentheses, or as three, three and four digits. Other numbers are more often figures than phones.
    [GeneratedRegex(
        @"(?<![\p{L}0-9.,+])(?:\+[0-9]{1,3}[ \u00A0./-]?(?:\([0-9]{1,4}\))?|\(0?[0-9]{2,4}\)|0[0-9]{1,4}[ \u00A0/-])[ \u00A0/-]?[0-9]{2,}(?:[ \u00A0./-]?[0-9]{2,}){0,5}(?![0-9])|(?<![0-9.,-])[2-9][0-9]{2}[ .-][0-9]{3}[ .-][0-9]{4}(?![0-9])",
        RegexOptions.CultureInvariant,
        1000)]
    private static partial Regex Phone();
}
