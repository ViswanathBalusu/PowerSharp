// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Text.Unicode;

namespace PowerSharp.Text.Layout;

#pragma warning disable PSR003 // Lengths are float points and angles float degrees, the units that layout computes in (spec 12 section 3.4), not Length and Angle values.

/// <summary>
/// Everything that the layout of one text box depends on besides the fonts and the options (chapter 12 section 3.4, FR-LYT-190): effective values only, so that layout never reads a
/// document. Lengths are in points. The object and all that it refers to must not change after it was handed to layout; it may then be used by several threads.
/// </summary>
public sealed record TextLayoutInput
{
    /// <summary>Gets the size of the text rectangle of the shape, before the insets.</summary>
    public required SizeF TextRectangle { get; init; }

    /// <summary>Gets the settings of the box.</summary>
    public required TextBoxSettings Box { get; init; }

    /// <summary>Gets the paragraphs.</summary>
    public required IReadOnlyList<LayoutParagraph> Paragraphs { get; init; }

    /// <summary>Gets the characters that must not start or end a line (<c>p:kinsoku</c>), or <see langword="null"/>.</summary>
    public KinsokuSet? Kinsoku { get; init; }

    /// <summary>Gets a transform of the text that is laid out, or <see langword="null"/>.</summary>
    public ITextTransform? Transform { get; init; }
}

/// <summary>How text is placed in its box. The defaults are those of a shape that declares nothing.</summary>
public sealed record TextBoxSettings
{
    /// <summary>Gets the left inset in points.</summary>
    public float InsetLeftPt { get; init; } = 7.2f;

    /// <summary>Gets the top inset in points.</summary>
    public float InsetTopPt { get; init; } = 3.6f;

    /// <summary>Gets the right inset in points.</summary>
    public float InsetRightPt { get; init; } = 7.2f;

    /// <summary>Gets the bottom inset in points.</summary>
    public float InsetBottomPt { get; init; } = 3.6f;

    /// <summary>Gets a value indicating whether lines break at the edge of the box.</summary>
    public bool Wrap { get; init; } = true;

    /// <summary>Gets the vertical anchor.</summary>
    public LayoutAnchor Anchor { get; init; }

    /// <summary>Gets a value indicating whether the block of lines is centered horizontally.</summary>
    public bool AnchorCenter { get; init; }

    /// <summary>Gets the direction of the text.</summary>
    public LayoutVerticalType VerticalType { get; init; }

    /// <summary>Gets what happens to text that is too high.</summary>
    public LayoutVerticalOverflow VerticalOverflow { get; init; }

    /// <summary>Gets what happens to text that is too wide.</summary>
    public LayoutHorizontalOverflow HorizontalOverflow { get; init; }

    /// <summary>Gets the number of columns, at least 1.</summary>
    public int ColumnCount { get; init; } = 1;

    /// <summary>Gets the space between columns in points.</summary>
    public float ColumnSpacingPt { get; init; }

    /// <summary>Gets a value indicating whether the columns run from right to left.</summary>
    public bool RightToLeftColumns { get; init; }

    /// <summary>Gets the rotation of the text inside its shape, in degrees clockwise.</summary>
    public float RotationDegrees { get; init; }

    /// <summary>Gets a value indicating whether the text stays upright when its shape is rotated.</summary>
    public bool Upright { get; init; }

    /// <summary>Gets the rotation of the shape on the page, in degrees clockwise, which <see cref="Upright"/> cancels.</summary>
    public float ShapeRotationDegrees { get; init; }

    /// <summary>Gets a value indicating whether the space before the first and after the last paragraph counts.</summary>
    public bool SpaceFirstLastParagraph { get; init; }

    /// <summary>Gets a value indicating whether the line spacing is the simple one of old presentations (<c>compatLnSpc</c>).</summary>
    public bool CompatibleLineSpacing { get; init; }

    /// <summary>Gets a value indicating whether the text was converted from WordArt.</summary>
    public bool FromWordArt { get; init; }

    /// <summary>Gets a value indicating whether the text is always anti-aliased.</summary>
    public bool ForceAntialias { get; init; }

    /// <summary>Gets the fitting of text and shape.</summary>
    public LayoutAutofit Autofit { get; init; } = LayoutAutofit.None;

    /// <summary>Gets the text warp, or <see langword="null"/>.</summary>
    public LayoutWarp? Warp { get; init; }
}

/// <summary>The fitting of text and shape.</summary>
/// <param name="Kind">The kind.</param>
/// <param name="FontScale">The declared scale of the font sizes, as a fraction: 1 changes nothing.</param>
/// <param name="LineSpacingReduction">What a line spacing in percent is reduced by, as a fraction.</param>
/// <param name="IsStale">Whether the text changed since the values were computed, so that they no longer fit it (FR-LYT-261).</param>
public sealed record LayoutAutofit(LayoutAutofitKind Kind, float FontScale = 1, float LineSpacingReduction = 0, bool IsStale = false)
{
    /// <summary>Gets no fitting.</summary>
    public static LayoutAutofit None { get; } = new(LayoutAutofitKind.None);
}

/// <summary>A text warp: a preset and the values of its adjustments.</summary>
/// <param name="Preset">The name of the preset (<c>ST_TextShapeType</c>), for example <c>textArchUp</c>.</param>
/// <param name="Adjustments">The names and formulas of the adjustments that are declared.</param>
public sealed record LayoutWarp(string Preset, IReadOnlyList<KeyValuePair<string, string>> Adjustments);

/// <summary>A paragraph.</summary>
/// <param name="Style">The formatting.</param>
/// <param name="Inlines">The content in logical order; empty for an empty paragraph.</param>
/// <param name="EndStyle">The formatting of the paragraph end, which gives an empty paragraph its height.</param>
/// <param name="Bullet">The bullet, or <see langword="null"/> when none is shown.</param>
/// <param name="SourceIndex">The index of the paragraph in its text body.</param>
public sealed record LayoutParagraph(LayoutParagraphStyle Style, IReadOnlyList<LayoutInline> Inlines, LayoutRunStyle EndStyle, LayoutBullet? Bullet, int SourceIndex)
{
    /// <summary>
    /// Gets a value indicating whether the paragraph mark has formatting of its own (<c>a:endParaRPr</c>). Its font then takes part in the
    /// metrics of the last line; without it the mark is like the text before it.
    /// </summary>
    public bool HasEndStyle { get; init; }
}

/// <summary>One piece of the content of a paragraph: <see cref="Text"/>, <see cref="Break"/> or <see cref="Object"/>.</summary>
[ModelHierarchy]
public abstract record LayoutInline
{
    private protected LayoutInline(LayoutRunStyle style, int sourceOffset, int sourceLength)
    {
        Style = style;
        SourceOffset = sourceOffset;
        SourceLength = sourceLength;
    }

    /// <summary>Gets the formatting.</summary>
    public LayoutRunStyle Style { get; init; }

    /// <summary>Gets the offset in the agent text of the paragraph (chapter 11 section 6.5), in UTF-16 code units.</summary>
    public int SourceOffset { get; init; }

    /// <summary>Gets the length in the agent text.</summary>
    public int SourceLength { get; init; }

    /// <summary>Text, which may contain tabs but no line breaks: a run, or the value of a field.</summary>
    /// <param name="Value">The text to show, never empty.</param>
    /// <param name="Style">The formatting.</param>
    /// <param name="SourceOffset">The offset in the agent text of the paragraph.</param>
    /// <param name="SourceLength">The length in the agent text: that of <paramref name="Value"/> for a run, that of the cached text for a field.</param>
    /// <param name="IsField">Whether the text is the value of a field. A position inside it has no offset of its own in the agent text.</param>
    public sealed record Text(string Value, LayoutRunStyle Style, int SourceOffset, int SourceLength, bool IsField = false) : LayoutInline(Style, SourceOffset, SourceLength);

    /// <summary>A line break.</summary>
    /// <param name="Style">The formatting, which gives a line without other content its height.</param>
    /// <param name="SourceOffset">The offset in the agent text of the paragraph.</param>
    public sealed record Break(LayoutRunStyle Style, int SourceOffset) : LayoutInline(Style, SourceOffset, 1);

    /// <summary>An object that stands in the line like one character, such as an equation.</summary>
    /// <param name="Metrics">The size.</param>
    /// <param name="ObjectId">The handle that whoever built the input maps to the object.</param>
    /// <param name="Style">The formatting of the text around the object.</param>
    /// <param name="SourceOffset">The offset in the agent text of the paragraph.</param>
#pragma warning disable CA1716, CA1720 // The name is that of spec 12 section 3.4.
    public sealed record Object(InlineObjectMetrics Metrics, int ObjectId, LayoutRunStyle Style, int SourceOffset) : LayoutInline(Style, SourceOffset, 1);
#pragma warning restore CA1716, CA1720
}

/// <summary>The size of an inline object, in points.</summary>
/// <param name="WidthPt">The width.</param>
/// <param name="AscentPt">The height above the baseline.</param>
/// <param name="DescentPt">The depth below the baseline, positive downwards.</param>
public readonly record struct InlineObjectMetrics(float WidthPt, float AscentPt, float DescentPt);
