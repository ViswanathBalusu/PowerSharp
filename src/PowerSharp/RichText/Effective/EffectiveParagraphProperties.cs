// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formatting;
using PowerSharp.Primitives;

namespace PowerSharp.RichText;

/// <summary>
/// The formatting that a paragraph has after inheritance (spec 11 section 6.1.3, FR-TXT-132). <see cref="Paragraph.GetEffective"/> and <see cref="ListStyle.Materialize(int, SlideBase)"/> return it.
/// </summary>
/// <remarks>The object is an immutable snapshot and may be shared between threads; two snapshots with the same values are equal.</remarks>
public sealed record EffectiveParagraphProperties
{
    private readonly ExplanationSource _source;
    private readonly IReadOnlyList<TabStop> _tabStops = TextDefaults.TabStops;

    internal EffectiveParagraphProperties(TextQuery query)
    {
        _source = new ExplanationSource(query);
    }

    /// <summary>Gets the outline level of the paragraph, 0 to 8.</summary>
    public int Level { get; internal init; }

    /// <summary>Gets the left margin.</summary>
    public Length MarginLeft { get; internal init; }

    /// <summary>Gets the right margin.</summary>
    public Length MarginRight { get; internal init; }

    /// <summary>Gets the indent of the first line, relative to the left margin.</summary>
    public Length Indent { get; internal init; }

    /// <summary>Gets the alignment. A paragraph for which no level declares one is aligned left, and right when it runs from right to left.</summary>
    public TextAlignment Alignment { get; internal init; }

    /// <summary>Gets the default tab size; 1 inch by default.</summary>
    public Length DefaultTabSize { get; internal init; }

    /// <summary>Gets a value indicating whether the paragraph runs from right to left.</summary>
    public bool RightToLeft { get; internal init; }

    /// <summary>Gets a value indicating whether East Asian words may be broken.</summary>
    public bool EastAsianLineBreak { get; internal init; }

    /// <summary>Gets a value indicating whether Latin words may be broken.</summary>
    public bool LatinLineBreak { get; internal init; }

    /// <summary>Gets a value indicating whether punctuation may hang over the edge of the text; <see langword="true"/> by default, as in PowerPoint.</summary>
    public bool HangingPunctuation { get; internal init; }

    /// <summary>Gets the vertical alignment of different fonts on a line.</summary>
    public FontAlignment FontAlignment { get; internal init; }

    /// <summary>Gets the line spacing.</summary>
    public TextSpacing LineSpacing { get; internal init; }

    /// <summary>Gets the space before the paragraph.</summary>
    public TextSpacing SpaceBefore { get; internal init; }

    /// <summary>Gets the space after the paragraph.</summary>
    public TextSpacing SpaceAfter { get; internal init; }

    /// <summary>Gets the tab stops, as a whole from the first level that declares a list. Never <see langword="null"/>.</summary>
    public IReadOnlyList<TabStop> TabStops
    {
        get => _tabStops;
        internal init => _tabStops = value;
    }

    /// <summary>Gets the bullet.</summary>
    public EffectiveBullet Bullet { get; internal init; } = null!;

    /// <summary>Gets the formatting of a run of the paragraph that declares nothing itself.</summary>
    public EffectiveRunProperties DefaultRun { get; internal init; } = null!;

    /// <summary>Explains where a property comes from: every level of its chain, what it declares and which one counts (FR-TXT-141).</summary>
    /// <param name="property">The property.</param>
    /// <returns>The explanation, computed from the presentation as it is now.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="property"/> is not a member of <see cref="ParagraphProperty"/>.</exception>
    public EffectiveExplanation Explain(ParagraphProperty property)
    {
        return ParagraphChains.Explain(property, _source.Query);
    }

    /// <summary>Compares every value; the tab stops are compared one by one.</summary>
    /// <param name="other">The other properties.</param>
    /// <returns><see langword="true"/> when all values are equal.</returns>
    public bool Equals(EffectiveParagraphProperties? other)
    {
        if (other is null
            || Level != other.Level
            || MarginLeft != other.MarginLeft
            || MarginRight != other.MarginRight
            || Indent != other.Indent
            || Alignment != other.Alignment
            || DefaultTabSize != other.DefaultTabSize
            || RightToLeft != other.RightToLeft
            || EastAsianLineBreak != other.EastAsianLineBreak
            || LatinLineBreak != other.LatinLineBreak
            || HangingPunctuation != other.HangingPunctuation
            || FontAlignment != other.FontAlignment
            || LineSpacing != other.LineSpacing
            || SpaceBefore != other.SpaceBefore
            || SpaceAfter != other.SpaceAfter
            || !Bullet.Equals(other.Bullet)
            || !DefaultRun.Equals(other.DefaultRun)
            || TabStops.Count != other.TabStops.Count)
        {
            return false;
        }

        for (int i = 0; i < TabStops.Count; i++)
        {
            if (!TabStops[i].Equals(other.TabStops[i]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Gets a hash code that agrees with <see cref="Equals(EffectiveParagraphProperties?)"/>.</summary>
    /// <returns>The hash code.</returns>
    public override int GetHashCode()
    {
        return HashCode.Combine(Level, MarginLeft, Indent, Alignment, LineSpacing, TabStops.Count, Bullet, DefaultRun);
    }
}
