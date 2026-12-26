// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Text.Caching;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Shaping;

namespace PowerSharp.Text.Layout;

/// <summary>A part of an item that was shaped in one piece. An item has several after a line broke where its glyphs depend on each other.</summary>
/// <param name="ItemIndex">The index of the item.</param>
/// <param name="Start">The first code unit in the text of the paragraph.</param>
/// <param name="End">The index after the last code unit.</param>
/// <param name="Glyphs">The glyphs, or <see langword="null"/> for tabs, breaks, objects and text without any face.</param>
/// <param name="Synthetic">The synthetic bold and oblique of the glyphs; the widths of the clusters have the bold already.</param>
internal sealed record ShapedPiece(int ItemIndex, int Start, int End, ShapedText? Glyphs, SyntheticSelection Synthetic = default);

/// <summary>What a cluster is for line breaking.</summary>
internal enum LayoutClusterKind : byte
{
    /// <summary>Visible text.</summary>
    Text = 0,

    /// <summary>White space that hangs at the end of a line.</summary>
    Space = 1,

    /// <summary>A tab; its advance comes from the tab stops.</summary>
    Tab = 2,

    /// <summary>A line break.</summary>
    Break = 3,

    /// <summary>An inline object.</summary>
    Object = 4,
}

/// <summary>The smallest part of a line that is never divided: one or more grapheme clusters and their glyphs.</summary>
#pragma warning disable PSR003 // Float points, the unit that layout computes in (spec 12 section 3.4).
internal readonly record struct LayoutCluster
{
    private const int KindBits = 3;
    private const int UnsafeBit = 1 << KindBits;
    private const int CountShift = KindBits + 1;

    // The number of glyphs, whether the cluster is unsafe to break, and its kind; a layout has one cluster per character, so that its size counts.
    private readonly int _glyphs;

    internal LayoutCluster(int start, int length, int itemIndex, int pieceIndex, int glyphStart, int glyphCount, float advancePt, float spacingPt, LayoutClusterKind kind, bool isUnsafeToBreak)
    {
        Start = start;
        Length = length;
        ItemIndex = itemIndex;
        PieceIndex = pieceIndex;
        GlyphStart = glyphStart;
        AdvancePt = advancePt;
        SpacingPt = spacingPt;
        _glyphs = checked(glyphCount * (1 << CountShift)) | (isUnsafeToBreak ? UnsafeBit : 0) | (int)kind;
    }

    /// <summary>Gets the first code unit in the text of the paragraph.</summary>
    internal int Start { get; init; }

    /// <summary>Gets the number of code units.</summary>
    internal int Length { get; init; }

    /// <summary>Gets the index of the item.</summary>
    internal int ItemIndex { get; init; }

    /// <summary>Gets the index of the shaped piece that has the glyphs.</summary>
    internal int PieceIndex { get; init; }

    /// <summary>Gets the index of the first glyph in the piece.</summary>
    internal int GlyphStart { get; init; }

    /// <summary>Gets the advance along the line in points, with the character spacing.</summary>
    internal float AdvancePt { get; init; }

    /// <summary>Gets the part of the advance that is character spacing.</summary>
    internal float SpacingPt { get; init; }

    /// <summary>Gets the number of glyphs, which follow each other.</summary>
    internal int GlyphCount
    {
        get => _glyphs >> CountShift;
        init => _glyphs = checked(value * (1 << CountShift)) | (_glyphs & ((1 << CountShift) - 1));
    }

    /// <summary>Gets what the cluster is.</summary>
    internal LayoutClusterKind Kind
    {
        get => (LayoutClusterKind)(_glyphs & (UnsafeBit - 1));
        init => _glyphs = (_glyphs & ~(UnsafeBit - 1)) | (int)value;
    }

    /// <summary>Gets whether the glyphs change when a line breaks before the cluster (FR-LYT-150).</summary>
    internal bool IsUnsafeToBreak
    {
        get => (_glyphs & UnsafeBit) != 0;
        init => _glyphs = value ? _glyphs | UnsafeBit : _glyphs & ~UnsafeBit;
    }

    /// <summary>Gets the index after the last code unit.</summary>
    internal int End => Start + Length;
}
#pragma warning restore PSR003

/// <summary>A paragraph with the glyphs and the clusters of its items at one font scale.</summary>
/// <param name="Paragraph">The itemized paragraph.</param>
/// <param name="FontScale">The font scale of the autofit.</param>
/// <param name="Pieces">The shaped pieces, one for each item.</param>
/// <param name="Clusters">The clusters in text order; they partition the text. Nobody changes them after the paragraph is made.</param>
internal sealed record ShapedParagraph(ItemizedParagraph Paragraph, float FontScale, ShapedPiece[] Pieces, List<LayoutCluster> Clusters);

/// <summary>Shapes the items of a paragraph and measures their clusters (chapter 12 section 6.11.1 step 3).</summary>
internal sealed class ParagraphShaper
{
    private const float MinEmSize = 0.01f;

    // Text for which no font exists at all still takes space, so that lines break.
    private const float MissingFaceAdvance = 0.5f;

    private readonly ShapingCache? _cache;
    private readonly DiagnosticsReporter? _reporter;
    private readonly bool _disableLigatures;
    private readonly LayoutCompatibility _profile;

    /// <summary>Initializes a shaper.</summary>
    /// <param name="provider">The provider of the faces; its shaping cache is used when it has one.</param>
    /// <param name="reporter">The reporter that receives PS1207 for synthesized styles, or <see langword="null"/>.</param>
    /// <param name="disableLigatures">Whether optional ligatures are off (<see cref="TextLayoutOptions.DisableLigatures"/>).</param>
    /// <param name="profile">The compatibility profile, which says what a cell of horizontal digits in vertical text holds; <see langword="null"/> for that of PowerPoint.</param>
    internal ParagraphShaper(IFontProvider provider, DiagnosticsReporter? reporter = null, bool disableLigatures = false, LayoutCompatibility? profile = null)
    {
        ArgumentNullException.ThrowIfNull(provider);
        _cache = (provider as FontProvider)?.Shaping;
        _reporter = reporter;
        _disableLigatures = disableLigatures;
        _profile = profile ?? LayoutCompatibility.PowerPoint;
    }

    /// <summary>Gets the em size in points that an item is shaped at; it is greater than 0.</summary>
    internal static float GetEmSize(LayoutItem item, float fontScale)
    {
        return Math.Max(item.GetEmSize(fontScale), MinEmSize);
    }

    /// <summary>Shapes a paragraph.</summary>
    /// <param name="paragraph">The itemized paragraph.</param>
    /// <param name="fontScale">The font scale of the autofit, 1 for none.</param>
    /// <returns>The glyphs and clusters.</returns>
    internal ShapedParagraph Shape(ItemizedParagraph paragraph, float fontScale = 1)
    {
        ArgumentNullException.ThrowIfNull(paragraph);
        var pieces = new ShapedPiece[paragraph.Items.Count];
        var clusters = new List<LayoutCluster>(paragraph.Text.Length);
        for (int i = 0; i < pieces.Length; i++)
        {
            LayoutItem item = paragraph.Items[i];
            pieces[i] = ShapePiece(paragraph, i, i, item.Start, item.End, fontScale, clusters);
        }

        return new ShapedParagraph(paragraph, fontScale, pieces, clusters);
    }

    /// <summary>Shapes a part of an item and appends its clusters.</summary>
    /// <param name="paragraph">The itemized paragraph.</param>
    /// <param name="itemIndex">The index of the item.</param>
    /// <param name="pieceIndex">The index that the piece will have.</param>
    /// <param name="start">The first code unit of the part.</param>
    /// <param name="end">The index after the last code unit.</param>
    /// <param name="fontScale">The font scale.</param>
    /// <param name="clusters">Receives the clusters in text order.</param>
    /// <returns>The piece.</returns>
    internal ShapedPiece ShapePiece(ItemizedParagraph paragraph, int itemIndex, int pieceIndex, int start, int end, float fontScale, List<LayoutCluster> clusters)
    {
        LayoutItem item = paragraph.Items[itemIndex];
        if (item.Kind != LayoutItemKind.Text)
        {
            LayoutClusterKind kind = item.Kind switch
            {
                LayoutItemKind.Tab => LayoutClusterKind.Tab,
                LayoutItemKind.Break => LayoutClusterKind.Break,
                _ => LayoutClusterKind.Object,
            };
            float width = item.InlineObject is { } inlineObject ? inlineObject.Metrics.WidthPt * fontScale : 0;
            clusters.Add(new LayoutCluster(start, end - start, itemIndex, pieceIndex, 0, 0, width, 0, kind, isUnsafeToBreak: false));
            return new ShapedPiece(itemIndex, start, end, null);
        }

        float emSize = GetEmSize(item, fontScale);
        if (item.Face is not { } face)
        {
            var graphemes = new Unicode.GraphemeEnumerator(paragraph.Text.AsSpan(start, end - start));
            while (graphemes.MoveNext())
            {
                Add(clusters, paragraph, item, itemIndex, pieceIndex, start + graphemes.Start, start + graphemes.End, 0, 0, emSize * MissingFaceAdvance, isUnsafe: false);
            }

            return new ShapedPiece(itemIndex, start, end, null);
        }

        SyntheticSelection synthetic = SelectSynthetic(item, face);
        ShapingRequest request = CreateRequest(item, face, emSize) with { Coordinates = synthetic.Coordinates };
        ShapedText glyphs;
        OffsetMap? offsets = null;
        int offsetBase = 0;
        if (item.Mapped is { } mapped)
        {
            int from = FindMapped(mapped.Offsets, start - item.Start);
            int to = FindMapped(mapped.Offsets, end - item.Start);
            glyphs = Shape(mapped.Text, 0, mapped.Text.Length, from, to - from, request);
            offsets = mapped.Offsets;
            offsetBase = item.Start;
        }
        else
        {
            glyphs = Shape(paragraph.Text, item.Start, item.Length, start, end - start, request);
        }

        int firstCluster = clusters.Count;
        AddClusters(clusters, paragraph, itemIndex, pieceIndex, start, end, glyphs, offsets, offsetBase, emSize, synthetic);
        if (item.Orientation == LayoutItemOrientation.HorizontalInVertical)
        {
            TateChuYoko.JoinCells(clusters, firstCluster, (float)TateChuYoko.GetCellHeight(face, emSize, _profile), _profile.TateChuYokoDigits);
        }
        else if (item.Orientation == LayoutItemOrientation.Stacked)
        {
            VerticalLayout.StackCells(paragraph, clusters, firstCluster, (float)VerticalLayout.GetCellHeight(face, emSize, _profile));
        }

        return new ShapedPiece(itemIndex, start, end, glyphs, synthetic);
    }

    /// <summary>Shapes the hyphen that shows where a line breaks at a soft hyphen.</summary>
    /// <param name="item">The item of the soft hyphen.</param>
    /// <param name="fontScale">The font scale.</param>
    /// <returns>The glyphs and their advance, or <see langword="null"/> without a face.</returns>
    internal LineHyphen? ShapeHyphen(LayoutItem item, float fontScale)
    {
        if (item.Face is not { } face)
        {
            return null;
        }

        float emSize = GetEmSize(item, fontScale);
        SyntheticSelection synthetic = SelectSynthetic(item, face);
        ShapedText glyphs = Shape("-", 0, 1, 0, 1, CreateRequest(item, face, emSize) with { Coordinates = synthetic.Coordinates });
        float advance = 0;
        foreach (GlyphPosition position in glyphs.Positions)
        {
            advance += synthetic.Widen((glyphs.IsVertical ? -position.YAdvance : position.XAdvance) * emSize / face.UnitsPerEm, emSize);
        }

        return new LineHyphen(glyphs, advance + CharacterSpacing.Get(item, "-"));
    }

    /// <summary>Shapes a part of an item, from the cache of the provider when it can.</summary>
    private ShapedText Shape(string context, int itemStart, int itemLength, int start, int length, in ShapingRequest request)
    {
        if (_cache is null)
        {
            return TextShaper.Shared.Shape(context, start, length, request);
        }

        return start == itemStart && length == itemLength
            ? _cache.Shape(context, start, length, request)
            : _cache.ShapeSlice(context, itemStart, itemLength, start, length, request);
    }

    private SyntheticSelection SelectSynthetic(LayoutItem item, FontFace face)
    {
        return item.SyntheticBold || item.SyntheticItalic
            ? SyntheticStyles.Select(face, item.SyntheticBold, item.SyntheticItalic, item.Typeface, item.Slot, _reporter)
            : default;
    }

    /// <summary>Shapes a whole text, from the cache of the provider when it can.</summary>
    internal ShapedText Shape(string text, in ShapingRequest request)
    {
        return Shape(text, 0, text.Length, 0, text.Length, request);
    }

    /// <summary>Gets what is asked of the shaper for the text of an item, without the coordinates of a synthetic style.</summary>
    internal ShapingRequest CreateRequest(LayoutItem item, FontFace face, float emSize)
    {
        LayoutRunStyle style = item.Style;
        var script = ScriptTag.FromScript(item.Script);
        var features = new FeatureSettings
        {
            DisableLigatures = _disableLigatures
                || item.Orientation == LayoutItemOrientation.Stacked
                || (!_profile.SimpleScriptLigatures && ScriptShaper.For(script) == ScriptShaper.Default),
            CharacterSpacing = Length.FromPoints(style.SpacingPt),
            SmallCaps = item.UsesSmallCapsFeature,
            KerningMinSize = Length.FromPoints(style.KerningMinSizePt),
        };
        bool upright = item.Orientation == LayoutItemOrientation.Upright;
        bool leftToRight = upright || item.Orientation == LayoutItemOrientation.Stacked;
        return new ShapingRequest(
            face,
            emSize,
            item.IsRightToLeft && !leftToRight ? TextDirection.RightToLeft : TextDirection.LeftToRight,
            script,
            LanguageSystemTag.FromLanguage(style.Language),
            upright,
            features);
    }

    private static void AddClusters(List<LayoutCluster> clusters, ItemizedParagraph paragraph, int itemIndex, int pieceIndex, int start, int end, ShapedText glyphs, OffsetMap? offsets, int offsetBase, float emSize, SyntheticSelection synthetic)
    {
        float unit = emSize / glyphs.Face.UnitsPerEm;
        LayoutItem item = paragraph.Items[itemIndex];
        ReadOnlySpan<int> sources = glyphs.Clusters;
        ReadOnlySpan<GlyphPosition> positions = glyphs.Positions;
        ReadOnlySpan<GlyphFlags> flags = glyphs.Flags;
        int count = glyphs.GlyphCount;
        int step = glyphs.Direction == TextDirection.RightToLeft ? -1 : 1;
        int glyph = step > 0 ? 0 : count - 1;
        int position = start;
        while (glyph >= 0 && glyph < count)
        {
            int cluster = sources[glyph];
            int first = glyph;
            float advance = 0;
            GlyphFlags clusterFlags = GlyphFlags.None;
            while (glyph >= 0 && glyph < count && sources[glyph] == cluster)
            {
                advance += synthetic.Widen((glyphs.IsVertical ? -positions[glyph].YAdvance : positions[glyph].XAdvance) * unit, emSize);
                clusterFlags |= flags[glyph];
                glyph += step;
            }

            int next = glyph >= 0 && glyph < count ? ToText(sources[glyph]) : end;
            if (next <= position)
            {
                // Two glyph clusters of one character: a symbol whose replacement has several characters.
                next = position;
            }

            Add(clusters, paragraph, item, itemIndex, pieceIndex, position, next, Math.Min(first, glyph - step), Math.Abs(glyph - first), advance, position > start && (clusterFlags & GlyphFlags.UnsafeToBreak) != 0);
            position = next;
        }

        if (position < end)
        {
            // A shaper that gave no glyph for the rest.
            Add(clusters, paragraph, item, itemIndex, pieceIndex, position, end, 0, 0, 0, isUnsafe: false);
        }

        int ToText(int source)
        {
            return offsets is null ? source : offsetBase + offsets[source];
        }
    }

    private static void Add(List<LayoutCluster> clusters, ItemizedParagraph paragraph, LayoutItem item, int itemIndex, int pieceIndex, int start, int end, int glyphStart, int glyphCount, float advance, bool isUnsafe)
    {
        ReadOnlySpan<char> text = paragraph.Text.AsSpan(start, end - start);
        float spacing = CharacterSpacing.Get(item, text);
        LayoutClusterKind kind = IsSpace(text) ? LayoutClusterKind.Space : LayoutClusterKind.Text;
        clusters.Add(new LayoutCluster(start, end - start, itemIndex, pieceIndex, glyphStart, glyphCount, advance + spacing, spacing, kind, isUnsafe));
    }

    private static bool IsSpace(ReadOnlySpan<char> text)
    {
        foreach (char c in text)
        {
            if (!LineBreakOpportunities.IsHangingSpace(c))
            {
                return false;
            }
        }

        return !text.IsEmpty;
    }

    private static int FindMapped(OffsetMap offsets, int source)
    {
        int index = 0;
        while (index < offsets.Length && offsets[index] < source)
        {
            index++;
        }

        return index;
    }
}
