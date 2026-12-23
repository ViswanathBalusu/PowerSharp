// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Primitives;

namespace PowerSharp.RichText;

/// <summary>What <see cref="Paragraph.ApplyTypography"/> corrects (FR-TXT-249). Nothing is on by default.</summary>
public sealed record TypographyOptions : OptionsBase
{
    /// <summary>Gets the default options, which change nothing.</summary>
    public static TypographyOptions Default { get; } = new();

    /// <summary>Gets a value indicating whether straight quotation marks become those of the language of the run, and straight apostrophes U+2019. Marks of inches, feet, minutes and seconds after a digit stay.</summary>
    public bool Quotes { get; init; }

    /// <summary>Gets a value indicating whether two hyphens become an en dash. Longer rows, arrows such as <c>--&gt;</c> and command line options such as <c>--help</c> stay.</summary>
    public bool Dashes { get; init; }

    /// <summary>Gets a value indicating whether three full stops become an ellipsis. Longer rows stay.</summary>
    public bool Ellipsis { get; init; }

    /// <summary>
    /// Gets a value indicating whether French text gets a narrow no-break space (U+202F) before <c>:</c>, <c>;</c>, <c>!</c> and <c>?</c>, in place of a space that is there, and inside the guillemets that
    /// <see cref="Quotes"/> writes. Times, addresses and other signs inside a word stay.
    /// </summary>
    public bool FrenchSpacing { get; init; }

    /// <inheritdoc/>
    public override void Validate()
    {
    }
}

/// <summary>The kinds of typographic corrections.</summary>
public enum TypographyCategory
{
    /// <summary>A quotation mark.</summary>
    Quote,

    /// <summary>An apostrophe.</summary>
    Apostrophe,

    /// <summary>A dash.</summary>
    Dash,

    /// <summary>An ellipsis.</summary>
    Ellipsis,

    /// <summary>A French space before a punctuation mark.</summary>
    FrenchSpacing,
}

/// <summary>One typographic correction.</summary>
/// <param name="Category">The kind of correction.</param>
/// <param name="Paragraph">The paragraph.</param>
/// <param name="Offset">Where <paramref name="After"/> starts in the text of the paragraph (<see cref="AgentText"/>) once all corrections are made, in UTF-16 code units.</param>
/// <param name="Before">The text that was there; empty for a space that was put in.</param>
/// <param name="After">The text that is there now.</param>
public sealed record TypographyChange(TypographyCategory Category, Paragraph Paragraph, int Offset, string Before, string After);

/// <summary>What the typographic correction did.</summary>
/// <param name="Changes">Every correction, in the order of the text.</param>
public sealed record TypographyResult(IReadOnlyList<TypographyChange> Changes);
