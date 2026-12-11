// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Text.Shaping;

/// <summary>What the shaping stages know about a glyph of the buffer besides its ID and cluster.</summary>
[Flags]
internal enum GlyphProperties : ushort
{
    /// <summary>No property.</summary>
    None = 0,

    /// <summary>A mark: <c>GDEF</c> glyph class 3, or, when the face has no glyph classes, a character of General_Category Mn or Me that is not default-ignorable.</summary>
    Mark = 1 << 0,

    /// <summary>A glyph that replaced several glyphs (set by the substitution stage).</summary>
    Ligature = 1 << 1,

    /// <summary>The character is Default_Ignorable_Code_Point: the finishing stage hides it (chapter 12 section 6.10.1, step 7).</summary>
    DefaultIgnorable = 1 << 2,

    /// <summary>The character is a variation selector (Variation_Selector: U+180B to U+180D, U+180F, U+FE00 to U+FE0F, U+E0100 to U+E01EF).</summary>
    VariationSelector = 1 << 3,

    /// <summary>The glyph is the glyph of a variation sequence of the <c>cmap</c> format 14 subtable.</summary>
    VariationSequence = 1 << 4,

    /// <summary>The face maps no glyph to the character: the glyph is 0 (<c>.notdef</c>).</summary>
    Unmapped = 1 << 5,

    /// <summary>The character was replaced by its Bidi_Mirroring_Glyph (chapter 12 section 6.8).</summary>
    Mirrored = 1 << 6,
}

/// <summary>One glyph of a <see cref="ShapingBuffer"/>.</summary>
internal struct GlyphInfo
{
    /// <summary>The character the glyph stands for, after normalization and mirroring; for a ligature, the character of its first component.</summary>
    public int CodePoint;

    /// <summary>The UTF-16 index, in the context text, of the start of the cluster.</summary>
    public int Cluster;

    /// <summary>The glyph ID; 0 until the mapping stage runs.</summary>
    public ushort GlyphId;

    /// <summary>The properties.</summary>
    public GlyphProperties Properties;

    /// <summary>The Canonical_Combining_Class of <see cref="CodePoint"/>.</summary>
    public byte CombiningClass;

    /// <summary>The feature mask (<see cref="FeaturePlan"/>): a lookup applies to the glyph when its mask shares a bit with this one.</summary>
    public uint Mask;
}

/// <summary>
/// The working buffer of <see cref="TextShaper"/> (chapter 12 section 6.10, FR-LYT-140, FR-LYT-149): the glyph infos and positions of
/// one item in logical order, each glyph with the UTF-16 index of its cluster in the context text.
/// </summary>
/// <remarks>
/// <para>
/// The stages of chapter 12 section 6.10.1 run on the buffer in order. The normalization stage fills it with one entry per character,
/// all characters of a grapheme cluster sharing the cluster of its first code unit; the mapping stage gives every entry a glyph; later
/// stages substitute, reorder and position glyphs. Whatever they do, a stage that joins glyphs of several clusters merges those
/// clusters (<see cref="MergeClusters"/>), and the finishing stage makes the clusters monotonic (<see cref="MakeClustersMonotonic"/>),
/// so every glyph of the result maps to one UTF-16 range made of whole grapheme clusters.
/// </para>
/// <para>
/// The buffer may hold at most <see cref="MaxLength"/> glyphs, <c>Shaping.MaxBufferFactor</c> (32) per UTF-16 code unit of the item
/// (chapter 12 section 8.2); a stage that would grow it further stops and reports PS1220 (T12.04.07).
/// </para>
/// </remarks>
internal sealed class ShapingBuffer
{
    /// <summary>The most glyphs per UTF-16 code unit of the item: <c>Shaping.MaxBufferFactor</c> (chapter 12 section 8.2).</summary>
    public const int MaxBufferFactor = 32;

    private const int MinimumCapacity = 8;

    private GlyphInfo[] _info;
    private GlyphPosition[] _positions;
    private int _count;

    /// <summary>Initializes an empty buffer for an item.</summary>
    /// <param name="textStart">The UTF-16 index of the item in the context text.</param>
    /// <param name="textLength">The number of UTF-16 code units of the item.</param>
    /// <param name="direction">The direction of the item.</param>
    /// <param name="vertical"><see langword="true"/> for vertical text.</param>
    public ShapingBuffer(int textStart, int textLength, TextDirection direction, bool vertical)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(textStart);
        ArgumentOutOfRangeException.ThrowIfNegative(textLength);
        TextStart = textStart;
        TextLength = textLength;
        Direction = direction;
        IsVertical = vertical;
        MaxLength = (int)Math.Min(Array.MaxLength, Math.Max((long)textLength * MaxBufferFactor, MinimumCapacity));
        int capacity = Math.Max(textLength, MinimumCapacity);
        _info = new GlyphInfo[capacity];
        _positions = new GlyphPosition[capacity];
    }

    /// <summary>Gets the UTF-16 index of the item in the context text.</summary>
    public int TextStart { get; }

    /// <summary>Gets the number of UTF-16 code units of the item.</summary>
    public int TextLength { get; }

    /// <summary>Gets the direction of the item.</summary>
    public TextDirection Direction { get; }

    /// <summary>Gets a value indicating whether the item is vertical text.</summary>
    public bool IsVertical { get; }

    /// <summary>Gets the most glyphs the buffer may hold: <see cref="MaxBufferFactor"/> per UTF-16 code unit of the item.</summary>
    public int MaxLength { get; }

    /// <summary>Gets the number of glyphs.</summary>
    public int Count => _count;

    /// <summary>Gets the glyph infos, in logical order.</summary>
    public Span<GlyphInfo> Info => _info.AsSpan(0, _count);

    /// <summary>Gets the glyph positions, parallel to <see cref="Info"/>.</summary>
    public Span<GlyphPosition> Positions => _positions.AsSpan(0, _count);

    /// <summary>Appends a character, with glyph 0 and a zero position.</summary>
    /// <param name="codePoint">The character.</param>
    /// <param name="cluster">The UTF-16 index of its cluster in the context text.</param>
    /// <returns><see langword="false"/>, and nothing appended, when the buffer holds <see cref="MaxLength"/> glyphs already.</returns>
    public bool TryAdd(int codePoint, int cluster)
    {
        if (_count >= MaxLength)
        {
            return false;
        }

        if (_count == _info.Length)
        {
            int capacity = (int)Math.Min(MaxLength, (long)_info.Length * 2);
            Array.Resize(ref _info, capacity);
            Array.Resize(ref _positions, capacity);
        }

        _info[_count] = new GlyphInfo { CodePoint = codePoint, Cluster = cluster };
        _positions[_count] = default;
        _count++;
        return true;
    }

    /// <summary>
    /// Gives the glyphs <paramref name="start"/> to <paramref name="end"/> (exclusive) one cluster, the smallest of their clusters, and
    /// extends the merge to the neighbouring glyphs that shared a cluster with the first or the last of them, so that no cluster is split.
    /// A stage calls this when it joins or reorders glyphs of several clusters (a ligature, a reordered syllable).
    /// </summary>
    /// <param name="start">The first glyph.</param>
    /// <param name="end">The glyph after the last.</param>
    public void MergeClusters(int start, int end)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(start);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(end, _count);
        if (end - start < 2)
        {
            return;
        }

        Span<GlyphInfo> info = Info;
        int smallest = int.MaxValue;
        for (int i = start; i < end; i++)
        {
            smallest = Math.Min(smallest, info[i].Cluster);
        }

        while (start > 0 && info[start - 1].Cluster == info[start].Cluster)
        {
            start--;
        }

        while (end < info.Length && info[end].Cluster == info[end - 1].Cluster)
        {
            end++;
        }

        for (int i = start; i < end; i++)
        {
            info[i].Cluster = smallest;
        }
    }

    /// <summary>
    /// Makes the clusters non-decreasing in logical order (FR-LYT-149): every run of glyphs whose clusters cross, so that a glyph comes
    /// before a glyph of an earlier cluster, becomes one cluster with the smallest value of the run. The work is linear in the number
    /// of glyphs.
    /// </summary>
    /// <remarks>
    /// A boundary between glyphs <c>i - 1</c> and <c>i</c> survives when every glyph before it has a smaller cluster than every glyph
    /// after it; the glyphs between two surviving boundaries are merged. Clusters that already grow are left unchanged.
    /// </remarks>
    public void MakeClustersMonotonic()
    {
        Span<GlyphInfo> info = Info;
        if (info.Length < 2)
        {
            return;
        }

        int[] rented = ArrayPool<int>.Shared.Rent(info.Length);
        try
        {
            Span<int> suffixMinimum = rented.AsSpan(0, info.Length);
            int minimum = int.MaxValue;
            for (int i = info.Length - 1; i >= 0; i--)
            {
                minimum = Math.Min(minimum, info[i].Cluster);
                suffixMinimum[i] = minimum;
            }

            int segmentStart = 0;
            int prefixMaximum = info[0].Cluster;
            for (int i = 1; i <= info.Length; i++)
            {
                if (i < info.Length && prefixMaximum >= suffixMinimum[i])
                {
                    prefixMaximum = Math.Max(prefixMaximum, info[i].Cluster);
                    continue;
                }

                // The glyphs segmentStart to i - 1 form one segment; its smallest cluster is the suffix minimum at its start.
                int value = suffixMinimum[segmentStart];
                for (int k = segmentStart; k < i; k++)
                {
                    info[k].Cluster = value;
                }

                if (i < info.Length)
                {
                    segmentStart = i;
                    prefixMaximum = Math.Max(prefixMaximum, info[i].Cluster);
                }
            }
        }
        finally
        {
            ArrayPool<int>.Shared.Return(rented);
        }
    }

    /// <summary>Makes the result: the glyphs in visual order (reversed for a right-to-left item), with their clusters, positions and flags.</summary>
    /// <param name="face">The face the glyph IDs belong to.</param>
    /// <returns>The shaped text.</returns>
    public ShapedText ToShapedText(FontFace face)
    {
        int count = _count;
        ushort[] glyphIds = new ushort[count];
        int[] clusters = new int[count];
        var positions = new GlyphPosition[count];
        var flags = new GlyphFlags[count];
        bool reverse = Direction == TextDirection.RightToLeft;
        for (int i = 0; i < count; i++)
        {
            int target = reverse ? count - 1 - i : i;
            ref readonly GlyphInfo info = ref _info[i];
            glyphIds[target] = info.GlyphId;
            clusters[target] = info.Cluster;
            positions[target] = _positions[i];
            flags[target] = ToFlags(info.Properties);
        }

        return new ShapedText(face, TextStart, TextLength, Direction, IsVertical, glyphIds, clusters, positions, flags);
    }

    private static GlyphFlags ToFlags(GlyphProperties properties)
    {
        GlyphFlags flags = GlyphFlags.None;
        if ((properties & GlyphProperties.Mark) != 0)
        {
            flags |= GlyphFlags.Mark;
        }

        if ((properties & GlyphProperties.Ligature) != 0)
        {
            flags |= GlyphFlags.Ligature;
        }

        return flags;
    }
}
