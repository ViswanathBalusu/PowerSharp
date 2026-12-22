// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.RichText;

/// <summary>
/// The formatting that a run, field, line break or paragraph end has after inheritance (spec 11 section 6.1.2, FR-TXT-131). <c>GetEffective</c> of the item returns it.
/// </summary>
/// <remarks>
/// <para>
/// A property comes from the item itself, the default run properties of its paragraph (<c>a:pPr/a:defRPr</c>), the list style of the text body, the style of the table, the list styles of the layout and master placeholders, the font reference of the shape
/// style, the text style of the master or the default text style of the presentation, whichever declares it first, else from the built-in defaults. Fill, outline and effects are taken as
/// a whole. Colors are not resolved. On a run or field with a click hyperlink, <see cref="Fill"/> and <see cref="Underline"/> are those of the link (spec 11 section 6.10).
/// </para>
/// <para>The object is an immutable snapshot and may be shared between threads; two snapshots with the same values are equal.</para>
/// </remarks>
public sealed record EffectiveRunProperties
{
    private readonly ExplanationSource _source;

    internal EffectiveRunProperties(TextQuery query)
    {
        _source = new ExplanationSource(query);
    }

    /// <summary>Gets the font size; 18 pt by default.</summary>
    public Length Size { get; internal init; }

    /// <summary>Gets a value indicating whether the text is bold.</summary>
    public bool Bold { get; internal init; }

    /// <summary>Gets a value indicating whether the text is italic.</summary>
    public bool Italic { get; internal init; }

    /// <summary>Gets the underline style.</summary>
    public TextUnderline Underline { get; internal init; }

    /// <summary>Gets the strike-through.</summary>
    public TextStrike Strike { get; internal init; }

    /// <summary>Gets the capitalization.</summary>
    public TextCaps Caps { get; internal init; }

    /// <summary>Gets the space added between characters.</summary>
    public Length Spacing { get; internal init; }

    /// <summary>Gets the font size from which kerning applies; 0 turns kerning off.</summary>
    public Length KerningMinSize { get; internal init; }

    /// <summary>Gets the baseline offset: positive for superscript, negative for subscript.</summary>
    public Ratio Baseline { get; internal init; }

    /// <summary>Gets the BCP 47 language tag; <see cref="TextOptions.DefaultLanguage"/> when no level declares one.</summary>
    public string Language { get; internal init; } = null!;

    /// <summary>Gets the alternate language, or <see langword="null"/>.</summary>
    public string? AlternateLanguage { get; internal init; }

    /// <summary>Gets the font of Latin text.</summary>
    public ResolvedTextFont Latin { get; internal init; } = null!;

    /// <summary>Gets the font of East Asian text.</summary>
    public ResolvedTextFont EastAsian { get; internal init; } = null!;

    /// <summary>Gets the font of complex-script text.</summary>
    public ResolvedTextFont ComplexScript { get; internal init; } = null!;

    /// <summary>Gets the font of symbols, or <see langword="null"/>.</summary>
    public ResolvedTextFont? Symbol { get; internal init; }

    /// <summary>Gets the fill; the theme color <c>tx1</c> by default. A picture fill is not resolved yet and counts as not declared.</summary>
    public Fill Fill { get; internal init; } = null!;

    /// <summary>Gets the outline, or <see langword="null"/>.</summary>
    public LineProperties? Outline { get; internal init; }

    /// <summary>Gets the effects, or <see langword="null"/>.</summary>
    public EffectProperties? Effects { get; internal init; }

    /// <summary>Gets the highlight color, or <see langword="null"/>.</summary>
    public ColorSpec? Highlight { get; internal init; }

    /// <summary>Gets the line of the underline.</summary>
    public UnderlineLine UnderlineLine { get; internal init; } = null!;

    /// <summary>Gets the fill of the underline.</summary>
    public UnderlineFill UnderlineFill { get; internal init; } = null!;

    /// <summary>Gets the hyperlink followed on a click, or <see langword="null"/>. It is never inherited.</summary>
    public Hyperlink? ClickHyperlink { get; internal init; }

    /// <summary>Gets the hyperlink followed when the pointer is over the text, or <see langword="null"/>. It is never inherited.</summary>
    public Hyperlink? HoverHyperlink { get; internal init; }

    /// <summary>Gets a value indicating whether the text runs from right to left.</summary>
    public bool RightToLeft { get; internal init; }

    /// <summary>Gets a value indicating whether numbers are horizontal in vertical text.</summary>
    public bool Kumimoji { get; internal init; }

    /// <summary>Gets a value indicating whether all glyphs get the same height.</summary>
    public bool NormalizeHeight { get; internal init; }

    /// <summary>Gets a value indicating whether the text is not checked for errors.</summary>
    public bool NoProof { get; internal init; }

    // Set when a click hyperlink decides Fill and Underline (HyperlinkAppearance).
    internal bool HasHyperlinkAppearance { get; init; }

    /// <summary>Explains where a property comes from: every level of its chain, what it declares and which one counts (FR-TXT-141).</summary>
    /// <param name="property">The property.</param>
    /// <returns>The explanation, computed from the presentation as it is now.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="property"/> is not a member of <see cref="RunProperty"/>.</exception>
    public EffectiveExplanation Explain(RunProperty property)
    {
        EffectiveExplanation chain = RunChains.Explain(property, _source.Query);
        return HasHyperlinkAppearance ? HyperlinkAppearance.Explain(property, this, chain) : chain;
    }
}
