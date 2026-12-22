// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.RichText;

/// <summary>
/// The rules of the text chain where PowerPoint differs from ECMA-376 or ECMA-376 is silent: the "follow Office" rows of the deviation register (spec 11 section 6.9, FR-TXT-145).
/// Everything here was measured with PowerPoint 2019 (16.0 build 20625) or is stated in [MS-OI29500]; the resolvers ask this class and hold no such rule themselves.
/// </summary>
internal static class OfficeDeviations
{
    /// <summary>
    /// Row 5: the level of a list style that applies to a paragraph. <c>a:defPPr</c> is ignored ([MS-OI29500] 2.1.1383, also measured in every list style and text style), so a list style without the level contributes nothing.
    /// </summary>
    internal static ParagraphProperties? GetLevel(ListStyle? style, int level)
    {
        return style?.GetLevel(level);
    }

    /// <summary>Row 7: a paragraph without an alignment is aligned to its start side, the right one when it runs from right to left; declared alignments are absolute.</summary>
    internal static TextAlignment GetDefaultAlignment(bool rightToLeft)
    {
        return rightToLeft ? TextAlignment.Right : TextAlignment.Left;
    }

    /// <summary>Row 1: a threshold of 0, declared or because no level declares one, turns kerning off.</summary>
    internal static bool IsKerned(Length size, Length kerningMinSize)
    {
        return kerningMinSize > Length.Zero && size >= kerningMinSize;
    }

    /// <summary>Row 2: an empty paragraph shows no bullet; one that holds only white space does.</summary>
    internal static bool IsBulletVisible(BulletKind kind, bool hasText)
    {
        return kind != BulletKind.None && hasText;
    }

    /// <summary>
    /// Row 3: the fill that the text of a run with a click hyperlink is drawn with, the theme color <c>hlink</c> unless the hyperlink says to use the text color. A bullet that follows
    /// the text takes the fill of the run, not this one.
    /// </summary>
    internal static Fill GetHyperlinkFill(Hyperlink hyperlink, Fill runFill)
    {
        return hyperlink.ColorSource == HyperlinkColorSource.Text ? runFill : new SolidFill(ColorSpec.FromScheme(SchemeColor.Hyperlink));
    }

    /// <summary>
    /// Row 3: text with a click hyperlink is drawn with a single underline, whatever the run declares (measured with <c>none</c>, <c>dbl</c> and <c>heavy</c>).
    /// </summary>
    internal static TextUnderline HyperlinkUnderline => TextUnderline.Single;

    /// <summary>
    /// Row 3: whether a run that has only a hover hyperlink looks like one with a click hyperlink, as PowerPoint 2019 draws it. With <see langword="false"/> such a run keeps its look.
    /// </summary>
    internal static bool HoverHyperlinkChangesAppearance => true;
}
