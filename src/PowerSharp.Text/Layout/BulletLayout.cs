// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Text.Layout;

#pragma warning disable PSR003 // Float points, the unit that layout computes in (spec 12 section 3.4).

/// <summary>
/// The bullet of the first line of a paragraph. It is not part of the paragraph's text: it neither wraps nor takes part in
/// justification, and its box is measured from the start edge like the lines, so that it is on the right in a right-to-left paragraph.
/// Its bottom is on the baseline.
/// </summary>
/// <param name="StartPt">Where the bullet starts.</param>
/// <param name="WidthPt">The advance of the label or the width of the picture.</param>
/// <param name="HeightPt">The height of a picture; 0 for a label.</param>
/// <param name="StyleKey">The style key that stands for the color of the bullet.</param>
/// <param name="Label">The shaped label, a bidi paragraph of its own in the direction of the paragraph; <see langword="null"/> for a picture.</param>
/// <param name="PictureId">The handle of the picture; -1 for a label.</param>
internal sealed record BulletBox(float StartPt, float WidthPt, float HeightPt, int StyleKey, ShapedParagraph? Label, int PictureId);

/// <summary>Sizes, shapes and places bullets and automatic-number labels (chapter 12 section 6.11.7, FR-LYT-199).</summary>
internal sealed class BulletLayout(Itemizer itemizer, ParagraphShaper shaper)
{
    /// <summary>The height of a picture bullet in PowerPoint as a part of the bullet size.</summary>
    internal const float PictureScale = 11f / 16f;

    /// <summary>Lays the bullet of a paragraph out; <see langword="null"/> when it has none.</summary>
    internal BulletBox? Layout(LayoutParagraph paragraph, float fontScale = 1, TextLayoutRules rules = TextLayoutRules.PowerPoint, LayoutVerticalType verticalType = LayoutVerticalType.Horizontal)
    {
        ArgumentNullException.ThrowIfNull(paragraph);
        if (paragraph.Bullet is not { } bullet)
        {
            return null;
        }

        float start = Indents.BulletStart(paragraph.Style, rules);
        if (bullet.Kind == LayoutBulletKind.Picture)
        {
            float height = AutofitScaling.ScaleSize(bullet.Style.SizePt, fontScale) * (rules == TextLayoutRules.PowerPoint ? PictureScale : 1);
            return new BulletBox(start, height * bullet.PictureAspectRatio, height, bullet.Style.StyleKey, null, bullet.PictureId);
        }

        if (CreateLabel(paragraph) is not { } label)
        {
            return null;
        }

        ShapedParagraph shaped = shaper.Shape(itemizer.Itemize(label, verticalType), fontScale);
        float width = 0;
        foreach (LayoutCluster cluster in shaped.Clusters)
        {
            width += cluster.AdvancePt;
        }

        return new BulletBox(start, width, 0, bullet.Style.StyleKey, shaped, -1);
    }

    /// <summary>Makes a paragraph of the label of a bullet; <see langword="null"/> when it has none.</summary>
    internal static LayoutParagraph? CreateLabel(LayoutParagraph paragraph)
    {
        ArgumentNullException.ThrowIfNull(paragraph);
        return paragraph.Bullet is not { Kind: not LayoutBulletKind.Picture, Text.Length: > 0 } bullet
            ? null
            : new LayoutParagraph(
                new LayoutParagraphStyle { RightToLeft = paragraph.Style.RightToLeft },
                [new LayoutInline.Text(bullet.Text, bullet.Style, 0, bullet.Text.Length)],
                bullet.Style,
                null,
                paragraph.SourceIndex);
    }
}
#pragma warning restore PSR003
