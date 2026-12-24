// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Text;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Shaping;
using PowerSharp.Text.Unicode;

namespace PowerSharp.Text.Caching;

/// <summary>
/// Shaping results per (text, face, instance, script, language, direction, features), bounded by <c>Shaping.CacheEntries</c> and by
/// bytes (FR-LYT-412). The cache is transparent: <see cref="Shape"/> gives what <see cref="TextShaper.Shape"/> gives.
/// </summary>
/// <remarks>
/// <para>
/// The key also holds the characters around the item that a shaper can look at: back to the nearest character that is not of joining
/// type Transparent and on to the next one, each at most <see cref="ArabicJoining.MaxContextScan"/> code points (Arabic and USE
/// joining, and the word-initial form of Indic scripts, which looks at the one character before). The em size matters only through the
/// kerning threshold. <see cref="ShapingRequest"/> has no variation instance, so shaping is that of the default instance.
/// </para>
/// <para>Entries hold glyph data only, never the face, so that the face cache can let a face go.</para>
/// </remarks>
internal sealed class ShapingCache
{
    /// <summary>The default of <c>Shaping.CacheEntries</c>.</summary>
    internal const int DefaultMaxEntries = 16_384;

    /// <summary>The bound on the bytes of all entries, so that 16,384 long items cannot take memory without limit.</summary>
    internal const long DefaultCapacityBytes = 32L * 1024 * 1024;

    /// <summary>Longer items are shaped without the cache: the cache is for words.</summary>
    internal const int MaxItemLength = 4096;

    private const long EntryOverheadBytes = 256;
    private const long GlyphBytes = sizeof(ushort) + sizeof(int) + (4 * sizeof(int)) + sizeof(int);

    private readonly ByteBoundedLru<Key, Entry> _words;

    internal ShapingCache(int maxEntries = DefaultMaxEntries, long capacityBytes = DefaultCapacityBytes)
    {
        _words = new ByteBoundedLru<Key, Entry>(TextCacheMetrics.Shaping, capacityBytes, maxEntries);
    }

    internal long SizeInBytes => _words.SizeInBytes;

    internal int Count => _words.Count;

    internal long Hits => _words.Hits;

    internal long Misses => _words.Misses;

    /// <summary>Shapes an item as <see cref="TextShaper.Shape"/> does, from the cache when the same item was shaped before.</summary>
    internal ShapedText Shape(string context, int start, int length, in ShapingRequest request)
    {
        // Arguments that the shaper rejects go to it, so that it names them; empty and very long items are not kept.
        if (start < 0 || length <= 0 || length > MaxItemLength || length > context.Length - start
            || request.Face is not { } face || !float.IsFinite(request.EmSize) || request.EmSize <= 0 || !Enum.IsDefined(request.Direction))
        {
            return TextShaper.Shared.Shape(context, start, length, request);
        }

        var key = new Key(
            context.Substring(start, length),
            context[ContextStart(context, start)..start],
            context[(start + length)..ContextEnd(context, start + length)],
            face.Id,
            face.MetricOverrides,
            request.Direction,
            request.Script,
            request.Language,
            request.Vertical,
            request.Features.AreLigaturesEnabled,
            request.Features.IsKerningEnabled(request.EmSize),
            request.Features.SmallCaps,
            request.Coordinates);
        if (_words.TryGet(key, out Entry entry))
        {
            return entry.ToShapedText(face, start, length, request);
        }

        ShapedText shaped = TextShaper.Shared.Shape(context, start, length, request);
        var added = Entry.Of(shaped);
        long bytes = EntryOverheadBytes + (sizeof(char) * (long)(key.Text.Length + key.Before.Length + key.After.Length)) + (shaped.GlyphCount * GlyphBytes);
        _ = _words.Add(key, added, bytes);
        return shaped;
    }

    /// <summary>
    /// Shapes a part of an item, reusing the shaped item when both ends of the part are cluster starts that are not
    /// <see cref="GlyphFlags.UnsafeToBreak"/>, and shaping the part otherwise (FR-LYT-150, FR-LYT-412). Glyphs, clusters and positions
    /// are those of shaping the part; <see cref="GlyphFlags.UnsafeToConcat"/> may be set on more glyphs.
    /// </summary>
    internal ShapedText ShapeSlice(string context, int itemStart, int itemLength, int start, int length, in ShapingRequest request)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(itemStart);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(itemLength, context.Length - itemStart);
        ArgumentOutOfRangeException.ThrowIfLessThan(start, itemStart);
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(length, itemStart + itemLength - start);

        // Without a stated script the part could be detected as another script than the item.
        if ((start == itemStart && length == itemLength) || length == 0 || itemLength > MaxItemLength || request.Script.IsUnspecified)
        {
            return Shape(context, start, length, request);
        }

        ShapedText item = Shape(context, itemStart, itemLength, request);
        int end = start + length;
        if ((start != itemStart && !IsSafeBreak(item, start)) || (end != itemStart + itemLength && !IsSafeBreak(item, end)))
        {
            return Shape(context, start, length, request);
        }

        ReadOnlySpan<int> clusters = item.Clusters;
        int first = -1;
        int count = 0;
        for (int i = 0; i < clusters.Length; i++)
        {
            if (clusters[i] >= start && clusters[i] < end)
            {
                first = first < 0 ? i : first;
                count++;
            }
        }

        first = Math.Max(first, 0);
        GlyphFlags[] flags = item.Flags.Slice(first, count).ToArray();
        for (int i = 0; i < flags.Length; i++)
        {
            // As after shaping: nothing precedes the first cluster of an item.
            if (clusters[first + i] == start)
            {
                flags[i] &= ~(GlyphFlags.UnsafeToBreak | GlyphFlags.UnsafeToConcat);
            }
        }

        return new ShapedText(
            item.Face,
            start,
            length,
            item.Direction,
            item.IsVertical,
            item.GlyphIds.Slice(first, count).ToArray(),
            clusters.Slice(first, count).ToArray(),
            item.Positions.Slice(first, count).ToArray(),
            flags);
    }

    internal void Clear()
    {
        _words.Clear();
    }

    private static bool IsSafeBreak(ShapedText item, int index)
    {
        bool found = false;
        for (int i = 0; i < item.GlyphCount; i++)
        {
            if (item.Clusters[i] == index)
            {
                if ((item.Flags[i] & GlyphFlags.UnsafeToBreak) != 0)
                {
                    return false;
                }

                found = true;
            }
        }

        return found;
    }

    private static int ContextStart(ReadOnlySpan<char> context, int start)
    {
        for (int scanned = 0; start > 0 && scanned < ArabicJoining.MaxContextScan; scanned++)
        {
            _ = Rune.DecodeLastFromUtf16(context[..start], out Rune rune, out int length);
            start -= length;
            if (UnicodeTables.GetJoiningType(rune.Value) != UcdJoiningType.Transparent)
            {
                break;
            }
        }

        return start;
    }

    private static int ContextEnd(ReadOnlySpan<char> context, int end)
    {
        for (int scanned = 0; end < context.Length && scanned < ArabicJoining.MaxContextScan; scanned++)
        {
            OperationStatus status = Rune.DecodeFromUtf16(context[end..], out Rune rune, out int length);
            end += status == OperationStatus.Done ? length : 1;
            if (UnicodeTables.GetJoiningType(rune.Value) != UcdJoiningType.Transparent)
            {
                break;
            }
        }

        return end;
    }

    private readonly record struct Key(
        string Text,
        string Before,
        string After,
        FontFaceId Face,
        FontMetricOverrides? Overrides,
        TextDirection Direction,
        ScriptTag Script,
        LanguageSystemTag Language,
        bool Vertical,
        bool Ligatures,
        bool Kerning,
        bool SmallCaps,
        VariationCoordinates Coordinates);

    // Clusters are relative to the start of the item, so that the same word is found wherever it stands. The arrays are never changed.
    private sealed record Entry(ushort[] GlyphIds, int[] Clusters, GlyphPosition[] Positions, GlyphFlags[] Flags)
    {
        public static Entry Of(ShapedText shaped)
        {
            int[] clusters = shaped.Clusters.ToArray();
            for (int i = 0; i < clusters.Length; i++)
            {
                clusters[i] -= shaped.TextStart;
            }

            return new Entry(shaped.GlyphIds.ToArray(), clusters, shaped.Positions.ToArray(), shaped.Flags.ToArray());
        }

        public ShapedText ToShapedText(FontFace face, int start, int length, in ShapingRequest request)
        {
            if (start == 0)
            {
                return new ShapedText(face, start, length, request.Direction, request.Vertical, GlyphIds, Clusters, Positions, Flags);
            }

            int[] clusters = new int[Clusters.Length];
            for (int i = 0; i < clusters.Length; i++)
            {
                clusters[i] = Clusters[i] + start;
            }

            return new ShapedText(face, start, length, request.Direction, request.Vertical, GlyphIds, clusters, Positions, Flags);
        }
    }
}
