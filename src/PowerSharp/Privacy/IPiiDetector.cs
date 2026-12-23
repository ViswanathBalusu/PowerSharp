// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Primitives;

namespace PowerSharp.Privacy;

/// <summary>Finds one or more kinds of personal data in a text (FR-ENH-083, FR-ENH-085). The built-in detectors are rules; a package such as <c>PowerSharp.Ai</c> can add its own through <see cref="RedactionOptions.Detectors"/>.</summary>
/// <remarks>What a detector finds is reported under the rules of FR-ENH-901: category, count and place, never the text. Exceptions of a detector reach the caller, so their messages must not quote the text.</remarks>
public interface IPiiDetector
{
    /// <summary>Gets ready for the texts that <see cref="Detect"/> is asked about next, for a detector that works in batches or over a network. Only the asynchronous methods of <see cref="Redactor"/> call it.</summary>
    /// <param name="texts">The distinct texts.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>The task.</returns>
    ValueTask PrepareAsync(IReadOnlyList<string> texts, CancellationToken cancellationToken)
    {
        return ValueTask.CompletedTask;
    }

    /// <summary>Finds the matches in a text.</summary>
    /// <param name="text">The text.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>The matches, in any order.</returns>
    IReadOnlyList<PiiMatch> Detect(string text, CancellationToken cancellationToken);
}

/// <summary>A place in a text that holds personal data.</summary>
/// <param name="Category">The kind of data as an identifier, for example <c>emailAddress</c>: 1 to 64 ASCII letters, digits, <c>-</c> and <c>_</c>, starting with a letter. Another value is reported as <see cref="PiiCategories.Other"/>.</param>
/// <param name="Start">The index of the first UTF-16 code unit.</param>
/// <param name="Length">The number of UTF-16 code units.</param>
public readonly record struct PiiMatch(string Category, int Start, int Length);

/// <summary>The category names of the built-in detectors.</summary>
public static class PiiCategories
{
    /// <summary>An e-mail address.</summary>
    public const string EmailAddress = "emailAddress";

    /// <summary>A phone number.</summary>
    public const string PhoneNumber = "phoneNumber";

    /// <summary>A payment card number.</summary>
    public const string PaymentCardNumber = "paymentCardNumber";

    /// <summary>An International Bank Account Number.</summary>
    public const string Iban = "iban";

    /// <summary>An IPv4 or IPv6 address.</summary>
    public const string IpAddress = "ipAddress";

    /// <summary>What a detector found under a name that is no identifier.</summary>
    public const string Other = "other";

    /// <summary>Tells whether a name can be a category.</summary>
    /// <param name="name">The name.</param>
    /// <returns><see langword="true"/> when it is an identifier.</returns>
    public static bool IsValidName(string? name)
    {
        if (string.IsNullOrEmpty(name) || name.Length > 64 || !char.IsAsciiLetter(name[0]))
        {
            return false;
        }

        foreach (char c in name)
        {
            if (!char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_'))
            {
                return false;
            }
        }

        return true;
    }
}
