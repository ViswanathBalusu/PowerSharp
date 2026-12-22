// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.RichText;

/// <content>Bulk formatting of a body (spec 11 FR-TXT-242).</content>
public sealed partial class TextBody
{
    /// <summary>
    /// Applies a patch to every run, line break and field of the body and to the end-of-paragraph run properties of every paragraph (FR-TXT-242).
    /// Math and preserved items are left alone. The call is one change.
    /// </summary>
    /// <param name="patch">The change.</param>
    /// <exception cref="ArgumentNullException"><paramref name="patch"/> or its <see cref="RunFormatPatch.Clear"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A value of the patch is not one that the run properties accept; nothing changes.</exception>
    public void ApplyRunFormat(RunFormatPatch patch)
    {
        BulkFormatting.Apply(this, [this], patch);
    }

    /// <summary>Applies a patch to the properties of every paragraph of the body (FR-TXT-242). The call is one change.</summary>
    /// <param name="patch">The change.</param>
    /// <exception cref="ArgumentNullException"><paramref name="patch"/> or its <see cref="ParagraphFormatPatch.Clear"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A value of the patch is not one that the paragraph properties accept; nothing changes.</exception>
    public void ApplyParagraphFormat(ParagraphFormatPatch patch)
    {
        BulkFormatting.Apply(this, [this], patch);
    }
}

/// <summary>Applies patches to whole bodies, after trying them on detached properties so that an invalid value changes nothing.</summary>
internal static class BulkFormatting
{
    internal static void Apply(ModelNode scope, IEnumerable<TextBody> bodies, RunFormatPatch patch)
    {
        ArgumentNullException.ThrowIfNull(patch);
        ArgumentNullException.ThrowIfNull(patch.Clear, nameof(patch));
        TextRange.ApplyPatch(new RunProperties(), patch);
        using var batch = ChangeBatch.Begin(scope);
        foreach (TextBody body in bodies)
        {
            foreach (Paragraph paragraph in body.Paragraphs)
            {
                foreach (InlineItem item in paragraph.Items)
                {
                    if (RunSplitter.PropertiesOf(item) is { } properties)
                    {
                        TextRange.ApplyPatch(properties, patch);
                    }
                }

                TextRange.ApplyPatch(paragraph.EndProperties, patch);
            }
        }
    }

    internal static void Apply(ModelNode scope, IEnumerable<TextBody> bodies, ParagraphFormatPatch patch)
    {
        ArgumentNullException.ThrowIfNull(patch);
        ArgumentNullException.ThrowIfNull(patch.Clear, nameof(patch));
        ApplyPatch(new ParagraphProperties(), patch);
        using var batch = ChangeBatch.Begin(scope);
        foreach (TextBody body in bodies)
        {
            foreach (Paragraph paragraph in body.Paragraphs)
            {
                ApplyPatch(paragraph.Properties, patch);
            }
        }
    }

    internal static void ApplyPatch(ParagraphProperties target, ParagraphFormatPatch patch)
    {
        foreach (ParagraphProperty property in patch.Clear)
        {
            ModelProperty.ThrowIfUndefined(property, nameof(patch));
        }

        // In the order of the enumeration, whatever the order of the set.
        foreach (ParagraphProperty property in Enum.GetValues<ParagraphProperty>())
        {
            if (patch.Clear.Contains(property))
            {
                Clear(target, property);
            }
        }

        target.Level = patch.Level ?? target.Level;
        target.MarginLeft = patch.MarginLeft ?? target.MarginLeft;
        target.MarginRight = patch.MarginRight ?? target.MarginRight;
        target.Indent = patch.Indent ?? target.Indent;
        if (patch.Alignment is { } alignment)
        {
            target.Alignment = alignment;
        }

        target.DefaultTabSize = patch.DefaultTabSize ?? target.DefaultTabSize;
        target.RightToLeft = patch.RightToLeft ?? target.RightToLeft;
        target.EastAsianLineBreak = patch.EastAsianLineBreak ?? target.EastAsianLineBreak;
        target.LatinLineBreak = patch.LatinLineBreak ?? target.LatinLineBreak;
        target.HangingPunctuation = patch.HangingPunctuation ?? target.HangingPunctuation;
        if (patch.FontAlignment is { } fontAlignment)
        {
            target.FontAlignment = fontAlignment;
        }

        target.LineSpacing = patch.LineSpacing ?? target.LineSpacing;
        target.SpaceBefore = patch.SpaceBefore ?? target.SpaceBefore;
        target.SpaceAfter = patch.SpaceAfter ?? target.SpaceAfter;
        if (patch.TabStops is { } tabStops)
        {
            target.SetTabStops(tabStops);
        }

        target.Bullet = patch.Bullet ?? target.Bullet;
        target.BulletColor = patch.BulletColor ?? target.BulletColor;
        target.BulletSize = patch.BulletSize ?? target.BulletSize;
        target.BulletFont = patch.BulletFont ?? target.BulletFont;
    }

    private static void Clear(ParagraphProperties target, ParagraphProperty property)
    {
        switch (property)
        {
            case ParagraphProperty.MarginLeft:
                target.MarginLeft = null;
                break;
            case ParagraphProperty.MarginRight:
                target.MarginRight = null;
                break;
            case ParagraphProperty.Indent:
                target.Indent = null;
                break;
            case ParagraphProperty.Alignment:
                target.Alignment = null;
                break;
            case ParagraphProperty.DefaultTabSize:
                target.DefaultTabSize = null;
                break;
            case ParagraphProperty.RightToLeft:
                target.RightToLeft = null;
                break;
            case ParagraphProperty.EastAsianLineBreak:
                target.EastAsianLineBreak = null;
                break;
            case ParagraphProperty.LatinLineBreak:
                target.LatinLineBreak = null;
                break;
            case ParagraphProperty.HangingPunctuation:
                target.HangingPunctuation = null;
                break;
            case ParagraphProperty.FontAlignment:
                target.FontAlignment = null;
                break;
            case ParagraphProperty.LineSpacing:
                target.LineSpacing = null;
                break;
            case ParagraphProperty.SpaceBefore:
                target.SpaceBefore = null;
                break;
            case ParagraphProperty.SpaceAfter:
                target.SpaceAfter = null;
                break;
            case ParagraphProperty.TabStops:
                target.SetTabStops(null);
                break;
            case ParagraphProperty.Bullet:
                target.Bullet = null;
                break;
            case ParagraphProperty.BulletColor:
                target.BulletColor = null;
                break;
            case ParagraphProperty.BulletSize:
                target.BulletSize = null;
                break;
            case ParagraphProperty.BulletFont:
                target.BulletFont = null;
                break;
            default:
                throw new InvalidOperationException("The paragraph property " + property + " cannot be cleared. Add it to BulkFormatting.Clear.");
        }
    }
}
