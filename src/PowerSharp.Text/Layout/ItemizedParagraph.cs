// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Primitives.Unicode;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Unicode;

namespace PowerSharp.Text.Layout;

/// <summary>What an item of a paragraph is.</summary>
internal enum LayoutItemKind
{
    /// <summary>Text to shape.</summary>
    Text = 0,

    /// <summary>One tab character (U+0009); its width comes from the tab stops.</summary>
    Tab = 1,

    /// <summary>One line break (U+2028).</summary>
    Break = 2,

    /// <summary>One inline object (U+FFFC).</summary>
    Object = 3,
}

/// <summary>How the characters of an item stand in the line.</summary>
internal enum LayoutItemOrientation
{
    /// <summary>The item is laid out along a horizontal line.</summary>
    Horizontal = 0,

    /// <summary>The characters stand upright, one below the other, in a vertical line.</summary>
    Upright = 1,

    /// <summary>The item is shaped like horizontal text and rotated 90 degrees clockwise in a vertical line.</summary>
    Sideways = 2,

    /// <summary>Digits that stand side by side in the cells of a vertical line (<see cref="TateChuYoko"/>).</summary>
    HorizontalInVertical = 3,

    /// <summary>The characters have the glyphs of horizontal text and stand upright, each in a cell of its own (<see cref="VerticalLayout.IsStacked"/>).</summary>
    Stacked = 4,
}

/// <summary>The characters that replace those of an item because its symbol font was replaced by a Unicode font (FR-LYT-072).</summary>
/// <param name="Text">The text to shape.</param>
/// <param name="Offsets">The offsets of <paramref name="Text"/> in the text of the item.</param>
internal sealed record MappedItemText(string Text, OffsetMap Offsets);

/// <summary>
/// A stretch of a paragraph that is shaped in one piece: one bidi level, script, font slot, face, size, style, language and orientation
/// (FR-LYT-191).
/// </summary>
internal sealed record LayoutItem
{
    /// <summary>Gets what the item is.</summary>
    public required LayoutItemKind Kind { get; init; }

    /// <summary>Gets the index of the first code unit in <see cref="ItemizedParagraph.Text"/>.</summary>
    public required int Start { get; init; }

    /// <summary>Gets the number of code units; at least 1.</summary>
    public required int Length { get; init; }

    /// <summary>Gets the index after the last code unit.</summary>
    public int End => Start + Length;

    /// <summary>Gets the index of the inline of the paragraph that the item starts in.</summary>
    public required int InlineIndex { get; init; }

    /// <summary>Gets the style of the text.</summary>
    public required LayoutRunStyle Style { get; init; }

    /// <summary>Gets the bidi level after rules I1 and I2, before the rules for a line.</summary>
    public byte Level { get; init; }

    /// <summary>Gets a value indicating whether the item runs from right to left.</summary>
    public bool IsRightToLeft => (Level & 1) != 0;

    /// <summary>Gets the script that the item is shaped with.</summary>
    public UnicodeScript Script { get; init; } = UnicodeScript.Common;

    /// <summary>Gets the font slot that gave the typeface.</summary>
    public FontSlot Slot { get; init; }

    /// <summary>Gets the face, or <see langword="null"/> when the provider has no face at all.</summary>
    public FontFace? Face { get; init; }

    /// <summary>Gets the typeface that the text asks for, which can be another one than that of <see cref="Face"/>.</summary>
    public string Typeface { get; init; } = string.Empty;

    /// <summary>Gets a value indicating whether the face has to be emboldened.</summary>
    public bool SyntheticBold { get; init; }

    /// <summary>Gets a value indicating whether the face has to be slanted.</summary>
    public bool SyntheticItalic { get; init; }

    /// <summary>Gets where <see cref="Face"/> came from.</summary>
    public FallbackOrigin Origin { get; init; }

    /// <summary>Gets what changed on the way from <see cref="Typeface"/> to the face of the run, which a fallback face may stand for.</summary>
    public IReadOnlyList<FontSubstitutionInfo> PrimarySubstitutions { get; init; } = [];

    /// <summary>Gets a value indicating whether the item is shaped with the small capitals of the face.</summary>
    public bool UsesSmallCapsFeature { get; init; }

    /// <summary>Gets the factor on the size of the style: synthesized small capitals, superscript and subscript are smaller.</summary>
    public float SizeScale { get; init; } = 1;

    /// <summary>Gets how the characters stand in the line.</summary>
    public LayoutItemOrientation Orientation { get; init; }

    /// <summary>Gets the characters to shape in place of those of the paragraph, or <see langword="null"/>.</summary>
    public MappedItemText? Mapped { get; init; }

    /// <summary>Gets the inline object of an item of the kind <see cref="LayoutItemKind.Object"/>.</summary>
    public LayoutInline.Object? InlineObject { get; init; }

    /// <summary>Gets the em size in points.</summary>
    /// <param name="fontScale">The font scale of the autofit, 1 for none.</param>
    /// <returns>The size.</returns>
    internal float GetEmSize(float fontScale)
    {
        return AutofitScaling.ScaleSize(Style.SizePt, fontScale) * SizeScale;
    }

    /// <summary>Tells whether the item can grow by the one after it: everything but the position is equal.</summary>
    internal bool CanMergeWith(LayoutItem next)
    {
        return Kind == LayoutItemKind.Text
            && next.Kind == LayoutItemKind.Text
            && Mapped is null
            && next.Mapped is null
            && End == next.Start
            && Level == next.Level
            && Script == next.Script
            && Slot == next.Slot
            && ReferenceEquals(Face, next.Face)
            && SyntheticBold == next.SyntheticBold
            && SyntheticItalic == next.SyntheticItalic
            && Origin == next.Origin
            && UsesSmallCapsFeature == next.UsesSmallCapsFeature
            && SizeScale.Equals(next.SizeScale)
            && Orientation == next.Orientation
            && (ReferenceEquals(Style, next.Style) || Style.Equals(next.Style));
    }
}

/// <summary>Where the text of one inline is in the text of an itemized paragraph.</summary>
/// <param name="Inline">The inline.</param>
/// <param name="Start">The index of its first code unit.</param>
/// <param name="Length">The number of code units.</param>
/// <param name="Offsets">The offsets back to the value of the inline, or <see langword="null"/> when its text did not change.</param>
internal readonly record struct InlineSpan(LayoutInline Inline, int Start, int Length, OffsetMap? Offsets)
{
    /// <summary>Gets the index after the last code unit.</summary>
    internal int End => Start + Length;
}

/// <summary>
/// A paragraph after steps 1 to 3 of chapter 12 section 6.11.1: its text in logical order with caps applied, the bidi levels and the
/// items. It does not depend on the font scale or the width, so the autofit search builds it once.
/// </summary>
internal sealed class ItemizedParagraph
{
    private readonly InlineSpan[] _spans;
    private readonly MappedItemText? _letters;

    /// <summary>Initializes the paragraph.</summary>
    /// <param name="source">The paragraph of the layout input.</param>
    /// <param name="text">The text that is laid out.</param>
    /// <param name="spans">Where the text of each inline is.</param>
    /// <param name="bidi">The bidi levels.</param>
    /// <param name="items">The items.</param>
    /// <param name="endItem">The item of the end of the paragraph.</param>
    /// <param name="letters">The text with the letters that synthesized small capitals stand for and the offsets of <paramref name="text"/> in it, or <see langword="null"/> without such capitals.</param>
    internal ItemizedParagraph(LayoutParagraph source, string text, InlineSpan[] spans, BidiParagraph bidi, IReadOnlyList<LayoutItem> items, LayoutItem endItem, MappedItemText? letters = null)
    {
        Source = source;
        Text = text;
        _spans = spans;
        Bidi = bidi;
        Items = items;
        EndItem = endItem;
        _letters = letters;
    }

    /// <summary>Gets the paragraph of the layout input.</summary>
    public LayoutParagraph Source { get; }

    /// <summary>Gets the text that is laid out: runs with caps applied, U+2028 for line breaks and U+FFFC for objects.</summary>
    public string Text { get; }

    /// <summary>Gets where the text of each inline is, in text order.</summary>
    public IReadOnlyList<InlineSpan> Spans => _spans;

    /// <summary>Gets the bidi levels and the reordering of lines.</summary>
    public BidiParagraph Bidi { get; }

    /// <summary>Gets the items in text order; they partition the text.</summary>
    public IReadOnlyList<LayoutItem> Items { get; }

    /// <summary>
    /// Gets an empty item with the style and the face of the end of the paragraph: it gives the height of a line without any text.
    /// </summary>
    public LayoutItem EndItem { get; }

    /// <summary>Gets the range of the model text that a range of <see cref="Text"/> shows.</summary>
    /// <param name="start">The first code unit.</param>
    /// <param name="length">The number of code units.</param>
    /// <returns>
    /// The range in the offsets of <see cref="LayoutInline.SourceOffset"/>. A field is always covered wholly, because its characters are
    /// not in the model.
    /// </returns>
    internal (int Offset, int Length) GetModelRange(int start, int length)
    {
        if (_spans.Length == 0)
        {
            return (0, 0);
        }

        (int from, int fromLength) = MapInSpan(FindSpan(start), start, length);
        if (length == 0)
        {
            return (from, 0);
        }

        int last = FindSpan(start + length - 1);
        (int lastStart, int lastLength) = MapInSpan(last, Math.Max(start, _spans[last].Start), start + length - Math.Max(start, _spans[last].Start));
        _ = fromLength;
        return (from, Math.Max(0, lastStart + lastLength - from));
    }

    /// <summary>
    /// Gets the text that a glyph run carries for a range of <see cref="Text"/>, for extraction and search. Small capitals are a form of the lower-case
    /// letters, so synthesized ones give these letters, as those of the <c>smcp</c> feature do; the text of <c>cap="all"</c> is the capitals.
    /// </summary>
    /// <param name="start">The first code unit.</param>
    /// <param name="length">The number of code units.</param>
    /// <returns>The text and the index of its first code unit in the text that <see cref="GetRunRange"/> refers to.</returns>
    internal (string Text, int Start) GetRunText(int start, int length)
    {
        (int from, int count) = GetRunRange(start, length);
        return ((_letters?.Text ?? Text).Substring(from, count), from);
    }

    /// <summary>Gets the range of the text for glyph runs that a range of <see cref="Text"/> stands for (see <see cref="GetRunText"/>).</summary>
    /// <param name="start">The first code unit.</param>
    /// <param name="length">The number of code units.</param>
    /// <returns>The range; it has a letter wholly when the range has only a part of its capitals, such as one S of a sharp s.</returns>
    internal (int Start, int Length) GetRunRange(int start, int length)
    {
        return _letters is null ? (start, length) : _letters.Offsets.GetSourceRange(start, length);
    }

    /// <summary>Gets the index of the item that has a code unit.</summary>
    /// <param name="index">The index in <see cref="Text"/>.</param>
    internal int FindItem(int index)
    {
        int low = 0;
        int high = Items.Count - 1;
        while (low < high)
        {
            int middle = (low + high + 1) / 2;
            if (Items[middle].Start <= index)
            {
                low = middle;
            }
            else
            {
                high = middle - 1;
            }
        }

        return low;
    }

    /// <summary>Gets the index of the span that has a code unit; the last one for the end of the text.</summary>
    internal int FindSpan(int index)
    {
        int low = 0;
        int high = _spans.Length - 1;
        while (low < high)
        {
            int middle = (low + high) / 2;
            if (_spans[middle].End > index)
            {
                high = middle;
            }
            else
            {
                low = middle + 1;
            }
        }

        return low;
    }

    private (int Offset, int Length) MapInSpan(int index, int start, int length)
    {
        InlineSpan span = _spans[index];
        LayoutInline inline = span.Inline;
        if (start >= span.End)
        {
            return (inline.SourceOffset + inline.SourceLength, 0);
        }

        if (inline is not LayoutInline.Text text || text.IsField || text.Value.Length != text.SourceLength)
        {
            return (inline.SourceOffset, inline.SourceLength);
        }

        int local = start - span.Start;
        int count = Math.Min(length, span.End - start);
        if (span.Offsets is null)
        {
            return (inline.SourceOffset + local, count);
        }

        (int sourceStart, int sourceLength) = span.Offsets.GetSourceRange(local, count);
        return (inline.SourceOffset + sourceStart, sourceLength);
    }
}
