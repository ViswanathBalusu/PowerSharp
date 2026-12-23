// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using PowerSharp.Primitives;
using PowerSharp.Privacy.Detectors;
using PowerSharp.Sanitization;
using PowerSharp.SmartArt;

namespace PowerSharp.Privacy;

/// <summary>A pattern of the caller for <see cref="RedactionOptions.Patterns"/>.</summary>
/// <param name="Name">The category that its matches are reported under: an identifier as <see cref="PiiCategories.IsValidName"/> checks it. It appears in reports, so it must not hold personal data.</param>
/// <param name="Pattern">A .NET regular expression that <see cref="RegexOptions.NonBacktracking"/> accepts: no backreferences, no lookarounds and no atomic groups. It is matched culture-invariant and with case; <c>(?i)</c> ignores the case.</param>
public sealed record PiiPattern(string Name, string Pattern)
{
    /// <summary>Gives the name; the pattern can itself name a person.</summary>
    /// <returns>The name.</returns>
    public override string ToString()
    {
        return "PiiPattern " + Name;
    }
}

/// <summary>What <see cref="Redactor"/> looks for and what it writes in its place (FR-ENH-083, FR-ENH-084).</summary>
public sealed record RedactionOptions : OptionsBase
{
    /// <summary>The character that the default mask repeats: U+2588 FULL BLOCK.</summary>
    public const char DefaultMaskCharacter = '\u2588';

    /// <summary>The regions whose national phone numbers are looked for by default.</summary>
    public static IReadOnlyList<string> DefaultPhoneRegions => PhoneDetector.KnownRegions;

    /// <summary>Gets the built-in detectors to use. Default: all.</summary>
    public IReadOnlyList<PiiKind> Kinds { get; init; } = Array.AsReadOnly(Enum.GetValues<PiiKind>());

    /// <summary>Gets the ISO 3166-1 codes of the regions whose national phone numbers are looked for, out of <see cref="DefaultPhoneRegions"/>. Numbers with <c>+</c> or <c>00</c> are always found.</summary>
    public IReadOnlyList<string> PhoneRegions { get; init; } = DefaultPhoneRegions;

    /// <summary>Gets further patterns. Default: none.</summary>
    public IReadOnlyList<PiiPattern> Patterns { get; init; } = [];

    /// <summary>Gets further detectors, for example one with a model. Default: none.</summary>
    public IReadOnlyList<IPiiDetector> Detectors { get; init; } = [];

    /// <summary>Gets the text that takes the place of a match, or <see langword="null"/> for <see cref="DefaultMaskCharacter"/> repeated to the length of the match. In the address of a link, which allows only some characters, it is always <c>redacted</c>.</summary>
    public string? Mask { get; init; }

    /// <summary>Gets the service that makes the drawing of a SmartArt diagram anew after its text was masked. Without it the drawing is removed, and PowerPoint makes a new one when it opens the file.</summary>
    public ISmartArtLayoutService? SmartArtLayout { get; init; }

    /// <summary>Gets whether the presentation is written to memory as PPTX after the masking and every part of that package is searched, also inside embedded packages. Default: <see langword="true"/>. Without it the report cannot name what the file still holds.</summary>
    public bool VerifySavedFile { get; init; } = true;

    /// <inheritdoc/>
    public override void Validate()
    {
        RequireNotNull(Kinds, nameof(Kinds));
        RequireNotNull(PhoneRegions, nameof(PhoneRegions));
        RequireNotNull(Patterns, nameof(Patterns));
        RequireNotNull(Detectors, nameof(Detectors));
        if (Kinds.Count == 0 && Patterns.Count == 0 && Detectors.Count == 0)
        {
            ThrowInvalid(nameof(Kinds), "Give at least one kind, pattern or detector.");
        }

        foreach (PiiKind kind in Kinds)
        {
            if (!Enum.IsDefined(kind))
            {
                ThrowInvalid(nameof(Kinds), FormattableString.Invariant($"The value {(int)kind} is not a member of PiiKind."));
            }
        }

        foreach (string region in PhoneRegions)
        {
            if (region is null || !PhoneDetector.KnownRegions.Contains(region, StringComparer.OrdinalIgnoreCase))
            {
                ThrowInvalid(nameof(PhoneRegions), "The national formats are known for " + string.Join(", ", PhoneDetector.KnownRegions) + ".");
            }
        }

        foreach (IPiiDetector detector in Detectors)
        {
            RequireNotNull(detector, nameof(Detectors));
        }

        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (PiiPattern pattern in Patterns)
        {
            RequireNotNull(pattern, nameof(Patterns));
            Check(pattern, names);
        }
    }

    // The messages name the pattern and never quote it.
    private static void Check(PiiPattern pattern, HashSet<string> names)
    {
        if (!PiiCategories.IsValidName(pattern.Name))
        {
            ThrowInvalid(nameof(Patterns), "The name of a pattern must have 1 to 64 ASCII letters, digits, '-' and '_' and start with a letter.");
        }

        if (!names.Add(pattern.Name))
        {
            ThrowInvalid(nameof(Patterns), "Two patterns have the name '" + pattern.Name + "'.");
        }

        if (string.IsNullOrEmpty(pattern.Pattern))
        {
            ThrowInvalid(nameof(Patterns), "The pattern '" + pattern.Name + "' is empty.");
        }

        try
        {
            _ = CustomPatternDetector.Create(pattern);
        }
        catch (RegexParseException exception)
        {
            ThrowInvalid(nameof(Patterns), FormattableString.Invariant($"The pattern '{pattern.Name}' is not a regular expression: {exception.Error} at offset {exception.Offset}."));
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException)
        {
            ThrowInvalid(nameof(Patterns), "The pattern '" + pattern.Name + "' cannot run without backtracking: backreferences, lookarounds and atomic groups are not supported.");
        }
    }
}
