// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace PowerSharp.Agents;

/// <summary>
/// Finds questions for passwords, keys, tokens and payment data (FR-AGT-139). It is a net against a model that was talked into such a question, not a proof: the front end shows
/// that the question is from the agent, too. Common words of presentations, such as "key message", pass.
/// </summary>
internal static class SecretPatterns
{
    private static readonly FrozenSet<string> s_formats = FrozenSet.Create(StringComparer.Ordinal, "email", "uri", "date", "time", "date-time");

    // Words that name a secret wherever they stand in the name of a field.
    private static readonly FrozenSet<string> s_words = FrozenSet.Create(
        StringComparer.Ordinal,
        "password", "passwords", "passwd", "pwd", "passphrase", "passcode", "passwort", "kennwort", "secret", "secrets", "credential", "credentials", "token", "tokens",
        "apikey", "apikeys", "cvv", "cvc", "cvv2", "iban", "otp", "totp", "ssn");

    // Pairs of words, written together.
    private static readonly string[] s_pairs =
    [
        "apikey", "accesskey", "privatekey", "secretkey", "encryptionkey", "sshkey", "authkey", "signingkey", "securitykey", "licensekey", "recoverykey", "securitycode",
        "verificationcode", "recoverycode", "creditcard", "debitcard", "cardnumber", "cardno", "bankaccount", "accountnumber", "routingnumber", "sortcode", "pincode", "pinnumber",
        "onetimecode",
    ];

    // Not a generated expression: without backtracking there is no code to generate, and the generated type would build the automaton in its initializer.
    // The time of a match grows with the length of the text only. The limit is far above it, and a question that reached it would fail and not be shown.
    private static readonly Lazy<Regex> s_demand = new(static () => new Regex(
        @"\b(?:your|enter|type|provide|give|send|paste|share|need|tell)\b(?: \w+){0,5} (?:passwords?|passwd|passphrase|passcode|passwort|kennwort|pin|secrets?|credentials?|(?:api|access|private|secret|encryption|ssh|license|recovery) ?keys?|(?:access|api|auth|bearer|session|security)? ?tokens?|(?:security|verification|recovery|one time) codes?|(?:credit|debit) ?cards?|card (?:number|details)|bank account|account number|cvv|cvc|iban|otp|ssn)\b",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(5)));

    internal static bool IsAllowedFormat(string format)
    {
        return s_formats.Contains(format);
    }

    /// <summary>Tells whether the name or the label of a field asks for a secret.</summary>
    internal static bool IsSecretName(string text)
    {
        string[] words = Words(text);
        if (words.Any(s_words.Contains) || words is ["key"] or ["keys"] or [.., "pin"])
        {
            return true;
        }

        for (int i = 0; i < words.Length; i++)
        {
            string pair = i + 1 < words.Length ? words[i] + words[i + 1] : words[i];
            if (s_pairs.Any(secret => pair == secret || pair == secret + "s") || (words[i].Length > 8 && words[i].Contains("password", StringComparison.Ordinal)))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Tells whether a sentence asks the person for a secret. A sentence that is about such a thing, as a slide can be, does not.</summary>
    internal static bool IsDemand(string text)
    {
        return s_demand.Value.IsMatch(string.Join(' ', Words(text)));
    }

    // Lowercase words of letters and digits. camelCase is more than one word.
    private static string[] Words(string text)
    {
        var words = new StringBuilder();
        char before = ' ';
        foreach (char given in text)
        {
            // Full-width forms are the same letters, and what nobody sees cannot part a word. String.Normalize is not used: what it does depends on the machine.
            char c = given is >= '\uFF01' and <= '\uFF5E' ? (char)(given - 0xFEE0) : given;
            if (char.GetUnicodeCategory(c) is UnicodeCategory.Format or UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            if (char.IsUpper(c) && char.IsLower(before))
            {
                _ = words.Append(' ');
            }

            _ = words.Append(char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : ' ');
            before = c;
        }

        return words.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries);
    }
}
