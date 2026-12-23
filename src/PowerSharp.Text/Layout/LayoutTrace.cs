// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Text.Layout;

#pragma warning disable PSR003 // Float points, the unit that layout computes in (spec 12 section 3.4).

/// <summary>A font scale and line-spacing reduction that the autofit tried, as fractions.</summary>
/// <param name="FontScale">The font scale.</param>
/// <param name="LineSpacingReduction">The reduction.</param>
/// <param name="Fits">Whether the text fitted.</param>
internal readonly record struct AutofitTrial(float FontScale, float LineSpacingReduction, bool Fits);

/// <summary>What a layout was made from, for the explanations of it; the positions do not need it.</summary>
/// <param name="Paragraphs">The paragraphs with their items, also those that are hidden.</param>
/// <param name="Bullets">The labels of the bullets with the index of their paragraph.</param>
/// <param name="Available">The text area along and across the lines, in points.</param>
/// <param name="FirstOverflowParagraph">The index of the first paragraph that does not fit wholly, or -1.</param>
/// <param name="Trials">What the autofit tried, in order; empty when it used declared values.</param>
internal sealed record LayoutTrace(IReadOnlyList<ItemizedParagraph> Paragraphs, IReadOnlyList<(int ParagraphIndex, ItemizedParagraph Label)> Bullets, SizeF Available, int FirstOverflowParagraph, IReadOnlyList<AutofitTrial> Trials);

/// <summary>A stretch of text that one face draws.</summary>
/// <param name="ParagraphIndex">The index of the paragraph.</param>
/// <param name="Paragraph">The text and items: those of the paragraph, or of the label of its bullet.</param>
/// <param name="Item">The item.</param>
/// <param name="IsBullet">Whether the text is the label of the bullet.</param>
internal readonly record struct FontUse(int ParagraphIndex, ItemizedParagraph Paragraph, LayoutItem Item, bool IsBullet)
{
    /// <summary>Gets the text as it is shown.</summary>
    internal ReadOnlySpan<char> Text => Paragraph.Text.AsSpan(Item.Start, Item.Length);

    /// <summary>Gets a value indicating whether no face has the characters.</summary>
    internal bool IsMissing => Item.Origin == FallbackOrigin.NotDef;

    /// <summary>Lists the text of a layout in reading order. Tabs, line breaks and objects draw no glyph and are left out.</summary>
    internal static IEnumerable<FontUse> Of(TextLayout layout)
    {
        ArgumentNullException.ThrowIfNull(layout);
        return Of(layout.Trace.Paragraphs, layout.Trace.Bullets);
    }

    /// <summary>Lists the text of a body in reading order without laying it out, which takes much less time.</summary>
    /// <param name="input">The text and its formatting.</param>
    /// <param name="fonts">The provider of the fonts.</param>
    internal static IEnumerable<FontUse> Of(TextLayoutInput input, IFontProvider fonts)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(fonts);
        FontOptions? options = (fonts as FontProvider)?.Options;
        var itemizer = new Itemizer(fonts, new FontResolver(options), new FontFallback(options));
        var paragraphs = new ItemizedParagraph[input.Paragraphs.Count];
        var bullets = new List<(int, ItemizedParagraph)>();
        for (int i = 0; i < paragraphs.Length; i++)
        {
            paragraphs[i] = itemizer.Itemize(input.Paragraphs[i], input.Box.VerticalType, input.Transform);
            if (BulletLayout.CreateLabel(input.Paragraphs[i]) is { } label)
            {
                bullets.Add((i, itemizer.Itemize(label, input.Box.VerticalType)));
            }
        }

        return Of(paragraphs, bullets);
    }

    private static IEnumerable<FontUse> Of(IReadOnlyList<ItemizedParagraph> paragraphs, IReadOnlyList<(int ParagraphIndex, ItemizedParagraph Label)> bullets)
    {
        int bullet = 0;
        for (int i = 0; i < paragraphs.Count; i++)
        {
            for (; bullet < bullets.Count && bullets[bullet].ParagraphIndex == i; bullet++)
            {
                foreach (LayoutItem item in bullets[bullet].Label.Items)
                {
                    yield return new FontUse(i, bullets[bullet].Label, item, IsBullet: true);
                }
            }

            foreach (LayoutItem item in paragraphs[i].Items)
            {
                if (item.Kind == LayoutItemKind.Text)
                {
                    yield return new FontUse(i, paragraphs[i], item, IsBullet: false);
                }
            }
        }
    }

    /// <summary>Gets what was changed to draw the text (FR-LYT-073).</summary>
    internal IEnumerable<FontSubstitutionInfo> GetSubstitutions()
    {
        if (Item.Origin is FallbackOrigin.Primary or FallbackOrigin.NotDef)
        {
            return Item.PrimarySubstitutions;
        }

        if (Item.Face is not { } face)
        {
            return [];
        }

        var fallback = new FontSubstitutionInfo(Item.Typeface.Trim(), Item.Slot, face.FamilyName, face.Id, SubstitutionReason.Fallback);
        var result = new List<FontSubstitutionInfo>(3);
        foreach (FontSubstitutionInfo change in Item.PrimarySubstitutions)
        {
            // That the family is not there is news of its own; a family that would have replaced it is not used.
            if (change.Reason == SubstitutionReason.Missing)
            {
                result.Add(change);
            }
        }

        result.Add(fallback);
        if (Item.SyntheticBold || Item.SyntheticItalic)
        {
            result.Add(fallback with { Reason = SubstitutionReason.SyntheticStyle });
        }

        return result;
    }
}
#pragma warning restore PSR003
