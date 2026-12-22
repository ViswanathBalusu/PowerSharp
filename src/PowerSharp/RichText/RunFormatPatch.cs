// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Collections.Immutable;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Values;

namespace PowerSharp.RichText;

/// <summary>
/// A change of run properties (spec 11 section 3.4, FR-TXT-235): a member that is <see langword="null"/> leaves the value as it is, and
/// <see cref="Clear"/> names the declared values to remove, so that they inherit again. A property that is both cleared and given a value gets the value.
/// </summary>
public sealed record RunFormatPatch
{
    /// <summary>Gets the font size.</summary>
    public Length? Size { get; init; }

    /// <summary>Gets the bold flag.</summary>
    public bool? Bold { get; init; }

    /// <summary>Gets the italic flag.</summary>
    public bool? Italic { get; init; }

    /// <summary>Gets the underline style.</summary>
    public TextUnderline? Underline { get; init; }

    /// <summary>Gets the strikethrough.</summary>
    public TextStrike? Strike { get; init; }

    /// <summary>Gets the capitalization.</summary>
    public TextCaps? Caps { get; init; }

    /// <summary>Gets the extra space between characters.</summary>
    public Length? Spacing { get; init; }

    /// <summary>Gets the smallest font size that is kerned.</summary>
    public Length? KerningMinSize { get; init; }

    /// <summary>Gets the baseline shift.</summary>
    public Ratio? Baseline { get; init; }

    /// <summary>Gets the Latin font.</summary>
    public TextFont? Latin { get; init; }

    /// <summary>Gets the East Asian font.</summary>
    public TextFont? EastAsian { get; init; }

    /// <summary>Gets the complex-script font.</summary>
    public TextFont? ComplexScript { get; init; }

    /// <summary>Gets the symbol font.</summary>
    public TextFont? Symbol { get; init; }

    /// <summary>Gets the highlight color.</summary>
    public ColorSpec? Highlight { get; init; }

    /// <summary>Gets the language tag (BCP 47).</summary>
    public string? Language { get; init; }

    /// <summary>Gets the properties whose declared values are removed.</summary>
    public IReadOnlySet<RunProperty> Clear { get; init; } = ImmutableHashSet<RunProperty>.Empty;
}
