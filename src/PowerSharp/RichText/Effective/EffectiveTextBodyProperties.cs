// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;

namespace PowerSharp.RichText;

/// <summary>
/// The body properties that a text body has after inheritance (spec 11 section 6.1.4, FR-TXT-139). <see cref="TextBody.GetEffective"/> returns it.
/// </summary>
/// <remarks>
/// A placeholder takes what it does not declare from its layout placeholder, then from its master placeholder; other shapes take the built-in defaults. The autofit choice is taken as a
/// whole. In a table cell only <see cref="Warp"/> and <see cref="VerticalType"/> are those of the text body: the margins and the anchor belong to the cell. The object is an immutable
/// snapshot and may be shared between threads.
/// </remarks>
public sealed record EffectiveTextBodyProperties
{
    private readonly ExplanationSource _source;

    internal EffectiveTextBodyProperties(TextQuery query)
    {
        _source = new ExplanationSource(query);
    }

    /// <summary>Gets the rotation of the text inside its shape.</summary>
    public Angle Rotation { get; internal init; }

    /// <summary>Gets a value indicating whether the space before the first and after the last paragraph counts.</summary>
    public bool SpaceFirstLastParagraph { get; internal init; }

    /// <summary>Gets what happens to text that is too high.</summary>
    public TextVerticalOverflow VerticalOverflow { get; internal init; }

    /// <summary>Gets what happens to text that is too wide.</summary>
    public TextHorizontalOverflow HorizontalOverflow { get; internal init; }

    /// <summary>Gets the direction of the text.</summary>
    public VerticalTextKind VerticalType { get; internal init; }

    /// <summary>Gets the wrapping; square by default.</summary>
    public TextWrapping Wrap { get; internal init; }

    /// <summary>Gets the left inset; 0.1 inch by default.</summary>
    public Length InsetLeft { get; internal init; }

    /// <summary>Gets the top inset; 0.05 inch by default.</summary>
    public Length InsetTop { get; internal init; }

    /// <summary>Gets the right inset; 0.1 inch by default.</summary>
    public Length InsetRight { get; internal init; }

    /// <summary>Gets the bottom inset; 0.05 inch by default.</summary>
    public Length InsetBottom { get; internal init; }

    /// <summary>Gets the number of columns.</summary>
    public int ColumnCount { get; internal init; }

    /// <summary>Gets the space between columns.</summary>
    public Length ColumnSpacing { get; internal init; }

    /// <summary>Gets a value indicating whether the columns run from right to left.</summary>
    public bool RightToLeftColumns { get; internal init; }

    /// <summary>Gets a value indicating whether the text was converted from WordArt.</summary>
    public bool FromWordArt { get; internal init; }

    /// <summary>Gets the vertical anchor.</summary>
    public TextAnchor Anchor { get; internal init; }

    /// <summary>Gets a value indicating whether the text box is centered horizontally.</summary>
    public bool AnchorCenter { get; internal init; }

    /// <summary>Gets a value indicating whether the text is always anti-aliased.</summary>
    public bool ForceAntialias { get; internal init; }

    /// <summary>Gets a value indicating whether the text stays upright when the shape is rotated.</summary>
    public bool Upright { get; internal init; }

    /// <summary>Gets a value indicating whether the line spacing uses the font scene.</summary>
    public bool CompatibleLineSpacing { get; internal init; }

    /// <summary>Gets the text warp, or <see langword="null"/>.</summary>
    public TextWarp? Warp { get; internal init; }

    /// <summary>Gets the autofit choice; none by default.</summary>
    public Autofit Autofit { get; internal init; } = null!;

    /// <summary>Explains where a property comes from: every level of its chain, what it declares and which one counts (FR-TXT-141).</summary>
    /// <param name="property">The property.</param>
    /// <returns>The explanation, computed from the presentation as it is now.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="property"/> is not a member of <see cref="TextBodyProperty"/>.</exception>
    public EffectiveExplanation Explain(TextBodyProperty property)
    {
        return BodyPropertiesResolver.Explain(property, _source.Query);
    }
}
