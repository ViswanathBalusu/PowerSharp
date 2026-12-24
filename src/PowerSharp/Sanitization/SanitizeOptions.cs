// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Resources;

namespace PowerSharp.Sanitization;

/// <summary>A kind of personal data that the built-in detectors find (spec 40 FR-ENH-083).</summary>
public enum PiiKind
{
    /// <summary>E-mail addresses.</summary>
    EmailAddress = 0,

    /// <summary>Phone numbers, E.164 and common national formats.</summary>
    PhoneNumber = 1,

    /// <summary>Payment card numbers that pass the Luhn check.</summary>
    PaymentCardNumber = 2,

    /// <summary>IBANs that pass their checksum.</summary>
    Iban = 3,

    /// <summary>IP addresses.</summary>
    IpAddress = 4,
}

/// <summary>What <see cref="SanitizeCategory.PiiRedaction"/> looks for and what it writes instead (spec 40 FR-ENH-083, FR-ENH-084).</summary>
public sealed record PiiRedactionOptions : OptionsBase
{
    /// <summary>The default of <see cref="Mask"/>.</summary>
    public const string DefaultMask = "[redacted]";

    /// <summary>Gets the built-in kinds to find; all unless given.</summary>
    public IReadOnlyList<PiiKind> Kinds { get; init; } = Array.AsReadOnly(Enum.GetValues<PiiKind>());

    /// <summary>Gets further regular expressions to find. They run without backtracking, so backreferences and lookarounds are not allowed.</summary>
    public IReadOnlyList<string> Patterns { get; init; } = [];

    /// <summary>Gets the text that replaces each match; empty removes it.</summary>
    public string Mask { get; init; } = DefaultMask;

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">
    /// A list or <see cref="Mask"/> is <see langword="null"/>, a kind is undefined, a pattern is empty, not a regular expression or needs
    /// backtracking, or nothing is looked for.
    /// </exception>
    public override void Validate()
    {
        RequireNotNull(Kinds, nameof(Kinds));
        RequireNotNull(Patterns, nameof(Patterns));
        RequireNotNull(Mask, nameof(Mask));
        if (Kinds.Count == 0 && Patterns.Count == 0)
        {
            ThrowInvalid(nameof(Kinds), "Give at least one kind or pattern.");
        }

        foreach (PiiKind kind in Kinds)
        {
            if (!Enum.IsDefined(kind))
            {
                ThrowInvalid(nameof(Kinds), FormattableString.Invariant($"The value {(int)kind} is not a member of PiiKind."));
            }
        }

        foreach (string pattern in Patterns)
        {
            if (string.IsNullOrEmpty(pattern))
            {
                ThrowInvalid(nameof(Patterns), "A pattern must not be null or empty.");
            }

            try
            {
                _ = new Regex(pattern, RegexOptions.NonBacktracking | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(200));
            }
            catch (Exception exception) when (exception is ArgumentException or NotSupportedException)
            {
                ThrowInvalid(nameof(Patterns), "A pattern is not a regular expression that runs without backtracking: " + exception.Message);
            }
        }
    }
}

/// <summary>What <c>Sanitize</c> removes (spec 40 FR-ENH-082): exactly the selected categories, and nothing when none is selected.</summary>
public sealed record SanitizeOptions : OptionsBase
{
    /// <summary>Gets the categories to remove. The order does not matter and a repeat counts once.</summary>
    public IReadOnlyList<SanitizeCategory> Categories { get; init; } = [];

    /// <summary>Gets what is redacted and the mask; it takes effect only when <see cref="Categories"/> has <see cref="SanitizeCategory.PiiRedaction"/>.</summary>
    public PiiRedactionOptions PiiRedaction { get; init; } = new();

    /// <summary>
    /// Gets the resolver that <see cref="SanitizeCategory.ExternalLinks"/> embeds linked pictures with, so that they are inside the file, or <see langword="null"/> (the default)
    /// to remove the links. PowerSharp itself never opens a link.
    /// </summary>
    public IResourceResolver? LinkResolver { get; init; }

    /// <summary>
    /// Gets a value indicating whether the presentation is saved to memory after the removals to check that no relationship leads nowhere and no part is left over (FR-ENH-402).
    /// The default is <see langword="true"/>.
    /// </summary>
    public bool VerifySavedFile { get; init; } = true;

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">
    /// <see cref="Categories"/> is <see langword="null"/>, empty or has a value that is no member of <see cref="SanitizeCategory"/>, or
    /// <see cref="PiiRedaction"/> is <see langword="null"/> or, when selected, invalid.
    /// </exception>
    public override void Validate()
    {
        RequireNotNull(Categories, nameof(Categories));
        RequireNotNull(PiiRedaction, nameof(PiiRedaction));
        if (Categories.Count == 0)
        {
            ThrowInvalid(nameof(Categories), "The list must select at least one category.");
        }

        bool redacts = false;
        foreach (SanitizeCategory category in Categories)
        {
            if (!Enum.IsDefined(category))
            {
                ThrowInvalid(nameof(Categories), FormattableString.Invariant($"The value {(int)category} is not a member of SanitizeCategory."));
            }

            redacts |= category == SanitizeCategory.PiiRedaction;
        }

        if (redacts)
        {
            PiiRedaction.Validate();
        }
    }
}
