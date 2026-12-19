// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.RichText;

/// <summary>Cloning a text body (spec 11 section 3.3 and section 6.6, FR-TXT-010).</summary>
public sealed partial class TextBody
{
    /// <summary>
    /// Creates a detached deep copy of the body: the body properties, the list style, every paragraph with all of its items, and all
    /// preserved content with its anchors (FR-TXT-010). The copy has no owner and shares no node with this body, so editing one never
    /// changes the other; hand it to the shape or table cell that is to hold it. It keeps the autofit result the body declares and is
    /// layout-dirty exactly when this body is, because copying changes no text or formatting.
    /// </summary>
    /// <returns>The copy.</returns>
    /// <remarks>
    /// The fields of the copy have new identities (see <see cref="Paragraph.Clone()"/>). The copy is right for a body that stays in the
    /// presentation of its source: a hyperlink that jumps to a slide or custom show keeps that target, and preserved payloads are
    /// copied unchanged. The cloners of shapes and slides translate both when the text goes to another presentation.
    /// </remarks>
    public TextBody Clone()
    {
        return Clone(null);
    }

    /// <summary>
    /// Creates the copy that <see cref="Clone()"/> describes for a body that goes to another part or presentation, translating what
    /// <paramref name="map"/> names: the relationship IDs inside preserved payloads (T01.05.02) and the slides and custom shows that
    /// hyperlinks jump to. The cloners of shapes (T09.08.06), slides (T07.14.01) and table cells call it with one map for the whole shape.
    /// </summary>
    /// <param name="map">The translation, or <see langword="null"/> to copy as it is.</param>
    /// <returns>The detached copy.</returns>
    internal TextBody Clone(TextCloneMap? map)
    {
        var copy = new TextBody();
        TextBodyPropertiesCloning.Copy(Properties, copy.Properties, map);
        copy.ListStyle.CopyFrom(ListStyle, map);

        // The new body holds one empty paragraph that the first copy replaces.
        for (int i = 0; i < _paragraphs.Count; i++)
        {
            Paragraph paragraph = _paragraphs[i].Clone(map);
            if (i == 0)
            {
                _ = copy._paragraphs.ReplaceAt(0, paragraph);
            }
            else
            {
                copy._paragraphs.AttachLast(paragraph);
            }
        }

        // The payloads come after the paragraphs, because adding a paragraph shifts the anchors of the payloads that are already there.
        TextCloning.CopyPreserved(this, copy, map);

        // Filling the copy marked it dirty; a copy is as dirty as its source.
        copy._isLayoutDirty = _isLayoutDirty;
        return copy;
    }
}

/// <summary>
/// Copies the declared values of body properties onto a fresh set through the members that every set has: the public setters, the loader
/// of the four insets, and the file-token setters for a value that the schema does not list. <c>TextBodyProperties</c> declares its
/// state privately, so a member added to it is not copied until it is added here; <c>TextCloneTests</c> compares every declared field of
/// the type and fails with its name.
/// </summary>
internal static class TextBodyPropertiesCloning
{
    /// <summary>Copies every declared value and the preserved content of <paramref name="source"/> onto <paramref name="target"/>.</summary>
    /// <param name="source">The body properties to copy.</param>
    /// <param name="target">A set that declares nothing and is not handed out.</param>
    /// <param name="map">What the copy translates, or <see langword="null"/> to copy as it is.</param>
    internal static void Copy(TextBodyProperties source, TextBodyProperties target, TextCloneMap? map)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(target);
        target.Rotation = source.Rotation;
        target.SpaceFirstLastParagraph = source.SpaceFirstLastParagraph;
        if (source.VerticalOverflowRawToken is { } verticalOverflow)
        {
            target.SetVerticalOverflowToken(verticalOverflow);
        }
        else
        {
            target.VerticalOverflow = source.VerticalOverflow;
        }

        if (source.HorizontalOverflowRawToken is { } horizontalOverflow)
        {
            target.SetHorizontalOverflowToken(horizontalOverflow);
        }
        else
        {
            target.HorizontalOverflow = source.HorizontalOverflow;
        }

        if (source.VerticalTypeRawToken is { } verticalType)
        {
            target.SetVerticalTypeToken(verticalType);
        }
        else
        {
            target.VerticalType = source.VerticalType;
        }

        if (source.WrapRawToken is { } wrap)
        {
            target.SetWrapToken(wrap);
        }
        else
        {
            target.Wrap = source.Wrap;
        }

        target.LoadInsets(source.InsetLeft, source.InsetTop, source.InsetRight, source.InsetBottom);
        target.ColumnCount = source.ColumnCount;
        target.ColumnSpacing = source.ColumnSpacing;
        target.RightToLeftColumns = source.RightToLeftColumns;
        target.FromWordArt = source.FromWordArt;
        if (source.AnchorRawToken is { } anchor)
        {
            target.SetAnchorToken(anchor);
        }
        else
        {
            target.Anchor = source.Anchor;
        }

        target.AnchorCenter = source.AnchorCenter;
        target.ForceAntialias = source.ForceAntialias;
        target.Upright = source.Upright;
        target.CompatibleLineSpacing = source.CompatibleLineSpacing;
        if (source.WarpPresetRawToken is { } warpPreset)
        {
            target.SetWarpPresetToken(warpPreset);
        }
        else
        {
            target.WarpPreset = source.WarpPreset;
        }

        target.Autofit = source.Autofit;
        TextCloning.CopyPreserved(source, target, map);
    }
}
