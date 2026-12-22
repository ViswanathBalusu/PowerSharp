// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Collections.Immutable;
using PowerSharp.Primitives;

namespace PowerSharp.RichText;

/// <summary>
/// A change of paragraph properties (spec 11 section 3.4, FR-TXT-242): a member that is <see langword="null"/> leaves the value as it is, and
/// <see cref="Clear"/> names the declared values to remove, so that they inherit again. A property that is both cleared and given a value gets
/// the value.
/// </summary>
public sealed record ParagraphFormatPatch
{
    /// <summary>Gets the outline level, 0 to 8.</summary>
    public int? Level { get; init; }

    /// <summary>Gets the left margin.</summary>
    public Length? MarginLeft { get; init; }

    /// <summary>Gets the right margin.</summary>
    public Length? MarginRight { get; init; }

    /// <summary>Gets the indent of the first line.</summary>
    public Length? Indent { get; init; }

    /// <summary>Gets the alignment.</summary>
    public TextAlignment? Alignment { get; init; }

    /// <summary>Gets the default tab size.</summary>
    public Length? DefaultTabSize { get; init; }

    /// <summary>Gets the right-to-left flag.</summary>
    public bool? RightToLeft { get; init; }

    /// <summary>Gets the East Asian line break flag.</summary>
    public bool? EastAsianLineBreak { get; init; }

    /// <summary>Gets the Latin line break flag.</summary>
    public bool? LatinLineBreak { get; init; }

    /// <summary>Gets the hanging punctuation flag.</summary>
    public bool? HangingPunctuation { get; init; }

    /// <summary>Gets the font alignment.</summary>
    public FontAlignment? FontAlignment { get; init; }

    /// <summary>Gets the line spacing.</summary>
    public TextSpacing? LineSpacing { get; init; }

    /// <summary>Gets the space before the paragraph.</summary>
    public TextSpacing? SpaceBefore { get; init; }

    /// <summary>Gets the space after the paragraph.</summary>
    public TextSpacing? SpaceAfter { get; init; }

    /// <summary>Gets the tab stops, which replace the declared list.</summary>
    public IReadOnlyList<TabStop>? TabStops { get; init; }

    /// <summary>Gets the bullet.</summary>
    public Bullet? Bullet { get; init; }

    /// <summary>Gets the bullet color.</summary>
    public BulletColor? BulletColor { get; init; }

    /// <summary>Gets the bullet size.</summary>
    public BulletSize? BulletSize { get; init; }

    /// <summary>Gets the bullet font.</summary>
    public BulletTypeface? BulletFont { get; init; }

    /// <summary>Gets the properties whose declared values are removed.</summary>
    public IReadOnlySet<ParagraphProperty> Clear { get; init; } = ImmutableHashSet<ParagraphProperty>.Empty;
}
